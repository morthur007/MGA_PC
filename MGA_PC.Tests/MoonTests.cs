// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Search;
using MGA_PC.KSP;
using MGA_PC.Cli;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void MoonEvents()
    {
        That(Flow.LogApply(true, false, false), Is.True);
        That(Flow.LogApply(true, false, true), Is.False);
        That(Flow.LogApply(false, true, false), Is.False);
        That(Flow.LogSelection(true, false, true), Is.False);
        That(Flow.LogSelection(false, true, true), Is.False);
        That(Flow.LogSelection(true, true, true), Is.True);
    }
    [TestCase("8996629")]
    [TestCase("3401411")]
    [TestCase("1912694")]
    [TestCase("giant")]
    [TestCase("scale5")]
    [TestCase("scale20")]
    public void LunarArrival(string id)
    {
        double scale = id=="scale5" ? 5 : id=="scale20" ? 20 : 2;
        bool synthetic = id == "giant" || scale>2;
        if (synthetic)
            id = "8996629";
        var p = Recorded(id);
        var d = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var b = d.Find(p.departure.sequence.Last());
        var target = b.Snapshot(d.Find(b.Parent), d.Ut.Value, false);
        var moons = d.Bodies.Where(m => m.Parent == b.Name).Select(m => m.Snapshot(b, d.Ut.Value, false)).ToArray();
        if (synthetic)
        {
            id = "giant"+scale;
            BodySnapshot Scale(BodySnapshot x, string name) => new BodySnapshot(name, x.Mu * scale*scale*scale, x.Radius * scale, x.Atmosphere * scale, x.Soi * scale,
                new StateVector(scale * x.Epoch.R, scale * x.Epoch.V), scale * scale * scale * x.CentralMu, scale * x.CentralRadius, x.ReferenceUT);
            target = Scale(target, "Aster");
            moons = moons.Select((m, i) => Scale(m, "Satellite" + i)).ToArray();
            p.encounters.Last().body = p.departure.sequence[p.encounters.Length] = target.Name;
            p.encounters.Last().pe *= scale;
            var edge = p.boundaries.Last();
            edge.body = target.Name;
            edge.localR = FlightPlan.V(scale * EjectionPlan.Read(edge.localR));
            edge.localV = FlightPlan.V(scale * EjectionPlan.Read(edge.localV));
        }
        var options = new List<BrakePlan>();
        double margin = synthetic ? scale*10000 : 10000;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var best = MoonBrake.Solve(p, target, moons, margin, report: x => { options.Add(x); Console.WriteLine($"{id} {x.Moon} aim {x.AimDv:F5} burn {x.CaptureDv:F5} direct {x.DirectEllipticalCaptureDv:F5} saving {x.EllipseSaving:F4} post {x.PostCaptureCircularizationDv:F4} circ {x.CircularSaving:F4} pe {x.MoonPeAlt:F1} tgt {x.TargetPeAlt:F1} ap {x.TargetApAlt:F1}"); });
        Console.WriteLine("winner " + best?.Moon + " ms=" + clock.Elapsed.TotalMilliseconds);
        That(best, Is.Not.Null);
        That(options.Count, Is.EqualTo(3));
        That(moons.Length, Is.GreaterThan(options.Count));
        That(moons.Where(m => !LunarPolicy.Massive(m)).All(m => options.All(x => x.Moon != m.Name)), Is.True);
        That(best.MatchedSaving, Is.EqualTo(options.Max(x => x.MatchedSaving)));
        var blockedPlan = Recorded("3401411");
        blockedPlan.secondaryMoonEncounters = new[] { new SecondaryMoonEncounter { Index = 1, Body = "obstacle" } };
        That(MoonBrake.Solve(blockedPlan, target, moons, margin), Is.Null);
        var seven = Recorded("3401411");
        seven.encounters = new Encounter[6];
        That(MoonBrake.Solve(seven, target, moons, margin), Is.Null);
        That(best.MatchedSaving, Is.GreaterThan(50));
        That(best.Ballistic, Is.True);
        p.brakeOptions = options.ToArray();
        if (!synthetic)
        {
            var seq = p.departure.sequence.Select(name => d.Find(name).Snapshot(d.Find(p.departure.parent), d.Ut.Value, false)).ToArray();
            var updated = SelectedRoute.Refit(p.Choose("Tylo"), seq, d.Vessel.Orbit.State.State(), moons);
            That(updated.Brake.Moon, Is.EqualTo("Tylo"));
        }
        var measured = synthetic ? default : ReplayToArrival(id);
        foreach (var x in options)
        {
            var m = moons.Single(y => y.Name == x.Moon);
            That(LunarPolicy.Massive(m), Is.True);
            That(x.MoonPeAlt, Is.GreaterThan(m.Atmosphere + margin));
            That(x.TargetPeAlt, Is.GreaterThanOrEqualTo(target.Atmosphere + margin));
            That(x.Ap, Is.LessThanOrEqualTo(x.Limit));
            That(x.EnergyDrop, Is.Positive);
            Near(x.MoonAssistedLowCircularDv, x.MoonAssistedEllipticalCaptureDv + x.PostCaptureCircularizationDv, 1e-8);
            Near(x.MatchedSaving, x.CircularSaving, 1e-7);
            var chosen = p.Choose(m.Name);
            PlanJson.Validate(System.Text.Json.JsonSerializer.Serialize(chosen, PlanWriter.Options), "flightplan.json", false);
            That(chosen.nodes.Last().kind, Is.EqualTo(x.Ballistic ? "MoonAim" : "Capture"));
            That(chosen.Choose(null).nodes.Length, Is.EqualTo(p.nodes.Length));
            if (!synthetic)
                Near(x.DirectLowCircularDv, EjectionPlan.Read(p.nodes.Last().burn).Norm, .001);
            var entry = p.boundaries.Last();
            var state = Go(new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV)), target.Mu, x.AimUT - entry.ut);
            if (!synthetic)
                state = Go(measured.state, target.Mu, x.AimUT - measured.time);
            var real = new StateVector(state.R + new Vec3d(.02, -.01, .04), state.V + new Vec3d(.00004, -.00002, .00001));
            var aimPatch = new Orbit(new Body(target), x.AimUT, x.EntryUT, entry.ut, real);
            var aimed = LunarFlight.Aim(x, aimPatch, m, chosen.nodes.Single(n => n.kind == "MoonAim"));
            var dv = EjectionPlan.Read(aimed.burn);
            var approach = new StateVector(real.R, real.V + dv);
            var hit = LunarPolicy.Find(m, approach, x.AimUT, x.MoonPeUT - x.AimUT);
            That(hit, Is.Not.Null);
            Near(hit.PeR, x.MoonPe, .5);
            var a = Go(approach, target.Mu, hit.UT - x.AimUT);
            var y = m.At(hit.UT - m.ReferenceUT);
            var local = new StateVector(a.R - y.R, a.V - y.V);
            double dt = 2 * SoiCrossing.Transit(m.Mu, hit.PeR, m.Soi, Math.Sqrt(local.V.NormSq - 2 * m.Mu / m.Soi));
            var leave = Go(local, m.Mu, dt);
            var planet = m.At(hit.UT + dt - m.ReferenceUT);
            var back = new StateVector(leave.R + planet.R, leave.V + planet.V);
            var h = back.R.Cross(back.V);
            double ecc = (back.V.Cross(h) / target.Mu - back.R.Normalized()).Norm;
            double pe = h.NormSq / target.Mu / (1 + ecc);
            double correction = (dv - EjectionPlan.Read(x.Aim)).Norm;
            Console.WriteLine($"replay {x.Moon} dPe={pe - x.Pe:G6} correction={correction:G6} apErr={(x.Ballistic ? pe * (1 + ecc) / (1 - ecc) - x.Ap : 0):G6}");
            That(correction, Is.LessThan(.001));
            Near(pe, x.Pe, 1);
            if (x.Ballistic)
                That(ecc, Is.LessThan(1));
            double returnUt = hit.UT + dt;
            var moonArc = new Orbit(new Body(m), hit.UT, returnUt, hit.PeR, local);
            var after = new Orbit(new Body(target), returnUt, x.PeUT, pe, back) { eccentricity = ecc, period = ecc < 1 ? 2 * Math.PI * Math.Sqrt(Math.Pow(pe / (1 - ecc), 3) / target.Mu) : double.PositiveInfinity };
            if (m.Name=="Laythe") ProbeLaythe(chosen,aimPatch,moonArc,after);
            var patches = new List<Orbit> { moonArc, after };
            That(LunarFlight.Return(x, patches), Is.SameAs(after));
            if (!x.Ballistic)
            {
                var final = LunarFlight.Capture(x, after, chosen.nodes.Last());
                var before = after.State(final.ut);
                var post = new StateVector(before.R, before.V + EjectionPlan.Read(final.burn));
                var eccPost = (post.V.Cross(post.R.Cross(post.V)) / target.Mu - post.R.Normalized()).Norm;
                That(final.closedLoopCorrectionDv, Is.LessThan(.01));
                patches.Add(new Orbit(new Body(target), final.ut, final.ut + 1, post.R.Norm, post, true) { eccentricity = eccPost });
            }
            Near(LunarFlight.Verify(x, patches), 0, 1);
            var foreign = moons.First(z => z.Name != x.Moon);
            var unexpected = new Orbit(new Body(foreign), x.EntryUT - 60, x.EntryUT - 30, foreign.Safe + 5000, local);
            var blocked = Assert.Throws<InvalidOperationException>(() => LunarFlight.Corridor(new[] { unexpected, moonArc }, x, x.AimUT, x.PeUT, true));
            That(blocked.Message, Does.Contain(foreign.Name));
            That(blocked.Message, Does.Contain("Pe alt."));
            var later = unexpected with {StartUT=returnUt+1, EndUT=returnUt+2};
            foreach (string language in new[]{"pt-BR","en"})
            {
                using var locale = new LocaleScope(language);
                var absent=Assert.Throws<InvalidOperationException>(()=>LunarFlight.Return(x,new[]{later with {StartUT=x.PeUT+1,EndUT=x.PeUT+2}}));
                That(absent.Message, Does.Contain(x.Moon).And.Contain(language=="en"?"map":"mapa").And.Not.Contain("limit"));
            }
            Assert.Throws<InvalidOperationException>(()=>LunarFlight.Verify(x,patches.Concat(new[]{later})));
            Assert.Throws<InvalidOperationException>(() => LunarFlight.Corridor(new[] { moonArc with { PeR = m.Safe } }, x, x.AimUT, x.PeUT, true));
            That(chosen.Choose(null).Brake, Is.Null);
            var save = new MGA_PC.KSP.ConfigNode();
            new MGA_PC.KSP.FlightStore().Save(save, new MGA_PC.KSP.FlightMemory { id = "test", tracked = chosen, results = new[] { chosen } });
            var store = new MGA_PC.KSP.FlightStore();
            store.Load(save);
            That(store.Find("test").tracked.Brake.Moon, Is.EqualTo(m.Name));
        }
    }
}
