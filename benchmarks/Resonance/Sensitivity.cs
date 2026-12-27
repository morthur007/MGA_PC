// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using MGA_PC.Search;
using static System.Math;

namespace MGA_PC;
static partial class Study
{
    static StateVector Coast(StateVector s,double mu,double dt)
    {
        if(KeplerPropagator.Propagate(s,mu,dt,out var a)!=SolverStatus.Success)
            throw new ArithmeticException("propagation");
        return a;
    }

    // Perturb one encounter parameter at a time, keeping incoming v-infinity
    // fixed in the inertial frame. beta rotates the B-plane around that vector.
    static void Sensitivity(BodySnapshot b,Trajectory tr,int k,int turns)
    {
        var leg=tr.Legs[k];
        var inbound=tr.LocalEntry[k];
        var normal=inbound.R.Cross(inbound.V);
        double rp=tr.Periapsis[k];
        double u=Sqrt(inbound.V.NormSq-2*b.Mu/b.Soi);
        double half=Flyby.Half(u,b.Mu,rp);
        var r=(inbound.V.Cross(normal)/b.Mu-inbound.R.Normalized()).Normalized();
        var v=normal.Normalized().Cross(r);
        var a=Sin(half)*r+Cos(half)*v;
        var w=Sin(half)*v-Cos(half)*r;
        double mu=b.CentralMu;
        var dest=b.At(leg.End);
        void Trial(double dr,double degrees,double dt)
        {
            double h=Flyby.Half(u,b.Mu,rp+dr),beta=degrees*PI/180;
            var lateral=Cos(beta)*w+Sin(beta)*a.Cross(w);
            var radial=Sin(h)*a-Cos(h)*lateral;
            var tangent=Cos(h)*a+Sin(h)*lateral;
            if(SoiCrossing.Create(b,rp+dr,u,radial,tangent,false,out var crossing)!=SolverStatus.Success)
                throw new ArithmeticException("SOI");
            double exit=tr.Tau[k]+dt+crossing.Dt;
            var planet=b.At(exit);
            var solar=new StateVector(planet.R+crossing.Relative.R,planet.V+crossing.Relative.V);
            var uncorrected=Coast(solar,mu,leg.End-exit);
            double miss=(uncorrected.R-leg.Arrival.R).Norm;
            // Locate the shifted inward crossing near nominal entry.
            StateVector Relative(double offset)
            {
                var ship=Coast(solar,mu,leg.End-exit+offset);
                var body=b.At(leg.End+offset);
                return new StateVector(ship.R-body.R,ship.V-body.V);
            }
            double lo=-10000,hi=10000;
            string shift="no bracket";
            if(Relative(lo).R.Norm>b.Soi && Relative(hi).R.Norm<b.Soi)
            {
                for(int i=0;i<48;i++)
                {
                    double mid=(lo+hi)/2;
                    if(Relative(mid).R.Norm>b.Soi) lo=mid; else hi=mid;
                }
                bool safe=MoonBrake.SafeInbound(Relative(hi),b.Mu,PeriapsisSafety.ComputeSafePeriapsisRadius(b),out double raw);
                shift=$"entryShiftS={hi:F3} rawPeAltM={raw-b.Radius:F2} safe={safe}";
            }
            // A single impulsive recovery one Kerbin day after SOI exit.
            const double delay=21600;
            var at=Coast(solar,mu,delay);
            double flight=leg.End-exit-delay;
            var aim=tr.LocalEntry[k+1].R;
            var axis=aim.Cross(tr.LocalEntry[k+1].V).Cross(aim).Normalized();
            // Slide the target along the SOI at fixed UT to recover periapsis.
            double Target(double offset,out string metrics)
            {
                metrics="no recovery";
                var target=dest.R+b.Soi*(aim+offset*axis).Normalized();
                var sols=LambertIzzo.Solve(at.R,target,mu,flight,maxRevs:turns+1);
                foreach(var arc in sols.Solutions.OrderBy(arc=>(arc.V0-at.V).Norm))
                {
                    var corrected=new StateVector(at.R,arc.V0);
                    var back=Coast(corrected,mu,flight);
                    var local=new StateVector(back.R-dest.R,back.V-dest.V);
                    double err=(back.R-target).Norm;
                    if(err>1 || !MoonBrake.SafeInbound(local,b.Mu,PeriapsisSafety.ComputeSafePeriapsisRadius(b),out double pe))
                        continue;
                    metrics=$"tcm={(arc.V0-at.V).Norm:F6} entryErrorM={err:F5} dPeM={pe-tr.Periapsis[k+1]:F3} dVin={(back.V-leg.Arrival.V).Norm:F6} aimShiftM={offset:F2}";
                    return pe-tr.Periapsis[k+1];
                }
                return double.NaN;
            }
            double delta=0;
            string result="no recovery";
            for(int step=0;step<6;step++)
            {
                double diff=Target(delta,out result);
                if(Abs(diff)<.1) break;
                result="no recovery";
                if(!MathCompat.IsFinite(diff)) break;
                delta-=diff*10/(Target(delta+10,out _)-diff);
            }
            Console.WriteLine($"drM={dr} betaDeg={degrees} dtS={dt} missM={miss:F3} {shift} {result}");
        }
        Trial(0,0,0);
        foreach(double sign in new[]{-1d,1d})
        {
            Trial(sign*100,0,0);
            Trial(0,sign*.01,0);
            Trial(0,0,sign);
        }
    }

