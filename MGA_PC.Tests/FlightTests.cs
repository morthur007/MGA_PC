// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using MGA_PC.Cli;
namespace MGA_PC;
public partial class Cases
{
    static string Example(string name) => Path.Combine(AppContext.BaseDirectory, "examples", name + ".json");
    [Test]
    public void OrbitCheckAndMutation()
    {
        var data = FlightData.Load(Example("orbit-check"));
        Near(data.Check(), 0);
        data.Vessel.Orbit.Samples[1].State.R[0] += 100;
        Near(data.Check(), 2);
    }
    [Test]
    public void RejectIncompleteOrbit()
    {
        var data = FlightData.Load(Example("orbit-check"));
        var samples = data.Vessel.Orbit.Samples;
        samples[0] = samples[0] with
        {
            Dt = -1
        };
        try
        {
            data.Check();
        }
        catch (InvalidDataException) { return; }
        throw new Exception("Negative sample time accepted");
    }
    [Test]
    public void EccentricSnapshot()
    {
        Near(Routes.Run(new[] { "route-from-snapshot", Example("snapshot"), "--seq", "Terra,Vênus,Marte", "--min", "Terra=450km,Vênus=280000m,Marte=300km" }), 0);
        Near(Routes.Distance("0.25km"), 250);
    }
    [Test]
    public void DirectBaseline()
    {
        Near(Routes.Run(new[] { "direct", "--from", "Kerbin", "--to", "Eve", "--min", "Kerbin=100km,Eve=100km" }), 0);
        Near(Routes.Run(new[] { "direct", Example("snapshot"), "--from", "Terra", "--to", "Vênus", "--capture", "none" }), 0);
    }
}
