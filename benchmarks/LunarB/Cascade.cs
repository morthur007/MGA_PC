using MGA_PC.Search;
using static System.Math;
namespace MGA_PC;
internal sealed class Cascade {
    public static readonly string Mode=Environment.GetEnvironmentVariable("CASCADE")??"C";
    public static bool Enabled=>Mode!="base";
    public static bool Exhaustive;
    [ThreadStatic] public static Cascade Current;
    public sealed class Hint {
        public string moon;
        public double phase,v,dec,az,time,q,angle,score;
        public int cell;
    }
    static Dictionary<string,Hint[]> tables=new();
    static long cut,calls,inside,early,warm,miss,uncertain,phaseHits,ranked,first,full;
    public double upper,prefix,original;
    public string prediction;
    public Dictionary<string,Hint> results=new();
    Dictionary<string,Hint> near=new();
    Dictionary<string,Hint> sig=new();
    Dictionary<string,double> lower=new();
    static double Delta(double a,double b)=>Abs(IEEERemainder(a-b,2*PI));
    static double Longitude(Vec3d v)=>Atan2(v.Y,v.X);
    // For a validated solution, the post-flyby conic reaches at least R.
    // Bound each of the two circularisation impulses over [a,b] separately.
    static double Transfer(double mu,double low,double R){
        if(R<=low)return 0;
        double Speed(double x,double y)=>Sqrt(2*mu*y/(x*(x+y)));
        double circ=Sqrt(mu/low),floor=Speed(low,R)-circ;
        double a=low;
        for(int i=1;i<=128;i++){
            double b=low+(R-low)*i/128;
            double dv=Max(0,Speed(b,R)-Speed(a,low))+Speed(low,a)-circ;
            floor=Min(floor,dv);
            a=b;
        }
        return Max(0,floor-1);
    }
    // Energy envelope for a single, unpowered finite-SOI passage.
    static double Bound(BodySnapshot m,double mu,double low,double energy,double aimSpeed){
        double ecc=(m.Epoch.V.Cross(m.Epoch.R.Cross(m.Epoch.V))/mu-m.Epoch.R.Normalized()).Norm;
        double r=m.Axis*(1-ecc),R=r-m.Soi-10;
        if(!(R>0&&energy>0))return 0;
        double rp=MoonBrake.SafeRadius(m,Arrival.Margin(m)),vm=Sqrt(mu*(1+ecc)/r);
        double c=2*m.Mu/m.Soi;
        // max 2*vm*sqrt(u^2+c)/(1+rp*u^2/muMoon), u the asymptotic speed
        double z=Max(0,m.Mu/rp-2*c);
        double loss=2*vm*Sqrt(z+c)/(1+rp*z/m.Mu);
        // Motion of the satellite during transit and potential across the SOI.
        loss+=2*Sqrt(2)*m.Soi*mu/(r*r)+2*mu*(1/R-1/r);
        double speed=Max(aimSpeed,Sqrt(2*(energy+mu/low)));
        double energyBound=Max(0,(energy-loss+mu/(2*low))/speed-1);
        return Max(energyBound,Transfer(mu,low,R));
    }
    public Cascade(FlightPlan p,BodySnapshot target,BodySnapshot[] children,double limit,double price){
        prefix=price;
        upper=original=limit-prefix;
        var edge=p.boundaries.Last();
        var r=EjectionPlan.Read(edge.localR);var v=EjectionPlan.Read(edge.localV);
        double mu=target.Mu,e=v.NormSq/2-mu/r.Norm,low=p.encounters.Last().pe;
        bool circular=p.captureApo<=0&&p.parkingRadius<=0&&p.arrivalMu==mu;
        foreach(var m in children){
            if(!LunarPolicy.Massive(m))continue;
            if(Mode=="D"){
                lower[m.Name]=circular?Bound(m,mu,low,e,Sqrt(Max(0,2*(e+mu/low)))):0;
                continue;
            }
            double scale=m.Axis/Sqrt(2*mu/m.Axis+Max(0,2*e));
            double center=p.departure.epochs.Last()-.78*scale;
            var state=m.At(center-m.ReferenceUT);
            double phase=IEEERemainder(Longitude(state.R)-Longitude(r),2*PI);
            var h=new Hint{moon=m.Name,phase=phase,v=Sqrt(Max(0,2*e)),dec=Asin(v.Z/v.Norm),az=Longitude(v),
                cell=Min(63,Max(0,(int)((phase+PI)*32/PI)))};
            sig[m.Name]=h;
            lower[m.Name]=circular?Bound(m,mu,low,e,Sqrt(Max(0,2*(e+mu/low)))):0;
            if(!tables.TryGetValue(m.Name,out var bins))continue;
            Hint pick=null;double distance=double.PositiveInfinity;
            for(int j=0;j<bins.Length;j++){
                var a=bins[j];if(a==null)continue;
                double d=Delta(h.phase,a.phase)+Abs(h.dec-a.dec)+Delta(h.az,a.az)+Abs(h.v-a.v)/1000;
                if(d<distance){distance=d;pick=a;}
            }
            if(pick!=null){
                if(bins[h.cell]!=null)Interlocked.Increment(ref phaseHits);
                near[m.Name]=pick;
            }
        }
    }
    public bool Skip(){
        Interlocked.Increment(ref calls);
        if(Exhaustive||lower.Values.Any(x=>x<=upper)||lower.Count==0)return false;
        Interlocked.Increment(ref cut);return true;
    }
    public BodySnapshot[] Order(BodySnapshot[] bodies){
        if(Mode=="B"||Mode=="D")return bodies;
        var order=bodies.OrderBy(m=>near.TryGetValue(m.Name,out var h)?h.score:double.PositiveInfinity).ToArray();
        if(near.Count>0)prediction=order[0].Name;
        return order;
    }
    public bool SkipMoon(string m){
        if(Exhaustive||lower[m]<=upper)return false;
        Interlocked.Increment(ref inside);
        if(upper<original&&lower[m]<=original)Interlocked.Increment(ref early);
        return true;
    }
    public Hint Seed(string moon)=>Mode=="A"&&near.TryGetValue(moon,out var seed)?seed:null;
    public void Trial(double cost){
        Interlocked.Increment(ref warm);
        if(!(cost<upper))Interlocked.Increment(ref miss);
        else Interlocked.Increment(ref uncertain);
        // Beating upper is not a certificate. Neither branch may skip the cold sweep.
    }
    public void Done(string m,double t,double q,double angle,double score){
        if(Mode=="D"){upper=Min(upper,score);return;}
        var h=sig[m];h.time=t;h.q=q;h.angle=angle;h.score=score;
        results[m]=h;
        upper=Min(upper,score);
    }
    public void Publish(string winner){
        if(prediction!=null&&winner!="-"){
            ranked++;if(winner==prediction)first++;
        }
        foreach(var h in results.Values){
            if(!tables.TryGetValue(h.moon,out var bins))tables.Add(h.moon,bins=new Hint[64]);
            bins[h.cell]=h;
        }
    }
    public static void Cold()=>Interlocked.Increment(ref full);
    public static void Summary()=>Console.WriteLine($"CASCADE {Mode} calls={calls} cut={cut} internal={inside} early={early} phaseHits={phaseHits} ranked={ranked} correct={first} warm={warm} fallbackMiss={miss} fallbackUncertain={uncertain} coldMoons={full}");
}
