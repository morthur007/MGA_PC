// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    static readonly GameCalendar KerbinCalendar = TestCalendar(21600, 426, 1);
    static readonly GameCalendar EarthCalendar = TestCalendar(86400, 365, 1951);

    static GameCalendar TestCalendar(int day, int days, int epoch)
    {
        string Format(double ut, bool includeTime, bool seconds)
        {
            var t = (long)ut;
            return $"A{epoch + t/day/days} D{t/day%days + 1}" +
                (includeTime ? $" {t%day/3600:00}:{t%3600/60:00}" : "") +
                (seconds ? $":{t%60:00}" : "");
        }
        return new GameCalendar(day, day * days, Format);
    }

    [Test]
    public void CalendarKeepsFormatterEpochAndUsesSystemDays()
    {
        using var language = new LocaleScope("en");
        That(KerbinCalendar.Date(21600 + 65, true), Is.EqualTo("A1 D2 00:01:05"));
        That(EarthCalendar.Date(21600 + 65, true), Is.EqualTo("A1951 D1 06:01:05"));
        That(EarthCalendar.Date(365 * 86400), Is.EqualTo("A1952 D1 00:00"));
        That(KerbinCalendar.Duration(90000), Is.EqualTo("4d 1h"));
        That(EarthCalendar.Duration(90000), Is.EqualTo("1d 1h"));
        That(EarthCalendar.Duration(366 * 86400), Is.EqualTo("1y 1d"));
    }

    [Test]
    public void SavedBudgetRemainsInSecondsAcrossCalendars()
    {
        var memory = new FlightMemory { id = "legacy", earth = true, budget = "129600", width = "30000000" };
        var node = new ConfigNode();
        new FlightStore().Save(node, memory);
        var store = new FlightStore();
        store.Load(node);
        var restored = store.Find(memory.id);
        That(KerbinCalendar.Days(restored.budget), Is.EqualTo("6"));
        That(EarthCalendar.Days(restored.budget), Is.EqualTo("1.5"));
        That(EarthCalendar.Seconds("1,5"), Is.EqualTo(restored.budget));
        That(KerbinCalendar.Seconds("6"), Is.EqualTo(restored.budget));
        That(KerbinCalendar.Days("auto"), Is.EqualTo("auto"));
        That(EarthCalendar.Seconds("auto"), Is.EqualTo("auto"));
        That(EarthCalendar.Seconds("NaN"), Is.Null);
        That(EarthCalendar.Seconds("-1"), Is.Null);
        That(ThemeGeometry.Window(restored.width), Is.EqualTo(restored.width));
        Near(ThemeGeometry.WindowSeconds(restored.width, 999), 30000000);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void WindowPresetsFollowSystemScale(bool rss)
    {
        var bodies = Synthetic.Route(rss).Bodies;
        double automatic = Arrival.Window(bodies.First(), bodies.Last());
        That(automatic, rss ? Is.GreaterThan(130000000d) : Is.GreaterThan(20000000d));
        var factors = new[] { 1, .1875, .75, 2.25 };
        for (int i = 0; i < factors.Length; i++)
        {
            string key = ThemeGeometry.Spans[i];
            That(ThemeGeometry.Window(key), Is.EqualTo(key));
            Near(ThemeGeometry.WindowSeconds(key, automatic), automatic * factors[i]);
        }
    }

    [Test]
    public void LongBurnRequiresValidDurationAndParkingPeriod()
    {
        That(Human.LongBurn(50, 1000), Is.False);
        That(Human.LongBurn(50.001, 1000), Is.True);
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, 0, -1 })
        {
            That(Human.LongBurn(invalid, 1000), Is.False);
            That(Human.LongBurn(60, invalid), Is.False);
        }
        That(Human.LongBurn(NodeChain.Duration(new Vessel(null, null), 500), 1000), Is.False);
    }

    [TestCase("pt-BR", "Voo máximo (dias)", "Queima longa")]
    [TestCase("en", "Max flight (days)", "Long burn")]
    public void SystemTimeLabels(string language, string budget, string burn)
    {
        using var scope = new LocaleScope(language);
        That(MgaLoc.T("Voo máximo (dias)"), Is.EqualTo(budget));
        That(MgaLoc.T(" • Queima longa. Considere uma TCM após o escape."), Does.Contain(burn));
    }

    [Test]
    public void ViewRefreshUsesRealTimeAndDetectsInPlaceChanges()
    {
        var cache = new ViewCache();
        var nodes = new List<ManeuverNode> { new ManeuverNode(null, 50) };
        var orbit = new Orbit(null, 0, 1000, 10, default);
        var ship = new Vessel(orbit, null);
        bool Refresh(float time, double axis = 1000)
        {
            orbit.semiMajorAxis = axis;
            return cache.Refresh(time, ship, orbit, nodes);
        }
        That(Refresh(0), Is.True);
        That(Refresh(.2f), Is.False);
        That(Refresh(.34f), Is.True);
        That(Refresh(.35f, 1100), Is.True);
        That(Refresh(.36f, 1100), Is.False);
        nodes[0].OnGizmoUpdated(new Vector3d(1, 0, 0), 50);
        That(Refresh(.37f, 1100), Is.True);
        nodes[0].OnGizmoUpdated(nodes[0].DeltaV, 51);
        That(Refresh(.38f, 1100), Is.True);
        nodes[0] = new ManeuverNode(null, 51) { DeltaV = nodes[0].DeltaV };
        That(Refresh(.39f, 1100), Is.True);
        nodes.Clear();
        That(Refresh(.4f, 1100), Is.True);
        cache.Invalidate();
        That(Refresh(.41f, 1100), Is.True);
    }
}
