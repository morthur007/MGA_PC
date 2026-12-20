// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using System.Globalization;
using System.Text.Json;
using static MGA_PC.KSP.Json;
namespace MGA_PC;
public partial class Cases
{
    [Test]
    public void ExportInvariant()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            const string name = "Vênus \"A\"\n\\🚀";
            using var doc = JsonDocument.Parse(Obj("name", Quote(name), "r", Vector(new Vec3d(1.25, -3, 2)), "period", Number(double.PositiveInfinity)));
            var root = doc.RootElement;
            That(root.GetProperty("name").GetString(), Is.EqualTo(name));
            Near(root.GetProperty("r")[0].GetDouble(), 1.25);
            That(root.GetProperty("period").ValueKind, Is.EqualTo(JsonValueKind.Null));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
