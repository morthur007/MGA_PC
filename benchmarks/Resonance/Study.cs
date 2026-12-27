// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Threading;
using MGA_PC.Search;
using static System.Math;

namespace MGA_PC;
static partial class Study
{
    internal static bool Enabled;
    static int pairs;
    internal static void Note(BodySnapshot[] seq)
    {
        if (Pair(seq)>0) Interlocked.Increment(ref pairs);
    }
    internal static int Pair(BodySnapshot[] seq)
    {
        for(int i=1;i+1<seq.Length;i++)
            if(seq[i].Name==seq[i+1].Name) return i;
        return 0;
    }
    // n:m means n planet years during m spacecraft revolutions.
    static readonly (int n,int m)[] Ratios={(1,1),(2,1),(3,2),(2,3)};
    internal static void Configure(MgaProblem p,int seed)
    {
        if(!Enabled || (p.PairIndex=Pair(p.Bodies))==0) return;
        (p.Years,p.Turns)=Ratios[(seed-42)%Ratios.Length];
        // The optimizer's repeated-leg coordinate now encodes cone azimuth.
        int k=p.PairIndex+1;
        p.Lower[k]=0.001;
        p.Upper[k]=2*PI+.001;
    }
    internal static bool Cone(MgaProblem p,StateVector a,Vec3d vin,double phase,out LambertArc arc)
    {
        arc=default;
        var body=p.Bodies[p.PairIndex];
        double axis=body.Axis*Pow((double)p.Years/p.Turns,2d/3);
        double speed2=p.Mu*(2/a.R.Norm-1/axis);
        double c=(speed2-a.V.NormSq-vin.NormSq)/(2*a.V.Norm*vin.Norm);
        if(!(Abs(c)<1)) return false;
        var h=a.V.Normalized();
        var normal=h.Cross(vin);
        if(normal.Norm<1e-10) return false;
        var y=normal.Normalized();
        var x=y.Cross(h);
        double angle=phase-.001-PI;
        var velocity=a.V+vin.Norm*(c*h+Sqrt(1-c*c)*(Cos(angle)*x+Sin(angle)*y));
        arc=new LambertArc(velocity,velocity,0,p.Turns);
        return true;
    }

    static Vec3d Read(double[] v,int i)=>new Vec3d(v[i],v[i+1],v[i+2]);
    static void Put(double[] v,int i,Vec3d a){v[i]=a.X; v[i+1]=a.Y; v[i+2]=a.Z;}

    // Pivoted elimination for the finite-difference shooting system.
    static bool Solve(double[,] a,double[] b)
    {
        int n=b.Length;
        for(int i=0;i<n;i++)
        {
            int k=i;
            for(int j=i+1;j<n;j++) if(Abs(a[j,i])>Abs(a[k,i])) k=j;
            if(!(Abs(a[k,i])>1e-13)) return false;
            for(int j=i;j<n;j++) (a[i,j],a[k,j])=(a[k,j],a[i,j]);
            (b[i],b[k])=(b[k],b[i]);
            for(int j=i+1;j<n;j++)
            {
                double f=a[j,i]/a[i,i];
                for(int l=i;l<n;l++) a[j,l]-=f*a[i,l];
                b[j]-=f*b[i];
            }
        }
        for(int i=n-1;i>=0;i--)
        {
            for(int j=i+1;j<n;j++) b[i]-=a[i,j]*b[j];
            b[i]/=a[i,i];
        }
        return true;
    }

