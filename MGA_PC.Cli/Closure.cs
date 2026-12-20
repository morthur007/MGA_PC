// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
namespace MGA_PC.Cli;
internal static class Closure
{
    internal static (MgaProblem p, double[] x) Load(string dir)
    {
        var d = FlightData.Load(Path.Combine(dir, "01-state.json"));
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "02-plan.json")));
        var plan = doc.RootElement.GetProperty("plan").Deserialize<FlightPlan>(PlanWriter.Options);
        var dep = plan.departure;
        var bodies = dep.sequence.Select(n => d.Find(n).Snapshot(d.Find(dep.parent), d.Ut.Value, false)).ToArray();
        var x = dep.epochs.Select((ut, i) => ut - (i == 0 ? d.Ut.Value : dep.epochs[i - 1])).ToArray();
        if (KeplerPropagator.Propagate(new StateVector(EjectionPlan.Read(dep.position), EjectionPlan.Read(dep.velocity)), dep.mu, -x[0], out var ship) != SolverStatus.Success)
            throw new ArithmeticException();
        return (new MgaProblem(bodies, 9e7, altitudeMeters: bodies.Select(b => b.Atmosphere + 10000).ToArray(), vessel: ship), x);
    }
    internal static int Run(string dir)
    {
        var (p, x) = Load(dir);
        foreach (bool reduced in new[] { false, true })
        {
            var t = TrajectoryRefiner.Refine(p, x, .86, 64, 1e-9, windowSeconds: 3000, polish: false, reducedPhase: reduced);
            Console.WriteLine($"reducedPhase={reduced} {t.Status} {t.Hazard} it={t.Iterations} residual={t.Residual:G9} replay={t.EscapeVelocityError:G7}");
        }
        return 0;
    }
}
