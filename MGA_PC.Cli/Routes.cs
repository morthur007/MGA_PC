// SPDX-License-Identifier: MPL-2.0
using static System.Math;
using System.Globalization;
namespace MGA_PC.Cli;
internal static class Routes
{
    internal static double Distance(string value)
    {
        var s = value.Trim().ToLowerInvariant();
        int unit = s.EndsWith("km") ? 2 : s.EndsWith("m") ? 1 : 0;
        double h = double.Parse(s[..(s.Length - unit)], NumberStyles.Float, CultureInfo.InvariantCulture) * (unit == 2 ? 1000 : 1);
        if (!(h >= 0 && double.IsFinite(h)))
            throw new ArgumentException("Altitude inválida");
        return h;
    }
    static double Hohmann(MgaProblem p)
    {
        var a = p.Bodies[0];
        var b = p.Bodies[1];
        double sum = a.Axis + b.Axis;
        double Excess(BodySnapshot body) => Sqrt(p.Mu / body.Axis) * Abs(Sqrt(2 * (1 - body.Axis / sum)) - 1);
        return p.Burn(0, Excess(a)) + p.Burn(1, Excess(b));
    }
    public static int Run(string[] args)
    {
        bool direct = args[0] is "direct" or "porkchop";
        bool search = args[0] == "search";
        int index = 1;
        string source = index < args.Length && !args[index].StartsWith("--") ? args[index++] : "synthetic";
        var options = new Dictionary<string, string>();
        var heights = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        while (index < args.Length)
        {
            string key = args[index++];
            if (key == "--dsm" && (index == args.Length || args[index].StartsWith("--")))
            {
                options.Add(key, "all");
                continue;
            }
            if (index == args.Length)
                throw new ArgumentException("Missing value for " + key);
            string value = args[index++];
            if (key == "--min")
            {
                foreach (var item in value.Split(','))
                {
                    var pair = item.Split('=');
                    if (pair.Length != 2)
                        throw new ArgumentException("Use --min Kerbin=100km,Eve=120km");
                    heights.Add(pair[0].Trim(), Distance(pair[1]));
                }
            }
            else if (key is "--margin" or "--t0" or "--launch-window" or "--budget" or "--dsm" or "--csv" or "--size" or "--tof-min" or "--tof-max" or "--export" or "--ra" or "--trace" or "--capture" or "--frame" or "--seed" or "--departure" or "--window" || (search && key is "--seeds" or "--top-k" or "--via" or "--max-legs" or "--budget" or "--ms" or "--max-sequences" or "--generations") || (direct || search ? key is "--from" or "--to" : key == "--seq"))
                options.Add(key, value);
            else
                throw new ArgumentException("Invalid option: " + key);
        }
        string Require(string key) => options.TryGetValue(key, out var s) ? s : throw new ArgumentException("Specify " + key);
        var seq = direct || search ? new[] { Require("--from"), Require("--to") } : Require("--seq").Split(',', StringSplitOptions.TrimEntries);
        if (seq.Length < 2)
            throw new ArgumentException("Sequência muito curta");
        bool swap = options.GetValueOrDefault("--frame", "xyz") switch
        {
            "xyz" => false,
            "xzy" => true,
            _ => throw new ArgumentException("Use xyz or xzy")
        };
        bool capture = options.GetValueOrDefault("--capture", "circular") switch
        {
            "circular" or "capture" => true,
            "none" or "flyby" => false,
            _ => throw new ArgumentException("Use circular, capture or none")
        };
        int seed = int.Parse(options.GetValueOrDefault("--seed", "42"));
        BodySnapshot[] catalog;
        Entry vessel = null;
        string primary = null;
        if (source is "synthetic" or "rss")
        {
            catalog = Synthetic.Route(source == "rss").Bodies;
            Console.WriteLine("Dados sintéticos circulares");
        }
        else
        {
            var data = FlightData.Load(source);
            var first = data.Find(seq[0]);
            var parent = data.Find(first.Parent);
            primary = parent.Name;
            if (seq.Any(name => data.Find(name).Parent != parent.Name))
                throw new ArgumentException("Todos os corpos devem orbitar o mesmo primário");
            catalog = data.Bodies.Where(b => b.Parent == parent.Name).Select(b => b.Snapshot(parent, data.Ut.Value, swap)).ToArray();
            vessel = data.Vessel;
            Console.WriteLine($"Época UT {data.Ut:R} s | primário {parent.Name} | {(swap ? "XZY" : "XYZ")}");
        }
        var bodies = seq.Select(name => catalog.SingleOrDefault(b => name.Equals(b.Name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("Corpo ausente: " + name)).ToArray();
        if (heights.Keys.Except(search ? catalog.Select(c => c.Name) : seq, StringComparer.OrdinalIgnoreCase).Any())
            throw new ArgumentException("Altitude fornecida para corpo fora da sequência");
        double margin = Distance(options.GetValueOrDefault("--margin", "10km"));
        var alt = bodies.Select(b => heights.GetValueOrDefault(b.Name, b.Atmosphere + margin)).ToArray();
        bool sync = options.GetValueOrDefault("--departure", "free") switch
        {
            "vessel" => true,
            "free" => false,
            _ => throw new ArgumentException("Use vessel or free")
        };
        double window = double.Parse(options.GetValueOrDefault("--window", "3600"), CultureInfo.InvariantCulture);
        if (!(window > 0 && double.IsFinite(window)))
            throw new ArgumentException("Janela em segundos inválida");
        if (sync && (vessel?.Parent != bodies[0].Name || vessel.Orbit?.State == null))
            throw new ArgumentException("Nave ausente ou primário de partida incompatível");
        double? apo = options.GetValueOrDefault("--capture") == "capture" ? (options.TryGetValue("--ra", out var ra) ? Distance(ra) : .95 * bodies[^1].Soi) : null;
        if (options.ContainsKey("--ra") && apo == null)
            throw new ArgumentException("--ra requires --capture capture");
        double? Num(string k) => options.TryGetValue(k, out var val) ? double.Parse(val, CultureInfo.InvariantCulture) : null;
        double budget = Num("--budget") ?? double.PositiveInfinity, t0 = Num("--t0") ?? 0;
        double? width = Num("--launch-window");
        int mask = 0;
        if (options.TryGetValue("--dsm", out var legs))
        {
            if (legs == "all")
                mask = -1;
            else
                foreach (string s in legs.Split(','))
                {
                    int l = int.Parse(s);
                    if (l < 1 || l > 31 || (!search && l >= bodies.Length))
                        throw new ArgumentException("Perna DSM inválida");
                    mask |= 1 << (l - 1);
                }
        }
        var p = new MgaProblem(bodies, budget, dsmMask: mask, t0: t0, launchWindow: width, altitudeMeters: alt, capture: capture, vessel: sync ? vessel.Orbit.State.State(swap) : null, apoapsis: apo);
        Console.WriteLine($"Captura {options.GetValueOrDefault("--capture", "circular")} | seed {seed} | Gate B {(sync ? "nave" : "livre")}");
        if (apo.HasValue)
            Console.WriteLine($"Raio de apoastro no destino {apo.Value:F2} m");
        bool write = options.TryGetValue("--export", out string file);
        if (write && (!sync || swap))
            throw new ArgumentException("--export requires --departure vessel and frame xyz");
        if (args[0] == "porkchop")
        {
            int n = int.Parse(options.GetValueOrDefault("--size", "64"));
            var grid = new Porkchop(p, n, min: Num("--tof-min"), max: Num("--tof-max"));
            using var csv = new StreamWriter(new FileStream(Require("--csv"), FileMode.CreateNew));
            csv.WriteLine("UT,tof_s,dv_mps");
            for (int i = 0; i < n * n; i++)
                csv.WriteLine(FormattableString.Invariant($"{bodies[0].ReferenceUT + grid.Departure[i % n]:R},{grid.Duration[i / n]:R},{grid.Cost[i]:R}"));
            Console.WriteLine($"{n}x{n} Gate B mínimo {grid.Cost.Min():F3} m/s");
            return double.IsFinite(grid.Cost.Min()) ? 0 : 2;
        }
        if (search)
        {
            int Limit(string key, int fallback) => options.TryGetValue(key, out var val) ? int.Parse(val) : fallback;

            var via = options.TryGetValue("--via", out var list)
                ? list.Split(',', StringSplitOptions.TrimEntries).Select(name => catalog.Single(b => name.Equals(b.Name, StringComparison.OrdinalIgnoreCase))).ToArray()
                : catalog.Where(b => b.Name != bodies[1].Name).ToArray();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            int[] seeds = options.TryGetValue("--seeds", out var seedList) ? seedList.Split(',').Select(int.Parse).ToArray() : null;
            var report = Search.RouteSearcher.Run(bodies[0], bodies[1], via, catalog, b => heights.GetValueOrDefault(b.Name, b.Atmosphere + margin),
                maxLegs: Limit("--max-legs", 3), maxSequences: Limit("--max-sequences", 32), budget: budget,
                milliseconds: Limit("--ms", 5000), seed: seed, generations: Limit("--generations", 32), vessel: sync ? vessel.Orbit.State.State(swap) : null, window: window, capture: capture, apoapsis: apo, topK: Limit("--top-k", 4), seeds: seeds, dsmMask: mask, t0: t0, launchWindow: width);
            Console.WriteLine($"Tempo {timer.Elapsed.TotalMilliseconds:F2} ms | execuções DE {report.SeedRuns} | refinamentos {report.Refined}");
            Console.WriteLine($"Tentativas {report.Tried} | aceitas {report.Ranked.Count} | parcial {report.Truncated} | partida {(sync ? "nave" : "livre")}");
            foreach (var hit in report.Ranked)
                Console.WriteLine($"{string.Join(" -> ", hit.Sequence.Select(b => b.Name))} | seed {hit.Seed} | B {hit.Estimate:F3} | C {hit.Path.DeltaV:F3} m/s | UT {hit.Path.Tau[0] + bodies[0].ReferenceUT:F3} | duração {hit.Duration:F2} s | resíduo {hit.Path.Residual:G5} m/s | economia chegada {hit.Path.ArrivalSavings:F3} m/s");
            foreach (var rejected in report.RejectedRoutes)
                Console.WriteLine("Rejeitada: " + rejected);
            if (write && report.Ranked.Count > 0)
                PlanWriter.Save(file, report.Ranked[0].Sequence, report.Ranked[0].Path, vessel.Name, primary);
            return report.Ranked.Count > 0 ? 0 : 2;
        }
        if (direct)
            Console.WriteLine($"Hohmann coplanar (partida circular de referência, mesma política de captura) {Hohmann(p):F3} m/s");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var best = DifferentialEvolution.Optimize(p, seed);
        Console.WriteLine($"Gate B {best.Score.DeltaV:F3} m/s | violação {best.Score.Violation:G5}");
        if (!best.Score.Valid)
            return 2;
        var path = TrajectoryRefiner.Refine(p, best.X, catalog: catalog, vessel: sync ? vessel.Orbit.State.State(swap) : null, windowSeconds: window);
        watch.Stop();
        Console.WriteLine($"Tempo busca e refinamento {watch.Elapsed.TotalMilliseconds:F2} ms");
        if (options.GetValueOrDefault("--trace") is "roots" or "cost")
        {
            p.Evaluate(best.X);
            double check = 0;
            long baseline = GC.GetAllocatedBytesForCurrentThread();
            for (int j = 0; j < 1024; j++)
                check += p.Evaluate(best.X).DeltaV;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - baseline;
            Console.WriteLine($"1024 avaliações Gate B: {allocated} bytes | soma {check:F3}");
        }
        Console.WriteLine($"Gate C {path.Status} {path.Hazard} | {path.Iterations} it | {path.InitialResidual:G5} -> {path.Residual:G5} m/s");
        if (path.Status != SolverStatus.Success)
            return 2;
        foreach (var l in path.Legs)
            if (l.Dsm.Offset > 0)
                Console.WriteLine($"DSM UT {bodies[0].ReferenceUT + l.Start + l.Dsm.Offset:F3} Δv {l.Dsm.Burn.Norm:F4}");
        Console.WriteLine($"Δv {path.DeltaV:F3} m/s | dr máx {path.Legs.Max(l => l.PositionResidual):G6} m");
        Console.WriteLine($"Chegada {path.Burns[^1].Norm:F3} m/s | economia vs circular na mesma aproximação {path.ArrivalSavings:F3} m/s");
        Console.WriteLine("corpo | UT(s) | h_atm(m) | r_min(m) | r_p(m) | h_superfície(m) | burn(m/s)");
        for (int i = 0; i < bodies.Length; i++)
        {
            var b = bodies[i];
            Console.WriteLine($"{b.Name} | {b.ReferenceUT + path.Tau[i]:F3} | {b.Atmosphere:F1} | {p.MinRadius(i):F1} | {path.Periapsis[i]:F1} | {path.Periapsis[i] - b.Radius:F1} | {path.Burns[i].Norm:F3}");
        }
        if (options.GetValueOrDefault("--trace") == "roots" && sync && mask == 0)
            RootTrace.Print(p, best.X, path, vessel.Orbit.State.State(swap), window);
        if (write)
            PlanWriter.Save(file, bodies, path, vessel.Name, primary);
        if (path.SynchronizedDeparture is Departure burn)
        {
            double angle = EjectionSolver.PlaneResidual(burn.Before, burn.After) * 180 / PI;
            Console.WriteLine($"Nave sincronizada | deslocamento {burn.Tau - best.X[0]:F6} s | plano {angle:F6}° incluído | Δv XYZ ({burn.Burn.X:F6}, {burn.Burn.Y:F6}, {burn.Burn.Z:F6}) m/s");
            Console.WriteLine($"Saída SOI repropagada | dr {path.EscapePositionError:G6} m | dv {path.EscapeVelocityError:G6} m/s");
            return 0;
        }
        if (vessel?.Parent == bodies[0].Name && vessel.Orbit?.State != null)
        {
            var s = vessel.Orbit.State.State(swap);
            if (s.R.Cross(s.V).Norm > 0)
            {
                double angle = EjectionSolver.PlaneResidual(s, path.Ejection);
                Console.WriteLine($"Resíduo de plano da nave {angle * 180 / PI:F6}° (fora do Δv). Fase não sincronizada.");
                if (KeplerPropagator.Propagate(s, bodies[0].Mu, path.Tau[0], out var actual) == SolverStatus.Success)
                    Console.WriteLine($"Separação no UT de ejeção {(actual.R - path.Ejection.R).Norm:F1} m (extrapolação de dois corpos)");
                return 0;
            }
        }
        Console.WriteLine("Plano e fase da nave não verificados: falta órbita válida no corpo de saída.");
        return 0;
    }
}
