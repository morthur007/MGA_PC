// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    static PlanningJob LunarBatch(int workers, int count, string id = "7075682")
    {
        var d = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var b = d.Find("Jool");
        var job = new PlanningJob {
            To = b.Snapshot(d.Find(b.Parent), d.Ut.Value, false), Tree = new Hierarchy(),
            Workers = workers, Capture = true, Vessel = d.Vessel.Orbit.State.State(),
            Margin = 10000, AutoMargin = true
        };
        foreach (var moon in d.Bodies.Where(x => x.Parent == b.Name))
            job.Tree.Add(b.Name, moon.Snapshot(b, d.Ut.Value, false));
        for (int i = 0; i < count; i++)
        {
            var plan = Recorded(id);
            plan.arrivalMu = job.To.Mu;
            plan.brakeOptions = null;
            job.Results.Add(new PlanningJob.Result { Plan = plan.Choose(null) });
        }
        return job;
    }

    [Test]
    public void FourthRouteWinsOnlyWithLunarBrake()
    {
        var job = LunarBatch(1, 4);
        // Earlier routes have a secondary encounter that rules out lunar braking.
        foreach (var row in job.Results.Take(3))
            row.Plan.secondaryMoonEncounters = new[] { new SecondaryMoonEncounter { Index = 1, Body = "Obstacle" } };
        var fourth = job.Results[3];
        fourth.Plan.nodes[0].burn = FlightPlan.V(1.01 * EjectionPlan.Read(fourth.Plan.nodes[0].burn));
        int Winner() => Card.Rank(job.Results.Select((r,i) => new Card(i,r.Plan,KerbinCalendar)).ToArray(),0,false)[0].Index;
        That(Winner(), Is.EqualTo(0));
        job.Polish(default);
        That(Winner(), Is.EqualTo(3));
        That(fourth.Plan.selectedMoon, Is.EqualTo("Laythe"));
        fourth.Plan = fourth.Plan.Choose(null);
        That(new Card(3,fourth.Plan,KerbinCalendar).MoonBadge, Is.Empty);
        That(Winner(), Is.EqualTo(0));
    }

    [TestCase("ellipse")]
    [TestCase("circular")]
    [TestCase("parking")]
    public void LunarCardMatchesPlanNodes(string mode)
    {
        var job = LunarBatch(1, 1, mode == "circular" ? "8996629" : "7075682");
        var row = job.Results.Single();
        if (mode == "ellipse")
        {
            row.Plan.parkingRadius = 0;
            row.Plan = row.Plan.Choose(null);
        }
        job.Polish(default);
        var p = row.Plan;
        That(p.Brake, Is.Not.Null);
        That(p.ArrivalSaving(p.Brake), Is.GreaterThan(1));
        var direct = p.Choose(null);
        foreach (var plan in new[] {p, direct})
            Near(new Card(0,plan,KerbinCalendar).Total, plan.nodes.Sum(n => EjectionPlan.Read(n.burn).Norm), 1e-7);
        Near(direct.departure.total - p.departure.total, p.ArrivalSaving(p.Brake), 1e-4);
    }

    [Test]
    public void LunarPolishIsDeterministic()
    {
        var serial = LunarBatch(1, 8);
        var parallel = LunarBatch(8, 8);
        serial.Polish(default);
        parallel.Polish(default);
        for (int i = 0; i < 8; i++)
        {
            var a = serial.Results[i].Plan;
            var b = parallel.Results[i].Plan;
            That(a.Brake, Is.Not.Null);
            That(b.selectedMoon, Is.EqualTo(a.selectedMoon));
            That(b.brakeOptions.Select(x => x.Moon), Is.EqualTo(a.brakeOptions.Select(x => x.Moon)));
            That(b.nodes.Select(n => n.ut), Is.EqualTo(a.nodes.Select(n => n.ut)));
            That(b.nodes.SelectMany(n => n.burn), Is.EqualTo(a.nodes.SelectMany(n => n.burn)));
        }
    }

    [Test, NonParallelizable]
    public void LunarPatchLimitExplainsSkippedBrake()
    {
        var language = MgaLoc.Language;
        try
        {
            foreach (var code in new[] {"pt-BR", "en"})
            {
                MgaLoc.Select(code);
                var job = LunarBatch(1, 1);
                job.EncounterLimit = 3;
                job.Polish(default);
                var row = job.Results.Single();
                That(row.Plan.Brake, Is.Null);
                That(row.BrakeDiagnostic, Does.Contain(code == "en" ? "4 encounters (limit 3)" : "4 encontros (limite 3)"));
            }
        }
        finally { MgaLoc.Select(language); }
    }
}
