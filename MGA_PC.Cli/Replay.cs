// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Search;
namespace MGA_PC.Cli;
internal static class Replay
{
    public static int Run(string[] args)
    {
        var d = FlightData.Load(args[1]);
        var names = args[2].Split(',');
        var parent = d.Find(d.Find(names[0]).Parent);
        var catalog = d.Bodies.Where(b => b.Parent == parent.Name).Select(b => b.Snapshot(parent, d.Ut.Value, false)).ToArray();
        var seq = names.Select(n => catalog.Single(b => b.Name == n)).ToArray();
        if (d.Vessel.Parent != names[0])
            throw new ArgumentException("Nave incompatível");
        var p = new MgaProblem(seq, 9e7, altitudeMeters: seq.Select(b => b.Atmosphere + 10000).ToArray(), vessel: d.Vessel.Orbit.State.State());
        int first = args.Length > 3 ? int.Parse(args[3]) : 42;
        for (int seed = first; seed < first + 20; seed++)
        {
            foreach (var c in DifferentialEvolution.Top(p, seed, 48, 8, default))
            {
                var old = TrajectoryRefiner.Refine(p, c.X, catalog: catalog, windowSeconds: 3000, tolerance: .01, polish: false);
                if (old.Status != SolverStatus.Success)
                    continue;
                Console.WriteLine($"seed={seed} x={string.Join(",", c.X)}");
                void Print(string label, Trajectory t)
                {
                    Console.WriteLine($"{label} {t.Status} iterations={t.Iterations} residual={t.Residual:G7} exitJump={t.EscapeVelocityError:G8} m/s");
                    if (t.Status != SolverStatus.Success)
                        return;
                    int i = 0;
                    foreach (var r in BallisticReplay.Run(seq, t))
                    {
                        Console.WriteLine(seq[++i].Name + (r == null ? " sem entrada válida" : $" dt={r.EntryTime - t.InTime[i]:F7}s dr={r.EntryError:F5}m dv={r.EntryVelocityError:G6}m/s dPe={r.PeError:F5}m"));
                    }
                }
                Print("original", old);
                Print("fine", TrajectoryRefiner.Refine(p, c.X, catalog: catalog, windowSeconds: 3000, limit: 32));
                return 0;
            }
        }
        return 2;
    }
}
