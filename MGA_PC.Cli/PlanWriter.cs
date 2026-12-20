// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using MGA_PC.Search;
namespace MGA_PC.Cli;
internal static class PlanWriter
{
    internal static EjectionPlan Create(BodySnapshot[] bodies, Trajectory path, string vessel, string parent) => FlightPlan.Create(bodies, path, vessel, parent);
    internal static readonly JsonSerializerOptions Options = WireOptions();
    static JsonSerializerOptions WireOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type =>
        {
            if (type.Type == typeof(FlightPlan) || type.Type == typeof(BrakePlan))
                for (int i = type.Properties.Count - 1; i >= 0; i--)
                    if (type.Properties[i].Set == null)
                        type.Properties.RemoveAt(i);
        });
        return new JsonSerializerOptions { IncludeFields = true, WriteIndented = true, TypeInfoResolver = resolver };
    }
    internal static void Save(string file, BodySnapshot[] bodies, Trajectory path, string vessel, string parent)
    {
        var plan = Create(bodies, path, vessel, parent);
        plan.Check(vessel, bodies[0].Name, parent, bodies[0].ReferenceUT, plan.mu, plan.soi);
        using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
        if (Path.GetFileName(file) == "flightplan.json")
            JsonSerializer.Serialize(stream, FlightPlan.Build(bodies, path, vessel, parent), Options);
        else
            JsonSerializer.Serialize(stream, plan, Options);
        Console.WriteLine($"Plano exportado: {file}");
    }
}
