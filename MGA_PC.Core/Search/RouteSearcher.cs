// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
namespace MGA_PC.Search
{
    public sealed class RouteHit
    {
        public readonly BodySnapshot[] Sequence;
        public readonly Trajectory Path;
        public List<SecondaryMoonEncounter> SecondaryMoonEncounters = new List<SecondaryMoonEncounter>();
        public CaptureMetrics CaptureAssist;
        internal MgaProblem Problem;
        public readonly double Estimate;
        public readonly int Seed;
        public readonly double[] Times;
        public double Duration => Path.Tau[Path.Tau.Length - 1] - Path.Tau[0];
        internal RouteHit(BodySnapshot[] sequence, Trajectory path, double estimate, int seed, double[] times)
        {
            Sequence = sequence;
            Path = path;
            Estimate = estimate;
            Seed = seed;
            Times = times;
        }
    }

    public sealed class SearchReport
    {
        public readonly List<RouteHit> Ranked = new List<RouteHit>();
        public int SeedRuns
        {
            get; internal set;
        }
        public int Refined
        {
            get; internal set;
        }
        public readonly Dictionary<string, int> Rejections = new Dictionary<string, int>();
        public readonly List<string> RejectedRoutes = new List<string>();
        public int Tried
        {
            get; internal set;
        }
        public bool Truncated
        {
            get; internal set;
        }
        internal void Reject(BodySnapshot[] sequence, string reason)
        {
            RejectedRoutes.Add(string.Join(" -> ", Array.ConvertAll(sequence, b => b.Name)) + " | " + reason);
            Rejections.TryGetValue(reason, out int count);
            Rejections[reason] = count + 1;
        }
    }

