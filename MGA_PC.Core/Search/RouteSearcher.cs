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
 CaptureAssistMode assist = CaptureAssistMode.Disabled, int topN = 3, SearchPerf perf = null, OrderedSearch ordered = null,
            BodySnapshot[] single = null, Action<RouteHit> validated = null, int returnGenerations=64, Action<double[],int,int,double> failedReturn=null)
        {
            if (maxLegs < 1 || maxLegs > 12 || maxSequences < 1 || milliseconds < 1 || generations < 1 || !(budget > 0)
                || from.Name == to.Name || !(window > 0))
                throw new ArgumentException("Invalid route limits");
            seeds = seeds ?? new[] { seed, unchecked(seed + 1), unchecked(seed + 2) };
            if (topK < 1 || topK > 32 || seeds.Length == 0 || new HashSet<int>(seeds).Count != seeds.Length)
                throw new ArgumentException("Invalid seeds or K");
            if (ordered == null)
            {
                var names = new HashSet<string>();
                foreach (var b in via)
                    if (!names.Add(b.Name) || b.Name == to.Name)
                        throw new ArgumentException("Duplicate intermediate or destination in via");
                via = via.Where(Hierarchy.Useful).ToArray();
            }
            else if (ordered.Sequence.Length > maxLegs + 1 || ordered.Sequence[0] != from ||
                     ordered.Sequence.Last() != to || workers < 1 || workers > 1024)
                throw new ArgumentException(nameof(ordered));
            var report = new SearchReport();
            perf = perf ?? new SearchPerf();
            perf.ByDepth=new int[maxLegs];
            var setup = SearchPerf.Now;

            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            using (var deadline = single==null ? CancellationTokenSource.CreateLinkedTokenSource(token) : null)
            {
                deadline?.CancelAfter(milliseconds);
                var ct = deadline?.Token ?? token;
                void Evaluate(BodySnapshot[] sequence, double start, double? span, int? attempt = null, double[] incumbent = null)
                {
                    int legs = sequence.Length - 1;
                    var alt = new double[legs + 1];
                    for (int i = 0; i <= legs; i++)
                        alt[i] = altitude(sequence[i]);
                    bool resonant = ordered != null && ordered.PairIndex > 0;
                    var problem = new MgaProblem(sequence, budget, altitudeMeters: alt, capture: capture, vessel: vessel, apoapsis: apoapsis, dsmMask: resonant ? 0 : dsmMask, t0: start, launchWindow: span);
                    if (resonant)
                    {
                        int index = attempt.Value - 42;
                        problem.SetReturn(ordered.PairIndex, 1 + ((index + (index >> 10)) & 1));
                    }
                    problem.PrepareSearch();
                    problem.Ballistic?.PrepareSearch();
                    bool counted=false;
                    long begin=SearchPerf.Now, first=0;
                    string reason = "Gate B";
                    RouteHit best = null;
                    try
                    {
                        foreach (int current in attempt.HasValue ? new[] { attempt.Value } : seeds)
                            foreach (var variant in problem.Ballistic == null ? new[] { problem } : new[] { problem.Ballistic, problem })
                            {
                                ct.ThrowIfCancellationRequested();
                                var t = SearchPerf.Now;
                                var calls=variant.Calls;
                                Candidate[] pool;
                                try
                                {
                                    pool = DifferentialEvolution.Top(variant, current, resonant ? returnGenerations : incumbent != null ? generations * 2 : generations,
                                        resonant ? 12 : topK, ct, out var closest, incumbent);
                                    if (ordered != null && pool.Length == 0 && reason == "Gate B")
                                        reason = ordered.Explain(variant, closest.X, ct);
                                }
                                finally
                                {
                                    first+=SearchPerf.Now-t;
                                    Interlocked.Add(ref perf.Evaluations,variant.Calls-calls);
                                }
                                if (ordered == null && !counted) { Interlocked.Increment(ref perf.ByDepth[legs-1]); counted=true; }
                                lock (report)
                                    report.SeedRuns++;
                                foreach (var candidate in pool)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    var path = resonant ? ResonantReturn.Close(variant,candidate.X,catalog,ct) : TrajectoryRefiner.Refine(variant, candidate.X, catalog: catalog, token: ct, windowSeconds: window);
                                    lock (report)
                                        report.Refined++;
                                    if (path.Status != SolverStatus.Success)
                                    {
                                        if (resonant) failedReturn?.Invoke(candidate.X, current, variant.Years, candidate.Score.DeltaV);
                                        reason = path.Status + " " + path.Hazard;
                                        continue;
                                    }
                                    var times = candidate.X;
                                    var hit = new RouteHit(sequence, path, candidate.Score.DeltaV, current, times);
                                    if (hierarchy != null)
                                    {
                                        hit.SecondaryMoonEncounters = LunarPolicy.Scan(sequence, path, hierarchy, ct);
                                        if (resonant && hit.SecondaryMoonEncounters.Count > 0)
                                        {
                                            reason = "moon";
                                            continue;
                                        }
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
                                    validated?.Invoke(hit);
                                    if (best == null || Compare(hit, best) < 0)
                                    {
                                        best = hit;
                                        if (ordered == null) progress?.Invoke(hit);
                                        else lock (report)
                                        {
                                            ordered.Found(elapsed.Elapsed.TotalMilliseconds);
                                            if (report.Ranked.Count == 0 || Compare(hit, report.Ranked[0]) < 0)
                                            {
                                                report.Ranked.Clear();
                                                report.Ranked.Add(hit);
                                                progress?.Invoke(hit);
                                            }
                                        }
                                    }
                                }
                            }
                    }
                    finally
                    {
                        Interlocked.Add(ref perf.First,first);
                        Interlocked.Add(ref perf.Second,SearchPerf.Now-begin-first);
                        lock (report)
                        {
                            if (ordered == null)
                            {
                                Interlocked.Increment(ref perf.Finished);
                                if (best != null) report.Ranked.Add(best);
                                else report.Reject(sequence, ct.IsCancellationRequested ? "interrupted" : reason);
                            }
                            else if (best == null && !ct.IsCancellationRequested)
                            {
                                report.Rejections.TryGetValue(reason, out int count);
                                report.Rejections[reason] = count + 1;
                            }
                        }
                    }
                }
                try
                {
                    if(single!=null){
                        if(ordered==null)Evaluate(single,t0,launchWindow);
                        else if(ordered.Check(budget,altitude))
                            Evaluate(single,t0,launchWindow,ordered.QueuedSeed.Value);
                    }
                    else if (ordered != null)
                    {
                        report.Tried = perf.Generated = 1;
                        perf.Stage = 1;
                        if (ordered.Check(budget, altitude))
                        {
                            perf.ByDepth[ordered.Sequence.Length-2] = 1;
                            ordered.Explore(t0, launchWindow ?? ordered.InitialWindow, milliseconds, workers,
                                () => elapsed.Elapsed.TotalMilliseconds, ct, () => report.Ranked.FirstOrDefault()?.Times,
                                (start, span, current, incumbent) => Evaluate(ordered.Sequence, start, span, current, incumbent));
                        }
                    }
                    else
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
                                Evaluate(seq, t0, launchWindow);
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
                                    Evaluate(pending[at], t0, launchWindow);
                                }
                            });
                        }
                    }
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && deadline?.IsCancellationRequested == true)
                {
                    report.Truncated = ordered == null;
                }
            }
            token.ThrowIfCancellationRequested();
            if (ordered != null)
            {
                perf.Finished = 1;
                if (report.Ranked.Count == 0)
                {
                    var reason = ordered.Failure ?? report.Rejections.OrderByDescending(x => x.Value)
                        .ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key).FirstOrDefault() ?? "timeout";
                    report.RejectedRoutes.Add(reason);
                }
            }
            perf.MaxDepth=Math.Max(0,Array.FindLastIndex(perf.ByDepth, n=>n>0));
            int Compare(RouteHit a, RouteHit b)
            {
                int risks = a.SecondaryMoonEncounters.Count.CompareTo(b.SecondaryMoonEncounters.Count);
                if (risks != 0)
                    return risks;
                int price = a.Path.DeltaV.CompareTo(b.Path.DeltaV);
                if (price != 0) return price;
                int duration = a.Duration.CompareTo(b.Duration);
                return duration != 0 || ordered == null ? duration : a.Seed.CompareTo(b.Seed);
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
