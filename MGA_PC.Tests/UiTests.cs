// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using MGA_PC.Cli;
using MGA_PC.Search;
using System.Globalization;
using System.Text.Json;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    [TestCase("pt-BR"), TestCase("en")]
    public void CaptureAltitudeWarnings(string language)
    {
        using var locale = new LocaleScope(language);
        var body = StockCatalog().Single(b => b.Name == "Moho");
        string Warning(double km, bool high = false)
        {
            double r = PeriapsisSafety.CircularRadius(body, 10000, km, high, out _);
            return Human.CaptureWarning(body, 10000, km, high, r);
        }
        That(Warning(0), Is.Null);
        That(Warning(0, true), Is.Null);
        That(Warning(20), Is.Null);
        That(Warning(100), Does.Contain("100 km").And.Contain(language == "en" ? "automatic" : "automática"));
        foreach (bool high in new[] { false, true })
            That(Warning(15000, high), Does.Contain("Moho").And.Contain("SOI")
                .And.Contain(language == "en" ? "7,987.16 km" : "7.987,16 km"));
    }

    static FlightPlan Recorded(string id) => JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllText(Path.Combine(DumpPath(id), "02-plan.json"))).GetProperty("plan").Deserialize<FlightPlan>(PlanWriter.Options);
    [Test]
    public void PresentationSurvivesFlightStore()
    {
        var ui = new FlightMemory
        {
            id = "saved", capture = 3, parkingKm = "78456.2",
            tab = 2,
            keep = true,
            max = "8,5",
            positioned = true,
            windowX = 139,
            windowY = 42,
            minimized = true,
            expanded = true,
            wide = true,
            clean = true,
            customVia = true,
            previewMoon = true,
            order = 2
        };
        var state = new ConfigNode();
        new FlightStore().Save(state, ui);
        var restored = new FlightStore();
        restored.Load(state);
        var m = restored.Find("saved");
        That(m.tab, Is.EqualTo(2));
        That(m.capture, Is.EqualTo(3));
        That(m.parkingKm, Is.EqualTo("78456.2"));
        That(m.keep && m.positioned && m.minimized && m.expanded && m.wide && m.clean && m.customVia && m.previewMoon, Is.True);
        That(m.max, Is.EqualTo("8,5"));
        Near(m.windowX, 139);
        Near(m.windowY, 42);
        That(m.order, Is.EqualTo(2));
    }
    [TestCase("pt-BR")]
    [TestCase("en-US")]
    public void HumanUnits(string locale)
    {
        using var lang = new LocaleScope("pt-BR");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(locale);
            That(Human.Speed(1274), Is.EqualTo("1.274"));
            That(Human.Speed(2579.3), Is.EqualTo("2.579,3"));
            That(Human.Speed(.00002), Is.EqualTo("< 0,01"));
            That(Human.Error(.000374), Is.EqualTo("+0,4 mm"));
            That(Human.Error(-14500), Is.EqualTo("−14,5 km"));
            That(Human.Error(1.2), Is.EqualTo("+1,2 m"));
            That(Human.Error(.00001), Is.EqualTo("Sub-mm"));
            That(Human.Alt(800000, 700000), Is.EqualTo("100 km"));
            That(KerbinCalendar.Date(41 * 21600 + 4 * 3600 + 720), Is.EqualTo("A1 D42 04:12"));
            That(KerbinCalendar.Duration(568 * 21600), Is.EqualTo("1a 142d"));
            That(EarthCalendar.Duration(365 * 86400), Is.EqualTo("1a 0d"));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
    [TestCase("9986960", 2535.7, 689.9, 3225.6)]
    [TestCase("6299476", 1397.1, 2930, 4327)]
    [TestCase("1047118", 2060.8, 518.5, 2579.3)]
    public void ActualCostSplit(string id, double outbound, double capture, double total)
    {
        var p = Recorded(id);
        var c = new Card(0, p, KerbinCalendar);
        Near(c.Outbound, outbound, .051);
        Near(c.Capture, capture, .051);
        Near(c.Total, total, .051);
        Near(c.Total, p.departure.total, 1e-8);
    }
    [Test]
    public void RankingWithMoonPreview()
    {
        using var lang = new LocaleScope("pt-BR");
        var p = Recorded("6299476");
        var plain = new Card(0, p, KerbinCalendar);
        var h = new SecondaryMoonEncounter { Body = "Mun", PeR = 450000, Index = 2 };
        p.secondaryMoonEncounters = new[] { h };
        var optional = new PlanningJob.Result { Preview = new CaptureMetrics { Moon = "Tylo", DirectCaptureDv = 1100, MoonAssistedCaptureDv = 900 } };
        var risky = new Card(0, p, KerbinCalendar, optional);
        That(risky.Alert(h, 200000, "Kerbin"), Does.Contain("250 km antes do nó em Kerbin"));
        Near(risky.Total, plain.Total);
        That(risky.Preview.Moon, Is.EqualTo("Tylo"));
        var all = new[] { risky, new Card(1, Recorded("1047118"), KerbinCalendar), new Card(2, Recorded("9986960"), KerbinCalendar) };
        That(Card.Rank(all, 0, false)[0].Index, Is.EqualTo(1));
        That(Card.Rank(all, 1, false)[0].Index, Is.EqualTo(0));
        That(Card.Rank(all, 2, false)[0].Index, Is.EqualTo(0));
        That(Card.Rank(all, 2, true).Select(c => c.Index), Is.EqualTo(new[] { 2, 1 }));
    }
    [TestCase("9986960")]
    [TestCase("6299476")]
    public void PreviewFromMeasuredPlan(string id)
    {
        var plan = Recorded(id);
        var d = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var a = plan.boundaries[0];
        var entry = plan.boundaries[1];
        var target = d.Find(entry.body).Snapshot(d.Find(plan.departure.parent), d.Ut.Value, false);
        var start = new StateVector(EjectionPlan.Read(a.lambertR), EjectionPlan.Read(a.lambertV));
        double t = (entry.ut - a.ut) * .6;
        var coast = Go(start, target.CentralMu, t);
        var disturbed = new StateVector(coast.R, coast.V + new Vec3d(.5, 0));
        var dv = LiveTarget.AimEncounter(disturbed, target.CentralMu, a.ut + t, entry, target.Mu, plan.departure.epochs[1]);
        var predicted = PreviewReadout.PredictedPe(target, disturbed, dv, a.ut + t, plan.departure.epochs[1]);
        That(predicted.HasValue, Is.True);
        Near(predicted.Value, plan.encounters[0].pe, 1);
        Near(dv.Norm, .5, .0001);
        That(PreviewReadout.PredictedPe(target, coast, dv, a.ut + t, a.ut), Is.Null);
    }
    [Test]
    public void Journey()
    {
        using var lang = new LocaleScope("pt-BR");
        That(Flow.After(false, false), Is.EqualTo(Flow.Plan));
        That(Flow.After(false, true), Is.EqualTo(Flow.Inspect));
        That(Flow.After(true, true), Is.EqualTo(Flow.Fly));
        That(Flow.Action(ScreenState.Ready, 4, true), Does.Contain("Substituir"));
        That(Flow.Action(ScreenState.Replace, 4, true), Does.Contain("Confirmar"));
        That(Flow.Action(ScreenState.Ready, 4, false), Does.Contain("4 nós"));
    }
    [TestCase(0, "Buscar")]
    [TestCase(1, "Ampliar")]
    [TestCase(2, "órbita")]
    [TestCase(3, "Confirmar")]
    [TestCase(4, "limpa")]
    [TestCase(5, "orçamento")]
    [TestCase(6, "Validar")]
    public void RecoveryActions(int i, string action)
    {
        using var lang = new LocaleScope("pt-BR");
        var state = Flow.State(i > 0, i > 1, i == 2, i == 3, i == 4, i == 5, i == 6);
        That((int)state, Is.EqualTo(i));
        That(Flow.Action(state, 5, i == 3), Does.Contain(action));
    }
}
