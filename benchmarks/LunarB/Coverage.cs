using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static partial class Study {
    enum SegmentStatus { Feasible,Unknown,ProvenImpossible }
    // No continuous variation certificate for the arrival phase or departure.
    // A failed sample is not a proof about its neighbourhood.
    static double SegmentBound(SegmentStatus state,double w0,double w1,double variation=Inf,double error=0){
        if(state==SegmentStatus.ProvenImpossible)return Inf;
        if(state==SegmentStatus.Unknown||double.IsInfinity(variation))return 0;
        return Max(0,.5*(w0+w1-variation)-error);
    }
    static void Coverage(string t){
        var known=File.ReadLines("../LegDP/renew/"+t+"-best.csv").Skip(1).Select(x=>x.Split(',')[0]).ToArray();
        var lines=File.ReadLines("../LegDP/grid-Jool-"+t+".txt").Where(l=>l.StartsWith("L "));
        foreach(var line in lines){
            var f=line.Split(' ');
            var seq=f[1].Split('-').Select(n=>job.Catalog.Single(b=>b.Name==n)).ToArray();
            var order=new OrderedSearch(seq,false);
            int pair=order.PairIndex;
            double budget=pair==0?job.Budget:order.Budget;
            var p=new MgaProblem(seq,budget,altitudeMeters:seq.Select(Height).ToArray(),
                vessel:job.Vessel,t0:job.Start,launchWindow:job.Width);
            double lower=Inf,upper=0;int oldMask=0,newMask=0;
            for(int m=1;m<=(pair==0?1:2);m++){
                double lo=0,hi=0;
                for(int k=1;k<seq.Length;k++){
                    bool ret=pair!=0&&k==pair+1;
                    lo+=ret?m*Arrival.Period(seq[pair]):p.Lower[k];
                    hi+=ret?m*Arrival.Period(seq[pair]):p.Upper[k];
                }
                lower=Min(lower,lo);upper=Max(upper,Min(hi,budget));
                if(lo>budget)continue;
                // Earliest feasible arrival for every fixed departure. Each
                // non-return time interval is wider than the next body's grid step.
                int Samples(BodySnapshot b)=>(int)Ceiling(2*PI*Sqrt(Sqrt(b.CentralMu/b.Axis)/160));
                double Step(BodySnapshot b)=>Arrival.Period(b)/Samples(b);
                for(int j=0;j*Step(seq[0])<=job.Width;j++){
                    double launch=j*Step(seq[0]),time=launch;
                    bool valid=true;
                    for(int k=1;k<seq.Length;k++){
                        if(pair!=0&&k==pair+1){time+=m*Arrival.Period(seq[pair]);continue;}
                        double dt=Step(seq[k]);
                        if(p.Upper[k]-p.Lower[k]<dt)throw new Exception("Narrow time domain");
                        double next=Ceiling((time+p.Lower[k])/dt)*dt;
                        if(next>time+p.Upper[k]){valid=false;break;}
                        time=next;
                    }
                    if(!valid||time-launch>budget)continue;
                    newMask|=m;
                    if(time-launch<=120000000)oldMask|=m;
                }
            }
            bool witness=known.Contains(f[1]);
            var status=witness?SegmentStatus.Feasible:lower>budget?SegmentStatus.ProvenImpossible:SegmentStatus.Unknown;
            var bound=SegmentBound(status,0,0);
            if(witness&&double.IsInfinity(bound))throw new Exception("Lost known path");
            var reason=witness?"witness":status==SegmentStatus.ProvenImpossible?"budget":
                newMask==0?"no-grid-date":oldMask==0?"old-horizon":"dates-exist";
            Console.WriteLine($"CLASS {t} {f[1]} {f[2]} {(pair==0?"ordinary":"return")} {lower:R} {upper:R} {oldMask} {newMask} {status} {reason} {bound:R}");
        }
    }
}