    static void Compare(BodySnapshot b,Trajectory tr,int k,int years,int turns,bool perturb)
    {
        var a=b.At(tr.Tau[k]);
        var leg=tr.Legs[k];
        double dt=Arrival.Period(b)*years;
        var exact=LambertIzzo.Solve(a.R,a.R,b.CentralMu,dt,maxRevs:turns);
        // Construct an independent point-planet solution using the inbound
        // asymptote at the accepted flyby and the fitted outbound azimuth.
        Vec3d Asymptote(bool incoming)
        {
            var s=incoming?tr.LocalEntry[k]:tr.LocalExit[k];
            double t=incoming?tr.InTime[k]:tr.OutTime[k];
            var pe=Coast(s,b.Mu,tr.Tau[k]-t);
            double u=Sqrt(s.V.NormSq-2*b.Mu/b.Soi);
            double h=Flyby.Half(u,b.Mu,tr.Periapsis[k]);
            return u*((incoming?1:-1)*Sin(h)*pe.R.Normalized()+Cos(h)*pe.V.Normalized());
        }
        var vin=Asymptote(true);
        var vout=Asymptote(false);
        var h=a.V.Normalized();
        var y=h.Cross(vin).Normalized();
        double angle=Atan2(vout.Dot(y),vout.Dot(y.Cross(h)));
        var model=new MgaProblem(new[]{b,b,b}){PairIndex=1,Years=years,Turns=turns};
        if(!Cone(model,a,vin,angle+PI+.001,out var point)) throw new ArithmeticException("cone");
        var check=Coast(new StateVector(a.R,point.V0),b.CentralMu,dt);
        var arcs=LambertIzzo.Solve(leg.Departure.R,leg.Arrival.R,b.CentralMu,leg.End-leg.Start,maxRevs:turns);
        var best=arcs.Solutions.OrderBy(s=>(s.V0-leg.Departure.V).Norm).First();
        Console.WriteLine($"exact={exact.Status} pointMissM={(check.R-a.R).Norm:R} energySpeedError={Abs((point.V0-a.V).Norm-vin.Norm):R} finiteTimeOffsetS={tr.Tau[k+1]-tr.Tau[k]-dt:F3} arcs={arcs.Solutions.Count} bestRev={best.Revolutions} dv0={(best.V0-leg.Departure.V).Norm:R} dv1={(best.V1-leg.Arrival.V).Norm:R} zeroRevError={(arcs.Solutions.First().V0-leg.Departure.V).Norm:F3}");
        if(perturb) Sensitivity(b,tr,k,turns);
    }
}