    public static class RouteSearcher
    {
        // Iterative deepening keeps the baseline first without queuing a factorial tree.
        // Revisit any earlier body, but never twice in succession. Target is terminal.
        public static SearchReport Run(BodySnapshot from, BodySnapshot to, BodySnapshot[] via,
            BodySnapshot[] catalog, Func<BodySnapshot, double> altitude,
            int maxLegs = 3, int maxSequences = 32, double budget = double.PositiveInfinity,
            int milliseconds = 5000, int seed = 42, int generations = 32,
            StateVector? vessel = null, double window = 3000, bool capture = true, CancellationToken token = default, double? apoapsis = null, int topK = 4, int[] seeds = null, int dsmMask = 0, double t0 = 0, double? launchWindow = null, Hierarchy hierarchy = null, int workers = 1, Action<RouteHit> progress = null,
 CaptureAssistMode assist = CaptureAssistMode.Disabled, int topN = 3, SearchPerf perf = null)
        {
            if (maxLegs < 1 || maxLegs > 12 || maxSequences < 1 || milliseconds < 1 || generations < 1 || !(budget > 0)
                || from.Name == to.Name || !(window > 0))
                throw new ArgumentException("Invalid route limits");
            seeds = seeds ?? new[] { seed, unchecked(seed + 1), unchecked(seed + 2) };
            if (topK < 1 || topK > 32 || seeds.Length == 0 || new HashSet<int>(seeds).Count != seeds.Length)
                throw new ArgumentException("Invalid seeds or K");
            var names = new HashSet<string>();
            foreach (var b in via)
                if (!names.Add(b.Name) || b.Name == to.Name)
                    throw new ArgumentException("Duplicate intermediate or destination in via");
            via = via.Where(Hierarchy.Useful).ToArray();
            var report = new SearchReport();
            perf = perf ?? new SearchPerf();
            perf.ByDepth=new int[maxLegs];
            var setup = SearchPerf.Now;

            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(milliseconds);
                var ct = deadline.Token;
                void Evaluate(BodySnapshot[] sequence)
                {
                    int legs = sequence.Length - 1;
                    var alt = new double[legs + 1];
                    for (int i = 0; i <= legs; i++)
                        alt[i] = altitude(sequence[i]);
                    var problem = new MgaProblem(sequence, budget, altitudeMeters: alt, capture: capture, vessel: vessel, apoapsis: apoapsis, dsmMask: dsmMask, t0: t0, launchWindow: launchWindow);
                    problem.PrepareSearch();
                    problem.Ballistic?.PrepareSearch();
                    bool counted=false;
                    long begin=SearchPerf.Now, first=0;
                    string reason = "Gate B";
                    RouteHit best = null;
                    try
                    {
                        foreach (int current in seeds)
                            foreach (var variant in problem.Ballistic == null ? new[] { problem } : new[] { problem.Ballistic, problem })
                            {
                                ct.ThrowIfCancellationRequested();
                                var t = SearchPerf.Now;
                                var calls=variant.Calls;
                                Candidate[] pool;
                                try { pool = DifferentialEvolution.Top(variant, current, generations, topK, ct); }
                                finally
                                {
                                    first+=SearchPerf.Now-t;
                                    Interlocked.Add(ref perf.Evaluations,variant.Calls-calls);
                                }
                                if (!counted) { Interlocked.Increment(ref perf.ByDepth[legs-1]); counted=true; }
                                lock (report)
                                    report.SeedRuns++;
                                foreach (var candidate in pool)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    var path = TrajectoryRefiner.Refine(variant, candidate.X, catalog: catalog, token: ct, windowSeconds: window);
                                    lock (report)
                                        report.Refined++;
                                    if (path.Status != SolverStatus.Success)
                                    {
                                        reason = path.Status + " " + path.Hazard;
                                        continue;
                                    }
                                    var times = candidate.X;
                                    var hit = new RouteHit(sequence, path, candidate.Score.DeltaV, current, times);
                                    if (hierarchy != null)
                                    {
                                        hit.SecondaryMoonEncounters = LunarPolicy.Scan(sequence, path, hierarchy, ct);
                                        if (hit.SecondaryMoonEncounters.Count > 0)
                                        {
                                            int index = Math.Max(1, hit.SecondaryMoonEncounters[0].Index);
                                            foreach (double shift in new[] { -60d, 60, -300, 300, -1200, 1200 })
                                            {
                                                var moved = (double[])times.Clone();
                                                moved[index] += shift;
                                                if (index < legs)
                                                    moved[index + 1] -= shift;
                                                if (moved[index] < variant.Lower[index] || moved[index] > variant.Upper[index] ||
                                                  (index < legs && (moved[index + 1] < variant.Lower[index + 1] || moved[index + 1] > variant.Upper[index + 1])))
                                                    continue;
                                                var score = variant.Evaluate(moved, ct);
                                                if (!score.Valid)
                                                    continue;
                                                var test = TrajectoryRefiner.Refine(variant, moved, catalog: catalog, token: ct, windowSeconds: window);
                                                if (test.Status == SolverStatus.Success && test.DeltaV <= path.DeltaV + 25 && LunarPolicy.Scan(sequence, test, hierarchy, ct).Count == 0)
                                                {
                                                    hit = new RouteHit(sequence, test, score.DeltaV, current, moved);
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                    hit.Problem = variant;
                                    if (best == null || Compare(hit, best) < 0)
                                    {
                                        best = hit;
                                        progress?.Invoke(hit);
                                    }
                                }
                            }
                    }
                    finally
                    {
                        Interlocked.Add(ref perf.First,first);
                        Interlocked.Add(ref perf.Second,SearchPerf.Now-begin-first);
                        Interlocked.Increment(ref perf.Finished);
                        lock (report)
                            if (best != null)
                                report.Ranked.Add(best);
                            else
                                report.Reject(sequence, ct.IsCancellationRequested ? "interrupted" : reason);
                    }
                }
                try
                {
                    var pending=DepthBudget.Select(from,to,via,maxLegs,maxSequences,budget,report,perf,ct);
                    perf.Generation=SearchPerf.Now-setup;
                    perf.Generated=report.Tried;
                    perf.MaxDepth=pending.Count==0?0:pending.Last().Length-2;
                    perf.Stage=1;
                    if (workers <= 1)
                        foreach (var seq in pending)
                        {
                            ct.ThrowIfCancellationRequested();
                            Evaluate(seq);
                        }
                    else
                    {
                        // Demand-driven assignment avoids giving one worker a tail of long routes.
                        int cursor = -1;
                        Parallel.For(0, Math.Min(workers, pending.Count), new ParallelOptions
                        { CancellationToken=ct, MaxDegreeOfParallelism=workers }, _ =>
                        {
                            int at;
                            while ((at=Interlocked.Increment(ref cursor)) < pending.Count)
                            {
                                ct.ThrowIfCancellationRequested();
                                Evaluate(pending[at]);
                            }
                        });
                    }
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline.IsCancellationRequested)
                {
                    report.Truncated = true;
                }
            }
            token.ThrowIfCancellationRequested();
            perf.MaxDepth=Math.Max(0,Array.FindLastIndex(perf.ByDepth, n=>n>0));
            int Compare(RouteHit a, RouteHit b)
            {
                int risks = a.SecondaryMoonEncounters.Count.CompareTo(b.SecondaryMoonEncounters.Count);
                if (risks != 0)
                    return risks;
                int price = a.Path.DeltaV.CompareTo(b.Path.DeltaV);
                return price != 0 ? price : a.Duration.CompareTo(b.Duration);
            }
            report.Ranked.Sort(Compare);
            if (assist == CaptureAssistMode.SingleMoon && hierarchy != null && capture)
                using (var polish = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    int remaining = milliseconds - (int)elapsed.ElapsedMilliseconds;
                    if (remaining > 0)
                    {
                        polish.CancelAfter(remaining);
                        try
                        {
                            foreach (var hit in report.Ranked.Take(topN))
                                hit.CaptureAssist = LunarPolicy.Polish(hit, hierarchy, polish.Token, catalog, window);
                        }
                        catch (OperationCanceledException) when (!token.IsCancellationRequested) { report.Truncated = true; }
                    }
                }
            token.ThrowIfCancellationRequested();
            return report;
        }
    }
}
