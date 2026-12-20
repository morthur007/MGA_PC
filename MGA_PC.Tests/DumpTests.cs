// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using System.Text.Json;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [TestCase(0)]
    [TestCase(.005)]
    public void IdentifyInjectedPatchJump(double dv)
    {
        var d = Real("snapshot");
        var pair = new[] { "Kerbin", "Eve" }.Select(name => StockCatalog().Single(b => b.Name == name)).ToArray();
        var p = new MgaProblem(pair, 9e7, altitudeMeters: new[] { 80000d, 100000 }, vessel: d.Vessel.Orbit.State.State());
        var path = TrajectoryRefiner.Refine(p, new[] { 12582128.345975634, 4269287.8138330765 }, windowSeconds: 3000);
        var plan = FlightPlan.Build(pair, path, "test", "Sun");
        var a = plan.boundaries[0];
        var z = plan.boundaries[1];
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            void Put(string key, object o) => File.WriteAllText(Path.Combine(dir.FullName, key + ".json"), JsonSerializer.Serialize(o, PlanWriter.Options));
            Put("01-state", d);
            Put("02-plan", new
            {
                plan
            });
            Put("03-ksp-nodes", Array.Empty<object>());
            var changed = (double[])a.primaryV.Clone();
            changed[1] += dv;
            Put("04-ksp-patches", new object[]{
                new{body=a.body,StartUT=plan.departure.ut,EndUT=a.ut,end=new{r=a.localR,v=a.localV}},
                new{body="Sun",StartUT=a.ut,EndUT=z.ut,start=new{r=a.primaryR,v=changed}},
                new{body=z.body,StartUT=z.ut,PeR=plan.encounters[0].pe,start=new{r=z.localR,v=z.localV}}
            });
            var writer = new StringWriter();
            Near(DumpDiff.Run(dir.FullName, writer), 0);
            That(writer.ToString(), Does.Contain("Primeira divergência observada — " + (dv == 0 ? "nenhuma" : "Sun patch StartUT")));
        }
        finally { dir.Delete(true); }
    }
}
