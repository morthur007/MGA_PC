// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using static System.Math;

namespace MGA_PC
{
    // Orbit.xyz has the equatorial pole at +Z. Branch signs are invariant
    // under the rotation about that pole performed by FrameAlignment.
    [Serializable]
    public struct ArrivalPlane
    {
        // strategy: 0 free, 1 incoming plane, 2 capture, 3 apoapsis
        // aim: 0 original approach, 1 inclined asymptote, 2 equatorial apses
        public int strategy, aim, branch, approach;
        public double requested, achieved, minimum, fraction, correction, captureExtra, circleExtra;
        public double normalX, normalY, normalZ;
        public Vec3d Incoming() => new Vec3d(normalX,normalY,normalZ);
        public void SetIncoming(Vec3d value)
        {
            normalX=value.X;
            normalY=value.Y;
            normalZ=value.Z;
        }
        public bool Active() => strategy != 0;
        public bool Applies(int leg, FlightPlan plan) => Active() && leg == plan.encounters.Length;
        public double Goal() => Max(minimum, Min(180 - minimum, requested));
        public bool OnTarget(double angle) => Abs(angle - achieved) <= .1;
        public static double Inclination(StateVector state) =>
            Acos(MathCompat.Unit(state.R.Cross(state.V).Normalized().Z)) * 180 / PI;

        // Intersection of h.u=0 and h.z=cos(i) on the unit sphere.
        public static Vec3d Normal(Vec3d direction, double degrees, int side, out double limit)
        {
            var u = direction.Normalized();
            double length = Sqrt(u.X*u.X + u.Y*u.Y);
            limit = Atan2(Abs(u.Z), length) * 180 / PI;
            if (length < 1e-13) return new Vec3d(side, 0, 0);
            var east = new Vec3d(-u.Y / length, u.X / length, 0);
            var north = u.Cross(east);
            double c = MathCompat.Clamp(Cos(degrees * PI / 180) / length,-1,1);
            return c * north + side * Sqrt(Max(0, 1 - c*c)) * east;
        }

        static Vec3d Asymptote(StateVector state, double mu)
        {
            var h = state.R.Cross(state.V);
            var e = state.V.Cross(h) / mu - state.R.Normalized();
            double speed = Sqrt(state.V.NormSq - 2 * mu / state.R.Norm);
            double s = 1 / e.Norm;
            var r = e.Normalized();
            return speed * (s * r + Sqrt(1-s*s) * h.Normalized().Cross(r));
        }

        static StateVector Local(Boundary b) => new StateVector(EjectionPlan.Read(b.localR), EjectionPlan.Read(b.localV));

        // Rebuild the incoming hyperbola for each updated asymptote. Holding
        // the encounter epoch fixed prevents a TCM drifting to another pass.
        public bool Target(StateVector coast, double primaryMu, double ut, Boundary entry,
            double mu, double pe, double encounter, out Vec3d burn, out StateVector peri, out double limit)
        {
            var local = Local(entry);
            var body = new StateVector(EjectionPlan.Read(entry.primaryR)-local.R, EjectionPlan.Read(entry.primaryV)-local.V);
            double soi = local.R.Norm;
            var vin = Asymptote(local, mu);
            burn = default;
            peri = default;
            limit = 0;
            for (int i=0; i<24; i++)
            {
                double u = vin.Norm;
                if (!(u > 0)) return false;
                var normal = Normal(vin, requested, approach, out limit);
                if (aim == 2)
                {
                    // Set periapsis latitude to zero so both apses are nodes.
                    double z = vin.Z / u / Cos(Flyby.Half(u,mu,pe));
                    if (!(Abs(z) <= 1)) return false;
                    double angle = Asin(Abs(z)) * 180 / PI;
                    normal = Normal(vin, approach > 0 ? angle : 180-angle, vin.Z > 0 ? -1 : 1, out limit);
                }
                if (EjectionSolver.Basis(vin, normal, mu, pe, true, out var r, out var t) != SolverStatus.Success) return false;
                peri = new StateVector(pe*r, Flyby.Peri(u,mu,pe)*t);
                double transit = SoiCrossing.Transit(mu,pe,soi,u);
                double dt = encounter - ut - transit;
                if (!(dt > CourseCorrection.Buffer) ||
                    KeplerPropagator.Propagate(peri,mu,-transit,out var crossing) != SolverStatus.Success ||
                    KeplerPropagator.Propagate(body,primaryMu,encounter-entry.ut-transit,out var planet) != SolverStatus.Success ||
                    LambertIzzo.Single(coast.R,planet.R+crossing.R,primaryMu,dt,out var arc,coast.R.Cross(coast.V).Z<0) != SolverStatus.Success)
                    return false;
                var residual = arc.V1 - planet.V - crossing.V;
                if (residual.Norm < 1e-8)
                {
                    burn = arc.V0-coast.V;
                    return MathCompat.IsFinite(burn.Norm) &&
                        KeplerPropagator.Propagate(new StateVector(coast.R,arc.V0),primaryMu,dt,out var check)==SolverStatus.Success &&
                        (check.R-planet.R-crossing.R).Norm <= Max(1,2e-12*planet.R.Norm);
                }
                vin += residual;
            }
            return false;
        }

