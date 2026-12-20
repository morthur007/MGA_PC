// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using NUnit.Framework;
using MGA_PC.Cli;
namespace MGA_PC;
public partial class Cases
{
    [TestCase("3716748")]
    [TestCase("6674743")]
    public void Feedback(string id) => ReplayToArrival(id);
    (StateVector state, double time) ReplayToArrival(string id)
    {
        var dir = DumpPath(id);
        JsonElement Read(string key) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(dir, key + ".json")));
        var data = FlightData.Load(Path.Combine(dir, "01-state.json"));
        var o = Read("04-ksp-patches");
        var plan = Read("02-plan").GetProperty("plan").Deserialize<FlightPlan>(PlanWriter.Options);
        var seq = plan.departure.sequence.Select(n => data.Find(n).Snapshot(data.Find(plan.departure.parent), data.Ut.Value, false)).ToArray();
        var state = o[3].GetProperty("start").Deserialize<Cartesian>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }).State();
        double t = o[3].GetProperty("StartUT").GetDouble();
        for (int i = 1; i < seq.Length - 1; i++)
        {
            var n = plan.nodes[i];
            var b = seq[i];
            var target = seq[i + 1];
            var approach = Go(state, b.Mu, n.ut - t);
            var nominal = EjectionPlan.Read(n.burn);
            var entry = plan.boundaries[2 * i + 1];
            var dv = CourseCorrection.Assist(approach, n.ut, nominal, b, null, 0, 0, plan.boundaries[2 * i].ut, entry, target.Mu, plan.nodes[i + 1].ut);
            Console.WriteLine($"{id} {n.body} correction={(dv - nominal).Norm:R}");
            That((dv - nominal).Norm, Is.LessThan(.01));
            var solar = CourseCorrection.Escape(new StateVector(approach.R, approach.V + dv), n.ut, b, null, 0, 0, plan.boundaries[2 * i].ut, out var exit);
            t = entry.ut;
            for (int k = 0; k < 10; k++)
            {
                var s = Go(solar, b.CentralMu, t - exit);
                var p = target.At(t - target.ReferenceUT);
                state = new StateVector(s.R - p.R, s.V - p.V);
                double miss = state.R.Norm - target.Soi;
                if (Math.Abs(miss) < .0001)
                    break;
                t -= miss / state.R.Normalized().Dot(state.V);
            }
            var h = state.R.Cross(state.V);
            double pe = h.NormSq / target.Mu / (1 + (state.V.Cross(h) / target.Mu - state.R.Normalized()).Norm);
            double error = pe - plan.encounters[i].pe;
            Console.WriteLine($"{target.Name} dPe={error:R}");
            Near(error, 0, 1);
        }
        return (state, t);
    }
}
