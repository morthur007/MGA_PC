// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;

public partial class Cases
{
    static BodySnapshot CircularAssistant(string id, double axis, double escape)
    {
        const double mu = 1e18, radius = 5e5;
        return new BodySnapshot(id, escape * escape * radius / 2, radius, 0, 5e7,
            new StateVector(new Vec3d(axis, 0), new Vec3d(0, Math.Sqrt(mu / axis))), mu, 1e8);
    }

    static List<BodySnapshot[]> SelectedPaths(BodySnapshot start, BodySnapshot end, BodySnapshot[] via) =>
        DepthBudget.Select(start, end, via.Where(Hierarchy.Useful).ToArray(),
            4, 38, Arrival.Budget(start, end, 4), new SearchReport(), new SearchPerf(), default);

    [Test]
    public void ReturnAssistDependsOnViaMembership()
    {
        var a = CircularAssistant("A", 1e10, 3000);
        var b = CircularAssistant("B", 8e9, 4000);
        var z = CircularAssistant("Z", 6e10, 9000);
        var auto = SelectedPaths(a, z, new[] { a, b });
        That(auto.Any(p => p.SequenceEqual(new[] { a,b,a,z })), Is.True);
        That(auto.Any(p => p.SequenceEqual(new[] { a,b,a,b,z })), Is.True);
        var manual = SelectedPaths(a, z, new[] { b });
        That(manual.Any(p => p.Skip(1).Contains(a)), Is.False);
        That(manual.Any(p => p.SequenceEqual(new[] { a,b,z })), Is.True);
    }

    [Test]
    public void AdjacentSelfTransfersAreExcluded()
    {
        var a = CircularAssistant("A", 1e10, 3000);
        var b = CircularAssistant("B", 8e9, 4000);
        var z = CircularAssistant("Z", 6e10, 9000);
        var paths = SelectedPaths(a, z, new[] { a, b });
        That(paths.Count, Is.EqualTo(4));
        That(paths.All(p => p.Zip(p.Skip(1)).All(pair => pair.First != pair.Second)), Is.True);
    }

    [Test]
    public void BoundedSearchKeepsShortTransfersAndOuterOptions()
    {
        var a = CircularAssistant("A", 1e10, 3000);
        var inner = CircularAssistant("I", 7e9, 4600);
        var mid = CircularAssistant("M", 1.5e10, 1500);
        var z = CircularAssistant("Z", 5e10, 9000);
        var outer = Enumerable.Range(1, 6).Select(i =>
            CircularAssistant("G"+i, (5+i)*1e10, 8000)).ToArray();
        var via = outer.Concat(new[] { a, inner, mid }).ToArray();
        var paths = SelectedPaths(a, z, via);
        That(paths.Count, Is.EqualTo(38));
        That(paths.Any(p => p.SequenceEqual(new[] { a,mid,inner,z })), Is.True);
        That(paths.Any(p => p.SequenceEqual(new[] { a,mid,a,z })), Is.True);
        That(paths.Any(p => p.SequenceEqual(new[] { a,inner,a,z })), Is.True);
        That(paths.Any(p => p.Length == 4 && outer.Contains(p[1])), Is.True);
        That(paths.Any(p => p.Length == 5), Is.True);
        That(paths.Select(p => string.Join("/",p.Select(b => b.Name))).Distinct().Count(), Is.EqualTo(paths.Count));
    }
}
