// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class LiveTarget
    {
        // Preserve the encounter times and target positions of the accepted itinerary.
        public static Vec3d Aim(StateVector current, double mu, Vec3d target, double dt)
        {
            if (LambertIzzo.Single(current.R, target, mu, dt, out var arc, current.R.Cross(current.V).Z < 0) != SolverStatus.Success)
                throw new ArithmeticException("Alvo de correção inacessível");
            return arc.V0 - current.V;
        }
        // The second pass can be reached by multiple Lambert arcs. Start from
        // the smallest correction on the live coast, then slide the entry point
        // along the SOI tangent at fixed UT until the local periapsis matches.
        public static Vec3d AimReturn(StateVector current, double mu, double ut, Boundary entry,
            double bodyMu, double targetPe, FlightPlan plan=null)
        {
            var aim = EjectionPlan.Read(entry.localR);
            var relative = EjectionPlan.Read(entry.localV);
            var direction = aim.Cross(relative).Cross(aim).Normalized();
            var planet = EjectionPlan.Read(entry.primaryR) - aim;
            var velocity = EjectionPlan.Read(entry.primaryV) - relative;
            double dt = entry.ut - ut;
            // After an internal DSM the remaining coast can change Lambert index as UT
            // advances. Recover its physical branch from the saved arrival state.
            int fixedIndex=-1;
            if(plan?.returnArc?.Length>0 && plan.IsReturn(entry.leg)){
                var split=ReturnArc.Load(plan);
                var end=new StateVector(EjectionPlan.Read(entry.lambertR),EjectionPlan.Read(entry.lambertV));
                if(split==null || split.Clockwise!=(current.R.Cross(current.V).Z<0) ||
                    KeplerPropagator.Propagate(end,mu,-dt,out var start)!=SolverStatus.Success)
                    throw new ArithmeticException("DSM branch");
                var reference=LambertIzzo.Solve(start.R,end.R,mu,dt,split.Clockwise,1);
                fixedIndex=reference.Solutions.FindIndex(a=>(a.V0-start.V).Norm<1e-5 && (a.V1-end.V).Norm<1e-5);
                if(fixedIndex<0)throw new ArithmeticException("DSM branch");
            }
            double Miss(double shift, out Vec3d burn)
            {
                var target = planet + aim.Norm * (aim + shift * direction).Normalized();
                var arcs = LambertIzzo.Solve(current.R, target, mu, dt, current.R.Cross(current.V).Z < 0, 1);
                double best = double.PositiveInfinity, miss = double.NaN;
                burn = default;
                for (int i=0;i<arcs.Solutions.Count;i++)
                {
                    if(fixedIndex>=0 && i!=fixedIndex)continue;
                    var arc=arcs.Solutions[i];
                    var dv = arc.V0 - current.V;
                    if (dv.Norm >= best || KeplerPropagator.Propagate(new StateVector(current.R, arc.V0),
                        mu, dt, out var state) != SolverStatus.Success || (state.R - target).Norm > 1) continue;
                    var local = new StateVector(state.R - planet, state.V - velocity);
                    if (!Search.MoonBrake.SafeInbound(local, bodyMu, 1, out double pe)) continue;
                    best = dv.Norm;
                    burn = dv;
                    miss = pe - targetPe;
                }
                if (!MathCompat.IsFinite(miss)) throw new ArithmeticException("Entrada da SOI inacessível no ajuste");
                return miss;
            }
            double offset = 0;
            for (int step = 0; step < 6; step++)
            {
                double error = Miss(offset, out var burn);
                if (Abs(error) < .1) return burn;
                double slope = (Miss(offset + 10, out _) - error) / 10;
                if (!(Abs(slope) > 1e-10)) break;
                offset -= error / slope;
            }
            throw new ArithmeticException("TCM sem convergência no encontro");
        }

        // Post-burn retargeting only. Fix the encounter position and epoch, varying
        // the incoming velocity there until both arcs meet continuously at the SOI.
        public static Vec3d AimEncounter(StateVector current, double primaryMu, double ut,
            Boundary entry, double bodyMu, double encounterUT)
        {
            StateVector At(StateVector state, double mu, double dt)
            {
                if (KeplerPropagator.Propagate(state, mu, dt, out var result) != SolverStatus.Success)
                    throw new ArithmeticException("Propagação da TCM inválida");
                return result;
            }
            var local = new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV));
            var planet = new StateVector(EjectionPlan.Read(entry.primaryR) - local.R, EjectionPlan.Read(entry.primaryV) - local.V);
            var target = At(local, bodyMu, encounterUT - entry.ut);
            Vec3d Residual(Vec3d velocity, out Vec3d correction)
            {
                var peri = new StateVector(target.R, velocity);
                double dt = entry.ut - encounterUT;
                for (int i = 0; i < 8; i++)
                {
                    var crossing = At(peri, bodyMu, dt);
                    double rate = crossing.R.Normalized().Dot(crossing.V);
                    double miss = crossing.R.Norm - local.R.Norm;
                    if (!(rate < 0 && dt < 0))
                        break;
                    if (Abs(miss) < .0001)
                    {
                        var body = At(planet, primaryMu, dt + (encounterUT - entry.ut));
                        if (LambertIzzo.Single(current.R, body.R + crossing.R, primaryMu, encounterUT - ut + dt,
                            out var arc, current.R.Cross(current.V).Z < 0) != SolverStatus.Success)
                            break;
                        correction = arc.V0 - current.V;
                        return arc.V1 - body.V - crossing.V;
                    }
                    dt -= miss / rate;
                }
                throw new ArithmeticException("Entrada da SOI inacessível no ajuste");
            }
            var v = target.V;
            for (int i = 0; i < 8; i++)
            {
                var f = Residual(v, out var burn);
                if (f.Norm < 1e-8)
                    return burn;
                const double h = .001;
                Vec3d Column(Vec3d d) => (Residual(v + d, out _) - Residual(v - d, out _)) / (2 * h);
                var a = Column(new Vec3d(h, 0, 0));
                var b = Column(new Vec3d(0, h, 0));
                var c = Column(new Vec3d(0, 0, h));
                double det = a.Dot(b.Cross(c));
                if (!(Abs(det) > 1e-12))
                    break;
                v -= new Vec3d(f.Dot(b.Cross(c)), a.Dot(f.Cross(c)), a.Dot(b.Cross(f))) / det;
            }
            throw new ArithmeticException("TCM sem convergência no encontro");
        }
        public static Vec3d EncounterBurn(StateVector actual, double mu, Boundary entry, Boundary exit, FlightNode planned)
        {
            if (planned.kind == "Flyby" && exit != null)
                return Aim(actual, mu, EjectionPlan.Read(exit.localR), exit.ut - planned.ut);
            if (planned.kind != "Capture")
                throw new ArgumentException("Falta saída do flyby");
            var arrival = new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV));
            if (KeplerPropagator.Propagate(arrival, mu, planned.ut - entry.ut, out var peri) != SolverStatus.Success)
                throw new ArithmeticException("Captura nominal inválida");
            // Preserve the post-burn specific energy. Cancel radial velocity in the measured plane.
            double speed2 = (peri.V + EjectionPlan.Read(planned.burn)).NormSq + 2 * mu * (1 / actual.R.Norm - 1 / peri.R.Norm);
            if (!(speed2 > 0 && speed2 < 2 * mu / actual.R.Norm))
                throw new ArithmeticException("Captura fora da órbita ligada");
            var tangent = actual.R.Cross(actual.V).Cross(actual.R).Normalized();
            return Sqrt(speed2) * tangent - actual.V;
        }
    }
}
