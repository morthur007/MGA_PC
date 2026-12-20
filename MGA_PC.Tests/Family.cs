// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using MGA_PC.Search;
using NUnit.Framework;
using System.Text.Json;
namespace MGA_PC;
public partial class Cases
{
    [TestCase("9632430", 7, "Mun")]
    [TestCase("7885511", 3, "Ike")]
    [TestCase("9343350", 9, "Tylo")]
    public void LunarRegression(string id, int index, string moon)
    {
        string dir = DumpPath(id);
        var d = FlightData.Load(Path.Combine(dir, "01-state.json"));
        var m = d.Find(moon);
        var b = m.Snapshot(d.Find(m.Parent), d.Ut.Value, false);
        var o = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(dir, "04-ksp-patches.json")));
        double UT(int i) => o[i].GetProperty("StartUT").GetDouble();
        var current = o[index].GetProperty("start").Deserialize<Cartesian>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }).State();
        var hit = LunarPolicy.Find(b, current, UT(index), UT(index + 1) - UT(index) + 5);
        That(hit, Is.Not.Null);
        Near(hit.UT, UT(index + 1), .1);
        Near(hit.PeR, o[index + 1].GetProperty("PeR").GetDouble(), 10);
        if (moon != "Mun")
            That(hit.UT, Is.LessThan(UT(index + 3)));
        That(LunarPolicy.Shell(b, 0, 10), Is.False);
    }
    [Test]
    public void TreeAndFilter()
    {
        var tree = new Hierarchy();
        BodySnapshot AddBody(string parent, string name, double mu = 1e12)
        {
            var b = new BodySnapshot(name, mu, 1e5, 0, 1e7, new StateVector(new Vec3d(1e9, 0), new Vec3d(0, 1000)), 1e15, 1e7);
            tree.Add(parent, b);
            return b;
        }
        AddBody("G", "A");
        AddBody("G", "B");
        var a = AddBody("A", "p");
        var dwarf = AddBody("A", "d", 1e5);
        AddBody("B", "q");
        AddBody("q", "m");
        That(tree.Stages("p", "d").Single().Family.Select(x => x.Name), Is.EquivalentTo(new[] { "p", "d" }));
        var stages = tree.Stages("p", "q");
        That(stages.Select(s => s.Parent), Is.EqualTo(new[] { "A", "G", "B" }));
        That(stages[1].Family.Select(x => x.Name), Is.EquivalentTo(new[] { "A", "B" }));
        That(Hierarchy.Useful(dwarf), Is.False);
        That(Hierarchy.Useful(a), Is.True);
        var source = new[] { a, dwarf };
        var route = new MgaProblem(source);
        Array.Clear(source, 0, source.Length);
        double[] times = { 5000, route.Lower[1] };
        for (int j = 0; j < 100; j++)
            route.Evaluate(times);
        That(Allocated(route, times), Is.EqualTo(0L));
        That(route.Bodies.Length, Is.EqualTo(2));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static long Allocated(MgaProblem route, double[] times)
    {
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int j = 0; j < 1000; j++)
            route.Evaluate(times);
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }
    [Test]
    public void LunarCapture()
    {
        var d = Real("snapshot");
        var m = d.Find("Tylo").Snapshot(d.Find("Jool"), d.Ut.Value, false);
        That(LunarPolicy.Massive(m), Is.True);
        foreach (string name in new[] { "Bop", "Pol" })
            That(LunarPolicy.Massive(d.Find(name).Snapshot(d.Find("Jool"), d.Ut.Value, false)), Is.False);
        var planet = d.Find("Jool");
        var moon = m.Epoch;
        var radial = moon.R.Normalized();
        var tangent = moon.V.Normalized();
        CaptureMetrics best = null;
        for (int k = 0; k < 360 && best == null; k++)
        {
            double angle = k * Math.PI / 180;
            var r = Math.Cos(angle) * radial + Math.Sin(angle) * tangent;
            var t = -Math.Sin(angle) * radial + Math.Cos(angle) * tangent;
            if (SoiCrossing.Create(m, m.Safe + 50000, 4000, r, t, true, out var pass) != SolverStatus.Success)
                continue;
            var incoming = new StateVector(moon.R + pass.Relative.R, moon.V + pass.Relative.V);
            if (incoming.V.NormSq < 2 * planet.GravParameter / incoming.R.Norm || incoming.R.Dot(incoming.V) >= 0)
                continue;
            double pe = incoming.R.Cross(incoming.V).NormSq / planet.GravParameter / (1 + (incoming.V.Cross(incoming.R.Cross(incoming.V)) / planet.GravParameter - incoming.R.Normalized()).Norm);
            if (pe < planet.Radius + planet.AtmosphereDepth)
                continue;
            var hit = LunarPolicy.Find(m, incoming, d.Ut.Value, 10);
            if (hit != null)
                best = LunarPolicy.Capture(hit, incoming, pe, planet.SphereOfInfluence.Value * .9);
        }
        That(best, Is.Not.Null);
        Console.WriteLine($"Direct={best.DirectCaptureDv:R} assisted={best.MoonAssistedCaptureDv:R} circular={best.PostCaptureCircularizationDv:R} Pe={best.PeR:R} Ap={best.ApR:R}");
        That(best.MoonAssistedCaptureDv, Is.LessThan(best.DirectCaptureDv));
        That(best.PostCaptureCircularizationDv, Is.Positive);
        var options = new PostFlybyPumpDownOptions();
        That(options.Permitted(true, 4, 1), Is.False);
        options.Enabled = true;
        That(options.Permitted(false, 2, 1) || options.Permitted(true, 5, 2), Is.False);
    }
}