        public Vec3d Aim(FlightPlan plan, StateVector coast, double primaryMu, double ut,
            Boundary entry, double mu, double encounter)
        {
            if (aim == 0 || !Applies(entry.leg,plan))
                return LiveTarget.AimEncounter(coast,primaryMu,ut,entry,mu,encounter);
            if (!Target(coast,primaryMu,ut,entry,mu,plan.encounters.Last().pe,encounter,out var burn,out _,out _))
                throw new ArithmeticException("Arrival plane TCM");
            return burn;
        }

        static Vec3d Tangent(StateVector s) => s.R.Cross(s.V).Cross(s.R).Normalized();
        public Vec3d Burn(StateVector s, double speed, bool circle)
        {
            bool turn = strategy == (circle ? 3 : 2);
            var tangent = turn ? Normal(s.R, requested, branch, out _).Cross(s.R.Normalized()) : Tangent(s);
            return speed*tangent-s.V;
        }
        public Vec3d Capture(FlightPlan p, StateVector s, double mu)
        {
            double r = s.R.Norm;
            double ap = p.Brake != null ? (p.CircleRadius > 0 ? p.CircleRadius : p.Brake.Ap) :
                p.parkingRadius > 0 ? p.parkingRadius : p.captureApo;
            return Burn(s, ap > 0 ? Sqrt(mu*(2/r-2/(r+ap))) : Sqrt(mu/r),false);
        }

