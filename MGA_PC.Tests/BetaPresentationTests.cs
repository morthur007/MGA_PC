// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using NUnit.Framework;

namespace MGA_PC;

public partial class Cases
{
    [TestCase("en", "586.0", "1,675.0", "2,261.0")]
    [TestCase("pt-BR", "586,0", "1.675,0", "2.261,0")]
    public void CardPrecisionAndBadgeGap(string language, string trip, string arrival, string total)
    {
        using var scope = new LocaleScope(language);
        var p = Recorded("9986960");
        p.parkingRadius = 0;
        p.nodes = new[] {
            new FlightNode {kind="Ejection", burn=new[]{586d,0,0}},
            new FlightNode {kind="Capture", burn=new[]{1675d,0,0}}
        };
        var card = new Card(0, p, KerbinCalendar);
        That(card.Columns[0], Is.EqualTo(trip));
        That(card.Columns[1], Is.EqualTo(arrival));
        That(card.Columns[2], Is.EqualTo(total));
        That(RouteAppearance.BadgeGap, Is.GreaterThanOrEqualTo(8));
    }

    [TestCase("en", "Lunar aim • M (at P)", "Park at M's orbital altitude • new search")]
    [TestCase("pt-BR", "Mira lunar • M (em P)", "Estacionar na altitude orbital de M • nova busca")]
    public void LunarPresentation(string language, string aim, string parking)
    {
        using var scope = new LocaleScope(language);
        That(Human.NodeName("MoonAim","P","M"), Is.EqualTo(aim));
        That(Human.NodeName("MoonAim","P"," "), Is.EqualTo(Human.Kind("MoonAim")+" • P"));
        That(Human.ParkLabel("M"), Is.EqualTo(parking));
    }

    [TestCase("en", "Unsafe lunar aim at M")]
    [TestCase("pt-BR", "Mira lunar insegura em M")]
    public void LunarDiagnosticKeepsBody(string language,string expected)
    {
        using var scope = new LocaleScope(language);
        That(MgaLoc.Detail(MgaLoc.Format("Mira lunar insegura em {0}","M")),Is.EqualTo(expected));
    }

    [TestCase("en", "Saved plan • not yet validated", "Validate saved nodes")]
    [TestCase("pt-BR", "Plano salvo • validação pendente", "Validar nós salvos")]
    public void RestoredPlanNeedsReview(string language, string badge, string action)
    {
        using var scope = new LocaleScope(language);
        That(Flow.ShowFlight(true), Is.False);
        That(Flow.ShowFlight(false), Is.True);
        That(Flow.ReviewBadge, Is.EqualTo(badge));
        That(Flow.Action(ScreenState.Restore,0,false), Is.EqualTo(action));
        That(MgaLoc.Secondary(MgaLoc.T("SOI secundária")+" M UT=123"), Is.True);
    }
}
