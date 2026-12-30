// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using NUnit.Framework;
using MGA_PC.KSP;
using MGA_PC.Search;
namespace MGA_PC;
public partial class Cases {
    [TestCase("Karen"),TestCase("Probe"),TestCase("EveSync"),NonParallelizable]
    public void RealApplication(string name)=>CheckReturn(name,false);
    [TestCase("Karen"),TestCase("Probe"),NonParallelizable]
    public void DsmReturn(string name)=>CheckReturn(name,true);
    void CheckReturn(string name,bool experiment){
        var d=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures",$"Return{name}.json"))).RootElement;
        var q=d.GetProperty("plan").Deserialize<FlightPlan>(new JsonSerializerOptions{IncludeFields=true});
        var epoch=d.GetProperty("ut").GetDouble();
        var bodies=d.GetProperty("bodies").EnumerateArray().ToDictionary(b=>b.GetProperty("name").GetString());
        StateVector State(JsonElement b)=>new(EjectionPlan.Read(b.GetProperty("r").Deserialize<double[]>()),EjectionPlan.Read(b.GetProperty("v").Deserialize<double[]>()));
        BodySnapshot B(string key){
         var b=bodies[key];var parent=bodies[b.GetProperty("parent").GetString()];
         return new BodySnapshot(key,b.GetProperty("gravParameter").GetDouble(),b.GetProperty("Radius").GetDouble(),b.GetProperty("atmosphereDepth").GetDouble(),b.GetProperty("sphereOfInfluence").GetDouble(),State(b.GetProperty("orbit").GetProperty("state")),parent.GetProperty("gravParameter").GetDouble(),parent.GetProperty("Radius").GetDouble(),epoch,b.GetProperty("terrainRadius").GetDouble());
        }
        var seq=q.departure.sequence.Select(B).ToArray();var ship=State(d.GetProperty("ship"));
        var moons=bodies.Where(k=>k.Value.GetProperty("parent").GetString()==seq.Last().Name).Select(k=>B(k.Key)).ToArray();
        if(name=="EveSync"){
            // Dump taken 24.46 s after freeze. Reproject all bodies, not just the vessel.
            // The old secant stalled at +1.0078 ms at the second epoch on Mono.
            foreach(double ut in new[]{9075.7000001048364,9081.2000001048364,epoch}){
                BodySnapshot Shift(BodySnapshot b)=>new BodySnapshot(b.Name,b.Mu,b.Radius,b.Atmosphere,b.Soi,
                    b.At(ut-epoch),b.CentralMu,b.CentralRadius,ut,b.TerrainRadius);
                var tree=new Hierarchy();
                foreach(var k in bodies.Where(k=>k.Value.GetProperty("parent").GetString()!=null))
                    tree.Add(k.Value.GetProperty("parent").GetString(),Shift(B(k.Key)));
                Assert.That(KeplerPropagator.Propagate(ship,seq[0].Mu,ut-epoch,out var actual),Is.EqualTo(SolverStatus.Success));
                var result=SelectedRoute.Refit(q,seq.Select(Shift).ToArray(),actual,moons.Select(Shift).ToArray(),
                    resynchronize:true,live:tree);
                Assert.That(result.departure.epochs.Last(),Is.EqualTo(q.departure.epochs.Last()).Within(.001));
                Assert.That(result.departure.total,Is.EqualTo(2170.64085).Within(.001));
                Assert.That(result.Brake.Moon,Is.EqualTo("Karen"));
                Assert.That(result.Brake.MoonAssistedEllipticalCaptureDv,Is.LessThanOrEqualTo(q.Brake.MoonAssistedEllipticalCaptureDv+1));
                Assert.That(result.returnBranch,Is.EqualTo(q.returnBranch));
                Assert.That(result.returnYears,Is.EqualTo(2));
                Assert.That(result.returnSeed,Is.EqualTo(43));
                Assert.That(result.searchVersion,Is.EqualTo("B.1.43.0"));
            }
            return;
        }
        var orig=new StateVector(EjectionPlan.Read(q.departure.position),EjectionPlan.Read(q.departure.velocity));
        KeplerPropagator.Propagate(orig,seq[0].Mu,epoch-q.departure.ut,out var predicted);
        var live=new Hierarchy();
        foreach(var b in bodies.Where(k=>k.Value.GetProperty("parent").GetString()!=null))
         live.Add(b.Value.GetProperty("parent").GetString(),B(b.Key));
        var prob=new MgaProblem(seq,altitudeMeters:q.altitudes,capture:true,vessel:predicted,apoapsis:q.captureApo,launchWindow:q.departure.ut-epoch+3000);
        prob.SetReturn(q.resonantPair,q.returnYears);
        var x=(double[])q.seed.Clone();x[0]=q.departure.epochs[1]-epoch-x[1];

        var tr=ResonantReturn.Close(prob,x,seq,default,q.returnSolution);
        Assert.That(tr.Status,Is.EqualTo(SolverStatus.Success));
        var r=FlightPlan.Build(seq,tr,"test","Sun");
        r.altitudes=q.altitudes;r.seed=x;r.returnSeed=q.returnSeed;r.captureApo=q.captureApo;r.parkingRadius=q.parkingRadius;r.arrivalMu=seq.Last().Mu;
        r.brakeOptions=new[]{MoonBrake.Solve(r,seq.Last(),moons,q.Brake?.Margin??10000,only:q.selectedMoon,satelliteMargin:q.Brake?.Clearance,autoMargin:q.Brake==null)};
        var chosen=q.Brake==null?r.Choose(q.selectedMoon):q;
        Assert.That(chosen.Brake.MoonAssistedEllipticalCaptureDv,Is.EqualTo(name=="Karen"?446.7473137649562:415.1314378243049).Within(1e-5));
        if(experiment){
            CheckDsm(chosen,seq,predicted,live,moons,epoch);
            return;
        }
        var original=chosen.seed.ToArray();
        var replay=SelectedRoute.Refit(chosen,seq,predicted,moons,live:live);
        Assert.That(replay.Brake.EntryUT,Is.EqualTo(chosen.Brake.EntryUT).Within(.01));
        var failure=Assert.Throws<RefitFailure>(()=>SelectedRoute.Refit(chosen,seq,ship,moons,live:live));
        Assert.That(failure.Field,Is.EqualTo("Moon.Brake"));
        var synced=SelectedRoute.Refit(chosen,seq,ship,moons,resynchronize:true,live:live);
        Assert.That(synced.Brake.Moon,Is.EqualTo(chosen.selectedMoon));
        Assert.That(synced.returnBranch,Is.EqualTo(chosen.returnBranch));
        Assert.That(synced.returnSeed,Is.EqualTo(chosen.returnSeed));
        Assert.That(synced.departure.epochs.Last(),Is.EqualTo(chosen.departure.epochs.Last()).Within(.001));
        Assert.That(synced.departure.total,Is.EqualTo(name=="Karen"?2155.66828:1412.84046).Within(.001));
        Assert.That(chosen.seed,Is.EqualTo(original));
        if(name=="Probe"){
            double ut=67978739.053914636;
            var jool=seq.Last();
            Assert.That(PeriapsisSafety.Issue(jool,6116456.115,ut),Is.Not.Null);
            Assert.That(PeriapsisSafety.Issue(jool,synced.encounters.Last().pe,ut),Is.Null);
            Assert.That(NodeChain.PendingCorrection(chosen,chosen.nodes[2],"Jool",ut),Is.True);
            Assert.That(NodeChain.PendingCorrection(chosen,chosen.nodes[2],"Kerbin",25455178.6990715),Is.False);
            Assert.That(NodeChain.PendingCorrection(chosen,chosen.nodes[2],"Eve",ut),Is.False);
            Assert.That(NodeChain.PendingCorrection(chosen,chosen.nodes.First(a=>a.kind=="MoonAim"),"Jool",ut),Is.False);
        }
        var job=new PlanningJob{Tree=live,Vessel=predicted,Workers=1};
        var stream=new PlanningJob.Stream(job);
        var path=new PlanningJob.Stream.Path(seq,true);
        int rejected=0;
        stream.Rejected=_=>rejected++;
        PlanningJob.Entry Entry(FlightPlan v,string version)=>new PlanningJob.Entry(new PlanningJob.Result{Bodies=seq,Plan=v,Path=tr},path.key,version);
        var good=Entry(chosen,"b");
        var invalid=chosen.Choose(null);
        invalid.returnSolution=null;
        invalid.nodes=Array.Empty<FlightNode>();
        var bad=Entry(invalid,"a");
        stream.Publish(path,bad,default);
        Assert.That(stream.Current.Rows,Is.Empty);
        stream.Publish(path,good,default);
        Assert.That(stream.Current.Rows.Single(),Is.SameAs(good));
        stream.Publish(path,bad,default);
        Assert.That(rejected,Is.EqualTo(2));
        Assert.That(stream.Current.Rows.Single(),Is.SameAs(good));
        var next=Entry(chosen,"a");
        var update=Task.Run(()=>stream.Publish(path,next,default));
        var applied=SelectedRoute.Refit(good.Row.Plan,seq,predicted,moons,live:live);
        update.GetAwaiter().GetResult();
        var board=new FlightHarness.Board(stream,stream.Current,good,chosen,0,false,new GameCalendar(21600,9201600,null),true);
        stream.Halt(true);
        var frozen=stream.Current;
        stream.Publish(path,Entry(chosen,"0"),default);
        Assert.That(stream.Current,Is.SameAs(frozen));
        stream.Halt(false);
        Assert.That(stream.Current.Rows,Is.Empty);
        Assert.That(frozen.Rows,Is.Not.Empty);
        Assert.That(board.Entries[board.Pin],Is.SameAs(good));
        Assert.That(board.Entries[board.Next],Is.SameAs(next));
        Assert.That(applied.Brake.EntryUT,Is.EqualTo(chosen.Brake.EntryUT).Within(.01));
        Assert.That(applied.returnSolution.Length,Is.EqualTo(chosen.returnSolution.Length));
        Assert.That(applied.returnSeed,Is.EqualTo(chosen.returnSeed));
    }
}
