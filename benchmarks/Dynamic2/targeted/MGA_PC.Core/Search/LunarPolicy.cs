// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Threading;
using static System.Math;
namespace MGA_PC.Search
{
    public enum CaptureAssistMode
    {
        Disabled, SingleMoon
    }
    public sealed class PostFlybyPumpDownOptions
    {
        public bool Enabled
        {
            get; set;
        }
        public bool Permitted(bool interplanetaryComplete, int used, int requested) => Enabled && interplanetaryComplete && used >= 0 && requested > 0 && requested <= 6 - used;
    }
    [Serializable]
    public sealed class SecondaryMoonEncounter
    {
        public string Body; public double UT, PeR, EffectMps; public int Index;
        internal StateVector Entry; internal BodySnapshot Moon;
    }
    public sealed class CaptureMetrics
    {
        public string Moon; public double DirectCaptureDv, MoonAssistedCaptureDv, PostCaptureCircularizationDv, PeR, ApR, PhaseSeconds;
    }
    public static class LunarPolicy
    {
        public static bool Massive(BodySnapshot moon)
        {
            double orbitalSq = moon.CentralMu / moon.Axis;
            if (!(orbitalSq > 0 && moon.Soi > 2 * moon.Safe && 2 * moon.Mu / moon.Safe > .025 * orbitalSq))
                return false;
            if (moon.Mu > 1e-4 * moon.CentralMu)
                return true;
            // For low mass fractions, screen at a representative v-infinity
            // of one orbital speed. This turn is not a prediction of savings.
            double pe = PeriapsisSafety.ComputeSafePeriapsisRadius(moon, true);
            double turn = 2 * Sqrt(orbitalSq) / (1 + pe * orbitalSq / moon.Mu);
            return moon.Soi > 2 * pe && turn >= Max(100, .05 * Sqrt(orbitalSq)); // m/s
        }
        static StateVector Go(StateVector s, double mu, double dt)
        {
            if (KeplerPropagator.Propagate(s, mu, dt, out var y) != SolverStatus.Success)
                throw new ArithmeticException("Lunar arc");
            return y;
        }
        public static bool Shell(BodySnapshot m, double min, double max)
        {
            var a = m.Axis;
            var h = m.Epoch.R.Cross(m.Epoch.V);
            double e = (m.Epoch.V.Cross(h) / m.CentralMu - m.Epoch.R.Normalized()).Norm;
            return a * (1 - e) - m.Soi <= max && a * (1 + e) + m.Soi >= min;
        }
        public static SecondaryMoonEncounter Find(BodySnapshot m, StateVector start, double ut, double duration, int index = 0, CancellationToken token = default)
        {
            double mu = m.CentralMu;
            var h = start.R.Cross(start.V);
            double rp = h.NormSq / mu / (1 + (start.V.Cross(h) / mu - start.R.Normalized()).Norm);
            if (!(duration > 0 && rp > 0) || !Shell(m, rp, Max(start.R.Norm, Go(start, mu, duration).R.Norm)))
                return null;
            double mp = m.Epoch.R.Cross(m.Epoch.V).NormSq / mu / 2;
            double vmax = Sqrt(start.V.NormSq + 2 * mu / rp) + Sqrt(2 * mu / mp);
            StateVector Relative(double t)
            {
                var a = Go(start, mu, t);
                var b = m.At(ut - m.ReferenceUT + t);
                return new StateVector(a.R - b.R, a.V - b.V);
            }
            double last = 0;
            for (double t = 0; ;)
            {
                token.ThrowIfCancellationRequested();
                var s = Relative(t);
                double gap = s.R.Norm - m.Soi;
                if (gap <= 0)
                {
                    for (int k = 0; k < 36; k++)
                    {
                        double mid = (last + t) / 2;
                        if (Relative(mid).R.Norm > m.Soi)
                            last = mid;
                        else
                            t = mid;
                    }
                    s = Relative(t);
                    var j = s.R.Cross(s.V);
                    double e = (s.V.Cross(j) / m.Mu - s.R.Normalized()).Norm;
                    return new SecondaryMoonEncounter { Body = m.Name, UT = ut + t, PeR = j.NormSq / m.Mu / (1 + e), Entry = s, Moon = m, Index = index, EffectMps = e > 1 ? 2 * Sqrt(Max(0, s.V.NormSq - 2 * m.Mu / m.Soi)) / e : 0 };
                }
                if (t >= duration)
                    return null;
                last = t;
                t = Min(duration, t + Max(.001, gap / vmax));
            }
        }
        public static List<SecondaryMoonEncounter> Scan(BodySnapshot[] seq, Trajectory tr, Hierarchy tree, CancellationToken token)
        {
            var list = new List<SecondaryMoonEncounter>();
            for (int i = 0; i < seq.Length; i++)
            {
                var b = seq[i];
                foreach (var moon in tree.Children(b.Name))
                {
                    if (i > 0)
                    {
                        var hit = Find(moon, tr.LocalEntry[i], b.ReferenceUT + tr.InTime[i], tr.Tau[i] - tr.InTime[i], i, token);
                        if (hit != null)
                            list.Add(hit);
                    }
                    if (i + 1 < seq.Length)
                    {
                        var state = Go(tr.LocalExit[i], b.Mu, tr.Tau[i] - tr.OutTime[i]);
                        var hit = Find(moon, state, b.ReferenceUT + tr.Tau[i], tr.OutTime[i] - tr.Tau[i], i, token);
                        if (hit != null)
                            list.Add(hit);
                    }
                }
            }
            return list;
        }
        // Propagate the actual lunar hyperbola through the far side of its SOI.
        public static CaptureMetrics Capture(SecondaryMoonEncounter hit, StateVector direct, double targetPe, double apo, double shift = 0)
        {
            var m = hit.Moon;
            double mu = m.CentralMu;
            var s = hit.Entry;
            if (!Massive(m) || hit.PeR <= m.Safe || s.R.Dot(s.V) >= 0 || !(apo > targetPe))
                return null;
            double v2 = s.V.NormSq - 2 * m.Mu / m.Soi;
            if (v2 <= 0)
                return null;
            double dt = 2 * SoiCrossing.Transit(m.Mu, hit.PeR, m.Soi, Sqrt(v2));
            if (!MathCompat.IsFinite(dt))
                return null;
            var moon = m.At(hit.UT - m.ReferenceUT + dt);
            var y = Go(s, m.Mu, dt);
            var r = moon.R + y.R;
            var v = moon.V + y.V;
            double energy = v.NormSq - 2 * mu / r.Norm, prior = direct.V.NormSq - 2 * mu / direct.R.Norm;
            if (energy >= prior || r.Dot(v) >= 0)
                return null;
            var h = r.Cross(v);
            double pe = h.NormSq / mu / (1 + (v.Cross(h) / mu - r.Normalized()).Norm);
            if (pe <= m.CentralRadius || pe >= apo)
                return null;
            double Speed(double p) => Sqrt(2 * mu * (1 / p - 1 / (p + apo)));
            double cost = Sqrt(energy + 2 * mu / pe) - Speed(pe);
            if (cost < 0)
                return null;
            double plain = Sqrt(prior + 2 * mu / targetPe) - Speed(targetPe);
            if (cost >= plain)
                return null;
            return new CaptureMetrics
            {
                Moon = m.Name,
                DirectCaptureDv = plain,
                MoonAssistedCaptureDv = cost,
                PeR = pe,
                ApR = apo,
                PostCaptureCircularizationDv = Abs(pe * Speed(pe) - targetPe * Speed(targetPe)) / apo + Speed(targetPe) - Sqrt(mu / targetPe),
                PhaseSeconds = shift
            };
        }
        public static CaptureMetrics Polish(RouteHit hit, Hierarchy tree, CancellationToken token, BodySnapshot[] catalog, double window)
        {
            var t = hit.Path;
            int i = hit.Sequence.Length - 1;
            var b = hit.Sequence[i];
            // No departure model is needed for a passive preview. Use exactly
            // the same final SOI state and targeting algorithm as the flight plan.
            var encounters = new Encounter[i];
            encounters[i - 1] = new Encounter { body = b.Name, pe = t.Periapsis[i] };
            var plan = new FlightPlan
            {
                departure = new EjectionPlan { epochs = new[] { b.ReferenceUT + t.Tau[i] } },
                encounters = encounters,
                boundaries = new[] { Boundary.Create(hit.Sequence[i - 1], t, i - 1, true) },
                captureApo = hit.Problem.Apoapsis ?? 0,
                secondaryMoonEncounters = hit.SecondaryMoonEncounters.ToArray()
            };
            var solution = MoonBrake.Solve(plan, b, tree.Children(b.Name), Max(0, hit.Problem.MinRadius(i) - b.Safe), token);
            if (solution == null || solution.MatchedSaving <= 1)
                return null;
            return new CaptureMetrics
            {
                Moon = solution.Moon,
                DirectCaptureDv = solution.DirectEllipticalCaptureDv,
                MoonAssistedCaptureDv = solution.MoonAssistedEllipticalCaptureDv,
                PeR = solution.Pe,
                ApR = solution.Ap,
                PostCaptureCircularizationDv = solution.PostCaptureCircularizationDv
            };
        }
    }
}
