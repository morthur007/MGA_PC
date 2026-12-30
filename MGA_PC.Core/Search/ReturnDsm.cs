// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Threading;

namespace MGA_PC.Search
{
    // One discrete location, four continuous coordinates. Only the caller knows
    // the final cost (arrival plane, lunar options and selected-route replay).
    public static class ReturnDsm
    {
        public static void Explore(MgaProblem problem, int pair, int years, int leg,
            double[] seed, int id, double[] solution, int branch, BodySnapshot[] catalog,
            Hierarchy tree, Func<RouteHit,double> validate, CancellationToken token, Action<Trajectory,string> trace=null,Action<double[,]> diagnose=null)
        {
            var seq = problem.Bodies;
            int n = seq.Length;
            if (leg < 0 || leg >= n-1 || leg == pair || seed.Length != n ||
                problem.Lower.Length != n+4 || !problem.Enabled(leg))
                throw new ArgumentException(nameof(leg));
            problem.SetReturn(pair, years);
            double best = double.PositiveInfinity;
            var center = new double[n+4];
            Array.Copy(seed, center, n);
            center[n] = .5;
            void Test(double[] x)
            {
                token.ThrowIfCancellationRequested();
                var tr = ResonantReturn.Close(problem, x, catalog, token, solution, diagnose);
                if (tr.Status != SolverStatus.Success || solution != null && tr.Branch != branch ||
                    tr.Legs[leg].Dsm.Offset <= 0 || !(tr.Legs[leg].Dsm.Burn.Norm > 0)) { trace?.Invoke(tr,tr.Hazard??"branch");return; }
                var hit = new RouteHit(seq, tr, tr.DeltaV, id, x);
                if (tree != null)
                {
                    hit.SecondaryMoonEncounters = LunarPolicy.Scan(seq,tr,tree,token);
                    if (hit.SecondaryMoonEncounters.Count != 0) { trace?.Invoke(tr,"moon");return; }
                }
                double cost = validate(hit);
                if (cost < best) { best = cost; center = x; }
            }
            // Fixed sweep per scale. No mutable vector escapes into a published plan.
            for (int level=0; level<3 || level<6 && double.IsInfinity(best); level++)
            {
                var origin = center;
                for (int j=level==0 ? 1 : 0; j<=3; j++)
                for (int sign=-1; sign<=1; sign+=2)
                {
                    var x = (double[])origin.Clone();
                    double step = j==0 ? .25 : problem.Upper[n+j]/512;
                    x[n+j] += sign*step/(1<<(level*2));
                    if (x[n+j] >= problem.Lower[n+j] && x[n+j] <= problem.Upper[n+j])
                        Test(x);
                }
            }
        }

        public static void Within(MgaProblem p,Trajectory reference,double[] seed,int id,BodySnapshot[] catalog,
            Hierarchy tree,Func<RouteHit,double> validate,CancellationToken token,
            Action<Trajectory,string> reject=null,Action<double[,]> diagnose=null)
        {
            int k=reference.Pair;
            if(k<1 || reference.Split!=null || reference.Legs.Any(l=>l.Dsm.Offset>0))throw new ArgumentException(nameof(reference));
            p.SetReturn(k,reference.Years);
            var start=ReturnArc.Compress(reference.Solution,reference.Legs.Length);
            foreach(double f in new[]{.25,.5,.75})
            {
                token.ThrowIfCancellationRequested();
                var anchor=ReturnArc.Anchor(p,reference,f);
                if(anchor==null){reject?.Invoke(null,"anchor");continue;}
                foreach(int sign in new[]{-1,1})
                {
                    var previous=start;
                    double angle=0,step=sign*1e-4;
                    double best=double.PositiveInfinity;
                    ReturnArc chosen=null;
                    double[] point=null;
                    bool Try(ReturnArc arc,double[] z,out Trajectory t)
                    {
                        token.ThrowIfCancellationRequested();
                        arc.Diagnose=diagnose;
                        t=ResonantReturn.Split(p,seed,catalog,token,z,arc);
                        arc.Diagnose=null;
                        if(t.Status!=SolverStatus.Success){
                            reject?.Invoke(t,t.Hazard??"solver");return false;
                        }
                        if(!(t.Legs[k].Dsm.Burn.Norm>1e-8)){reject?.Invoke(t,"zero");return false;}
                        var hit=new RouteHit(p.Bodies,t,t.DeltaV,id,seed);
                        if(tree!=null){
                            hit.SecondaryMoonEncounters=LunarPolicy.Scan(p.Bodies,t,tree,token);
                            if(hit.SecondaryMoonEncounters.Count!=0){reject?.Invoke(t,"moon");return false;}
                        }
                        double cost=validate(hit);
                        if(cost<best){best=cost;chosen=arc;point=t.Solution;}
                        return true;
                    }
                    for(int level=0;level<4;level++)
                    {
                        if(Try(anchor.Move(angle+step),previous,out var next)){
                            previous=next.Solution;angle+=step;step*=2;
                        }else step*=.5;
                    }
                    if(chosen==null)continue;
                    var center=chosen;
                    var z0=point;
                    foreach(int direction in new[]{-1,1})
                        Try(center.Move(center.Delta,direction*Math.Abs(center.Delta)),z0,out _);
                }
            }
        }
    }
}
