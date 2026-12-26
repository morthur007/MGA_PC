// SPDX-License-Identifier: MPL-2.0
using System.Text.RegularExpressions;
using System.Globalization;
using NUnit.Framework;
using MGA_PC.KSP;
namespace MGA_PC;
public partial class Cases
{
    sealed class LocaleScope : IDisposable
    {
        readonly string prior = MgaLoc.Language;
        public LocaleScope(string language) => MgaLoc.Select(language);
        public void Dispose() => MgaLoc.Select(prior);
    }
    [Test]
    public void CatalogParity()
    {
        static string Holes(string s)=>string.Join(";",Regex.Matches(s,@"\{\d+[^}]*\}").Select(m=>m.Value).OrderBy(x=>x));
        That(MgaLoc.Pairs.Count>260,Is.True);
        foreach(var pair in MgaLoc.Pairs)
        {
            That(string.IsNullOrWhiteSpace(pair.Key)||string.IsNullOrWhiteSpace(pair.Value),Is.False);
            That(Holes(pair.Key),Is.EqualTo(Holes(pair.Value)));
            That(Regex.IsMatch(pair.Value,@"[áãíúâõçêóé]|\b(rota|janela|voo|nave|sem|captura|freio|para|aviso)\b",RegexOptions.IgnoreCase),Is.False);
            using (new LocaleScope("pt-BR")) That(MgaLoc.T(pair.Key),Is.EqualTo(pair.Key));
            using (new LocaleScope("en")) That(MgaLoc.T(pair.Key),Is.EqualTo(pair.Value));
        }
    }
    [TestCase("en","4,119.0","12y 199d")]
    [TestCase("pt-BR","4.119,0","12a 199d")]
    public void LanguageRoundTrip(string language,string number,string duration)
    {
        var memory=new FlightMemory{id="i18n"};
        That(memory.language,Is.EqualTo("en"));
        memory.language=language;
        var state=new ConfigNode();
        new FlightStore().Save(state,memory);
        var copy=new FlightStore();
        copy.Load(state);
        using var scope=new LocaleScope(copy.Find("i18n").language);
        That(MgaLoc.Language,Is.EqualTo(language));
        That(Human.TotalSpeed(4119),Is.EqualTo(number));
        That(KerbinCalendar.Duration((12*426+199)*21600d),Is.EqualTo(duration));
        That(1.5.ToString(CultureInfo.InvariantCulture),Is.EqualTo("1.5"));
        MgaLoc.Select(null);
        That(MgaLoc.Language,Is.EqualTo("en"));
        That(Flow.Action(ScreenState.Start,0,false),Is.EqualTo("Search routes"));
    }
    [TestCase("en")]
    [TestCase("pt-BR")]
    public void CompactLabels(string language)
    {
        using var scope=new LocaleScope(language);
        foreach(var group in new[]{new[]{"Planejar","Inspecionar","Voar"},new[]{"Passagem","Circular baixa","Elíptica (mín. Δv)","Circular alta"},new[]{"Menor Δv total","Menor Δv ida","Mais rápida"}})
        foreach(string key in group)
        {
            var text=MgaLoc.T(key);
            That(text.Contains('\n'),Is.False);
            That(text.Length*6+12 <= (ThemeGeometry.Width-50)/group.Length,Is.True);
        }
        That(ThemeGeometry.Height>=669,Is.True);
    }
    [Test]
    public void DictionaryLookupDoesNotAllocate()
    {
        using var scope=new LocaleScope("en");
        LookupBatch();
        That(LookupBatch(),Is.EqualTo(0L));
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static long LookupBatch()
    {
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) MgaLoc.T("Planejar");
        long used=GC.GetAllocatedBytesForCurrentThread()-start;
        return used;
    }
}
