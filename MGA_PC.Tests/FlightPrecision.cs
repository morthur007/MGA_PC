// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using System.Globalization;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void Retooled202328()
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "examples", "retooled-202328.log"));
        JsonElement Row(string key) => JsonDocument.Parse(lines.Single(l => l.Contains(key + " {")).Split(key + " ")[1]).RootElement;
        var e = Row("exit");
        Vec3d Read(string key) => EjectionPlan.Read(e.GetProperty(key).Deserialize<double[]>());
        Near((Read("actualR") - Read("expectedR")).Norm, 1.727799319086e-5, 1e-10);
        Near((Read("actualV") - Read("expectedV")).Norm, 3.37329001713e-10, 1e-13);
        Near(e.GetProperty("actualUT").GetDouble(), e.GetProperty("expectedUT").GetDouble());
        var arrival = lines.Single(l => l.Contains("encounter Eve"));
        double Field(string name) => double.Parse(arrival.Split(name + "=")[1].Split(' ')[0], CultureInfo.InvariantCulture);
        Near(Field("actualUT") - Field("expectedUT"), -.002, 1e-5);
        Near(Field("drM"), 2.51);
        Near(Field("actualPe") - Field("expectedPe"), -1.2, 1e-7);
    }
}
