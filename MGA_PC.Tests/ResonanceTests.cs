// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void InitialFinalBeforeEjectionDoesNotHideEve()
    {
        var bodies=StockCatalog();
        var kerbin=new Body(bodies.Single(b=>b.Name=="Kerbin"));
        var eve=new Body(bodies.Single(b=>b.Name=="Eve"));
        var plan=new FlightPlan {
            departure=new EjectionPlan { parent="Sun",epochs=new[]{12507963d,16815970d} },
            boundaries=new[]{new Boundary {leg=1,side="exit",ut=12589833}},
            encounters=new[]{new Encounter {body="Eve",ut=16771489}}
        };
        var initial=new Orbit(kerbin,2418,5231,885620,default) {
            patchStartTransition=KSP.Orbit.PatchTransitionType.INITIAL,
            patchEndTransition=KSP.Orbit.PatchTransitionType.FINAL };
        var escape=new Orbit(kerbin,12507963,12589833,890172,default,true);
        var pass=new Orbit(eve,16771489,16860451,1335630,default);
        That(NodeChain.CheckReturns(plan,new[]{initial,escape,pass},1,out var arrival),Is.Null);
        That(arrival,Is.SameAs(pass));
        var terminal=escape with {patchEndTransition=KSP.Orbit.PatchTransitionType.FINAL};
        That(NodeChain.CheckReturns(plan,new[]{initial,terminal,pass},1,out _),Is.Not.Null);
        That(NodeChain.CheckReturns(plan,new[]{initial,pass},1,out _),Is.Not.Null);
    }

    [TestCase("Moho"), TestCase("Jool"), NonParallelizable]
    public void OrderedResonance(string destination)
    {
        var data = Real("snapshot");
        var tree = new Hierarchy();
        foreach (var item in data.Bodies.Where(b => b.Parent != null))
            tree.Add(item.Parent, item.Snapshot(data.Find(item.Parent),data.Ut.Value,false));
        var cat = tree.Children("Sun");
        var to = cat.Single(b => b.Name == destination);
        bool outer = destination == "Jool";
        var flybys = outer ? new[]{"Eve","Kerbin","Kerbin"} : new[]{"Eve","Eve"};
        var job = new PlanningJob {
            From = cat.Single(b => b.Name == "Kerbin"), To = to,
            Catalog = cat, Via = cat.Where(b => b != to).ToArray(), Tree = tree,
            Name = "Stock", Parent = "Sun", Vessel = data.Vessel.Orbit.State.State(),
            Start = 120, AutoMargin = true, Margin = Arrival.Margin(to), Capture = true,
            Workers = 8, Multi = true, Legs = flybys.Length+1, EncounterLimit = 6,
            Milliseconds = int.Parse(Environment.GetEnvironmentVariable("MGA_RETURN_MS") ?? "10000")
        };
        job.FixedCircle = PeriapsisSafety.CircularRadius(to,job.Margin,outer?15000:0,false,out _);
        That(job.SetOrder(flybys,true), Is.Null);
        job.Budget = job.Ordered.Budget;
        job.Width = job.Ordered.InitialWindow;
        job.Run(default);
        Console.WriteLine(job.Metrics + " " + job.Message);
        That(job.Results.Count, Is.EqualTo(1));
        var result = job.Results.Single();
        var p = result.Plan;
        Console.WriteLine($"total={p.nodes.Sum(n=>EjectionPlan.Read(n.burn).Norm):F3} moon={p.selectedMoon} start={p.departure.ut:R} flight={p.departure.epochs.Last()-p.departure.ut:R} seed={string.Join(",",p.seed)}");
        That(result.Risks, Is.Empty);
        That(p.nodes.Where(n=>n.kind=="Flyby").Select(n=>n.body),Is.EqualTo(flybys));
        That(p.nodes.Any(n=>n.kind=="DSM"),Is.False);
        That(result.Path.Legs.Max(l=>l.PositionResidual),Is.LessThanOrEqualTo(1));

        int k = job.Ordered.PairIndex;
        That(p.resonantPair, Is.EqualTo(k));
        That(p.returnSeed, Is.EqualTo(job.WinningSeed));
        That(p.returnYears, Is.AnyOf(1,2));
        That(p.RequiredEncounters, Is.EqualTo(flybys.Length+1+(p.Brake==null?0:1)));
        var json = System.Text.Json.JsonSerializer.Serialize(p, PlanWriter.Options);
        PlanJson.Validate(json, "resonant.json", false);
        var root = new ConfigNode();
        new FlightStore().Save(root,new FlightMemory {id="res",results=new[]{p},tracked=p,exactOrder=true,flybyOrder=flybys});
        var store = new FlightStore();
        store.Load(root);
        var saved = store.Find("res").tracked;
        That(FlightMemory.SameRoute(saved,p), Is.True);
        That(saved.seed,Is.EqualTo(p.seed));
        That(saved.returnSolution,Is.EqualTo(p.returnSolution));
        That(saved.departure.epochs,Is.EqualTo(p.departure.epochs));
        const double delay=21;
        var fresh = result.Bodies.Select(b=>new BodySnapshot(b.Name,b.Mu,b.Radius,b.Atmosphere,b.Soi,
            b.At(delay),b.CentralMu,b.CentralRadius,b.ReferenceUT+delay,b.TerrainRadius)).ToArray();
        var moons=tree.Children(to.Name).Select(b=>new BodySnapshot(b.Name,b.Mu,b.Radius,b.Atmosphere,b.Soi,
            b.At(delay),b.CentralMu,b.CentralRadius,b.ReferenceUT+delay,b.TerrainRadius)).ToArray();
        var revised=SelectedRoute.Refit(saved,fresh,Go(job.Vessel.Value,job.From.Mu,delay),moons);
        That(revised.returnBranch,Is.EqualTo(p.returnBranch));
        That(revised.returnYears,Is.EqualTo(p.returnYears));
        That(revised.returnSeed,Is.EqualTo(p.returnSeed));
        That(revised.selectedMoon,Is.EqualTo(p.selectedMoon));
        That(revised.departure.epochs,Is.EqualTo(p.departure.epochs).Within(1));
        for(int i=k;i<=k+1;i++)
        {
            var stage=StageDetector.Reconcile(revised,fresh[i].Name,"Sun",revised.departure.epochs[i]-10,
                1.1,-1,revised.encounters[i-1].pe,fresh[i].Soi,-1,0,Array.Empty<StageNodeSnapshot>());
            That(stage.Stage,Is.EqualTo(FlightStage.FlybySoi));
            That(stage.LegIndex,Is.EqualTo(i));
        }

        // A TCM on the coast must target the second SOI, even when the origin
        // is itself the repeated body. Replay the corrected state independently.
        var exit = revised.boundaries.Single(b => b.side=="exit" && b.leg==k+1);
        var entry = revised.boundaries.Single(b => b.side=="entry" && b.leg==k+1);
        double tc=exit.ut+21600;
        var body=fresh[k+1];
        var coast=Go(new StateVector(EjectionPlan.Read(exit.primaryR),EjectionPlan.Read(exit.primaryV)),body.CentralMu,tc-exit.ut);
        var perturbed=new StateVector(coast.R,coast.V+new Vec3d(.12,.03,.01));
        var correction=LiveTarget.AimReturn(perturbed,body.CentralMu,tc,entry,body.Mu,revised.encounters[k].pe);
        That(correction.Norm,Is.InRange(.11,.14));
        var pe=PreviewReadout.PredictedPe(body,perturbed,correction,tc,revised.departure.epochs[k+1]);
        That(pe,Is.EqualTo(revised.encounters[k].pe).Within(1));
        var midStage=StageDetector.Reconcile(revised,"Sun",null,tc,.5,0,0,0,1,0,Array.Empty<StageNodeSnapshot>());
        That(midStage.LegIndex,Is.EqualTo(k+1));

        var patches=revised.encounters.Select((e,i)=>new Orbit(new Body(fresh[i+1]),e.ut,
            revised.departure.epochs[i+1]+60,e.pe,default)).ToArray();
        That(NodeChain.CheckReturns(revised,patches,1,out var arrival),Is.Null);
        That(arrival,Is.SameAs(patches.Last()));
        That(NodeChain.CheckReturns(revised,patches,k+1,out _),Is.Null);
        That(NodeChain.CheckReturns(revised,patches.Where((_,i)=>i!=k-1),k,out _),Is.Not.Null);
        var missing=patches.Take(k+1).ToArray();
        That(NodeChain.CheckReturns(revised,missing,k,out _),Does.Contain(destination));
        patches[k]=patches[k] with { PeR=body.Safe-1 };
        foreach (var lang in new[] {"en","pt-BR"})
        {
            using var locale = new LocaleScope(lang);
            var warning=NodeChain.CheckReturns(revised,patches,k,out _);
            That(warning,Does.Contain(body.Name).And.Contain((k+1).ToString()).And.Contain(lang=="en"?"Unsafe":"inseguro"));
        }
        saved.returnBranch++;
        Assert.Throws<RefitFailure>(()=>SelectedRoute.Refit(saved,fresh,Go(job.Vessel.Value,job.From.Mu,delay),moons));
    }
}
