// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Cli;
using NUnit.Framework;
namespace MGA_PC;
public partial class Cases
{
    [TestCase("9436222", 0)]
    [TestCase("9986960", 0)]
    [TestCase("6299476", 0)]
    [TestCase("1047118", 0)]
    [TestCase("3716748", 1)]
    [TestCase("6674743", 1)]
    [TestCase("7885511", 2)]
    [TestCase("9444392", 2)]
    public void DestinationVerdict(string id, int code)
    {
        var report = new StringWriter();
        Near(DumpDiff.Run(DumpPath(id), report), code);
        That(report.ToString(), Does.Contain(new[] { "Destino dentro", "Divergência final", "Cadeia incompleta" }[code]));
        if (id == "9986960" || id == "1047118")
        {
            That(report.ToString(), Does.Contain("Desvio intermediário"));
            That(report.ToString(), Does.Not.Contain("Primeira divergência"));
        }
    }
}
