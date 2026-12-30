// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using static System.Math;

namespace MGA_PC.Search
{
    public static class SelectedRoute
    {
        const double Window = 3000;
        public static FlightPlan Refit(FlightPlan plan, BodySnapshot[] seq, StateVector ship, BodySnapshot[] moons = null, Action<string> trace = null, bool resynchronize = false, Hierarchy live = null, System.Threading.CancellationToken token = default)
        {
            try { return Run(plan, seq, ship, moons, trace,resynchronize,live,token); }
            catch (RefitFailure) { throw; }
            catch (Exception e) when (e is ArithmeticException || e is ArgumentException || e is InvalidOperationException)
            {
                throw new RefitFailure(plan, "Calculation", e.Message, "finite orbital solution", "A trajetória não fechou com a órbita atual.");
            }
        }

        static FlightPlan Run(FlightPlan plan, BodySnapshot[] seq, StateVector ship, BodySnapshot[] moons, Action<string> trace,bool resynchronize,Hierarchy live,System.Threading.CancellationToken token)
        {
            RefitFailure Bad(string field, object received, string expected, string hint = "Os dados da rota são incompatíveis.")
                => new RefitFailure(plan, field, received, expected, hint);
            var d = plan?.departure;
            int n = seq?.Length ?? 0;
            if (n < 2 || d?.sequence?.Length != n) throw Bad("Sequence.Length", n, ">=2, matching plan");
            if (d.epochs?.Length != n) throw Bad("Epochs.Length", d.epochs?.Length ?? -1, n.ToString());
            if (plan.nodes == null || plan.nodes.Any(node => node == null)) throw Bad("Nodes", "null", "maneuvers");
            if (plan.altitudes != null && plan.altitudes.Length != n) throw Bad("Altitudes.Length", plan.altitudes.Length, n.ToString());
            if (plan.encounters?.Length != n-1 || plan.encounters.Any(e => e == null)) throw Bad("Encounters.Length", plan.encounters?.Length ?? -1, (n-1).ToString());
            int mask = 0, dim = n;
            for (int i = 0; i < n; i++)
            {
                var b = seq[i];
                if (b == null || b.Name != d.sequence[i]) throw Bad($"Body[{i}].Name", b?.Name ?? "missing", d.sequence[i]);
                if (!MathCompat.IsFinite(b.ReferenceUT) || b.ReferenceUT != seq[0].ReferenceUT)
                    throw Bad($"Body[{i}].ReferenceUT", b.ReferenceUT, "finite, same as origin");
                if (!(b.Axis > 0 && MathCompat.IsFinite(b.Axis))) throw Bad($"Body[{i}].Axis", b.Axis, "positive finite");
                if (b.CentralMu != seq[0].CentralMu || b.CentralRadius != seq[0].CentralRadius)
                    throw Bad($"Body[{i}].Primary", RefitFailure.Value(b.CentralMu)+","+RefitFailure.Value(b.CentralRadius), "same mu,radius as origin");
                if (!MathCompat.IsFinite(d.epochs[i])) throw Bad($"Epochs[{i}]", d.epochs[i], "finite");
                if (i == 0) continue;
                double dt = d.epochs[i] - d.epochs[i-1];
                if (!(dt > 0 && MathCompat.IsFinite(dt))) throw Bad($"Leg[{i}].ToF", dt, ">0 finite", "Os horários das manobras estão fora de ordem.");
                if (plan.nodes.Any(node => node.kind == "DSM" && node.ut > d.epochs[i-1] && node.ut < d.epochs[i]))
                {
                    mask |= 1 << (i-1);
                    dim += 4;
                }
            }
            var split=ReturnArc.Load(plan);
            if(plan.returnArc!=null && plan.returnArc.Length>0){
                if(split==null || plan.resonantPair<1 || mask!=(1<<plan.resonantPair) ||
                    plan.nodes.Count(a=>a.kind=="DSM")!=1 || plan.returnBranch<0)
                    throw Bad("Return.DSM",mask,"one split return");
                mask=0;
                dim=n;
            }
            if (plan.seed != null && plan.seed.Length != dim || plan.seed == null && mask != 0)
                throw Bad("Length", plan.seed?.Length ?? 0, dim.ToString());
            double[] x = plan.seed == null ? new double[n] : (double[])plan.seed.Clone();
            if (plan.seed != null)
                for (int i = 0; i < dim; ++i)
                    if (!MathCompat.IsFinite(x[i]) || i > 0 && i < n && x[i] <= 0)
                        throw Bad($"X[{i}]", x[i], i > 0 && i < n ? "positive finite ToF" : "finite");
            double frozen = seq[0].ReferenceUT, sync = d.epochs[0] - frozen;
            if (!(sync > 10 && MathCompat.IsFinite(sync))) throw Bad("Leg[1].DepartureLead", sync, ">10 s", "O horário de partida já passou ou está próximo demais.");
            var alt = plan.altitudes?.ToArray() ?? seq.Select((b, i) => i == n-1 ? Max(b.Atmosphere, plan.encounters.Last().pe-b.Radius) : b.Atmosphere+10000).ToArray();
            for (int i = 0; i < n; ++i)
            {
                double r = seq[i].Radius + alt[i];
                if (!(r >= seq[i].Safe && r < seq[i].Soi))
                    throw Bad($"Body[{i}].MinPeR", r, "["+RefitFailure.Value(seq[i].Safe)+","+RefitFailure.Value(seq[i].Soi)+")", "Altitude insegura em "+seq[i].Name+".");
            }
            for(int i=1;i<n;i++)
                alt[i]=Max(alt[i],PeriapsisSafety.ComputeSafePeriapsisRadius(seq[i])-seq[i].Radius+PeriapsisSafety.Reserve);
            var origin = seq[0];
            var h = ship.R.Cross(ship.V);
            if (!(ship.R.Norm > 0 && h.Norm > 0 && MathCompat.IsFinite(ship.R.Norm + h.Norm)))
                throw Bad("Leg[1].Parking.R,H", RefitFailure.Value(ship.R.Norm)+","+RefitFailure.Value(h.Norm), "positive finite", "A órbita não tem posição ou momento angular válidos.");
            double ecc = (ship.V.Cross(h)/origin.Mu - ship.R.Normalized()).Norm;
            double parameter = h.NormSq / origin.Mu;
            double pe = parameter/(1+ecc), ap = parameter/(1-ecc);
            if (!(ecc < 1 && pe >= origin.Safe && ap < origin.Soi && ap >= origin.Radius+alt[0]))
                throw Bad("Leg[1].Parking.PeR,ApR,e", RefitFailure.Value(pe)+","+RefitFailure.Value(ap)+","+RefitFailure.Value(ecc),
                    "PeR>="+RefitFailure.Value(origin.Safe)+" ApR=["+RefitFailure.Value(origin.Radius+alt[0])+","+RefitFailure.Value(origin.Soi)+") e<1",
                    "Revise a órbita de estacionamento e a margem.");
            var end = seq[n-1];
            bool capture = plan.Brake != null || plan.nodes.Any(node => node.kind == "Capture");
            if (plan.captureApo != 0 && !(capture && plan.captureApo >= end.Radius+alt[n-1] && plan.captureApo < end.Soi))
                throw Bad($"Leg[{n-1}].CaptureApR", plan.captureApo, "0 or capture in ["+RefitFailure.Value(end.Radius+alt[n-1])+","+RefitFailure.Value(end.Soi)+")", "O apoastro de chegada está fora da faixa.");
            var p = new MgaProblem(seq, altitudeMeters: alt, capture: capture, vessel: ship,
                apoapsis: plan.captureApo > 0 ? (double?)plan.captureApo : null, dsmMask: mask, launchWindow: sync+Window);
            for (int i = n; i < dim; ++i)
                if (x[i] < p.Lower[i] || x[i] > p.Upper[i])
                    throw Bad($"DSM[{(i-n)/4}].X[{i}]", x[i], "["+RefitFailure.Value(p.Lower[i])+","+RefitFailure.Value(p.Upper[i])+"]");
            // Epochs[0] is a synchronized burn. It need not equal the seed epoch.
            // Anchor the original first duration at the first encounter, never at the old snapshot.
            double first = d.epochs[1]-frozen;
            double original = plan.seed == null ? sync : first - x[1];
            Trajectory tr;
            if (plan.resonantPair != 0)
            {
                int pair = plan.resonantPair;
                if (pair < 1 || pair > n-3 || seq[pair].Name != seq[pair+1].Name || (mask & (1 << pair)) != 0 || dim > n + 4 ||
                    plan.seed == null || plan.returnSolution == null || (plan.returnYears != 1 && plan.returnYears != 2))
                    throw Bad("Resonance", pair, "one internal 1:1 or 2:1 pair");
                p.SetReturn(pair, plan.returnYears);
                // The cone coordinate is an angle. The fitted time offsets and
                // asymptotes belong to the saved solution, not a fresh Lambert arc.
                x[0] = original;
                var catalog=live?.Children(d.parent) ?? seq;
                Trajectory RefineReturn()=>split==null
                    ? ResonantReturn.Close(p,x,catalog,token,plan.returnSolution)
                    : ResonantReturn.Split(p,x,catalog,token,plan.returnSolution,split);
                if(resynchronize && plan.Brake!=null){
                    // Lock the original epoch of the planet periapsis, not the
                    // launch phase of an orbit that has since drifted.
                    x[0]=sync;
                    double basis=first-sync, delta=0, previous=0, oldError=0;
                    // Near a root, subtracting two almost equal residuals from
                    // independent finite-SOI solves can flip the secant slope.
                    // Keep a resolved slope and bracket corrections of opposite sign.
                    const double epochTolerance=.001;
                    double slope=double.NaN;
                    double neg=double.NaN,pos=double.NaN;
                    tr=null;
                    for(int i=0;i<18;i++){
                        x[1]=basis+delta;
                        if(!(x[1]>=p.Lower[1] && x[1]<=p.Upper[1] && Abs(delta)<=Window))
                            throw Bad("Moon.Sync",delta,"first leg within flight limits");
                        tr=RefineReturn();
                        if(tr.Status!=SolverStatus.Success || tr.Branch!=plan.returnBranch)break;
                        double error=frozen+tr.Tau[n-1]-d.epochs[n-1];
                        trace?.Invoke(FormattableString.Invariant($"sync firstDelta={delta:R} arrivalDelta={error:R}"));
                        if(!MathCompat.IsFinite(error))throw Bad("Moon.Sync",error,"finite arrival epoch");
                        if(Abs(error)<epochTolerance)break;
                        if(error<0)neg=delta;else pos=delta;
                        if(i>0 && delta!=previous && error!=oldError &&
                            (!MathCompat.IsFinite(slope) || Abs(error-oldError)>32*epochTolerance))
                            slope=(error-oldError)/(delta-previous);
                        double next=i==0?1:delta-error/slope;
                        if(MathCompat.IsFinite(neg)&&MathCompat.IsFinite(pos)){
                            double lo=Min(neg,pos), hi=Max(neg,pos);
                            if(!(next>lo&&next<hi) || basis+next==x[1])
                                next=lo+(hi-lo)*.5;
                        }
                        if(!MathCompat.IsFinite(next)||basis+next==x[1])break;
                        previous=delta;oldError=error;delta=next;
                    }
                    if(tr.Status==SolverStatus.Success && Abs(frozen+tr.Tau[n-1]-d.epochs[n-1])>=epochTolerance)
                        throw Bad("Moon.Sync","no convergence","same arrival epoch","Não foi possível sincronizar a chegada com a lua. Refaça a busca com a órbita atual.");
                }else tr = RefineReturn();
                if (tr.Status == SolverStatus.Success && tr.Branch != plan.returnBranch)
                    throw Bad("Resonance.Branch", tr.Branch, plan.returnBranch.ToString());
            }
            else
            {
                for (int i = 1; i < n; ++i) x[i] = d.epochs[i]-d.epochs[i-1];
                x[0] = sync;
                for (int i = 1; i < n; ++i)
                {
                    double slack = 64*MathCompat.MachineEpsilon*Max(Abs(d.epochs[i]),Abs(d.epochs[i-1]));
                    if (x[i] < p.Lower[i]-slack || x[i] > p.Upper[i]+slack)
                        throw Bad($"Leg[{i}].ToF", x[i], "["+RefitFailure.Value(p.Lower[i])+","+RefitFailure.Value(p.Upper[i])+"]", $"O tempo de voo da perna {i} saiu da janela.");
                }
                if (!p.Evaluate(x).Valid)
                {
                    var failure = RefitFailure.Explain(plan,p,x,ship);
                    trace?.Invoke(failure.Message);
                    bool Try(double departure)
                    {
                        if (!(departure > 10 && Abs(departure-sync) <= Window && first-departure >= p.Lower[1] && first-departure <= p.Upper[1]))
                            return false;
                        x[0] = departure;
                        x[1] = first-departure;
                        return p.Evaluate(x).Valid;
                    }
                    bool valid = Try(original);
                    // DE often lands right on a turning-angle constraint. Re-evaluating
                    // the ephemerides at the new reference can change the last bits.
                    for (double step = .001; !valid && step <= Window; step *= 4)
                        valid = Try(original-step) || Try(original+step) || Try(sync-step) || Try(sync+step);
                    if (!valid) throw failure;
                    trace?.Invoke(FormattableString.Invariant($"selectedRefit route={RefitFailure.RouteOf(plan)} recovered shiftS={x[0]-sync:R} tof1={x[1]:R}"));
                }
                tr = TrajectoryRefiner.Refine(p, x, windowSeconds: Window, catalog:live?.Children(d.parent), token:token);
            }
            if (tr.Status == SolverStatus.InvalidInput && tr.Hazard == "seed") throw RefitFailure.Explain(plan,p,x,ship);
            if (tr.Status != SolverStatus.Success)
                throw Bad("GateC."+tr.Hazard, tr.Status, "Success", "O refino não fechou com a órbita atual.");
            if (Abs(tr.Tau[0]-sync) > Window)
                throw Bad("Leg[1].DepartureShift", tr.Tau[0]-sync, "[-3000,3000] s", "A partida saiu da janela escolhida.");
            var result = FlightPlan.Build(seq, tr, d.vessel, d.parent);
            result.altitudes = alt;
            result.seed = x;
            result.returnSeed = plan.returnSeed;
            result.searchVersion=plan.searchVersion;
            result.searchPhase=plan.searchPhase;
            result.captureApo = plan.captureApo;
            result.parkingRadius = plan.parkingRadius;
            result.arrivalMu = end.Mu;
            result.secondaryMoonEncounters = live==null?plan.secondaryMoonEncounters:LunarPolicy.Scan(seq,tr,live,token).ToArray();
            if(resynchronize && result.secondaryMoonEncounters?.Length>0)
                throw Bad("Moon.Sync","secondary encounter","clear path");
            if (plan.captureMode == CaptureAssistMode.SingleMoon)
            {
                var chosen = plan.Brake ?? throw Bad("Moon.Name", plan.selectedMoon ?? "missing", "available brake", "Seleção lunar incompleta.");
                if (moons == null || !moons.Any(m => m?.Name == chosen.Moon))
                    throw Bad("Moon.Ephemeris", "missing", chosen.Moon, "Efemérides lunares indisponíveis.");
                var solution = MoonBrake.Solve(result, seq.Last(), moons, chosen.Margin, ct:token, only: chosen.Moon, satelliteMargin: chosen.Clearance);
                if (solution == null || solution.Ballistic != chosen.Ballistic || solution.MoonAssistedEllipticalCaptureDv > chosen.MoonAssistedEllipticalCaptureDv + 1)
                    throw Bad("Moon.Brake", solution == null ? "unavailable" : RefitFailure.Value(solution.MoonAssistedEllipticalCaptureDv)+","+solution.Ballistic,
                        "dv<="+RefitFailure.Value(chosen.MoonAssistedEllipticalCaptureDv+1)+" ballistic="+chosen.Ballistic, "O freio lunar mudou. Revise a captura direta.");
                result.brakeOptions = new[] { solution };
                if (!plan.plane.Active()) return result.Choose(chosen.Moon);
                if (result.parkingRadius > 0) result = result.Choose(null);
                if (ArrivalPlane.Configure(result,end.CentralMu,plan.plane.requested,plan.directPlane))
                {
                    try { return result.Choose(chosen.Moon,plan.plane); }
                    catch (InvalidOperationException) { }
                }
                throw Bad("Moon.Plane",chosen.Moon,"same orientation","Inclinação incompatível após a lua. Use a captura direta.");
            }
            result.brakeOptions = plan.brakeOptions;
            if (result.parkingRadius > 0) result = result.Choose(null);
            if (plan.plane.Active() && !ArrivalPlane.Configure(result,end.CentralMu,plan.plane.requested,plan.plane))
                throw Bad("Arrival.Plane",plan.plane.requested,"same orientation","A orientação de chegada não pôde ser recuperada. Replaneje.");
            return result;
        }
    }
}
