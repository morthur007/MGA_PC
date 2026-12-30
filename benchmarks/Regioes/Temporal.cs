using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static partial class Study {
    static bool scalar;
    static long prefixes,complete;
    // Relaxed shortest number of legs to/from a node. Long TOFs require a prior visit.
    static void Temporal(Node[][] times){
        long total=0,dead=0;
        void Walk(Node n,int phase){
            int a=n.b;
            if(a==goal){n.post=0;return;}
            if(a==start&&n.t<=job.Start+job.Width)n.pre=0;
            for(int b=0;b<N;b++){
                if(a==b)continue;
                double scale=MgaProblem.TransferScale(bodies[a],bodies[b]);
                double lo=MgaProblem.MinTime(bodies[a],bodies[b],scale);
                double hi=Min(job.Budget,Max(1.85*scale,b==goal?0:1.95*Arrival.Period(bodies[b])));
                int first=Max(0,(int)Floor((n.t-job.Start+lo)/step[b]));
                for(int j=first;j<times[b].Length;j++){
                    Node dest=times[b][j];
                    double dt=dest.t-n.t;
                    if(dt>hi)break;
                    if(dt<lo)continue;
                    int before=Max(n.pre,dt<=1.85*scale?0:b==start?1:2);
                    if(phase==0)dest.pre=Min(dest.pre,before+1);
                    else{
                        n.post=Min(n.post,dest.post+1);
                        total++;
                        if(before+1+dest.post>5)dead++;
                    }
                }
            }
        }
        foreach(var n in nodes)Walk(n,0);
        for(int k=nodes.Length-1;k>=0;k--)Walk(nodes[k],1);
        Console.WriteLine($"TEMPORAL {total} dead={dead} alive={total-dead}");
    }
}
