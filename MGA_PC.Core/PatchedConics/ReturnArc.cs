// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using static System.Math;
namespace MGA_PC
{
    // Delay is periapsis-to-periapsis excess over mP, never a reduced coast.
    internal sealed class ReturnArc
    {
        internal double Phi,Alpha,Delta,Fraction,Delay;
        internal int Parent,Index,Revs;
        internal bool Clockwise;
        internal Action<double[,]> Diagnose;
        internal double[] Save()=>new[]{Phi,Alpha,Delta,Fraction,Delay,Index,Revs,Clockwise?1d:0d};
        internal static ReturnArc Load(FlightPlan plan)
        {
            var v=plan.returnArc;
            if(v==null || v.Length!=8 || v.Any(a=>!MathCompat.IsFinite(a)) ||
                !(v[3]>0 && v[3]<1) || !(v[1]+v[2]>0 && v[1]+v[2]<PI) ||
                !(v[5]==0 || v[5]==1 || v[5]==2) || v[6]!=(v[5]==0?0:1) ||
                !(v[7]==0 || v[7]==1))return null;
            return new ReturnArc{Phi=v[0],Alpha=v[1],Delta=v[2],Fraction=v[3],Delay=v[4],
                Index=(int)v[5],Revs=(int)v[6],Clockwise=v[7]==1,Parent=plan.returnBranch};
        }
        internal ReturnArc Move(double delta, double azimuth=0){
            var b=(ReturnArc)MemberwiseClone();
            b.Delta=delta;b.Phi+=azimuth;b.Diagnose=null;
            return b;
        }
        internal static double[] Compress(double[] z,int legs) =>
            z.Take(6*legs).Concat(z.Skip(6*legs+2)).ToArray();
        static Vec3d Read(double[] q,int i)=>new Vec3d(q[i],q[i+1],q[i+2]);
        internal static ReturnArc Anchor(MgaProblem p,Trajectory t,double fraction)
        {
            int k=t.Pair;
            var a=t.Legs[k];
            var h=p.Bodies[k].At(t.Tau[k]).V.Normalized();
            var v=Read(t.Solution,6*k);
            var normal=h.Cross(Read(t.Solution,6*k-3));
            if(normal.Norm<1e-10 || !(fraction>0 && fraction<1))return null;
            var y=normal.Normalized();var x=y.Cross(h);
            double dt=a.End-a.Start;
            if(KeplerPropagator.Propagate(a.Departure,p.Mu,fraction*dt,out var mid)!=SolverStatus.Success)return null;
            bool cw=mid.R.Cross(mid.V).Z<0;
            var arcs=LambertIzzo.Solve(mid.R,a.Arrival.R,p.Mu,dt-fraction*dt,cw,1).Solutions;
            int i=arcs.FindIndex(r=>(r.V0-mid.V).Norm<1e-5 && (r.V1-a.Arrival.V).Norm<1e-5);
            if(i<0)return null;
            return new ReturnArc{Phi=Atan2(v.Dot(y),v.Dot(x)),Alpha=Atan2(h.Cross(v).Norm,h.Dot(v)),
                Fraction=fraction,Delay=100*t.Solution[6*t.Legs.Length],Parent=t.Branch,
                Index=i,Revs=arcs[i].Revolutions,Clockwise=cw};
        }
        internal bool Resolve(Vec3d start,Vec3d end,double mu,double dt,out LambertArc arc)
        {
            arc=default;
            var arcs=LambertIzzo.Solve(start,end,mu,dt,Clockwise,1).Solutions;
            if(Index<0 || Index>=arcs.Count || arcs[Index].Revolutions!=Revs)return false;
            arc=arcs[Index];
            return true;
        }
        internal bool Match(MgaProblem p,double tau,Vec3d vin,Vec3d vout,StateVector a,StateVector b,
            double dt,out Impulse impulse,out Vec3d angular,out Vec3d terminal)
        {
            angular=terminal=default;
            impulse=default;
            var h=p.Bodies[p.PairIndex].At(tau).V.Normalized();
            var normal=h.Cross(vin);
            double alpha=Alpha+Delta;
            if(normal.Norm<1e-10 || !(alpha>0 && alpha<PI && Fraction>0 && Fraction<1))return false;
            var y=normal.Normalized();var x=y.Cross(h);
            var u=Cos(Phi)*x+Sin(Phi)*y;
            if(vout.Dot(Cos(alpha)*h+Sin(alpha)*u)<=0)return false;
            angular=new Vec3d(vout.Dot(Cos(alpha)*u-Sin(alpha)*h),vout.Dot(h.Cross(u)),0);
            impulse.Offset=dt*Fraction;
            if(KeplerPropagator.Propagate(a,p.Mu,impulse.Offset,out impulse.Before)!=SolverStatus.Success ||
                !Resolve(impulse.Before.R,b.R,p.Mu,dt-impulse.Offset,out var arc))return false;
            impulse.Burn=arc.V0-impulse.Before.V;
            terminal=arc.V1-b.V;
            return true;
        }
        internal bool Check(Leg leg,double mu)
        {
            double sweep=0;
            foreach(var s in leg.Segments()){
                var a=s.Departure;
                var h=a.R.Cross(a.V);
                if((h.Z<0)!=Clockwise || h.Norm==0)return false;
                double angle=Atan2(h.Normalized().Dot(a.R.Cross(s.Arrival.R)),a.R.Dot(s.Arrival.R));
                double inv=2/a.R.Norm-a.V.NormSq/mu;
                double laps=inv>0 ? Floor((s.End-s.Start)*Sqrt(mu*inv*inv*inv)/(2*PI)) : 0;
                sweep+=angle+(angle<0 ? 2*PI : 0)+laps*2*PI;
            }
            return Abs(sweep-2*PI)<PI;
        }
    }
}
