using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static partial class Study {
    const double Inf=double.PositiveInfinity;
    static readonly ParallelOptions parallel=new ParallelOptions{MaxDegreeOfParallelism=8};
    static BodySnapshot[] bodies,moons;
    static int start,goal,N;
    static double[] step,rmin;
    static double safe;
    static ParkingEstimate parking;
    static double Capture(double u)
    {
        double mu=job.To.Mu,pe=rmin[goal],energy=u*u/2,loss=0;
        double direct=Sqrt(2*(energy+mu/pe))-Sqrt(mu/pe);
        foreach(var m in moons){
            double vm=Sqrt(mu/m.Axis),vs=Sqrt(u*u+2*vm*vm);
            double rp=MoonBrake.SafeRadius(m,Arrival.Margin(m));
            double w=Max(Abs(vs-vm),Min(vs+vm,Sqrt(m.Mu/rp)));
            loss=Max(loss,2*vm*w/(1+rp*w*w/m.Mu));
        }
        double after=energy-loss;
        if(after<=-mu/(2*pe))return 0;
        return Min(direct,(after+mu/(2*pe))/Sqrt(2*(after+mu/safe)));
    }

    sealed class Node {
        public int b,pre=99,post=99;
        public bool enabled=true;
        public double t;
        public StateVector state;
        public List<int> incoming=new(), outgoing=new();
        public Edge[] batch;
    }
    readonly struct End {
        public readonly double speed,half;
        public readonly Vec3d dir;
        public End(Vec3d v,int b){
            speed=Sqrt(v.NormSq+2*bodies[b].Mu/rmin[b]);
            half=Flyby.Half(v.Norm,bodies[b].Mu,rmin[b]);
            dir=v.Normalized();
        }
    }
    struct Edge {
        public Node from,to;
        public End p,q;
        public double initial,arrival;
    }
    static Edge[] edges;
    static Node[] nodes;
    static double[][] H,W;
    static double Gap(in End a,in End b) =>
        a.dir.Dot(b.dir)>=Cos(a.half+b.half)?Abs(a.speed-b.speed):Inf;

    static void Build(bool small,double horizon){
        bodies=job.Catalog.Where(b=>Hierarchy.Useful(b)||b==job.To||b==job.From).OrderBy(b=>b.Axis).ToArray();
        N=bodies.Length; start=Array.IndexOf(bodies,job.From);goal=Array.IndexOf(bodies,job.To);
        moons=job.Tree.Children(job.To.Name).Where(LunarPolicy.Massive).ToArray();
        rmin=bodies.Select(b=>b.Radius+Height(b)).ToArray();
        safe=PeriapsisSafety.ComputeSafePeriapsisRadius(job.To);
        parking=new ParkingEstimate(job.Vessel.Value,job.From,rmin[start]);

        step=bodies.Select(b=>Arrival.Period(b)/Ceiling(2*PI*Sqrt(Sqrt(b.CentralMu/b.Axis)/160))*(small?6:1)).ToArray();
        var times=bodies.Select((b,i)=>Enumerable.Range(0,1+(int)((job.Width+horizon)/step[i]))
            .Select(j=>new Node{b=i,t=job.Start+j*step[i],state=b.At(job.Start+j*step[i])}).ToArray()).ToArray();
        nodes=times.SelectMany(a=>a).OrderBy(a=>a.t).ToArray();
        Temporal(times);
        Parallel.ForEach(nodes,parallel,n=>{
            int a=n.b;
            var list=new List<Edge>();
            for(int b=0;b<N&&a!=goal;b++){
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
                    if(LambertIzzo.Single(n.state.R,dest.state.R,bodies[a].CentralMu,dt,out var arc)!=SolverStatus.Success)continue;
                    var q=arc.V0-n.state.V;var p=arc.V1-dest.state.V;
                    if(!(q.NormSq>0&&p.NormSq>0))continue;
                    list.Add(new Edge{from=n,to=dest,p=new End(p,b),q=new End(q,a),
                        initial=a==start&&n.t<=job.Start+job.Width&&dt<=1.85*scale?parking.Estimate(q).DeltaV:Inf,
                        arrival=b==goal?Capture(p.Norm):Inf});
                }
            }
            n.batch=list.ToArray();
        });
        edges=new Edge[nodes.Sum(n=>n.batch.Length)];
        int index=0;
        foreach(var n in nodes){
            foreach(var e in n.batch){
                n.outgoing.Add(index);e.to.incoming.Add(index);edges[index++]=e;
            }
            n.batch=null;
        }
        Console.WriteLine($"GRID {nodes.Length} {edges.Length} horizon={horizon} budget={job.Budget}");
    }

    // Bounds enclose all speeds and unit vectors in a subtree.
    sealed class Box {
        int[] ids;
        int begin,end;
        double low=Inf,high,half,radius,min=Inf;
        Vec3d center;
        Box left,right;
        static double Angle(Vec3d a,Vec3d b)=>Acos(Max(-1,Min(1,a.Dot(b))));
        public Box(int[] ids,int begin,int end,bool back,double[] value){
            this.ids=ids;this.begin=begin;this.end=end;
            End Get(int i)=>back?edges[i].q:edges[i].p;
            for(int k=begin;k<end;k++){
                var e=Get(ids[k]);
                low=Min(low,e.speed); high=Max(high,e.speed);half=Max(half,e.half);
                center+=e.dir;min=Min(min,value[ids[k]]);
            }
            if(center.NormSq<1e-15)radius=PI;
            else{
                center=center.Normalized();
                for(int k=begin;k<end;k++)radius=Max(radius,Angle(center,Get(ids[k]).dir)+1e-6);
            }
            if(end-begin<=12)return;
            int mid=(begin+end)/2;
            Array.Sort(ids,begin,end-begin,Comparer<int>.Create((a,b)=>Get(a).speed.CompareTo(Get(b).speed)));
            left=new Box(ids,begin,mid,back,value);
            right=new Box(ids,mid,end,back,value);
            if(left.min>right.min)(left,right)=(right,left);
        }
        public double Query(in End x,bool back,double[] value,double best){
            if(min+Max(0,Max(low-x.speed,x.speed-high))>best+1e-8)return best;
            if(!(scalar&&back)&&radius+x.half+half<PI&&center.Dot(x.dir)<Cos(radius+x.half+half))return best;
            if(left!=null)return right.Query(x,back,value,left.Query(x,back,value,best));
            for(int k=begin;k<end;k++){
                int i=ids[k];
                if(value[i]<best)best=Min(best,value[i]+(scalar&&back?Abs(x.speed-edges[i].q.speed):Gap(x,back?edges[i].q:edges[i].p)));
            }
            return best;
        }
    }
    static double[][] Pass(bool back){
        var table=new double[5][];
        table[0]=edges.Select(e=>back?e.arrival:e.initial).ToArray();
        for(int r=1;r<=4;r++){
            var prev=table[r-1];
            var cur=table[r]=back?(double[])table[0].Clone():Enumerable.Repeat(Inf,edges.Length).ToArray();
            Parallel.ForEach(nodes,parallel,n=>{
                var queries=back?n.incoming:n.outgoing;
                if(queries.Count==0)return;
                var ids=(back?n.outgoing:n.incoming).Where(i=>prev[i]<Inf).ToArray();
                if(ids.Length==0)return;
                var tree=new Box(ids,0,ids.Length,back,prev);
                foreach(int i in queries)cur[i]=tree.Query(back?edges[i].p:edges[i].q,back,prev,Inf);
            });
        }
        return table;
    }
    static bool Verify(bool all){
        var prev=H[0];long checks=0,pairs=0,bad=0;
        for(int r=1;r<=4;r++){
            var cur=all?(double[])H[0].Clone():H[r];
            for(int k=0;k<nodes.Length;k++){
                if(!all&&(k*7919L%nodes.Length)>=400)continue;
                foreach(int i in nodes[k].incoming){
                    double best=edges[i].arrival;
                    foreach(int j in nodes[k].outgoing){
                        pairs++;
                        if(prev[j]>=best)continue;
                        var a=edges[i].p;var b=edges[j].q;
                        if(Acos(Min(1,Max(-1,a.dir.Dot(b.dir))))<=a.half+b.half)
                            best=Min(best,prev[j]+Abs(a.speed-b.speed));
                    }
                    if(all)cur[i]=best;
                    checks++;
                    if(best!=H[r][i]&&Abs(best-H[r][i])>.01)bad++;
                }
            }
            prev=cur;
        }
        Console.WriteLine($"VERIFY {all} {checks} checks {pairs} pairs {bad} mismatches");
        return bad==0;
    }

    static partial void Run(string[] args){
        if(args[0]=="count"){
            filter=args.Length>4?args[4]:"all";Domains(1);Reach();CountLive();return;
        }
        if(args[0]=="size"){
            var a=new Link[200000];var b=new Node[200000];
            var measure=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            long Read()=>GC.GetTotalMemory(true);
            Read();long x=Read();
            for(int i=0;i<a.Length;i++)a[i]=new Link();
            long y=Read();
            for(int i=0;i<b.Length;i++)b[i]=new Node();
            long z=Read();
            Console.WriteLine($"SIZE {measure!=null} link={(y-x)/200000.0} nodeLists={(z-y)/200000.0}");
            GC.KeepAlive(a);GC.KeepAlive(b);return;
        }
        if(args[0]=="coverage"){Coverage(args[2]);return;}
        if(args[0]=="local"||args[0]=="repeat"){
            Local(args);return;
        }
        if(args[0]=="full"||args[0]=="audit"||args[0]=="regions"||args[0]=="tiny"){
            Regions(args);
            return;
        }
        if(args[0]=="incident"){
            foreach(var line in File.ReadLines("../Corredor/Jool-2160000.txt").Where(l=>l.StartsWith("ROUTE Kerbin-Duna-Kerbin-Jool "))){
                var f=line.Split(' ');
                var c=Replay(new PathSeed{seq=f[1].Split('-').Select(b=>job.Catalog.Single(z=>z.Name==b)).ToArray(),
                    x=f[14].Split(',').Select(double.Parse).ToArray()},args);
                c.Finish();Console.WriteLine(c.line);
            }
            return;
        }
        if(args[0]=="replay"){
            foreach(var line in File.ReadLines(args[4]).Where(l=>l.StartsWith("BEST ")).Take(5)){
                var f=line.Split(' ');
                var a=new PathSeed{seq=f[1].Split('-').Select(b=>job.Catalog.Single(z=>z.Name==b)).ToArray(),
                    x=f[14].Split(',').Select(double.Parse).ToArray(),L=double.Parse(f[2]),
                    departure=double.Parse(f[3]),arrival=double.Parse(f[4])};
                var c=Replay(a,args);
                c.Finish();
                Console.WriteLine("REPLAY "+c.line);
                if(Abs(c.final-double.Parse(f[11]))>1e-5)throw new Exception("Replay mismatch");
            }
            return;
        }
        var total=System.Diagnostics.Stopwatch.StartNew();
        bool small=args[0]=="small";
        var clock=System.Diagnostics.Stopwatch.StartNew();
        Build(small,double.Parse(args[4]));
        Console.WriteLine($"TIME table {clock.Elapsed.TotalSeconds:F6}");
        clock.Restart();
        if(args[0]=="zero"){
            W=Pass(false);
            foreach(bool mode in new[]{false,true}){
                scalar=mode;
                H=null;GC.Collect();H=Pass(true);
                prefixes=complete=0;
                var found=Reconstruct(double.Parse(args[5]));
                Console.WriteLine($"COUNTS scalar={mode} prefixes={prefixes} sequences={found.Count} paths={complete}");
            }
            return;
        }
        H=Pass(true);
        Console.WriteLine($"TIME H {clock.Elapsed.TotalSeconds:F6}");
        if(args[0]!="bench"&&!Verify(small)){Environment.ExitCode=1;return;}
        if(small||args[0]=="check")return;
        clock.Restart();
        W=Pass(false);
        Console.WriteLine($"TIME W {clock.Elapsed.TotalSeconds:F6}");
        Search(args);
        Console.WriteLine($"TIME total {total.Elapsed.TotalSeconds:F6}");
    }
    static partial void Search(string[] args);
}
