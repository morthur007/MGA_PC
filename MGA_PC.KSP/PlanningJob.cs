// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MGA_PC.Search;
namespace MGA_PC.KSP
{
    // No Unity references on the worker. One immutable input snapshot per request.
    internal sealed class PlanningJob
    {
        internal Hierarchy Tree = null;
        internal BodySnapshot[] Catalog, Via;
        internal BodySnapshot From, To;
        internal StateVector? Vessel;
        internal string Name, Parent;
        internal int Legs, Milliseconds;
        internal bool Dsm, Multi, Capture, Grid;
        internal double? Apo;
        internal double Parking = 0, FixedCircle = 0;
        internal double Start, Width, Budget, Margin;
        internal Porkchop Map;
        internal readonly List<Result> Results = new List<Result>();
        internal string Message;
        internal int Found;
        internal bool AutoMargin = false;
        internal bool PreviewMoon = true;
        internal int EncounterLimit = 6;
        internal int Workers = Math.Max(1,Math.Min(8,Environment.ProcessorCount-1));
        internal SearchPerf Perf = new SearchPerf();
        internal string Metrics => Perf.Line(To.Name, Legs-1, Workers, Results.Count);
        internal void Polish(CancellationToken token)
        {
            if (!PreviewMoon || !Capture || Tree == null || !Vessel.HasValue)
                return;
            var children = Tree.Children(To.Name);
            if (!children.Any(LunarPolicy.Massive))
                return;
            var eligible = children.Count(LunarPolicy.Massive);
            Parallel.For(0, Results.Count, new ParallelOptions
            { CancellationToken = token, MaxDegreeOfParallelism = Workers }, index =>
            {
                token.ThrowIfCancellationRequested();
                var row=Results[index];
                var p = row.Plan;
                if (p == null)
                    return;
                int required = p.encounters.Length + 1;
                if (required > EncounterLimit)
                {
                    row.BrakeDiagnostic = MgaLoc.Format("Freio lunar ignorado: requer {0} encontros (limite {1}).", required, EncounterLimit);
                    return;
                }
                var choices = new List<BrakePlan>();
                Interlocked.Add(ref Perf.MoonCandidates,eligible);
                MoonBrake.Solve(p, To, children, Margin, token, report: choices.Add, autoMargin: AutoMargin);
                if (choices.Count == 0)
                    row.BrakeDiagnostic = MgaLoc.T("Sem corredor lunar seguro e viável. Use a captura direta.");
                p.brakeOptions = choices.OrderByDescending(x => p.ArrivalSaving(x)).ToArray();
                var best = p.brakeOptions.FirstOrDefault();
                if (best != null && p.ArrivalSaving(best) > 1)
                    row.Plan = p.Choose(best.Moon);
            });
        }
        internal sealed class Result
        {
            public BodySnapshot[] Bodies;
            public Trajectory Path;
            public FlightPlan Plan;
            public CaptureMetrics Preview;
            public double ParkingExtra;
            public string BrakeDiagnostic;
            public SecondaryMoonEncounter[] Risks;
        }
        void Add(BodySnapshot[] b, Trajectory t, RouteHit hit = null)
        {
            var p = Vessel.HasValue ? FlightPlan.Build(b, t, Name, Parent) : null;
            if (p != null)
            {
                p.altitudes = b.Select(Height).ToArray();
                p.captureApo = Apo ?? 0;
                p.parkingRadius = Parking;
                p.arrivalMu = To.Mu;
                if (Parking > 0) p = p.Choose(null);
                p.seed = hit?.Times;
                p.secondaryMoonEncounters = hit?.SecondaryMoonEncounters.ToArray() ?? (Tree == null ? null : LunarPolicy.Scan(b, t, Tree, default).ToArray());
            }
            Results.Add(new Result { ParkingExtra = Parking > 0 ? Arrival.Remaining(To.Mu, To.Radius + Height(To), Parking, Parking) : 0, Bodies = b, Path = t, Plan = p, Preview = hit?.CaptureAssist, Risks = hit?.SecondaryMoonEncounters.ToArray() });
        }
        double Height(BodySnapshot b) => b==To && FixedCircle>0 ? FixedCircle-b.Radius :
            PeriapsisSafety.PlannedAltitude(b,AutoMargin ? Arrival.Margin(b) : Margin);
        MgaProblem Direct() => new MgaProblem(new[] { From, To }, Budget, altitudeMeters: new[] { Height(From), Height(To) }, capture: Capture, vessel: Vessel, apoapsis: Apo, t0: Start, launchWindow: Width);
        internal void Run(CancellationToken token, int cell = -1)
        {
            Results.Clear();
            Found = 0;
            Message = null;
            Perf = new SearchPerf();
            var started=SearchPerf.Now;
            try { Execute(token,cell); }
            finally { Perf.Total=SearchPerf.Now-started; }
        }
        void Execute(CancellationToken token,int cell)
        {
            if (Grid)
            {
                if (cell < 0)
                {
                    Map = new Porkchop(Direct(), 64, token);
                    Message = MgaLoc.T("Clique na grade para refinar. X partida, Y duração");
                }
                else
                {
                    var p = Direct();
                    var tr = TrajectoryRefiner.Refine(p, new[] { Map.Departure[cell % Map.Size], Map.Duration[cell / Map.Size] }, catalog: Catalog, token: token, windowSeconds: 3600);
                    if (tr.Status == SolverStatus.Success)
                        Add(p.Bodies, tr);
                    Polish(token);
                    Message = tr.Status + " " + tr.Hazard;
                }
                return;
            }
            var report = RouteSearcher.Run(From, To, Via, Catalog, Height, maxLegs: Legs, maxSequences: 32+Math.Max(0,Legs-3)*6, budget: Budget, milliseconds: Milliseconds, vessel: Vessel,
                capture: Capture, token: token, apoapsis: Apo, seeds: Multi ? new[] { 42, 43, 44, 45 } : new[] { 42 }, dsmMask: Dsm ? -1 : 0, t0: Start, launchWindow: Width, hierarchy: Tree, workers: Workers, perf: Perf,
                progress: hit => Interlocked.Increment(ref Found));
            Perf.Stage=3;
            var stage=SearchPerf.Now;
            foreach (var hit in report.Ranked)
                Add(hit.Sequence, hit.Path, hit);
            var lunar=SearchPerf.Now;
            Polish(token);
            Perf.Moon=SearchPerf.Now-lunar;
            Perf.Third=SearchPerf.Now-stage;
            Message = $"{Results.Count}/{report.Tried} {MgaLoc.T("sequências")}" + (report.Truncated ? MgaLoc.T(" (parcial)") : "") + (Results.Count == 0 ? " " + report.RejectedRoutes.FirstOrDefault() : "");
        }
    }
}
