// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MGA_PC.Search
{
    // One instance per job. Only the coordinator advances the departure window.
    public sealed class OrderedSearch
    {
        public const int MaxFlybys = 4;
        public readonly BodySnapshot[] Sequence;
        public readonly bool Automatic;
        public readonly int PairIndex;
        public readonly double Budget, InitialWindow, Limit;
        double searched;
        public double Searched => Volatile.Read(ref searched);
        public double FirstSolutionMs { get; private set; } = -1;
        public int Rounds { get; private set; }
        public int FailedLeg { get; private set; }
        public string Failure { get; private set; }

        public OrderedSearch(BodySnapshot[] sequence, bool automatic)
        {
            if (sequence == null || sequence.Length < 2 || sequence.Length > MaxFlybys + 2)
                throw new ArgumentException(nameof(sequence));
            Sequence = (BodySnapshot[])sequence.Clone();
            Automatic = automatic;
            for (int i = 1; i < Sequence.Length; i++)
            {
                var a = Sequence[i-1];
                var b = Sequence[i];
                if (a == null || b == null || a.ReferenceUT != b.ReferenceUT ||
                    a.CentralMu != b.CentralMu || a.CentralRadius != b.CentralRadius)
                    throw new ArgumentException(nameof(sequence));
                if (a.Name == b.Name)
                {
                    if (i == 1 || i == Sequence.Length-1 || PairIndex != 0)
                        throw new ArgumentException(nameof(sequence));
                    PairIndex = i-1;
                    Budget += 2 * Arrival.Period(b);
                }
                else Budget += Arrival.Budget(a, b, 1);
            }
            InitialWindow = Arrival.Window(Sequence[0], Sequence.Last());
            Limit = Math.Max(InitialWindow, Sequence.Max(Arrival.Period));
            if (!(InitialWindow > 0 && MathCompat.IsFinite(Limit))) throw new ArgumentException(nameof(sequence));
        }

        internal bool Check(double budget, Func<BodySnapshot,double> height)
        {
            Volatile.Write(ref searched, 0);
            FirstSolutionMs = -1;
            Rounds = FailedLeg = 0;
            Failure = null;
            double minimum = 0;
            for (int i = 1; i < Sequence.Length; i++)
            {
                var a = Sequence[i-1];
                var b = Sequence[i];
                minimum += i == PairIndex+1 && PairIndex > 0 ? Arrival.Period(b) : MgaProblem.MinTime(a, b, MgaProblem.TransferScale(a,b));
                if (minimum > budget) Failure = "budget";
                else if (b.Soi <= Math.Max(b.Radius + height(b),
                    PeriapsisSafety.ComputeSafePeriapsisRadius(b) + PeriapsisSafety.Reserve))
                    Failure = "clearance";
                if (Failure != null) { FailedLeg = i; return false; }
            }
            return true;
        }

        // Replay only the closest rejected candidate. Never infer a specific
        // leg from the optimizer's aggregate violation or from a timeout.
        internal string Explain(MgaProblem problem, double[] x, CancellationToken token)
        {
            double elapsed = 0;
            for (int i = 1; i < Sequence.Length; i++)
            {
                elapsed += problem.LegDuration(x,i);
                if (elapsed > problem.Budget) return "duration:" + i;
            }
            var incoming = new Vec3d[Sequence.Length];
            var outgoing = new Vec3d[Sequence.Length];
            var score = problem.Evaluate(x, incoming, outgoing, token);
            for (int i = 1; i < Sequence.Length; i++)
            {
                if (!(incoming[i].NormSq > 0)) return "transfer:" + i;
                if (i == Sequence.Length - 1) break;
                if (!(outgoing[i].NormSq > 0)) return "transfer:" + (i + 1);
                var b = Sequence[i];
                Flyby.SearchRadius(incoming[i], outgoing[i], b.Mu, problem.MinRadius(i), b.Soi, out double miss);
                if (miss > 0) return "turn:" + i;
            }
            return score.Violation > 0 && problem.Vessel.HasValue ? "parking" : "Gate B";
        }

        // A queued search evaluates one logical worker without nesting parallel loops.
        internal int? QueuedSeed;
        internal bool Completed;
        internal static int Seed(int worker, int round) => unchecked(42 + worker + 1024 * round);

        internal void Explore(double start, double width, int milliseconds, int workers, Func<double> millisecondsUsed,
            CancellationToken token, Func<double[]> winner, Action<double,double,int,double[]> evaluate)
        {
            if (QueuedSeed.HasValue)
            {
                evaluate(start, width, QueuedSeed.Value, null);
                Completed = true;
                return;
            }
            var ends = new List<double> { Automatic ? InitialWindow : width };
            if (Automatic)
                while (ends.Last() < Limit) ends.Add(Math.Min(Limit, 2 * ends.Last()));

            var options = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = workers };
            int block = 0;
            while (millisecondsUsed() < milliseconds)
            {
                token.ThrowIfCancellationRequested();
                // Snapshot only between rounds. Worker 0 starts from the winning
                // time vector while the other workers keep independent populations.
                var incumbent = winner();
                double offset = block == 0 ? 0 : ends[block-1];
                Volatile.Write(ref searched, Math.Max(Searched, ends[block]));
                int round = Rounds++;
                Parallel.For(0, workers, options, worker =>
                    evaluate(start + offset, ends[block] - offset, Seed(worker, round), worker == 0 ? incumbent : null));
                // Spend at most 70% on the initial sweep. Stop expanding on
                // success. If still empty, revisit blocks with fresh seeds.
                if (winner() == null && millisecondsUsed() >= milliseconds * .7 * (block + 1) / ends.Count)
                    block = (block + 1) % ends.Count;
            }
        }

        internal void Found(double ms)
        {
            if (FirstSolutionMs < 0) FirstSolutionMs = ms;
        }
    }
}