    internal static Trajectory Close(MgaProblem p,double[] x,BodySnapshot[] catalog,CancellationToken token)
    {
        int n=p.Bodies.Length,k=p.PairIndex,d=6*(n-1);
        var vin=new Vec3d[n];
        var vout=new Vec3d[n];
        var entry=new StateVector[n];
        var exit=new StateVector[n];
        var vessel=p.Vessel;
        const double windowSeconds=3000;
        bool reducedPhase=true;
        var tr=new Trajectory(n);
        Trajectory Fail(SolverStatus status,string reason)
        {
            tr.Status=status; tr.Hazard=reason; return tr;
        }
        if(!p.Evaluate(x,vin,vout,token).Valid) return Fail(SolverStatus.InvalidInput,"seed");
        double span=p.Years*Arrival.Period(p.Bodies[k]);
        // Adjust the final leg and, for Jool, the Eve-Kerbin transfer too.
        int size=d+2+k;
        var z=new double[size];
        for(int i=0;i<n-1;i++)
        {
            Put(z,6*i,vout[i]);
            Put(z,6*i+3,vin[i+1]);
        }
        // Use a short signed propagation interval as an independent variable.
        // Its equality to flight time minus m periods is a separate constraint.
        Trajectory Residual(double[] q,double[] f)
        {
            for(int i=0;i<n-1;i++)
            {
                vout[i]=Read(q,6*i);
                vin[i+1]=Read(q,6*i+3);
            }
            for(int i=0;i<n;i++)
                tr.Tau[i]=(i>0?tr.Tau[i-1]:0)+(i==k+1?span+q[d]*100:x[i])
                    +(i==k+2?q[d+2]*1000:i==2 && k==2?q[d+3]*1000:0);
            tr.Status=SolverStatus.Success;
            tr.DeltaV=0;
            double geometry=0;
            // INSERT_BOUNDARIES
            for(int i=0;i<n-1;i++)
            {
                double start=tr.OutTime[i],end=tr.InTime[i+1],dt=end-start;
                if(dt<=0) return Fail(SolverStatus.NoSolution,"chronology");
                var a=exit[i]; var b=entry[i+1];
                if(i==k)
                {
                    double axis=1/(2/a.R.Norm-a.V.NormSq/p.Mu);
                    if(!(axis>0)) return Fail(SolverStatus.NoSolution,"unbound");
                    double t=q[d+1]*100;
                    if(KeplerPropagator.Propagate(a,p.Mu,t,out var check)!=SolverStatus.Success)
                        return Fail(SolverStatus.NoSolution,"coast");
                    Put(f,6*i,(check.R-b.R)/10000);
                    Put(f,6*i+3,check.V-b.V);
                    f[d]=(dt-t-p.Turns*2*PI*Sqrt(axis*axis*axis/p.Mu))/1000;
                    f[d+1]=vin[i].Norm-vout[i].Norm;
                    f[d+2]=vin[i+1].Norm-vout[i+1].Norm;
                    if(k==2) f[d+3]=vin[1].Norm-vout[1].Norm;
                }
                else
                {
                    if(LambertIzzo.Single(a.R,b.R,p.Mu,dt,out var arc)!=SolverStatus.Success)
                        return Fail(SolverStatus.NoSolution,"Lambert");
                    Put(f,6*i,arc.V0-a.V);
                    Put(f,6*i+3,arc.V1-b.V);
                    a=new StateVector(a.R,arc.V0);
                    b=new StateVector(b.R,arc.V1);
                }
                tr.Legs[i]=new Leg{Start=start,End=end,Departure=a,Arrival=b};
            }
            tr.Hazard=geometry>1e-10?"turn":null;
            return tr;
        }
        double Norm(double[] f)=>f.Max(a=>Abs(a));
        var f=new double[size];
        for(int step=0;step<24;step++)
        {
            token.ThrowIfCancellationRequested();
            if(Residual(z,f).Status!=SolverStatus.Success) return tr;
            tr.Iterations=step;
            tr.Residual=Norm(f);
            if(tr.Residual<1e-8)
            {
                for(int i=1;i<n;i++)
                {
                    double legTime=tr.Tau[i]-tr.Tau[i-1];
                    if(i!=k+1 && (legTime<p.Lower[i] || legTime>p.Upper[i]))
                        return Fail(SolverStatus.NoSolution,"bounds");
                }
                if(tr.Hazard!=null || tr.Tau[n-1]-tr.Tau[0]>p.Budget)
                    return Fail(SolverStatus.NoSolution,tr.Hazard??"budget");
                var repeated=tr.Legs[k].Departure;
                var h=repeated.R.Cross(repeated.V);
                double e=(repeated.V.Cross(h)/p.Mu-repeated.R.Normalized()).Norm;
                if(h.NormSq/(p.Mu*(1+e))<=p.Bodies[0].CentralRadius)
                    return Fail(SolverStatus.NoSolution,"star");
                // Replay the actual pre-burn parking state and both local halves.
                for(int j=0;j<n;j++)
                {
                    var body=p.Bodies[j];
                    if(j>0 && j<n-1)
                    {
                        if(tr.Burns[j].Norm>1e-6 || tr.Periapsis[j]<p.MinRadius(j) ||
                           KeplerPropagator.Propagate(tr.LocalEntry[j],body.Mu,tr.OutTime[j]-tr.InTime[j],out var local)!=SolverStatus.Success ||
                           (local.R-tr.LocalExit[j].R).Norm>1 || (local.V-tr.LocalExit[j].V).Norm>1e-5)
                            return Fail(SolverStatus.NoSolution,"local");
                    }
                    for(int side=0;side<2;side++)
                    {
                        bool inbound=side==0;
                        if(inbound?j==0:j==n-1) continue;
                        var leg=inbound?tr.Legs[j-1]:tr.Legs[j];
                        var state=inbound?leg.Arrival:leg.Departure;
                        var planet=body.At(inbound?leg.End:leg.Start);
                        var localState=inbound?tr.LocalEntry[j]:tr.LocalExit[j];
                        if(Abs(localState.R.Norm-body.Soi)>.1 || (localState.R.Dot(localState.V)<0)!=inbound ||
                           (state.R-planet.R-localState.R).Norm>1 || (state.V-planet.V-localState.V).Norm>1e-5)
                            return Fail(SolverStatus.NoSolution,"boundary");
                    }
                }
                foreach(var leg in tr.Legs)
                {
                    if(KeplerPropagator.Propagate(leg.Departure,p.Mu,leg.End-leg.Start,out var actual)!=SolverStatus.Success ||
                       (leg.PositionResidual=(actual.R-leg.Arrival.R).Norm)>1 || (actual.V-leg.Arrival.V).Norm>1e-5)
                        return Fail(SolverStatus.NoSolution,"replay");
                }
                var hazard=EncounterScanner.Scan(p,tr,catalog,token);
                if(hazard!=null) return Fail(SolverStatus.NoSolution,hazard);
                return tr;
            }
            var jac=new double[size,size];
            var test=new double[size];
            for(int j=0;j<size;j++)
            {
                double old=z[j],h=1e-4;
                z[j]=old+h;
                if(Residual(z,test).Status!=SolverStatus.Success) return tr;
                for(int i=0;i<size;i++) jac[i,j]=(test[i]-f[i])/h;
                z[j]=old;
            }
            if(!Solve(jac,f)) return Fail(SolverStatus.NonConvergence,"rank");
            double scale=1;
            for(;scale>=1d/128;scale*=.5)
            {
                var next=new double[size];
                for(int i=0;i<size;i++) next[i]=z[i]-scale*f[i];
                if(Residual(next,test).Status==SolverStatus.Success && Norm(test)<tr.Residual)
                { z=next; break; }
            }
            if(scale<1d/128) return Fail(SolverStatus.NonConvergence,"step");
        }
        return Fail(SolverStatus.NonConvergence,"limit");
    }
}
