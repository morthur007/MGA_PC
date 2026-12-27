// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    static PlanningJob VoyagerJob(int milliseconds)
    {
        var d = FlightData.Load(Path.Combine(DumpPath("3898999"), "01-state.json"));
        var family = d.Bodies.Where(b => b.Parent == "Sun")
            .Select(b => b.Snapshot(d.Find("Sun"), d.Ut.Value, false)).ToArray();
        var tree = new Hierarchy();
        foreach (var b in family)
        {
            tree.Add("Sun", b);
            foreach (var moon in d.Bodies.Where(m => m.Parent == b.Name))
                tree.Add(b.Name, moon.Snapshot(d.Find(b.Name), d.Ut.Value, false));
        }
        var seq = "Kerbin Jool Sarnus Urlum Neidon".Split(' ').Select(n => family.Single(b => b.Name == n)).ToArray();
        var ordered = new OrderedSearch(seq, true);
        return new PlanningJob {
            From = seq.First(), To = seq.Last(), Via = Array.Empty<BodySnapshot>(), Catalog = family,
            Tree = tree, Vessel = d.Vessel.Orbit.State.State(), Name = "Voyager", Parent = "Sun",
            Legs = 4, Workers = 8, Multi = true, Capture = false, Start = 120, Margin = 10000,
            Budget = ordered.Budget, Width = ordered.InitialWindow, Milliseconds = milliseconds, Ordered = ordered
        };
    }

    [Test, NonParallelizable]
    public void VoyagerOPM()
    {
        var job = VoyagerJob(10000);
        job.EncounterLimit = 3;
        That(job.SetOrder(new[] { "Jool", "Sarnus", "Urlum" }, true), Is.Null);
        That(PlanningJob.PatchWarning(4, job.EncounterLimit), Does.Contain("4"));
        job.Run(default);
        Console.WriteLine(job.Metrics);
        That(job.Results.Count, Is.EqualTo(1));
        That(job.WinningSeed.HasValue, Is.True);
        That(job.Ordered.FirstSolutionMs, Is.GreaterThanOrEqualTo(0));
        That(job.Ordered.Searched, Is.LessThanOrEqualTo(job.Ordered.Limit));
        var p = job.Results.Single().Plan;
        That(p.departure.sequence, Is.EqualTo("Kerbin Jool Sarnus Urlum Neidon".Split(' ')));
        Console.WriteLine(FormattableString.Invariant($"Voyager UT={p.departure.ut:R} duration={p.departure.epochs.Last()-p.departure.ut:R} dv={p.departure.total:R} risks={p.secondaryMoonEncounters.Length}"));
    }

    [Test]
    public void OrderedValidationAndLegacySave()
    {
        var job = VoyagerJob(100);
        That(job.SetOrder(new[] { "Kerbin" }, true), Is.Not.Null);
        That(job.SetOrder(new[] { "Jool", "Jool" }, true), Is.Null);
        That(job.SetOrder(new[] { "Jool", "Jool", "Jool" }, true), Is.Not.Null);
        That(job.SetOrder(new[] { "Jool", "Neidon" }, true), Is.Not.Null);
        That(job.SetOrder(new[] { "Missing" }, true), Is.Not.Null);
        That(job.SetOrder(new[] { "Jool", "Eve", "Kerbin", "Urlum" }, true), Is.Not.Null);
        job.Legs = 6;
        That(job.SetOrder(new[] { "Eve", "Eve", "Jool", "Jool" }, true), Is.Not.Null);
        That(job.SetOrder(new[] { "Jool", "Eve", "Kerbin", "Urlum", "Sarnus" }, true), Is.Not.Null);
        var names = new[] { "Jool", "Kerbin", "Jool" };
        That(job.SetOrder(names, true), Is.Null);
        That(job.Ordered.Sequence.Select(b => b.Name), Is.EqualTo(new[] { "Kerbin", "Jool", "Kerbin", "Jool", "Neidon" }));

        var root = new ConfigNode();
        new FlightStore().Save(root, new FlightMemory { id = "new", exactOrder = true, flybyOrder = names });
        var old = root.AddNode("MGA_FLIGHT");
        old.AddValue("vessel", "old");
        old.AddValue("part", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
            """{"id":"old","customVia":true,"via":["Eve"]}""")));
        var store = new FlightStore();
        store.Load(root);
        That(store.Find("new").exactOrder, Is.True);
        That(store.Find("new").flybyOrder, Is.EqualTo(names));
        That(store.Find("old").exactOrder, Is.False);
        That(store.Find("old").via, Is.EqualTo(new[] { "Eve" }));
    }

    [Test]
    public void OrderedWindowBlocksAndSeeds()
    {
        var job = VoyagerJob(1000);
        var order = job.Ordered;
        Near(order.InitialWindow, Arrival.Window(job.From, job.To));
        Near(order.Limit, Arrival.Period(job.To));
        double clock = 0, end = 120;
        var starts = new HashSet<double>();
        bool solved = false;
        int refinements = 0;
        order.Explore(120, 42, 1000, 1, () => clock, default, () => solved ? Array.Empty<double>() : null,
            (start, span, seed, refine) =>
            {
                if (starts.Add(start))
                {
                    Near(start, end, 1e-5);
                    end = start + span;
                }
                if (refine != null) refinements++;
                if (end >= 120 + order.Limit - .001) solved = true;
                clock += 10;
            });
        That(starts.Count, Is.GreaterThan(2));
        That(refinements, Is.GreaterThanOrEqualTo(30));
        Near(order.Searched, order.Limit);
        That(OrderedSearch.Seed(3, 15), Is.EqualTo(15405));
        var manual = new OrderedSearch(order.Sequence, false);
        clock = 0;
        manual.Explore(300, 9000, 100, 1, () => clock, default, () => null,
            (start, span, seed, refine) => { Near(start, 300); Near(span, 9000); clock += 10; });
        Near(manual.Searched, 9000);
        That(manual.Rounds, Is.EqualTo(10));
    }

    [Test]
    public void OrderedBudgetFailureAndCancellation()
    {
        var job = VoyagerJob(10000);
        job.Budget = 1;
        job.Run(default);
        That(job.Results, Is.Empty);
        That(job.Ordered.FailedLeg, Is.EqualTo(1));
        That(job.OrderFailure(), Does.Contain("Kerbin → Jool"));
        job.Budget = job.Ordered.Budget;
        using var stop = new CancellationTokenSource();
        stop.CancelAfter(50);
        Assert.Throws<OperationCanceledException>(() => job.Run(stop.Token));
    }

    [Test]
    public void OrderedAndAutomaticRoutes()
    {
        var catalog = StockCatalog();
        BodySnapshot Find(string name) => catalog.Single(b => b.Name == name);
        var from = Find("Kerbin");
        var to = Find("Jool");
        var via = new[] { Find("Duna") };
        var ship = Real("snapshot").Vessel.Orbit.State.State();
        // Replay of the automatic search at e71db2d with the same seed.
        var after = RouteSearcher.Run(from, to, via, catalog, b => b.Atmosphere + 10000,
            maxLegs: 2, seeds: new[] { 45 }, generations: 15, topK: 8, vessel: ship, milliseconds: 15000);
        That(after.Ranked.Select(h => h.Sequence.Length), Is.EqualTo(new[] { 2, 3 }));
        Near(after.Ranked[0].Path.DeltaV, 4952.650034429711, .001);
        Near(after.Ranked[1].Path.DeltaV, 5153.222631224078, .001);
        Near(after.Ranked[0].Path.Tau[0], 14628132.541289024, .01);
        Near(after.Ranked[1].Path.Tau[0], 4756926.735700767, .01);
        var exact = new OrderedSearch(new[] {from, via[0], to}, false);
        var result = RouteSearcher.Run(from, to, Array.Empty<BodySnapshot>(), catalog, b => b.Atmosphere + 10000,
            maxLegs: 2, vessel: ship, milliseconds: 2000, workers: 2, ordered: exact);
        That(result.Tried, Is.EqualTo(1));
        var only = result.Ranked.Single();
        That(only.Sequence, Is.EqualTo(exact.Sequence));
        That(only.Path.DeltaV, Is.GreaterThan(after.Ranked[0].Path.DeltaV));
    }

    [Test]
    public void AutomaticReturnsUseSeparateSlotsAndCustomSeeds()
    {
        var catalog = StockCatalog();
        BodySnapshot Find(string name) => catalog.Single(b => b.Name == name);
        var from = Find("Kerbin");
        var to = Find("Jool");
        var via = new[] { from, Find("Eve") };
        var queue = new ReturnQueue();
        var seen = new System.Collections.Concurrent.ConcurrentBag<string>();
        SearchReport Visit(OrderedSearch order, int ms)
        {
            That(ms, Is.Positive);
            order.Explore(120, order.InitialWindow, ms, 1, () => 0, default, () => null,
                (_, _, seed, _) => seen.Add(string.Join("/", order.Sequence.Select(b => b.Name)) + ":" + seed));
            return new SearchReport();
        }
        queue.Run(from, to, via, 4, 2, 10000, default, Visit);
        That(queue.Checked, Is.EqualTo(3));
        That(seen, Is.EquivalentTo(
            from route in new[] { "Kerbin/Eve/Eve/Jool", "Kerbin/Eve/Eve/Kerbin/Jool", "Kerbin/Eve/Kerbin/Kerbin/Jool" }
            from seed in new[] { 42, 43, 1066, 1067 }
            select route + ":" + seed));
        queue.Run(from, to, via, 4, 2, 0, default, Visit);
        That(queue.Checked, Is.Zero);
        That(queue.Total, Is.EqualTo(3));
        That(ReturnQueue.Sequences(from, to, via, 2), Is.Empty);
        Assert.Throws<OperationCanceledException>(() =>
            queue.Run(from, to, via, 4, 2, 10000, new CancellationToken(true), Visit));
    }

    [TestCase(1)]
    [TestCase(8)]
    public void ReturnBlocksFinishPromisingSequencesBeforeMovingOn(int workers)
    {
        var catalog = StockCatalog();
        var origin = catalog.Single(b => b.Name == "Kerbin");
        var target = catalog.Single(b => b.Name == "Jool");
        var via = catalog.Where(b => b != target).ToArray();
        string Key(BodySnapshot[] path) => string.Join("/", path.Select(b => b.Name));
        var paths = ReturnQueue.Sequences(origin, target, via, 5)
            .OrderBy(ReturnQueue.Priority).Select(Key).ToArray();
        That(paths.Length, Is.EqualTo(430));
        That(paths.Take(16), Does.Contain("Kerbin/Eve/Kerbin/Kerbin/Jool"));
        var seen = new System.Collections.Concurrent.ConcurrentQueue<int>();
        SearchReport Visit(OrderedSearch order, int remaining)
        {
            int i = Array.IndexOf(paths, Key(order.Sequence));
            seen.Enqueue(i);
            var report = new SearchReport();
            int seed = order.QueuedSeed.Value;
            // Simulate a deadline during the last refinement of the first winner.
            order.Completed = i != 0 || seed != OrderedSearch.Seed(31 % workers, 31 / workers);
            if (i == 0 && seed == 42)
                report.Ranked.Add(new RouteHit(order.Sequence, new Trajectory(order.Sequence.Length),
                    0, seed, Array.Empty<double>()));
            return report;
        }
        var queue = new ReturnQueue();
        var winner = queue.Run(origin, target, via, 5, workers, 10000, default, Visit).Single();
        That(winner.Seed, Is.EqualTo(42));
        That(queue.Checked, Is.EqualTo(paths.Length));
        That(queue.Completed, Is.EqualTo(paths.Length - 1));
        That(seen.Select(i => i / 16).ToArray(), Is.Ordered);
        That(seen.Count(i => i == 0), Is.EqualTo(32));
        That(seen.Count, Is.EqualTo(paths.Length * 4 + 28));
    }
}
