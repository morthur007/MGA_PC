// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using MGA_PC.Cli;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void Retooled183031()
    {
        var logs = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "examples", "exit-183031.jsonl"));
        Near(logs.Length, 3);
        That(logs[0], Is.EqualTo(logs[1]));
        var plan = JsonSerializer.Deserialize<EjectionPlan>(File.ReadAllText(Example("burn-183031")), PlanWriter.Options);
        var burn = JsonDocument.Parse(logs[0]).RootElement;
        var exit = JsonDocument.Parse(logs[2]).RootElement;
        Vec3d Read(JsonElement row, string key) => EjectionPlan.Read(row.GetProperty(key).Deserialize<double[]>());
        Check(CoordinateFrame.Xzy(Read(burn, "GetBurnVector")), EjectionPlan.Read(plan.burn), 1e-9);
        Near(plan.ut, burn.GetProperty("ut").GetDouble(), 1e-7);
        Near(exit.GetProperty("actualUT").GetDouble() - plan.exitUT, .00076090544, 1e-7);
        Near((Read(exit, "actualR") - EjectionPlan.Read(plan.exitPosition)).Norm, 14.67199885, 1e-6);
        Near((Read(exit, "actualV") - EjectionPlan.Read(plan.exitVelocity)).Norm, .0026275004, 1e-9);
        var s = Go(new StateVector(EjectionPlan.Read(plan.position), EjectionPlan.Read(plan.velocity) + EjectionPlan.Read(plan.burn)), plan.mu, plan.exitUT - plan.ut);
        Check(s.R, Read(exit, "expectedR"), .01);
        Check(s.V, Read(exit, "expectedV"), .01);
    }
}
