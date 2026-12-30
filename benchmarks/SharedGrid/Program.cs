using MGA_PC.KSP;
using MGA_PC.Search;
using System.Diagnostics;
using static System.Math;
namespace MGA_PC;
struct State
{
    public double Cost;
    public Vec3d Vin;
    public double T;
    public long Key;
    public double[] X;
    public int[] Seq;
    public int Res, Years;
    public double Max;
}

static partial class Study
{
    static string Name(BodySnapshot[] seq) => string.Join("-", seq.Select(b => b.Name));
    static double Cost(PlanningJob.Result r) => r.Plan.nodes.Sum(n => EjectionPlan.Read(n.burn).Norm);
    static PlanningJob Make(string dest, double dt)
    {
        var raw = new Hierarchy();
        Load(raw);
        var tree = new Hierarchy();
        foreach (var parent in new[] { "Sun" }.Concat(raw.Children("Sun").Select(b => b.Name)))
            foreach (var b in raw.Children(parent))
                tree.Add(parent, dt == 0 ? b : new BodySnapshot(b.Name, b.Mu, b.Radius, b.Atmosphere, b.Soi, b.At(dt), b.CentralMu, b.CentralRadius, b.ReferenceUT + dt, b.TerrainRadius));
        var cat = tree.Children("Sun");
        var to = cat.Single(b => b.Name == dest);
        var from = cat.Single(b => b.Name == "Kerbin");
        KeplerPropagator.Propagate(Ship, from.Mu, dt, out var v);
        var job = new PlanningJob { From = from, To = to, Catalog = cat, Via = cat.Where(b => b != to).ToArray(), Tree = tree, Name = "Stock", Parent = "Sun", Vessel = dt == 0 ? Ship : v, Apo = null, Grid = false, Dsm = false, AutomaticBudget = true, Start = 120, AutoMargin = true, Margin = Arrival.Margin(to), Capture = true, Workers = 1, Multi = true, Legs = 5, EncounterLimit = 6, Milliseconds = 10000 };
        job.FixedCircle = PeriapsisSafety.CircularRadius(to, job.Margin, dest == "Jool" ? 15000 : 0, false, out _);
        job.Budget = Arrival.Budget(from, to, 5);
        job.Width = Arrival.Window(from, to);
        return job;
    }
    static void Print(PlanningJob j, string label)
    {
        foreach (var r in j.Results.OrderBy(Cost))
            Console.WriteLine($"{label} {Name(r.Bodies)} {Cost(r):R} {r.Plan.returnYears} {r.Plan.returnSeed} {r.Plan.selectedMoon} {r.Risks?.Length}");
    }
    static BodySnapshot[] B;
    static double[] minimum;
    static StateVector[][] Eph;
    static double D;
    static (byte s, Vec3d o, Vec3d i)[][] cache;
    static int[] kmin, kmax;
    static int NT;
    static long lamberts;
    static (bool ok, Vec3d o, Vec3d i) Leg(int a, int b, int i, int k)
    {
        int p = a * B.Length + b, w = kmax[p] - kmin[p] + 1;
        var t = cache[p] ??= new (byte, Vec3d, Vec3d)[NT * w];
        ref var v = ref t[i * w + k - kmin[p]];
        if (v.s == 0)
        {
            lamberts++;
            v.s = 1;
            if (LambertIzzo.Single(Eph[a][i].R, Eph[b][i + k].R, B[0].CentralMu, k * D, out var arc) == SolverStatus.Success)
                v = (2, arc.V0 - Eph[a][i].V, arc.V1 - Eph[b][i + k].V);
        }
        return (v.s == 2, v.o, v.i);
    }
    static double Angle(Vec3d a, Vec3d b, double u, double v) => Acos(Max(-1, Min(1, a.Dot(b) / (u * v))));


