// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
namespace MGA_PC.Cli;
internal static class Sensitivity
{
    public static Targeting Run(string snapshot, string plan, string log)
    {
        var d = FlightData.Load(snapshot);
        var p = JsonSerializer.Deserialize<EjectionPlan>(File.ReadAllText(plan), PlanWriter.Options);
        var parent = d.Find(p.parent);
        BodySnapshot Body(int i) => d.Find(p.sequence[i]).Snapshot(parent, d.Ut.Value, false);
        using var doc = JsonDocument.Parse(File.ReadLines(log).Last());
        var row = doc.RootElement;
        Vec3d V(string k) => EjectionPlan.Read(row.GetProperty(k).Deserialize<double[]>());
        if (Math.Abs(row.GetProperty("expectedUT").GetDouble() - p.exitUT) > .001 || (V("expectedR") - EjectionPlan.Read(p.exitPosition)).Norm > 1)
            throw new ArgumentException("Saída incompatível");
        var r = Targeting.Measure(Body(0), Body(1), p, row.GetProperty("actualUT").GetDouble(), new StateVector(V("actualR"), V("actualV")));
        Console.WriteLine($"rp previsto {r.Nominal:F3} m | medido propagado {r.Actual:F3} m | diferença {r.Actual - r.Nominal:F3} m | derivada direcional {r.DirectionalDerivative:F3} m | TCM {r.Burn.Norm:F7} m/s UT {r.CorrectionUT:F3} | rp corrigido {r.Corrected:F3} m");
        return r;
    }
}
