// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public enum CostModel
    {
        Oberth, PyKep
    }
    public sealed partial class MgaProblem
    {
        readonly struct Ephemeris
        {
            readonly StateVector epoch; readonly double mu;
            public Ephemeris(BodySnapshot b)
            {
                epoch = b.Epoch;
                mu = b.CentralMu;
            }
            public StateVector At(double t)
            {
                if (KeplerPropagator.Propagate(epoch, mu, t, out var s) != SolverStatus.Success)
                    throw new ArithmeticException();
                return s;
            }
        }
        readonly Ephemeris[] states;
        // Owned by one sequence worker. Exact time keys, never interpolate.
        struct Sample { public double Tau; public StateVector Value; public bool Ready; }
        struct LegMemo { public double Start, Duration; public LambertArc Arc; public bool Ready; }
        internal int PairIndex { get; private set; }
        internal int Years { get; private set; }
        double returnDuration;
        internal void SetReturn(int pair, int years)
        {
            if (pair < 1 || pair+2 >= Bodies.Length || Bodies[pair].Name != Bodies[pair+1].Name ||
                offsets[pair] != 0 || (Lower.Length != Bodies.Length && Lower.Length != Bodies.Length + 4) || (years != 1 && years != 2))
                throw new ArgumentException(nameof(pair));
            PairIndex = pair;
            Years = years;
            returnDuration = years * Search.Arrival.Period(Bodies[pair]);
            // The return coordinate encodes cone azimuth, never seconds.
            Lower[pair+1] = .001;
            Upper[pair+1] = 2 * PI + .001;
        }
        internal double LegDuration(double[] x,int i) =>
            PairIndex != 0 && i == PairIndex+1 ? returnDuration : x[i];

        Sample[] samples;
        LegMemo[] arcs;
        internal void PrepareSearch()
        {
            samples = new Sample[128 * states.Length];
            if (Lower.Length == Bodies.Length) arcs = new LegMemo[128 * (states.Length-1)];
        }
        static int Slot(double t)
        {
            long bits = BitConverter.DoubleToInt64Bits(t);
            return (int)((bits ^ (bits >> 32) ^ (bits >> 17) ^ (bits >> 9)) & 127);
        }
        StateVector State(int i, double tau)
        {
            if (samples == null) return states[i].At(tau);
            ref var entry = ref samples[128*i + Slot(tau)];
            if (entry.Ready && entry.Tau == tau) return entry.Value;
            var value = states[i].At(tau);
            entry = new Sample { Tau=tau, Value=value, Ready=true };
            return value;
        }
        SolverStatus LegAt(int i, double[] x, Vec3d a, Vec3d b, double start, double dt, out LambertArc arc, out Impulse impulse)
        {
            if (arcs == null) return Transfer(i,x,a,b,dt,out arc,out impulse);
            ref var entry = ref arcs[128*i + (Slot(start)^Slot(dt))];
            if (entry.Ready && entry.Start == start && entry.Duration == dt)
            {
                impulse=default;
                arc=entry.Arc;
                return SolverStatus.Success;
            }
            var status = Transfer(i,x,a,b,dt,out arc,out impulse);
            if (status==SolverStatus.Success)
                entry = new LegMemo { Start=start, Duration=dt, Arc=arc, Ready=true };
            return status;
        }
        public readonly BodySnapshot[] Bodies;
        public readonly double[] Lower, Upper;
        private readonly double[] minimum;
        public double MinRadius(int i) => minimum[i];
        public readonly bool Capture;
        public readonly double? Apoapsis;
        readonly ParkingEstimate? parking;
        public readonly StateVector? Vessel;
        public readonly double Budget;
        public readonly CostModel Model;
        public double Mu => Bodies[0].CentralMu;
        internal static double TransferScale(BodySnapshot prev, BodySnapshot next) =>
            PI * Sqrt(Pow((prev.Axis + next.Axis) / 2, 3) / next.CentralMu);
        internal static double MinTime(BodySnapshot prev, BodySnapshot next, double h) =>
            (prev.Name == next.Name ? 1.1 : .35) * h;
        public MgaProblem(BodySnapshot[] bodies, double budget = double.PositiveInfinity, CostModel model = CostModel.Oberth, double[] altitudeMeters = null, bool capture = true, StateVector? vessel = null, double? apoapsis = null, int dsmMask = 0, double t0 = 0, double? launchWindow = null)
        {
            if (bodies.Length < 2 || !(budget > 0))
                throw new ArgumentException();
            states = Array.ConvertAll(bodies, b => new Ephemeris(b));
            Bodies = (BodySnapshot[])bodies.Clone();
            Budget = budget;
            Model = model;
            Capture = capture;
            Apoapsis = apoapsis;
            minimum = new double[bodies.Length];
            if (altitudeMeters != null && altitudeMeters.Length != bodies.Length)
                throw new ArgumentException("One altitude per encounter");
            int dim = bodies.Length;
            offsets = new int[dim - 1];
            for (int i = 0; i < offsets.Length && i < 31; i++)
                if ((dsmMask & (1 << i)) != 0)
                {
                    offsets[i] = dim;
                    dim += 4;
                }
            Lower = new double[dim];
            Upper = new double[dim];
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (i>0 && b.Soi<=Search.PeriapsisSafety.ComputeSafePeriapsisRadius(b)+Search.PeriapsisSafety.Reserve) noCorridor=true;
                minimum[i] = altitudeMeters == null ? b.Safe : b.Radius + altitudeMeters[i];
                if (i > 0 && minimum[i] >= b.Safe && b.Soi>Search.PeriapsisSafety.ComputeSafePeriapsisRadius(b)+Search.PeriapsisSafety.Reserve)
                    minimum[i]=Max(minimum[i],Search.PeriapsisSafety.ComputeSafePeriapsisRadius(b)+Search.PeriapsisSafety.Reserve);
                if (i == bodies.Length - 1 && apoapsis.HasValue && !(capture && apoapsis.Value >= minimum[i] && apoapsis.Value < b.Soi))
                    throw new ArgumentException("Apoastro requer rp <= ra < SOI e captura ligada");
                if (!(minimum[i] >= b.Safe && minimum[i] < b.Soi))
                    throw new ArgumentOutOfRangeException(b.Name, "Periapsis must clear atmosphere and lie inside SOI");
                if (b.CentralMu != Mu || b.ReferenceUT != bodies[0].ReferenceUT || b.CentralRadius != bodies[0].CentralRadius || !(b.Axis > 0))
                    throw new ArgumentException();
                if (i == 0 && vessel.HasValue)
                {
                    Vessel = vessel;
                    parking = new ParkingEstimate(vessel.Value, b, minimum[0]);
                }
                var prev = bodies[Max(0, i - 1)];
                double h = TransferScale(prev,b);
                bool same = prev.Name == b.Name;
                Lower[i] = i == 0 ? 0 : MinTime(prev,b,h);
                Upper[i] = i == 0 ? 4 * h : same ? 3.9 * h : 1.85 * h;
                for (int earlier = 0; earlier < i - 1; earlier++)
                    if (bodies[earlier].Name == b.Name)
                        Upper[i] = Max(Upper[i], 1.95 * 2 * PI * Sqrt(Pow(b.Axis, 3) / Mu));
            }
            Lower[0] = t0;
            Upper[0] = t0 + (launchWindow ?? Upper[0]);
            if (!(t0 >= 0 && Upper[0] > t0 && MathCompat.IsFinite(Upper[0])))
                throw new ArgumentException("Janela de partida inválida");
            if (dim > bodies.Length)
            {
                Ballistic = new MgaProblem(bodies, budget, model, altitudeMeters, capture, vessel, apoapsis, 0, t0, launchWindow);
                for (int i = 0; i < offsets.Length; i++)
                {
                    int k = offsets[i];
                    if (k == 0)
                        continue;
                    Lower[k] = .1;
                    Upper[k] = .9;
                    for (int j = k + 1; j <= k + 3; j++)
                        Lower[j] = -(Upper[j] = .12 * Sqrt(Mu / bodies[i].Axis));
                }
            }
        }

        public double CircularArrival(double speed)
        {
            int i = Bodies.Length - 1;
            return Flyby.Peri(speed, Bodies[i].Mu, minimum[i]) - Sqrt(Bodies[i].Mu / minimum[i]);
        }
        public double Burn(int i, double speed)
        {
            if (!Capture && i == Bodies.Length - 1)
                return 0;
            var b = Bodies[i];
            double r = minimum[i];
            if (i == Bodies.Length - 1 && Apoapsis.HasValue)
                return Flyby.Peri(speed, b.Mu, r) - Sqrt(2 * b.Mu * (1 / r - 1 / (r + Apoapsis.Value)));
            return Flyby.Peri(speed, b.Mu, r) - Sqrt(b.Mu / r);
        }
        public Score Evaluate(double[] x, System.Threading.CancellationToken token = default) => Evaluate(x, null, null, token);
        readonly bool noCorridor;
        internal long Calls;
        internal Score Evaluate(double[] x, Vec3d[] incoming, Vec3d[] outgoing, System.Threading.CancellationToken token = default, double ceiling = double.PositiveInfinity)
        {
            Calls++;
            if (noCorridor || x.Length != Lower.Length || !MathCompat.IsFinite(x[0]))
                return Score.Bad;
            double total = 0;
            for (int i = 1; i < Bodies.Length; i++)
            {
                if (!(x[i] > 0))
                    return Score.Bad;
                total += LegDuration(x,i);
            }
            if (!MathCompat.IsFinite(total))
                return Score.Bad;
            if (total > Budget)
                return new Score(total / Budget - 1, double.PositiveInfinity);
            double tau = x[0], dv = 0, violation = 0;
            var a = State(0,tau);
            Vec3d vin = default;
            for (int i = 1; i < Bodies.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                double start = tau;
                tau += LegDuration(x,i);
                var b = State(i,tau);
                LambertArc arc;
                Impulse impulse = default;
                if (PairIndex != 0 && i == PairIndex+1)
                {
                    if (!ResonantReturn.Cone(this,a,vin,x[i],out arc)) return Score.Bad;
                }
                else if (LegAt(i - 1, x, a.R, b.R, start, x[i], out arc, out impulse) != SolverStatus.Success)
                    return Score.Bad;
                dv += impulse.Burn.Norm;
                var vout = arc.V0 - a.V;
                var body = Bodies[i - 1];
                if (outgoing != null)
                    outgoing[i - 1] = vout;
                if (i == 1 && parking.HasValue)
                {
                    var estimate = parking.Value.Estimate(vout);
                    dv += estimate.DeltaV;
                    violation += estimate.Violation;
                }
                else if (i == 1)
                    dv += Burn(0, vout.Norm);
                else
                {
                    double proxy = 0;
                    if (!(vin.NormSq > 0 && vout.NormSq > 0 && MathCompat.IsFinite(vin.NormSq+vout.NormSq)) ||
                        (Model == CostModel.PyKep && Flyby.Constraints(vin, vout, body.Mu, minimum[i - 1], out _, out _, out proxy) != SolverStatus.Success))
                        return Score.Bad;
                    double miss;
                    double rp = samples == null
                        ? Flyby.Radius(vin,vout,body.Mu,minimum[i-1],body.Soi,out miss)
                        : Flyby.SearchRadius(vin,vout,body.Mu,minimum[i-1],body.Soi,out miss);
                    violation += miss;
                    dv += Model == CostModel.PyKep ? proxy : Flyby.Oberth(vin.Norm, vout.Norm, body.Mu, rp);
                }
                if (dv >= ceiling || (violation > 0 && ceiling < double.PositiveInfinity))
                    return Score.Bad;
                vin = arc.V1 - b.V;
                if (incoming != null)
                    incoming[i] = vin;
                a = b;
            }
            dv += Burn(Bodies.Length - 1, vin.Norm);
            return new Score(violation, dv);
        }
    }
}
