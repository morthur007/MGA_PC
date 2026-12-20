// SPDX-License-Identifier: MPL-2.0
using MGA_PC;
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using System.Globalization;
CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
foreach(int w in args[0].Split(',').Select(int.Parse))
foreach(string key in args.Skip(1))
{
    var stock=key!="OuterA" && !key.StartsWith("OuterB");
    var d=FlightData.Load(Environment.GetEnvironmentVariable("MGA_SNAPSHOT") ?? Directory.GetFiles("examples","snapshot-1*.json").Single());
    var home=d.Find(d.Vessel.Parent);
    var tree=new Hierarchy();
    foreach(var b in d.Bodies.Where(x=>x.Parent!=null))
        tree.Add(b.Parent,b.Snapshot(d.Find(b.Parent),d.Ut.Value,false));
    if(!stock)
    {
        var gas=tree.Children(home.Parent).OrderByDescending(b=>b.Mu).First();
        double scale=key=="OuterA"?1.7:3.3;
        tree.Add(home.Parent,new BodySnapshot(key,gas.Mu,gas.Radius,gas.Atmosphere,gas.Soi*scale,
            new StateVector(scale*gas.Epoch.R,gas.Epoch.V/Math.Sqrt(scale)),gas.CentralMu,gas.CentralRadius,gas.ReferenceUT));
        int i=0;
        foreach(var m in tree.Children(gas.Name))
            tree.Add(key,new BodySnapshot("M"+i++,m.Mu,m.Radius,m.Atmosphere,m.Soi,m.Epoch,m.CentralMu,m.CentralRadius,m.ReferenceUT));
    }
    var cat=tree.Children(home.Parent);
    var a=cat.Single(b=>b.Name==home.Name);
    var z=cat.Single(b=>b.Name==key);
    int legs=int.TryParse(Environment.GetEnvironmentVariable("MGA_FLY"),out int fly)?1+fly:key.EndsWith("4")?5:4;
    double park=Arrival.Parking(z,10000,double.Parse(Environment.GetEnvironmentVariable("MGA_KM") ?? "0"));
    var giant=cat.OrderByDescending(b=>b.Mu).First();
    var inner=cat.Where(b=>b.Axis<a.Axis).OrderByDescending(b=>b.Axis).FirstOrDefault();
    var j=new PlanningJob{Catalog=cat,From=a,To=z,Tree=tree,Via=cat.Where(x=>x!=z && (!key.Contains("Deep") || x==a || x==inner || x==giant)).ToArray(),Name="bench",Parent=home.Parent,
        Legs=legs,Width=Arrival.Window(a,z),Budget=Arrival.Budget(a,z,legs),Vessel=d.Vessel.Orbit.State.State(),Start=120,Margin=10000,
        Milliseconds=int.Parse(Environment.GetEnvironmentVariable("MGA_MS") ?? "120000"),Multi=true,Capture=true,Parking=park,Apo=park,Workers=w,Dsm=false,Grid=false};
    j.Run(default);
    var best=j.Results.OrderBy(r=>r.Path.DeltaV+r.ParkingExtra-Math.Max(0,r.Plan.brakeOptions?.FirstOrDefault() is BrakePlan b?r.Plan.ArrivalSaving(b):0)).First();
    var brake=best.Plan.brakeOptions?.FirstOrDefault();
    double direct=best.Path.DeltaV+best.ParkingExtra, saving=brake==null?0:Math.Max(0,best.Plan.ArrivalSaving(brake));
    var test = new MgaProblem(best.Bodies,j.Budget,altitudeMeters:best.Plan.altitudes,vessel:j.Vessel,apoapsis:park);
#if !BASELINE
    test.PrepareSearch();
#endif
    var vector=(double[])best.Plan.seed.Clone();
    for(int k=0;k<256;k++) test.Evaluate(vector);
#if NETFRAMEWORK
    var counter=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
    long start=counter();
#else
    long start=GC.GetAllocatedBytesForCurrentThread();
#endif
    for(int k=0;k<2048;k++)
    {
        vector[0]=best.Plan.seed[0]+k;
        test.Evaluate(vector);
    }
#if NETFRAMEWORK
    long alloc=counter()-start;
#else
    long alloc=GC.GetAllocatedBytesForCurrentThread()-start;
#endif
    if(alloc!=0) throw new Exception("M1 heap allocation");
    var chosen=best.Plan.Choose(saving>0?brake.Moon:null);
    long begin=SearchPerf.Now;
    var confirmed=SelectedRoute.Refit(chosen,best.Bodies,j.Vessel.Value,tree.Children(z.Name));
    Console.WriteLine($"{j.Metrics} refit={SearchPerf.Ms(SearchPerf.Now-begin):F2} residual={confirmed.gateCResidual:R} allocBytes={alloc} direct={direct:R} net={direct-saving:R} moonName={(saving>0?brake.Moon:"-")} route={string.Join("/",best.Plan.departure.sequence)}");
}