    static long initial, peak;
    static void Sample()
    {
        peak = Math.Max(peak, GC.GetTotalMemory(false));
    }
    // Control: same six populations and specified pair/ratio, without injecting
    // a grid vector. Never used to add results to the grid comparison.
    static void Control(PlanningJob job, Func<BodySnapshot, double> height,
        Action<BodySnapshot[], Trajectory, RouteHit> add, string route, int years)
    {
        var seq = route.Split('-').Select(name => job.Catalog.Single(b => b.Name == name)).ToArray();
        var order = new OrderedSearch(seq, true);
        var p = new MgaProblem(seq, order.Budget, altitudeMeters: seq.Select(height).ToArray(),
            vessel: job.Vessel, t0: job.Start, launchWindow: job.Width);
        p.SetReturn(order.PairIndex, years);
        p.PrepareSearch();
        RouteHit best = null;
        for (int worker = 0; worker < 6; worker++)
        {
            int seed = OrderedSearch.Seed(worker, 0);
            int accepted = 0;
            foreach (var candidate in DifferentialEvolution.Top(p, seed, 64, 12, default))
            {
                var path = ResonantReturn.Close(p, candidate.X, job.Catalog, default);
                if (path.Status != SolverStatus.Success || LunarPolicy.Scan(seq, path, job.Tree, default).Count != 0)
                    continue;
                accepted++;
                if (best == null || path.DeltaV < best.Path.DeltaV)
                    best = new RouteHit(seq, path, candidate.Score.DeltaV, seed, candidate.X);
            }
            Console.WriteLine($"CONTROL {seed} {accepted}");
        }
        if (best != null)
        {
            add(seq, best.Path, best);
            job.Polish(default);
            Print(job, "CONTROL_WIN");
        }
    }
    static void Main()
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            var input = Console.ReadLine().Split();
            var job = Make(input[0], int.Parse(input[1]));
            var div = int.Parse(input[2]);
            B = job.Catalog.Where(b => Hierarchy.Useful(b) || b == job.To || b == job.From).OrderBy(b => b.Axis).ToArray();
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var height = (Func<BodySnapshot, double>)Delegate.CreateDelegate(typeof(Func<BodySnapshot, double>), job, typeof(PlanningJob).GetMethod("Height", flags));
            var add = (Action<BodySnapshot[], Trajectory, RouteHit>)Delegate.CreateDelegate(typeof(Action<BodySnapshot[], Trajectory, RouteHit>), job, typeof(PlanningJob).GetMethod("Add", flags));
            if (div == 0)
            {
                Control(job, height, add, input[3], int.Parse(input[4]));
                Console.Out.Flush();
                return;
            }
            var all = job.Catalog;
            int from = Array.IndexOf(B, job.From), to = Array.IndexOf(B, job.To), n = B.Length;
            double period = Arrival.Period(job.From), start = job.Start, window = job.Width;
            D = period / div;
            double horizon = window + Max(B.Max(Arrival.Period), 2 * period + 2 * MgaProblem.TransferScale(job.From, job.To));
            NT = (int)Ceiling(horizon / D) + 1;
            const int depth = 4;
            minimum = B.Select(b => b.Radius + height(b)).ToArray();
            Console.WriteLine($"CASE {input[0]} {input[1]} {div} {D:R} {NT} {n}");
            Console.Out.Flush();
            initial = peak = GC.GetTotalMemory(true);
            // The stopwatch excludes loading the snapshot, conventional routes and lunar polish.
            var clock = Stopwatch.StartNew();
            Eph = B.Select(b => Enumerable.Range(0, NT).Select(i => b.At(start + i * D)).ToArray()).ToArray();
            var lo = new int[n, n];
            var hi = new int[n, n];
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    double h = MgaProblem.TransferScale(B[a], B[b]);
                    lo[a, b] = Max(1, (int)Ceiling(.35 * h / D));
                    hi[a, b] = (int)(1.85 * h / D);
                }
            var rv = B.Select(b => (int)(1.95 * Arrival.Period(b) / D)).ToArray();
            cache = new (byte, Vec3d, Vec3d)[n * n][];
            kmin = new int[n * n];
            kmax = new int[n * n];
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    kmin[a * n + b] = lo[a, b];
                    kmax[a * n + b] = Max(Max(hi[a, b], rv[b]), lo[a, b]);
                }
            const int K = 6;
            var layer = new List<State>[n][];
            var best = new Dictionary<string, State>();
            for (int b = 0; b < n; b++)
                layer[b] = new List<State>[NT];
            void Push(List<State>[][] L, int b, int j, State s)
            {
                var list = L[b][j] ??= new List<State>(K);
                for (int q = 0; q < list.Count; q++)
                    if (list[q].Key == s.Key)
                    {
                        if (s.Cost < list[q].Cost)
                            list[q] = s;
                        return;
                    }
                if (list.Count < K)
                {
                    list.Add(s);
                    return;
                }
                int w = 0;
                for (int q = 1; q < K; q++)
                    if (list[q].Cost > list[w].Cost)
                        w = q;
                if (s.Cost < list[w].Cost)
                    list[w] = s;
            }
            void Arrive(State s, int b, int j)
            {
                if (b == to)
                {
                    double u = s.Vin.Norm, total = s.Cost + Flyby.Peri(u, B[b].Mu, minimum[b]) - Sqrt(B[b].Mu / minimum[b]);
                    var id = string.Join(",", s.Seq) + ":" + s.Res + ":" + s.Years;
                    if (!best.TryGetValue(id, out var o) || total < o.Cost)
                    {
                        s.Cost = total;
                        best[id] = s;
                    }
                }
            }
            // first leg
            int dep = (int)(window / D);
            for (int i = 0; i <= dep; i++)
                for (int b = 0; b < n; b++)
                {
                    if (b == from)
                        continue;
                    for (int k = lo[from, b]; k <= hi[from, b] && i + k < NT; k++)
                    {
                        var l = Leg(from, b, i, k);
                        if (!l.ok)
                            continue;
                        double u = l.o.Norm, c = Flyby.Peri(u, B[from].Mu, minimum[from]) - Sqrt(B[from].Mu / minimum[from]);
                        if (c > 3000)
                            continue;
                        var s = new State { Cost = c, Vin = l.i, T = start + (i + k) * D, Key = b + 1, X = new[] { start + i * D, k * D }, Seq = new[] { from, b }, Res = 0 };
                        Arrive(s, b, i + k);
                        if (b != to)
                            Push(layer, b, i + k, s);
                    }
                }
            for (int d = 1; d <= depth; d++)
            {
                var next = new List<State>[n][];
                for (int b = 0; b < n; b++)
                    next[b] = new List<State>[NT];
                for (int b = 0; b < n; b++)
                {
                    if (b == to)
                        continue;
                    var body = B[b];
                    for (int j = 0; j < NT; j++)
                    {
                        if (j % 32 == 0)
                            Sample();
                        var list = layer[b][j];
                        if (list == null)
                            continue;
                        foreach (var s in list)
                        {
                            if (s.Seq.Length - 1 > depth)
                                continue;
                            double u = s.Vin.Norm;
                            double bend = 2 * Flyby.Half(u, body.Mu, minimum[b]);
                            // mode 0: plain flyby. modes 1,2: 1:1 / 2:1 ballistic return, then flyby
                            for (int years = 0; years <= 2; years++)
                            {
                                int jj = j;
                                var vin = s.Vin;
                                var V = Eph[b][j].V;
                                Vec3d e1 = default, e2 = default;
                                double cos = 0, sin = 0;
                                if (years > 0)
                                {
                                    if (s.Res > 0 || s.Seq.Length > depth || s.Max > 150)
                                        continue;
                                    jj = j + (int)Round(years * Arrival.Period(body) / D);
                                    if (jj >= NT)
                                        continue;
                                    double a = Pow(years, 2.0 / 3) * body.Axis, sp2 = body.CentralMu * (2 / Eph[b][j].R.Norm - 1 / a), vp = V.Norm;
                                    cos = (sp2 - vp * vp - u * u) / (2 * vp * u);
                                    if (Abs(cos) > 1)
                                        continue;
                                    sin = Sqrt(1 - cos * cos);
                                    var z = V.Normalized();
                                    e1 = z.Cross(Eph[b][j].R).Normalized();
                                    e2 = z.Cross(e1);
                                }
                                var dirs = new List<Vec3d>();
                                if (years == 0)
                                    dirs.Add(vin);
                                else
                                {
                                    var z = V.Normalized();
                                    for (int q = 0; q < 24; q++)
                                    {
                                        double az = q * PI / 12;
                                        var v = u * (cos * z + sin * (Cos(az) * e1 + Sin(az) * e2));
                                        if (Angle(s.Vin, v, u, u) <= bend)
                                            dirs.Add(v);
                                    }
                                }
                                if (dirs.Count == 0)
                                    continue;
                                for (int c = 0; c < n; c++)
                                {
                                    if (c == b)
                                        continue;
                                    int top = s.Seq.Take(s.Seq.Length - 1).Contains(c) ? Max(hi[b, c], rv[c]) : hi[b, c];
                                    for (int k = lo[b, c]; k <= top && jj + k < NT; k++)
                                    {
                                        var l = Leg(b, c, jj, k);
                                        if (!l.ok)
                                            continue;
                                        double v = l.o.Norm;
                                        double pu = Flyby.Peri(u, body.Mu, minimum[b]), pv = Flyby.Peri(v, body.Mu, minimum[b]), dv = Abs(pu - pv);
                                        if (s.Cost + dv > 3200)
                                            continue;
                                        bool resonant = years > 0 || s.Res > 0;
                                        if (resonant && dv > 150)
                                            continue;
                                        double half = Flyby.Half(v, body.Mu, minimum[b]), turn = PI;
                                        foreach (var w in dirs)
                                            turn = Min(turn, Angle(w, l.o, u, v));
                                        double excess = turn - (bend / 2 + half);
                                        if (excess > 0)
                                        {
                                            if (excess > .12)
                                                continue;
                                            dv += 2 * v * Sin(excess / 2);
                                        }
                                        var seq = years == 0 ? s.Seq.Append(c).ToArray() : s.Seq.Append(b).Append(c).ToArray();
                                        var x = years == 0 ? s.X.Append(k * D).ToArray() : s.X.Append(double.NaN).Append(k * D).ToArray();
                                        long key = 0;
                                        foreach (var q in seq)
                                            key = key * (n + 1) + q + 1;
                                        key = key * 4 + (years > 0 ? years : s.Years);
                                        if (resonant && dv > 150)
                                            continue;
                                        var t = new State
                                        {
                                            Max = Max(s.Max, dv),
                                            Cost = s.Cost + dv,
                                            Vin = l.i,
                                            T = start + (jj + k) * D,
                                            Key = key,
                                            X = x,
                                            Seq = seq,
                                            Res = years > 0 ? s.Seq.Length - 1 : s.Res,
                                            Years = years > 0 ? years : s.Years
                                        };
                                        Arrive(t, c, jj + k);
                                        if (c != to && seq.Length - 1 <= depth)
                                            Push(next, c, jj + k, t);
                                    }
                                }
                            }
                        }
                    }
                }
                Sample();
                layer = next;
            }
            double grid = clock.Elapsed.TotalSeconds;

            Sample();
            var reached = best.Values.Where(v => v.Res > 0).OrderBy(v => v.Cost).ThenBy(v => v.Key).ToArray();
            Console.WriteLine($"GRID {grid:F4} {lamberts} {reached.Length} {peak - initial} {GC.GetTotalMemory(false) - initial} {initial} {cache.Where(v => v != null).Sum(v => (long)v.Length)}");
            foreach (var state in reached)
                Console.WriteLine($"R {Name(state.Seq.Select(i => B[i]).ToArray())} {state.Years} {state.Cost:R}");
            Console.Out.Flush();
            clock.Restart();
            var hits = new Dictionary<string, RouteHit>();
            foreach (var state in reached.Take(8))
            {
                var seq = state.Seq.Select(i => B[i]).ToArray();
                var order = new OrderedSearch(seq, true);
                var problem = new MgaProblem(seq, order.Budget, altitudeMeters: seq.Select(height).ToArray(), vessel: job.Vessel, t0: start, launchWindow: window);
                problem.SetReturn(state.Res, state.Years);
                problem.PrepareSearch();
                var x = (double[])state.X.Clone();
                double bestScore = double.PositiveInfinity, az = 1;
                for (int m = 0; m < 72; m++)
                {
                    x[state.Res + 1] = .001 + m * PI / 36;
                    var sc = problem.Evaluate(x);
                    double penalty = sc.Violation * 1e6 + sc.DeltaV;
                    if (penalty < bestScore)
                    {
                        bestScore = penalty;
                        az = x[state.Res + 1];
                    }
                }
                x[state.Res + 1] = az;
                int closed = 0, unsafeMoon = 0;
                for (int i = 0; i < 6; i++)
                {
                    int seed = OrderedSearch.Seed(i, 0);
                    var pool = DifferentialEvolution.Top(problem, seed, 64, 12, default, out _, x);
                    foreach (var c in pool)
                    {
                        var path = ResonantReturn.Close(problem, c.X, all, default);
                        if (path.Status != SolverStatus.Success)
                            continue;
                        closed++;
                        if (LunarPolicy.Scan(seq, path, job.Tree, default).Count != 0)
                        {
                            unsafeMoon++;
                            continue;
                        }
                        if (!hits.TryGetValue(Name(seq), out var old) || path.DeltaV < old.Path.DeltaV)
                            hits[Name(seq)] = new RouteHit(seq, path, c.Score.DeltaV, seed, c.X);
                    }
                }
                Console.WriteLine($"F {Name(seq)} {state.Years} {closed} {unsafeMoon}");
                Sample();
            }
            var close = clock.Elapsed.TotalSeconds;
            clock.Restart();
            foreach (var h in hits.Values)
                add(h.Sequence, h.Path, h);
            job.Polish(default);
            var moon = clock.Elapsed.TotalSeconds;
            Sample();
            Console.WriteLine($"SUM {grid:F4} {close:F4} {moon:F4} {peak - initial} {GC.GetTotalMemory(false) - initial}");
            Print(job, "V");
        }
        catch (Exception ex) { Console.WriteLine("ERROR " + ex); }
        Console.Out.Flush();
    }
}
