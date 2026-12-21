// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    // Use the measured orbital scales with independent names and a single
    // assistant. No name lookup in the search depends on the original system.
    static PlanningJob RetryJob()
    {
        const string id = "3792764";
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var route = Recorded(id).departure;
        var primary = data.Find(route.parent);
        var destination = data.Find(route.sequence.Last());
        BodySnapshot Rename(Entry row, string name, Entry parent) =>
            (row with { Name = name }).Snapshot(parent, data.Ut.Value, false);
        var start = Rename(data.Find(route.sequence.First()), "A", primary);
        var mid = Rename(data.Find(route.sequence[1]), "B", primary);
        var end = Rename(destination, "C", primary);
        var tree = new Hierarchy();
        foreach (var child in data.Bodies.Where(b => b.Parent == destination.Name))
            tree.Add(end.Name, Rename(child, "Satellite", destination));
        return new PlanningJob {
            From = start, To = end, Via = new[] {mid}, Catalog = new[] {start, mid, end},
            Tree = tree, Vessel = data.Vessel.Orbit.State.State(), Name = "test", Parent = "Primary",
            Legs = 2, Workers = 1, Multi = true, Capture = true, Start = 120, Margin = 10000,
            Budget = Arrival.Budget(start,end,2), Width = Arrival.Window(start,end), Milliseconds = 60000
        };
    }

    static PlanningJob.Result SearchAt(PlanningJob job, double km)
    {
        job.FixedCircle = PeriapsisSafety.CircularRadius(job.To, job.Margin, km, false, out _);
        job.Run(default);
        return job.Results.Single(x => x.Bodies.Length == 3);
    }

    [Test]
    public void RetryReplacesLunarCandidatesAfterHighOrbitAndCancellation()
    {
        var cold = SearchAt(RetryJob(),150).Plan;
        var baseline = cold.brakeOptions.Single();
        var job = RetryJob();
        for (int i=0; i<2; i++)
        {
            var high = SearchAt(job,15000).Plan;
            That(high.brakeOptions, Is.Empty);
            Assert.Throws<OperationCanceledException>(() => job.Run(new CancellationToken(true)));
            That(job.Results, Is.Empty);
            var warm = SearchAt(job,150).Plan;
            var moon = warm.brakeOptions.Single();
            That(moon.Moon, Is.EqualTo(baseline.Moon));
            That(moon.Aim, Is.EqualTo(baseline.Aim));
            That(moon.Burn, Is.EqualTo(baseline.Burn));
            That(moon.Pe, Is.EqualTo(baseline.Pe));
            That(warm.nodes.Last().burn, Is.EqualTo(cold.nodes.Last().burn));
            That(warm.encounters.Last().pe, Is.EqualTo(job.To.Radius+150000));
            That(warm.ArrivalSaving(moon), Is.EqualTo(cold.ArrivalSaving(baseline)));
        }
    }

    [Test, NonParallelizable]
    public void MapDeletionReleasesFailedPreviewOnlyWhenReplanningBeforeDeparture()
    {
        var previous = FlightGlobals.ActiveVessel;
        var now = Planetarium.Now;
        var chain = new NodeChain();
        try
        {
            var job = RetryJob();
            Planetarium.Now = job.From.ReferenceUT;
            for (int attempt=0; attempt<2; attempt++)
            {
                var high = SearchAt(job,15000);
                var solver = new IdealSolver(high.Bodies, high.Path);
                solver.UpdateFlightPlan();
                FlightGlobals.ActiveVessel = new Vessel(solver.flightPlan[0],solver);
                chain.Apply(high.Plan,true,false,.01);
                // Simulate a missing ejection patch. The first node is left on the map.
                for (int frame=0;frame<6;frame++) chain.Tick();
                That(chain.Status,Does.Contain("Sem patch"));
                That(chain.ReleaseDeletedPreview(Planetarium.Now),Is.False);
                solver.maneuverNodes.Single().RemoveSelf();
                That(chain.ReleaseDeletedPreview(high.Plan.departure.ut+1),Is.False);
                That(chain.ReleaseDeletedPreview(Planetarium.Now),Is.True);
                var snapshot = new FlightMemory();
                chain.Snapshot(snapshot,Planetarium.Now);
                That(snapshot.tracked,Is.Null);
                That(chain.Schedule,Is.Null);
                That(chain.Status,Is.Empty);
                var retry = SearchAt(job,150);
                That(retry.Plan.brakeOptions.Single().Moon, Is.EqualTo("Satellite"));
                var revised = SelectedRoute.Refit(retry.Plan.Choose("Satellite"),retry.Bodies,
                    job.Vessel.Value,job.Tree.Children(job.To.Name));
                That(revised.Brake,Is.Not.Null);
            }
        }
        finally { chain.Stop(); FlightGlobals.ActiveVessel=previous; Planetarium.Now=now; }
    }

    [Test]
    public void RestoreDoesNotMergeDifferentArrivalOrbits()
    {
        var a = Recorded("3792764");
        var b = Recorded("3792764");
        That(FlightMemory.SameRoute(a,b),Is.True);
        b.parkingRadius += 1;
        That(FlightMemory.SameRoute(a,b),Is.False);
        b.parkingRadius = a.parkingRadius;
        b.captureApo += 1;
        That(FlightMemory.SameRoute(a,b),Is.False);
        b.captureApo = a.captureApo;
        b.encounters.Last().pe += 1;
        That(FlightMemory.SameRoute(a,b),Is.False);
    }
}
