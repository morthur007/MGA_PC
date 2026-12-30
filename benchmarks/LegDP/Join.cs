using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
static partial class Study
{
    // From identifies the chosen incoming leg. Launch+1 also flags a live label.
    struct Mark {public float w; public ushort from,launch;}
    class Layer {
        public Layer previous;
        public int offset;
        public Block edge;
        public Mark[][] cost,ball;
        public long bytes;
        public Layer(Block b,bool both){
            edge=b; cost=new Mark[b.rows.Length][];
            if(both)ball=new Mark[b.rows.Length][];
        }
        public void Write(int i,int j,Mark x,bool ballistic){
            var arr=ballistic?ball:cost;
            var row=edge.rows[j];
            if(arr[j]==null){
                var data=new Mark[row.legs.Length];
                if(Interlocked.CompareExchange(ref arr[j],data,null)==null)
                    Interlocked.Add(ref bytes,8L*data.Length);
            }
            arr[j][i-row.first]=x;
        }
    }
    struct Segment {
        public double low,high,cap;
        public Vec3d centre;
        public Mark label;
    }
    class Compare:IComparer<Segment>{
        public int CompareTo(Segment x,Segment y)=>x.label.w.CompareTo(y.label.w);
        int IComparer<Segment>.Compare(Segment x,Segment y)=>CompareTo(x,y);
    }
    static readonly Compare cmp=new Compare();
    [ThreadStatic]static Segment[] buffer;
    static int Segments(Row row,Mark[] costs,double escape)
    {
        if(costs==null)return 0;
        int size=row.legs.Length+(row.points?.Length??0);
        if(buffer==null||buffer.Length<size)buffer=new Segment[size*2];
        int n=0;
        for(int i=0;i<costs.Length;i++){
            int j=Min(i+1,costs.Length-1);
            if(i==j&&i>0)break;
            Mark a=costs[i],b=costs[j];
            if(a.launch==0&&b.launch==0)continue;
            bool left=b.launch==0||a.launch!=0&&a.w<=b.w;
            Mark label=left?a:b;
            label.from=(ushort)(row.first+(left?i:j));
            var p=row.In(i);var q=row.In(j);
            if(p.NormSq==0||q.NormSq==0)continue;
            int lo=row.index?[i]??0,hi=row.index?[j]??0;
            var v=p;
            for(int k=lo;k<=hi;k++){
                var w=k==hi?q:row.Sub(k);
                double err=0;
                if(i!=j && lo==hi)err=Error(row,i);
                else if(lo!=hi){
                    if(k>lo)err=(w+(k==lo+1?p:row.Sub(k-2))-2*v).Norm/8;
                    if(k<hi)err=Max(err,(v+(k+1==hi?q:row.Sub(k+1))-2*w).Norm/8);
                }
                double pad=1.5*err+1;
                double u=v.Norm,t=w.Norm;
                var x=v/u;var y=w/t;
                var mid=x+y;
                var center=mid.NormSq<1e-15?x:mid.Normalized();
                double angle=.5*Acos(Clamp(x.Dot(y)))+Asin(Min(1,pad/Min(u,t)));
                double low=Max(0,Min(u,t)-pad),high=Max(u,t)+pad;
                buffer[n++]=new Segment{low=Sqrt(low*low+escape),high=Sqrt(high*high+escape),
                    cap=angle+slack+Asin(1/(1+2*low*low/escape)),centre=center,label=label};
                v=w;
            }
        }
        Array.Sort(buffer,0,n,cmp);
        return n;
    }
    // Cosine caps on the resonance circle; intersect two arcs including wrapping.
    static bool Arc(Vec3d dir,Vec3d h,double c,double s,double turn,out double half){
        double z=dir.Dot(h),d=s*Sqrt(Max(0,1-z*z));
        double v=Cos(Min(PI,turn))-c*z;
        half=d<1e-14?PI:Acos(Clamp(v/d));
        return v<=d+1e-14;
    }
    static bool Compound(int b,int i,int years,double u,Vec3d q,double theta,ref Segment seg){
        var planet=bodies[b];var a=states[b][i];
        double speed=a.V.Norm;
        double c=(planet.CentralMu*(2/a.R.Norm-1/(planet.Axis*(years==1?1:1.5874010519681994)))-speed*speed-u*u)/(2*speed*u);
        if(Abs(c)>1)return false;
        double s=Sqrt(1-c*c);var h=a.V/speed;
        if(!Arc(seg.centre,h,c,s,seg.cap+theta,out double first)||!Arc(q,h,c,s,2*theta+slack,out double second))return false;
        if(first+second>=PI)return true;
        var p=h.Cross(seg.centre);var r=h.Cross(q);
        return p.Dot(r)>=Cos(first+second)*Sqrt(p.NormSq*r.NormSq);
    }
    static Mark Join(int b,int i,int years,int n,Vec3d q,double escape,bool exact){
        double u=q.Norm;
        if(!(u>0))return default;
        double v=Sqrt(u*u+escape),turn=Asin(1/(1+2*u*u/escape));
        q=q/u;
        double best=Inf;Mark winner=default;
        for(int k=0;k<n;k++){
            ref var seg=ref buffer[k];
            if(seg.label.w>=best)break;
            double d=Max(0,Max(seg.low-v,v-seg.high));
            double value=seg.label.w+d;
            if(value>=best||exact&&d>0)continue;
            if(years==0){
                if(seg.cap+turn<PI && seg.centre.Dot(q)<Cos(seg.cap+turn))continue;
            }else if(!Compound(b,i,years,u,q,turn,ref seg))continue;
            winner=seg.label;winner.w=(float)value;best=value;
            if(d==0)break;
        }
        return winner;
    }
    static HashSet<string> seedsFor;
    static long stack,highwater,allPrefixes,allLive,liveStack,livePeak;
    static Dictionary<string,(double cost,double duration,int year)> answers=new();
    static void Record(string name,double cost,double duration,int year){
        if(!answers.TryGetValue(name,out var old)||cost<old.cost)answers[name]=(cost,duration,year);
    }
    static void Expand(List<int> path,Layer parent,int year)
    {
        int a=path.Last();
        bool first=parent==null;
        if(path.Count>5)return;
        double escape=2*bodies[a].Mu/rmin[a];
        for(int b=0;b<N;b++){
            if(b==a||path.Count==5&&b!=goal)continue;
            var block=blocks[a,b];
            if(block==null)continue;
            bool final=b==goal;
            double upper=path.Contains(b)?block.upper:block.normal;
            int reps=first||year>0||path.Count>=5?0:2;
            for(int m=0;m<=reps;m++){
                if(targetRoute!=null){
                    int depth=path.Count;
                    int child=depth+(m==0?0:1);
                    if(child>=targetRoute.Length||targetRoute[child]!=bodies[b].Name||
                        m!=0&&targetRoute[depth]!=bodies[a].Name)continue;
                }
                int offset=m*samples[a];
                int end=Min(states[a].Length-offset,first?1+(int)(job.Width/step[a]):int.MaxValue);
                bool resonant=year>0||m>0;
                double budget=horizon;
                if(final){
                    // Conventional search and ordered returns have different mission limits.
                    var seq=path.Concat(m==0 ? new[]{b} : new[]{a,b}).Select(idx=>bodies[idx]).ToArray();
                    budget=Min(horizon,resonant ? new OrderedSearch(seq,false).Budget : job.Budget);
                }
                bool both=!resonant && path.Count<4 && !final;
                var next=final?null:new Layer(block,both){previous=parent,offset=offset};
                int winningI=-1,winningJ=-1;Mark winningLabel=default;
                double best=Inf,duration=0;
                long count=0;
                object sync=new object();
                void Sweep(int i,bool ballistic){
                    int n=first?0:Segments(parent.edge.rows[i],(m>0||ballistic?parent.ball:parent.cost)[i],escape);
                    if(!first&&n==0)return;
                    int t=i+offset;
                    double time=t*step[a];
                    int lo=(int)Ceiling((time+block.lower)/step[b]);
                    int hi=Min(block.rows.Length-1,(int)Floor((time+upper)/step[b]));
                    double local=Inf,dt=0;int reached=0,last=-1;Mark chosen=default;
                    for(int j=lo;j<=hi;j++){
                        var row=block.rows[j];int idx=t-(row?.first??0);
                        if(row==null||idx<0||idx>=row.legs.Length)continue;
                        var q=row.Out(idx);
                        Mark value;
                        if(first){
                            if(q.NormSq==0)continue;
                            double d=parking.Estimate(q).DeltaV;
                            if(double.IsInfinity(d)||double.IsNaN(d))continue;
                            value=new Mark{w=(float)d,launch=(ushort)(1+i)};
                        }else value=Join(a,i,m,n,q,escape,ballistic||resonant);
                        if(value.launch==0)continue;
                        double flight=j*step[b]-(value.launch-1)*step[start];
                        if(flight>budget)continue;
                        if(final){
                            double l=value.w+Capture(row.In(idx).Norm);
                            if(l<local){local=l;dt=flight;last=j;chosen=value;}
                        }else{
                            next.Write(t,j,value,ballistic);
                            if(first&&both)next.Write(t,j,value,true);
                            reached++;
                        }
                    }
                    if(reached>0)Interlocked.Add(ref count,reached);
                    if(local<Inf)lock(sync)if(local<best||local==best&&(dt<duration||dt==duration&&i<winningI)){best=local;duration=dt;winningI=i;winningJ=last;winningLabel=chosen;}
                }
                if(end>0)Parallel.For(0,end,parallel,i=>{
                    Sweep(i,false);
                    if(both&&!first)Sweep(i,true);
                });
                if(m>0)path.Add(a);
                path.Add(b);
                if(final && seedsFor!=null && best<Inf){
                    var key=string.Join("-",path.Select(i=>bodies[i].Name));
                    if(seedsFor.Contains(key)){
                        var dates=new List<double>{winningJ*step[b],(winningI+offset)*step[a]};
                        var label=winningLabel;
                        int at=winningI;
                        bool ball=m!=0;
                        if(ball)dates.Add(at*step[a]);
                        for(var layer=parent;layer!=null;layer=layer.previous){
                            int from=label.from;
                            var edge=layer.edge;
                            dates.Add(from*step[edge.a]);
                            label=(ball?layer.ball:layer.cost)[at][from-edge.rows[at].first];
                            if(label.launch==0)throw new Exception("predecessor");
                            at=from-layer.offset;
                            if(layer.offset>0){dates.Add(at*step[edge.a]);ball=true;}
                        }
                        dates.Reverse();
                        if(dates.Count!=path.Count)throw new Exception("dates");
                        Console.WriteLine($"SEED {key} {Max(year,m)} {best:R} "+string.Join(" ",dates.Select(t=>(t+job.Start).ToString("R"))));
                    }
                }
                if(final)Record(string.Join("-",path.Select(i=>bodies[i].Name)),best,duration,Max(year,m));
                else{
                    stack+=next.bytes; highwater=Max(highwater,stack);allPrefixes+=next.bytes;
                    count*=first&&both?2:1; allLive+=count;liveStack+=count;livePeak=Max(livePeak,liveStack);
                    if(next.bytes>0)Peak();
                    Expand(path,next,Max(year,m));
                    stack-=next.bytes;liveStack-=count;
                }
                path.RemoveAt(path.Count-1);
                if(m>0)path.RemoveAt(path.Count-1);
            }
        }
    }
    static partial void Search(){
        Expand(new List<int>{start},null,0);
        Console.WriteLine($"PREFIX {highwater} {allPrefixes} {allLive} {answers.Count} {livePeak}");
        foreach(var x in answers.OrderBy(x=>x.Value.cost).ThenBy(x=>x.Key))
            Console.WriteLine($"L {x.Key} {x.Value.cost:R} {x.Value.duration:F1} {x.Value.year}");
    }
}
