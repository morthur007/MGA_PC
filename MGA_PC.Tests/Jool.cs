// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using MGA_PC.Cli;
using System.Text.Json;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void FutureWindow()
    {
        foreach (double now in new[] { 501d, 760, 761, 900, 1001 })
        {
            bool ok = CourseCorrection.Select(now, 0, 1000, 10, .05, t => new Vec3d(1, 0), out var ut, out _, out _);
            That(ok, Is.EqualTo(now <= 760));
            if (ok)
                That(ut, Is.InRange(now + 120, 880));
        }
        That(CourseCorrection.Select(600, 0, 1000, 10, .05, t => new Vec3d(1, 0), out _, out _, out _, 500), Is.False);
    }
    [TestCase(false)]
    [TestCase(true)]
    public void Jool9632430(bool manual = false)
    {
        string dir = DumpPath("9632430");
        JsonElement Read(string key) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(dir, key + ".json")));
        var data = FlightData.Load(Path.Combine(dir, "01-state.json"));
        var o = Read("04-ksp-patches");
        var plan = Read("02-plan").GetProperty("plan").Deserialize<FlightPlan>(PlanWriter.Options);
        That(o.GetArrayLength(), Is.EqualTo(14));
        That(Read("03-ksp-nodes").GetArrayLength(), Is.EqualTo(4));
        BodySnapshot BodyAt(string name, string parent) => data.Find(name).Snapshot(data.Find(parent), data.Ut.Value, false);
        var k = BodyAt("Kerbin", "Sun");
        var m = BodyAt("Mun", "Kerbin");
        var j = BodyAt("Jool", "Sun");
        double Start(int i) => o[i].GetProperty("StartUT").GetDouble();
        var solar = o[5].GetProperty("start").Deserialize<Cartesian>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }).State();
        var a = Read("02-plan").GetProperty("aligned").Deserialize<EjectionPlan>(PlanWriter.Options);
        var live = Read("03-ksp-nodes")[0];
        Vec3d V(double[] v) => EjectionPlan.Read(v);
        var post = o[1].GetProperty("start").Deserialize<Cartesian>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }).State();
        var initial = new StateVector(V(a.position), V(a.velocity));
        var dvNative = V(live.GetProperty("DeltaV").Deserialize<double[]>());
        var projected = new NodeFrame(initial).Decode(dvNative);
        var lateRead = V(live.GetProperty("readRH").Deserialize<double[]>());
        Console.WriteLine($"Projection error={(projected - V(a.burn)).Norm:R}, applied={(post.V - initial.V - V(a.burn)).Norm:R}");
        That((post.V - initial.V - V(a.burn)).Norm, Is.LessThan(1e-7));
        That((projected - V(a.burn)).Norm, Is.LessThan(1e-7));
        Near((lateRead - V(a.burn)).Norm, .00272341923, 1e-10);
        // Counterfactual only: propagate the measured outgoing Kerbin state
        // to the same UT without the moon. Compare in Kerbin's local frame.
        StateVector Patch(int index, string side) => o[index].GetProperty(side).Deserialize<Cartesian>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }).State();
        var simple = Go(Patch(7, "start"), k.Mu, Start(10) - Start(7));
        var observed = Patch(9, "end");
        Console.WriteLine($"Moon dr={(simple.R - observed.R).Norm:R} dv={(simple.V - observed.V).Norm:R}");
        That((simple.V - observed.V).Norm, Is.GreaterThan(1));
        var b = plan.boundaries[3];
        double now = Start(5) + 10000, fly = plan.nodes[2].ut;
        var mid = (Start(5) + b.ut) / 2;
        StateVector Coast(double t) => Go(solar, k.CentralMu, t - Start(5));
        Vec3d? Aim(double t) => LiveTarget.AimEncounter(Coast(t), k.CentralMu, t, b, k.Mu, fly);
        bool ok = CourseCorrection.Select(now, Start(5), b.ut, 10, 0, Aim, out var tc, out var dv, out var why);
        Assert.That(ok, Is.True, why);
        That(tc, Is.InRange(mid, b.ut - 120));
        That(CourseCorrection.Select(mid + 500, Start(5), b.ut, 10, 0, Aim, out double later, out _, out _), Is.True);
        That(later, Is.InRange(mid + 620, b.ut - 120));
        StateVector Arrival(StateVector from, double t, BodySnapshot body, double seed, double peri, out double pe)
        {
            double time = seed;
            for (int i = 0; i < 10; i++)
            {
                var s = Go(from, body.CentralMu, time - t);
                var planet = body.At(time - body.ReferenceUT);
                var r = s.R - planet.R;
                var v = s.V - planet.V;
                if (Math.Abs(r.Norm - body.Soi) < .001)
                {
                    var h = r.Cross(v);
                    pe = h.NormSq / body.Mu / (1 + (v.Cross(h) / body.Mu - r.Normalized()).Norm);
                    return Go(new StateVector(r, v), body.Mu, peri - time);
                }
                time -= (r.Norm - body.Soi) / r.Normalized().Dot(v);
            }
            throw new ArithmeticException("SOI");
        }
        if (manual)
        {
            That(CourseCorrection.Select(now, Start(5), b.ut, 10, .05, Aim, out _, out _, out _), Is.False);
            dv = default;
        }
        double Sensitivity(double t)
        {
            var state = Coast(t);
            var corrected = state.V + Aim(t).Value;
            double sum = 0;
            foreach (var axis in new[] { new Vec3d(1, 0), new Vec3d(0, 1), new Vec3d(0, 0, 1) })
            {
                const double eps = 1e-5;
                Arrival(new StateVector(state.R, corrected + eps * axis), t, k, b.ut, fly, out var plus);
                Arrival(new StateVector(state.R, corrected - eps * axis), t, k, b.ut, fly, out var minus);
                sum += Math.Pow((plus - minus) / (2 * eps), 2);
            }
            return Math.Sqrt(sum);
        }
        double early = Sensitivity(mid), late = Sensitivity(tc);
        Console.WriteLine($"Sensitivity mid={early:R} late={late:R} midDV={Aim(mid).Value.Norm:R}");
        That(late, Is.LessThan(early));
        var before = Coast(tc);
        var incoming = Arrival(new StateVector(before.R, before.V + dv), tc, k, b.ut, fly, out var kp);
        var target = plan.boundaries[5];
        double jt = plan.nodes[3].ut;
        var nominal = EjectionPlan.Read(plan.nodes[2].burn);
        var impulse = CourseCorrection.Assist(incoming, fly, nominal, k, m, Start(8), Start(9), Start(10), target, j.Mu, jt);
        var escape = CourseCorrection.Escape(new StateVector(incoming.R, incoming.V + impulse), fly, k, m, Start(8), Start(9), Start(10), out var exit);
        Arrival(escape, exit, j, target.ut, jt, out var jp);
        double dk = kp - plan.encounters[1].pe, dj = jp - plan.encounters[2].pe;
        Console.WriteLine($"Jool t={tc:R} dv={dv.Norm:R} flyChange={(impulse - nominal).Norm:R} dK={dk:R} dJ={dj:R}");
        if (manual)
            Near(dk, -110.7983, .1);
        else
            Near(dk, 0, 1);
        Near(dj, 0, 100);
        That((impulse - nominal).Norm, Is.LessThan(10));
    }
}
