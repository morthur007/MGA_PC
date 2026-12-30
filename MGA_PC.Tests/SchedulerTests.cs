// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using NUnit.Framework;
using MGA_PC.Search;
using MGA_PC.KSP;
namespace MGA_PC;
public partial class Cases {
    [Test,NonParallelizable]
    public void NeidonThatmoAfterReturn(){
        using var file=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","ReturnNeidon.json")));
        var d=file.RootElement;
        var q=d.GetProperty("plan").Deserialize<FlightPlan>(new JsonSerializerOptions{IncludeFields=true});
        var epoch=d.GetProperty("ut").GetDouble();
        var bodies=d.GetProperty("bodies").EnumerateArray().ToDictionary(b=>b.GetProperty("name").GetString());
        StateVector State(JsonElement b)=>new(EjectionPlan.Read(b.GetProperty("r").Deserialize<double[]>()),EjectionPlan.Read(b.GetProperty("v").Deserialize<double[]>()));
        var at=epoch;
        BodySnapshot B(string key){
         var b=bodies[key];var parent=bodies[b.GetProperty("parent").GetString()];
         var sv=State(b.GetProperty("orbit").GetProperty("state"));
         return new BodySnapshot(key,b.GetProperty("gravParameter").GetDouble(),b.GetProperty("Radius").GetDouble(),b.GetProperty("atmosphereDepth").GetDouble(),b.GetProperty("sphereOfInfluence").GetDouble(),sv,parent.GetProperty("gravParameter").GetDouble(),parent.GetProperty("Radius").GetDouble(),at,b.GetProperty("terrainRadius").GetDouble());
        }
        var seq=q.departure.sequence.Select(B).ToArray();var ship=State(d.GetProperty("ship"));
        var moons=bodies.Where(k=>k.Value.GetProperty("parent").GetString()==seq.Last().Name).Select(k=>B(k.Key)).ToArray();

        var tree=new Hierarchy();
        foreach(var kv in bodies.Where(k=>k.Value.GetProperty("parent").GetString()!=null))
            tree.Add(kv.Value.GetProperty("parent").GetString(),B(kv.Key));

        var replay=SelectedRoute.Refit(q,seq,ship,moons,resynchronize:true,live:tree);
        Console.WriteLine($"Neidon replay {replay.departure.total:R}");
        Assert.That(replay.selectedMoon,Is.EqualTo("Thatmo"));
        Assert.That(replay.departure.total,Is.EqualTo(q.departure.total).Within(1e-5));
        Assert.That(replay.nodes.Single(t=>t.kind=="DSM").ut,Is.GreaterThan(replay.departure.epochs[3]));
        var copy=d.GetProperty("plan").Deserialize<FlightPlan>(new JsonSerializerOptions{IncludeFields=true});
        Assert.That(FlightMemory.SameRoute(q,copy),Is.True);
        q.returnArc=copy.returnArc=null;
        copy.searchVersion="other";
        Assert.That(FlightMemory.SameRoute(q,copy),Is.False);
    }
    [TestCase("NaN"),TestCase("Infinity"),TestCase("-0.1"),TestCase("1e309"),TestCase("")]
    public void RejectInvalidInput(string value){
        Assert.Throws<FormatException>(()=>ThemeGeometry.NonNegative(value));
        Assert.That(ThemeGeometry.NonNegative("0,25"),Is.EqualTo(.25));
    }
    [Test]
    public void TimedPreferenceAndLegacyDefault(){
        Assert.That(new FlightMemory().timedSearch,Is.False);
        var o=new JsonSerializerOptions{IncludeFields=true};
        Assert.That(JsonSerializer.Deserialize<FlightMemory>(JsonSerializer.Serialize(new FlightMemory{timedSearch=true},o),o).timedSearch,Is.True);
    }
    [Test, NonParallelizable]
    public void StopDoesNotLeakIntoNextSession(){
        var job=Study.SmallJob();
        var first=new PlanningJob.Stream(job);
        using var started=new ManualResetEventSlim();
        first.Trace=line=>{if(line.Contains(" R "))started.Set();};
        var task=Task.Run(()=>first.Run(default));
        try{Assert.That(started.Wait(TimeSpan.FromSeconds(30)),Is.True);}
        finally{first.Halt(true);}
        var board=first.Current;
        var second=new PlanningJob.Stream(Study.SmallJob());
        second.Halt(false);
        second.Run(default);
        Assert.That(task.Wait(TimeSpan.FromSeconds(5)),Is.True);
        Assert.That(first.Current,Is.SameAs(board));
        Assert.That(board.Rows,Is.Not.Empty);
        Assert.That(second.Current.Rows,Is.Empty);
    }
    [TestCase(false),TestCase(true),NonParallelizable]
    public void SchedulerAgreement(bool dsm){
        var one=Study.QueueTrial(1,dsm,2);
        var four=Study.QueueTrial(4,dsm,2);
        var previous=Study.QueueTrial(2,dsm,0);
        Assert.That(one.result,Is.EqualTo(four.result));
        Assert.That(one.work,Is.EqualTo(four.work));
        Assert.That(one.work.Distinct().Count(),Is.EqualTo(one.work.Length));
        Assert.That(previous.work.All(w=>one.work.Contains(w)),Is.True);
        foreach(var row in previous.result){
            var replacement=one.result.Single(r=>r.key==row.key);
            Assert.That(replacement.cost,Is.LessThanOrEqualTo(row.cost));
        }
    }
}
static partial class Study{
    internal static PlanningJob SmallJob(){
        var job=Make("Jool",0,false);
        job.Dsm=false;job.Workers=2;job.Multi=false;job.PreviewMoon=false;
        job.Via=job.Via.Where(b=>b.Name=="Eve"||b.Name=="Kerbin").ToArray();
        job.Legs=3;return job;
    }
    internal static ((string key,double cost,string version)[] result,string[] work) QueueTrial(int workers,bool dsm,int mode){
        var job=Make("Jool",0,false);
        job.Dsm=dsm;job.Workers=workers;job.Multi=false;
        job.PreviewMoon=false;
        job.Via=job.Via.Where(b=>b.Name=="Eve"||b.Name=="Kerbin").ToArray();
        job.Legs=3;
        var traces=new System.Collections.Concurrent.ConcurrentQueue<string>();
        var stream=new PlanningJob.Stream(job){Policy=mode,Trace=traces.Enqueue};
        var watch=System.Diagnostics.Stopwatch.StartNew();
        stream.Run(default);
        Console.WriteLine($"Scheduler DSM={dsm} workers={workers} policy={mode} routes={stream.Current.Rows.Length} best={stream.Current.Rows.First().Cost:R} ms={watch.ElapsedMilliseconds}");
        if(mode!=0){
            Assert.That(stream.Status(true),Does.Contain("Coverage"));
            Assert.That(stream.Status(false),Does.Contain("Cobertura"));
        }
        Assert.That(stream.Current.Rows,Is.Not.Empty);
        var work=traces.Select(r=>r.Split(' ')).Where(t=>t[1]=="W" && t[2]!="Econv")
            .Select(t=>string.Join(" ",t.Skip(4))).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
        return (stream.Current.Rows.Select(e=>(e.Key,e.Cost,e.Version)).ToArray(),work);
    }
}
