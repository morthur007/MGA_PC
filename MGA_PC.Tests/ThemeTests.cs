// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void WindowAndLegsRoundTrip()
    {
        That(ThemeGeometry.Window(new FlightMemory().width), Is.EqualTo("auto"));
        That(ThemeGeometry.Window("NaN"), Is.EqualTo("auto"));
        That(ThemeGeometry.Window("7500000"), Is.EqualTo("7500000"));
        That(ThemeGeometry.Legs("0"),Is.EqualTo(1));
        That(ThemeGeometry.Legs("99"),Is.EqualTo(5));
        That(ThemeGeometry.ListHeight(120,300),Is.EqualTo(120));
        That(ThemeGeometry.ListHeight(900,300),Is.EqualTo(300));
        That(ThemeGeometry.ListHeight(0,300),Is.EqualTo(300));
        That(ThemeGeometry.ListHeight(900,10),Is.EqualTo(ThemeGeometry.MinList));
        That(ThemeGeometry.ScrollContent(557,24,0,19),Is.EqualTo(514));
        float cell=ThemeGeometry.Cell(514,32,4,4);
        That(4*cell+3*4+32,Is.LessThanOrEqualTo(514));
        That(ThemeGeometry.Columns(120,4,4,510),Is.EqualTo(4));
        That(ThemeGeometry.Columns(140,4,4,510),Is.EqualTo(2));
        for(int count=0;count<=4;count++)
        {
            var node=new ConfigNode();
            new FlightStore().Save(node,new FlightMemory{id="flight",legs=(count+1).ToString(),width="auto"});
            var store=new FlightStore();
            store.Load(node);
            var saved=store.Find("flight");
            int legs=ThemeGeometry.Legs(saved.legs);
            That(legs-1,Is.EqualTo(count));
            That(ThemeGeometry.Warn(legs),Is.EqualTo(count==4));
            That(saved.width,Is.EqualTo("auto"));
        }
    }
    [Test]
    public void PillAndChromeDistance()
    {
        Near(ThemeGeometry.Distance(9,0,34,18,9),0);
        Near(ThemeGeometry.Distance(17,9,34,18,9),-9);
        That(ThemeGeometry.Distance(0,0,557,669,12),Is.GreaterThan(0));
        Near(ThemeGeometry.Distance(556,100,557,669,12),-1);
    }
}
