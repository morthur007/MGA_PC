// SPDX-License-Identifier: MPL-2.0
using MGA_PC;
using MGA_PC.Cli;
using System.Diagnostics;
using System.Globalization;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length > 0)
{
    try
    {
        if (args[0] == "bench-core")
            return CoreBench.Run(args[1]);
        if (args.Length == 4 && args[0] == "sensitivity")
        {
            Sensitivity.Run(args[1], args[2], args[3]);
            return 0;
        }
        if (args[0] == "replay" && args.Length >= 3)
            return Replay.Run(args);
        if (args.Length == 2 && args[0] == "closure")
            return Closure.Run(args[1]);
        if (args.Length == 2 && args[0] == "diff-dump")
            return DumpDiff.Run(args[1], Console.Out);
        if (args.Length == 2 && args[0] == "check-orbit")
            return FlightData.Load(args[1]).Check();
        if (args[0] is "route-from-snapshot" or "porkchop" or "direct" or "search")
            return Routes.Run(args);
        throw new ArgumentException("Usage: MGA_PC.Cli <check-orbit|route-from-snapshot|search|direct|porkchop|diff-dump|replay|closure|sensitivity|bench-core> [arguments]");
    }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
}
foreach (bool rss in new[] { false, true })
{
    var clock = Stopwatch.StartNew();
    var p = Synthetic.Route(rss);
    double day = rss ? 86400 : 21600;
    Console.WriteLine($"Sintético {(rss ? "RSS" : "Stock")} | dia {day} s | seed 42");
    var best = DifferentialEvolution.Optimize(p, 42, report: v => { if (v.Generation == 0) Console.WriteLine($"Inicial {v.Best.DeltaV:F3} m/s violação {v.Best.Violation:G4}"); });
    var t = TrajectoryRefiner.Refine(p, best.X);
    Console.WriteLine($"B {best.Score.DeltaV:F3} m/s | C {t.Status} {t.Hazard} {t.DeltaV:F3} m/s | {t.Iterations} it | {t.InitialResidual:F5} -> {t.Residual:F6} m/s");
    Console.WriteLine("Corpo       dia relativo       UT(s)       rp(m)   burn(m/s)    h_atm(m)   h_superfície(m)");
    for (int i = 0; i < p.Bodies.Length; i++)
        Console.WriteLine($"{p.Bodies[i].Name,-10} {t.Tau[i] / day,12:F4} {t.Tau[i] + p.Bodies[i].ReferenceUT,12:F2} {t.Periapsis[i],12:F1} {t.Burns[i].Norm,10:F3} {p.Bodies[i].Atmosphere,10:F1} {t.Periapsis[i] - p.Bodies[i].Radius,12:F1}");
    foreach (var l in t.Legs)
        if (l != null)
            Console.WriteLine($"SOI {l.Start:F2} -> {l.End:F2} s | dv {l.ExitResidual:F6} / {l.EntryResidual:F6} m/s | dr {l.PositionResidual:G4} m");
    Console.WriteLine($"{clock.Elapsed.TotalMilliseconds:F1} ms");
}
return 0;
