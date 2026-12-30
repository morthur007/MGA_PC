// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MGA_PC.Search
{
    // Separate from DepthBudget: duplicate exactly one intermediate body.
    public sealed class ReturnQueue
    {
        public int Total { get; private set; }
        public int Checked { get; private set; }
        public int Completed { get; private set; }
        public int Added { get; private set; }
        public int AvailableMs { get; private set; }

        internal static IEnumerable<BodySnapshot[]> Sequences(BodySnapshot from, BodySnapshot to,
            BodySnapshot[] via, int legs)
        {
            var bodies = via.Where(b => b.Name != to.Name && Hierarchy.Useful(b))
                .OrderBy(b => b.Axis).ThenBy(b => b.Name, StringComparer.Ordinal).ToArray();
            var path = new List<BodySnapshot> { from };
            IEnumerable<BodySnapshot[]> Expand(int remaining)
            {
                if (remaining == 0)
                {
                    for (int i = path.Count - 1; i > 0; --i)
                        yield return path.Take(i + 1)
                            .Concat(path.Skip(i)).Concat(new[] { to }).ToArray();
                    yield break;
                }
                foreach (var b in bodies)
                {
                    if (b.Name == path.Last().Name) continue;
                    path.Add(b);
                    foreach (var sequence in Expand(remaining - 1)) yield return sequence;
                    path.RemoveAt(path.Count - 1);
                }
            }
            for (int count = 1; count <= Math.Min(legs - 2, OrderedSearch.MaxFlybys - 1); count++)
                foreach (var sequence in Expand(count)) yield return sequence;
        }

        // Circular transfer speeds are a scheduling heuristic only. Never
        // require a successful conventional route or use this as a DV bound.
        internal static double Priority(BodySnapshot[] path)
        {
            double Speed(BodySnapshot a, BodySnapshot b) =>
                Math.Sqrt(a.CentralMu / a.Axis) * Math.Abs(Math.Sqrt(2 * b.Axis / (a.Axis + b.Axis)) - 1);

            double cost = Speed(path[0], path[1]) + .4 * Speed(path.Last(), path[path.Length - 2]);
            for (int i = 1; i < path.Length - 1; i++)
            {
                var body = path[i];
                double incoming = Speed(body, path[i - 1]), outgoing = Speed(body, path[i + 1]);
                double escape = Math.Sqrt(2 * body.Mu / body.Safe);
                // Empirical weights from the four-flyby Stock benchmark (m/s).
                cost += .25 * (incoming + outgoing) + Math.Max(0, Math.Abs(incoming - outgoing) - .4 * escape)
                    + 500000 / escape;
            }
            return cost;
        }

        // One population in the streaming scheduler. Each closure is delivered
        // before the legacy best-per-sequence comparison.
        public static void Run(BodySnapshot[] path,int attempt,int workers,
            Action<OrderedSearch,Action<RouteHit>> solve, Action<RouteHit> onClosed)
        {
            solve(Streams.Order(path,attempt,workers),onClosed);
        }

        public IEnumerable<RouteHit> Run(BodySnapshot from, BodySnapshot to, BodySnapshot[] via, int legs,
            int workers, int milliseconds, CancellationToken token,
            Func<OrderedSearch, int, SearchReport> search, Action<RouteHit> closed=null)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            AvailableMs = Math.Max(0, milliseconds);
            token.ThrowIfCancellationRequested();
            var paths = Sequences(from, to, via, legs).OrderBy(path =>
            {
                token.ThrowIfCancellationRequested();
                return Priority(path);
            }).ToArray();
            Total = paths.Length;
            var best = new RouteHit[Total];
            var checkedRatios = new int[Total];
            var finished = new int[Total];
            var options = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = workers };
            // Visit both ratios before allocating additional populations. Logical
            // worker and round numbers follow the same stream as custom search.
            // Give each sequence two attempts per ratio, then revisit viable paths.
            // Snapshot between passes so scheduling cannot change eligibility.
            const int attempts = 32;
            const int blockSize = 16;
            for (int offset = 0; offset < Total && clock.ElapsedMilliseconds < milliseconds; offset += blockSize)
            {
                int count = Math.Min(blockSize, Total - offset);
                for (int pass = 0; pass < attempts / 2 && clock.ElapsedMilliseconds < milliseconds; pass++)
                {
                    var active = Enumerable.Range(offset, count)
                        .Where(i => pass < 2 || best[i] != null).ToArray();
                    if (active.Length == 0) break;
                    Parallel.For(0, 2 * active.Length, options, (index, loop) =>
                    {
                        int remaining = milliseconds - (int)clock.ElapsedMilliseconds;
                        if (remaining <= 0) { loop.Stop(); return; }
                        int i = active[index / 2], attempt = 2 * pass + index % 2;
                        var order = new OrderedSearch(paths[i], false)
                        {
                            QueuedSeed = OrderedSearch.Seed(attempt % workers, attempt / workers)
                        };
                        var report = search(order, remaining);
                        if (order.Completed || order.Failure != null)
                        {
                            if (pass == 0) Interlocked.Increment(ref checkedRatios[i]);
                            Interlocked.Increment(ref finished[i]);
                        }
                        var hit = report.Ranked.FirstOrDefault();
                        if (hit == null) return;
                        closed?.Invoke(hit);
                        lock (best)
                        {
                            var old = best[i];
                            if (old == null || hit.Path.DeltaV < old.Path.DeltaV ||
                                hit.Path.DeltaV == old.Path.DeltaV && hit.Seed < old.Seed)
                                best[i] = hit;
                        }
                    });
                }
            }
            token.ThrowIfCancellationRequested();
            Checked = checkedRatios.Count(n => n == 2);
            Completed = Enumerable.Range(0, Total).Count(i => finished[i] == (best[i] == null ? 4 : attempts));
            Added = best.Count(h => h != null);
            return best.Where(h => h != null);
        }
    }
}
