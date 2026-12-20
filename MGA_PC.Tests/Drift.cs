// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using MGA_PC.Cli;
namespace MGA_PC;
public partial class Cases
{
    [TestCase("2990813", "3041655", -33.414006)]
    [TestCase("8078844", "8131403", 27.775372)]
    [TestCase("4748330", "4802375", 32.342739)]
    public void SameRecordedVesselDifferentRebuiltEscape(string before, string after, double change)
    {
        System.Text.Json.JsonElement Read(string id, string name) =>
            System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(File.ReadAllText(Path.Combine(DumpPath(id), name + ".json")));
        var a = Read(before, "01-state");
        var b = Read(after, "01-state");
        That(a.GetProperty("ut").GetDouble(), Is.EqualTo(b.GetProperty("ut").GetDouble()));
        That(a.GetProperty("vessel").GetRawText(), Is.EqualTo(b.GetProperty("vessel").GetRawText()));
        var x = Read(before, "04-ksp-patches");
        var y = Read(after, "04-ksp-patches");
        That(x[1].GetProperty("StartUT").GetDouble(), Is.EqualTo(y[1].GetProperty("StartUT").GetDouble()));
        That(x[1].GetProperty("start").GetRawText(), Is.Not.EqualTo(y[1].GetProperty("start").GetRawText()));
        Near(y[3].GetProperty("PeR").GetDouble() - x[3].GetProperty("PeR").GetDouble(), change, 1e-6);
    }
    static string DumpPath(string id) => Directory.GetDirectories(Path.Combine(AppContext.BaseDirectory, "examples", "flight"), "*" + id + "Z").Single();
    [Test]
    public void Polish4084203()
    {
        var (p, x) = Closure.Load(DumpPath("4084203"));
        var t = TrajectoryRefiner.Refine(p, x, windowSeconds: 3000);
        That(t.Status, Is.EqualTo(SolverStatus.Success));
        That(t.Residual, Is.LessThanOrEqualTo(1e-9));
        That(t.EscapeVelocityError, Is.LessThanOrEqualTo(1e-9));
        Check(Go(p.Vessel.Value, p.Bodies[0].Mu, t.Tau[0]).R, t.Ejection.R, .001);
    }
    [TestCase("2333972")]
    [TestCase("7385621")]
    public void GoodEntryAdvisory(string id)
    {
        var text = new StringWriter();
        Near(DumpDiff.Run(DumpPath(id), text), 0);
        That(text.ToString(), Does.Contain("nenhuma acima dos limiares"));
    }
    [Test]
    public void SameTimePrefix()
    {
        var a = new StateVector(new Vec3d(1e10, 0), new Vec3d(0, 10937));
        double mu = 1.17e18;
        var left = new PatchStamp("sun", 0, 1e10, 120, a, Go(a, mu, 120), mu);
        var right = new PatchStamp("sun", .01, 1e10, 119.8391, Go(a, mu, .01), Go(a, mu, 119.8391), mu);
        That((left.Before.R - right.Before.R).Norm, Is.GreaterThan(1700));
        That(left.Matches(right, out _), Is.True);
    }
}