        public static bool Configure(FlightPlan plan, double primaryMu, double degrees, ArrivalPlane locked = default)
        {
            if (!(degrees >= 0 && degrees <= 180)) return false;
            var brake = plan.Brake;
            var entry = plan.boundaries.Last();
            var e = plan.encounters.Last();
            double mu = plan.arrivalMu, encounter = plan.departure.epochs.Last();
            var local = brake == null ? Local(entry) :
                new StateVector(EjectionPlan.Read(brake.ReturnR), EjectionPlan.Read(brake.ReturnV));
            double dt = brake == null ? encounter-entry.ut : brake.PeUT-brake.ExitUT;
            if (KeplerPropagator.Propagate(local,mu,dt,out var original)!=SolverStatus.Success) return false;
            Normal(brake == null ? Asymptote(local,mu) : original.R,degrees,1,out var minimum);
            var capture = plan.nodes.FirstOrDefault(n=>n.kind=="Capture");
            var circle = plan.nodes.FirstOrDefault(n=>n.kind=="Circularize");
            var exit = plan.boundaries[plan.boundaries.Length-2];
            double begin = Max(exit.ut, plan.nodes.Where(n=>n.kind=="DSM" && n.ut<entry.ut).Select(n=>n.ut).DefaultIfEmpty(exit.ut).Max());
            var last = new StateVector(EjectionPlan.Read(entry.primaryR),EjectionPlan.Read(entry.primaryV));
            double bestError = double.PositiveInfinity, bestCost = double.PositiveInfinity;
            ArrivalPlane best = default;
            Vec3d bestCap = default, bestCirc = default, bestTcm = default;
            double bestUT = 0;
            void Consider(ArrivalPlane option, StateVector at, Vec3d correction, double ut)
            {
                if (locked.Active() && (option.strategy != locked.strategy || option.aim != locked.aim ||
                    option.branch != locked.branch || option.approach != locked.approach)) return;
                var cap = capture == null ? default : option.Capture(plan,at,mu);
                var post = new StateVector(at.R, at.V+cap);
                Vec3d circ = default;
                if (circle != null)
                {
                    double r = plan.CircleRadius;
                    var apo = new StateVector(-r*at.R.Normalized(), -(post.R.Norm/r)*post.V);
                    circ = option.Burn(apo,Sqrt(mu/r),true);
                    post = new StateVector(apo.R,apo.V+circ);
                }
                option.SetIncoming(at.R.Cross(at.V).Normalized());
                option.achieved = Inclination(post);
                option.correction = correction.Norm;
                option.captureExtra = cap.Norm-(capture==null ? 0 : EjectionPlan.Read(capture.burn).Norm);
                option.circleExtra = circ.Norm-(circle==null ? 0 : EjectionPlan.Read(circle.burn).Norm);
                double error = Abs(degrees-option.achieved), cost = correction.Norm+cap.Norm+circ.Norm;
                if (!MathCompat.IsFinite(error+cost)) return;
                if (error <= .1) error = 0;
                if (error > bestError+1e-6 || Abs(error-bestError)<=1e-6 && cost >= bestCost) return;
                bestError=error; bestCost=cost; best=option; bestCap=cap; bestCirc=circ; bestTcm=correction; bestUT=ut;
            }
            void Turns(ArrivalPlane option, StateVector at, Vec3d dv, double ut)
            {
                if (capture==null) return;
                for(int side=-1;side<=1;side+=2)
                {
                    option.branch=side;
                    option.strategy=2;
                    Consider(option,at,dv,ut);
                    if(circle!=null){option.strategy=3;Consider(option,at,dv,ut);}
                }
            }
            Turns(new ArrivalPlane{requested=degrees,minimum=minimum},original,default,0);
            // With a lunar pass the incoming trajectory is fixed. A ballistic
            // capture with no burn can only keep its natural plane.
            if (brake != null && capture == null)
                Consider(new ArrivalPlane{requested=degrees,strategy=1},original,default,0);
            for(int side=-1;brake==null && side<=1;side+=2)
            for(int mode=1;mode<=2;mode++)
            {
                if (locked.Active() && (mode!=locked.aim || side!=locked.approach)) continue;
                if (mode==2 && capture==null) continue;
                foreach(double fraction in locked.Active() ? new[]{locked.fraction} : new[]{.05,.25,.5,.75})
                {
                    double ut=begin+(entry.ut-begin)*fraction;
                    if (ut-begin<CourseCorrection.Lead) continue;
                    if (KeplerPropagator.Propagate(last,primaryMu,ut-entry.ut,out var coast)!=SolverStatus.Success) continue;
                    var option=new ArrivalPlane{requested=degrees,approach=side,aim=mode,strategy=1,fraction=fraction};
                    if (!option.Target(coast,primaryMu,ut,entry,mu,e.pe,encounter,out var dv,out var at,out option.minimum)) continue;
                    if (mode==1) Consider(option,at,dv,ut);
                    Turns(option,at,dv,ut);
                }
            }
            if (!best.Active() || brake != null && !best.OnTarget(degrees)) return false;
            plan.plane=best;
            var nodes=plan.nodes.ToList();
            if (capture!=null) capture.burn=FlightPlan.V(bestCap);
            if (circle!=null) circle.burn=FlightPlan.V(bestCirc);
            if (best.aim!=0 && best.correction>1e-8)
                nodes.Add(new FlightNode{kind="TCM",body=plan.departure.parent,ut=bestUT,burn=FlightPlan.V(bestTcm)});
            plan.nodes=nodes.OrderBy(n=>n.ut).ToArray();
            plan.departure.total=plan.nodes.Sum(n=>EjectionPlan.Read(n.burn).Norm);
            return true;
        }
    }
}
