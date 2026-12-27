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

        public IEnumerable<RouteHit> Run(BodySnapshot from, BodySnapshot to, BodySnapshot[] via, int legs,
            int workers, int milliseconds, CancellationToken token,
            Func<OrderedSearch, int, SearchReport> search)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            AvailableMs = Math.Max(0, milliseconds);
            token.ThrowIfCancellationRequested();
            var paths = Sequences(from, to, via, legs).Select(path =>
            {
                token.ThrowIfCancellationRequested();
                return path;
            }).ToArray();
            Total = paths.Length;
            var best = new RouteHit[Total];
            var done = new int[Total];
            var options = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = workers };
            // Visit both ratios before allocating additional populations. Logical
            // worker and round numbers follow the same stream as custom search.
            // Give each sequence two attempts per ratio, then revisit viable paths.
            // Snapshot between passes so scheduling cannot change eligibility.
            const int attempts = 32;
            for (int pass = 0; pass < attempts / 2 && clock.ElapsedMilliseconds < milliseconds; pass++)
            {
                var active = Enumerable.Range(0, Total)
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
                    if (pass == 0 && (order.Completed || order.Failure != null))
                        Interlocked.Increment(ref done[i]);
                    var hit = report.Ranked.FirstOrDefault();
                    if (hit == null) return;
                    lock (best)
                    {
                        var old = best[i];
                        if (old == null || hit.Path.DeltaV < old.Path.DeltaV ||
                            hit.Path.DeltaV == old.Path.DeltaV && hit.Seed < old.Seed)
                            best[i] = hit;
                    }
                });
            }
            Checked = done.Count(n => n == 2);
            Added = best.Count(h => h != null);
            return best.Where(h => h != null);
        }
    }
}
