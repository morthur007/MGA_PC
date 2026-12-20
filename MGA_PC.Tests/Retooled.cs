// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    static FlightData Real(string kind) => FlightData.Load(Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "examples"), kind + "-1.13.0-*.json").Single());
    [Test]
    public void RetooledEphemerides()
    {
        var data = Real("orbit-check");
        Near(data.Bodies.Length, 17);
        That(data.Find("Sun").SphereOfInfluence == null, Is.True);
        foreach (var b in data.Bodies.Where(b => b.Parent != null).Append(data.Vessel))
        {
            Near(b.Orbit.Samples.Length, 8);
            var mu = data.Find(b.Parent).GravParameter;
            var err = FlightData.Errors(b, mu, false);
            That(err.dr < .001 && err.dv < 1e-8 && err.di < 1e-9, Is.True);
            That(FlightData.Errors(b, mu, true).di > 70, Is.True);
        }
    }
    [Test]
    public void RetooledLanIsMetadata()
    {
        var data = Real("snapshot");
        var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "examples"), "snapshot-1.13.0-*.json").Single()));
        foreach (var b in json.RootElement.GetProperty("bodies").EnumerateArray())
        {
            var o = b.GetProperty("orbit");
            if (o.ValueKind == System.Text.Json.JsonValueKind.Null || o.GetProperty("inclinationDeg").GetDouble() < 1e-6)
                continue;
            var state = data.Find(b.GetProperty("name").GetString()).Orbit.State.State();
            var h = state.R.Cross(state.V);
            double lan = Math.Atan2(h.X, -h.Y) * 180 / Math.PI;
            Near((lan - o.GetProperty("lanDeg").GetDouble() + 720) % 360, 129.24133463797, 1e-8);
        }
    }
}
