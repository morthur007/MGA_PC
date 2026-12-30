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
    internal sealed partial class PlanningJob
    {
        internal Hierarchy Tree = null;
        internal BodySnapshot[] Catalog, Via;
        internal BodySnapshot From, To;
        internal StateVector? Vessel;
        internal string Name, Parent;
        internal int Legs, Milliseconds;
        internal bool Dsm, Multi, Capture, Grid;
        internal double? Apo;
        internal int Unoriented;
        internal double Inclination = -1;
        internal double Parking = 0, FixedCircle = 0;
        internal double Start, Width, Budget, Margin;
        internal Porkchop Map;
        internal List<Result> Results = new List<Result>();
        internal string Message;
        internal int Found;
        internal OrderedSearch Ordered;
        internal int? WinningSeed;
        internal string Rejection;
        internal string OrderMetrics => Ordered == null ? "" :
            FormattableString.Invariant($" ordered=true rounds={Ordered.Rounds} windowS={Ordered.Searched:R} firstMs={Ordered.FirstSolutionMs:F2} seed={WinningSeed?.ToString() ?? "-"} rejection={Rejection}");
        internal bool AutomaticBudget = false;
        internal ReturnQueue Returns;
        internal bool AutoMargin = false;
        internal bool PreviewMoon = true;
        internal int EncounterLimit = 6;
        internal int Workers=WorkerPolicy.Count(0,1,WorkerPolicy.Available);
        internal bool BackgroundPriority=false;
        internal SearchPerf Perf = new SearchPerf();
        internal string Metrics => Perf.Line(To.Name, Legs-1, Workers, Results.Count) + OrderMetrics +
            (Returns == null ? "" : $" returns={Returns.Checked}/{Returns.Total} completed={Returns.Completed} added={Returns.Added} availableMs={Returns.AvailableMs}");
        internal string SetOrder(IList<string> names, bool automatic)
        {
            Ordered = null;
            if (names.Count > OrderedSearch.MaxFlybys || names.Count + 1 > Legs)
                return MgaLoc.Format("Sequência com {0} flybys. Limite atual: {1}.", names.Count,
                    Math.Min(OrderedSearch.MaxFlybys, Legs - 1));
            bool repeated = false;
            var sequence = new BodySnapshot[names.Count + 2];
            sequence[0] = From;
            for (int i = 1; i < sequence.Length; i++)
            {
                string name = i == sequence.Length - 1 ? To.Name : names[i-1];
                var body = Catalog.FirstOrDefault(b => b.Name == name);
                if (body == null)
                    return MgaLoc.Format("Corpo indisponível: {0}. Revise a sequência.", name);
                if (sequence[i-1].Name == name)
                {
                    if (i == 1 || i == sequence.Length-1 || repeated)
                        return MgaLoc.T("Use apenas um par repetido entre os flybys, sem repetir a partida ou a chegada em seguida.");
                    repeated = true;
                }
                sequence[i] = body;
            }
            Ordered = new OrderedSearch(sequence, automatic);
            return null;
        }

        internal static string PatchWarning(int count, int limit) =>
            MgaLoc.Format("A sequência requer {0} encontros (limite {1}). A busca continua. Confira os trechos antes de aplicar.", count, limit);

        internal string OrderFailure()
        {
            string Leg(int i) => MgaLoc.Format("Perna {0}: {1} → {2}. ", i,
                Ordered.Sequence[i-1].Name, Ordered.Sequence[i].Name);
            if (Ordered.FailedLeg > 0)
                return Leg(Ordered.FailedLeg) + (Ordered.Failure == "budget"
                    ? MgaLoc.T("A duração mínima acumulada excede o voo máximo. Aumente o limite.")
                    : MgaLoc.T("Sem espaço para um periastro seguro. Confira a margem ou troque o corpo."));
            if (Rejection == "timeout" || Rejection == null)
                return MgaLoc.T("O tempo de busca acabou sem solução. Aumente o tempo ou a janela.");
            var parts = Rejection.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[1], out int leg) && leg > 0 && leg < Ordered.Sequence.Length)
            {
                if (parts[0] == "turn")
                    return Leg(leg) + MgaLoc.T("O desvio no flyby excedeu os limites testados. Tente outro corpo ou outra janela.");
                if (parts[0] == "transfer")
                    return Leg(leg) + MgaLoc.T("A transferência não fechou. Amplie a janela ou revise os corpos.");
                if (parts[0] == "duration")
                    return Leg(leg) + MgaLoc.T("Os candidatos excederam o voo máximo. Aumente o limite.");
            }
            if (Rejection == "parking")
                return Leg(1) + MgaLoc.T("A órbita inicial não permitiu a saída testada. Revise a partida.");
            if (Rejection == "Gate B")
                return MgaLoc.T("Nenhum candidato satisfez os limites orbitais e de tempo. Amplie a janela ou revise os flybys.");
            if (Rejection.EndsWith(" ejection window", StringComparison.Ordinal))
                return Leg(1) + MgaLoc.T("Não foi possível sincronizar a partida. Amplie a janela.");
            if (Rejection.EndsWith(" periapsis", StringComparison.Ordinal))
                return MgaLoc.T("Nenhum periastro viável no refino. Confira as margens de passagem.");
            for (int i = 1; i < Ordered.Sequence.Length; i++)
                if (Rejection.EndsWith(" " + Ordered.Sequence[i].Name, StringComparison.Ordinal))
                    return MgaLoc.Format("Falha no encontro com {0}. Revise a sequência ou a janela.", Ordered.Sequence[i].Name);
            return MgaLoc.T("O refino não confirmou os encontros. Amplie a janela ou revise a sequência.");
        }

        internal void Polish(CancellationToken token, int first = 0)
        {
            if (!PreviewMoon || !Capture || Tree == null || !Vessel.HasValue)
                return;
            var children = Tree.Children(To.Name);
            if (!children.Any(LunarPolicy.Massive))
                return;
            var eligible = children.Count(LunarPolicy.Massive);
            void EvaluateMoon(int index)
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
                if (p.plane.Active() && choices.Count > 0)
                {
                    p.brakeOptions = choices.ToArray();
                    int removed = choices.RemoveAll(x => {
                        try { p.Choose(x.Moon); return false; }
                        catch (InvalidOperationException) { return true; }
                    });
                    if (removed > 0)
                        row.BrakeDiagnostic = MgaLoc.Format("{0} opção(ões) de freio incompatível(is) com a inclinação após a lua. Captura direta disponível.",removed);
                }
                p.brakeOptions = choices.OrderByDescending(x => p.ArrivalSaving(x)).ToArray();
                var best = p.brakeOptions.FirstOrDefault();
                if (best != null && p.ArrivalSaving(best) > 1)
                    row.Plan = p.Choose(best.Moon);
            }
            if(Workers==1){
                for(int i=first;i<Results.Count;i++)EvaluateMoon(i);
            }else Parallel.For(first,Results.Count,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=Workers},EvaluateMoon);
        }
        internal sealed class Result
        {
            public BodySnapshot[] Bodies;
            internal Result Copy() => (Result)MemberwiseClone();
            public Trajectory Path;
            public FlightPlan Plan;
            public CaptureMetrics Preview;
            public double ParkingExtra;
            public string BrakeDiagnostic;
            public SecondaryMoonEncounter[] Risks;
        }
        internal void Add(BodySnapshot[] b, Trajectory t, RouteHit hit = null)
        {
            var p = Vessel.HasValue ? FlightPlan.Build(b, t, Name, Parent) : null;
            if (p != null)
            {
                p.altitudes = b.Select(Height).ToArray();
                p.captureApo = Apo ?? 0;
                p.parkingRadius = Parking;
                p.arrivalMu = To.Mu;
                if (Parking > 0) p = p.Choose(null);
                if (Inclination >= 0 && !ArrivalPlane.Configure(p,To.CentralMu,Inclination))
                { Unoriented++; return; }
                p.seed = hit?.Times;
                if (p.resonantPair > 0) p.returnSeed = hit.Seed;
                p.secondaryMoonEncounters = hit?.SecondaryMoonEncounters.ToArray() ?? (Tree == null ? null : LunarPolicy.Scan(b, t, Tree, default).ToArray());
            }
            Results.Add(new Result { ParkingExtra = Parking > 0 ? Arrival.Remaining(To.Mu, To.Radius + Height(To), Parking, Parking) : 0, Bodies = b, Path = t, Plan = p, Preview = hit?.CaptureAssist, Risks = hit?.SecondaryMoonEncounters.ToArray() });
        }
        internal double Height(BodySnapshot b) => b==To && FixedCircle>0 ? FixedCircle-b.Radius :
            PeriapsisSafety.PlannedAltitude(b,AutoMargin ? Arrival.Margin(b) : Margin);
        MgaProblem Direct() => new MgaProblem(new[] { From, To }, Budget, altitudeMeters: new[] { Height(From), Height(To) }, capture: Capture, vessel: Vessel, apoapsis: Apo, t0: Start, launchWindow: Width);
        internal void Run(CancellationToken token, int cell = -1)
        {
            Returns = null;
            Unoriented = 0;
            Results.Clear();
            Found = 0;
            WinningSeed = null;
            Rejection = null;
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
            long started = SearchPerf.Now;
            var report = RouteSearcher.Run(From, To, Via, Catalog, Height, maxLegs: Legs, maxSequences: 32+Math.Max(0,Legs-3)*6, budget: Budget, milliseconds: Milliseconds, vessel: Vessel,
                capture: Capture, token: token, apoapsis: Apo, seeds: Multi ? new[] { 42, 43, 44, 45 } : new[] { 42 }, dsmMask: Dsm ? -1 : 0, t0: Start, launchWindow: Width, hierarchy: Tree, workers: Workers, perf: Perf,
                progress: hit => Interlocked.Increment(ref Found), ordered: Ordered);
            WinningSeed = report.Ranked.FirstOrDefault()?.Seed;
            Rejection = report.RejectedRoutes.FirstOrDefault();
            Perf.Stage=3;
            var stage=SearchPerf.Now;
            foreach (var hit in report.Ranked)
                Add(hit.Sequence, hit.Path, hit);
            var lunar=SearchPerf.Now;
            Polish(token);
            Perf.Moon=SearchPerf.Now-lunar;
            Perf.Third=SearchPerf.Now-stage;
            if (Ordered == null && Legs >= 3)
            {
                int first = Results.Count;
                Returns = new ReturnQueue();
                int remaining = Milliseconds - (int)Math.Ceiling(SearchPerf.Ms(SearchPerf.Now - started));
                // Keep time for the new routes' lunar solves. Never interrupt a
                // selected brake or take time away from the original search.
                if (PreviewMoon && Capture && Vessel.HasValue && Tree != null && Tree.Children(To.Name).Any(LunarPolicy.Massive))
                    remaining -= Math.Min(Math.Max(0, remaining / 4), Math.Max(500, (int)Math.Ceiling(SearchPerf.Ms(Perf.Moon))));
                foreach (var hit in Returns.Run(From, To, Via, Legs, Workers, remaining, token,
                    (order, ms) => RouteSearcher.Run(From, To, Via, Catalog, Height, maxLegs: Legs,
                        budget: AutomaticBudget ? order.Budget : Budget, milliseconds: ms, vessel: Vessel,
                        capture: Capture, token: token, apoapsis: Apo, t0: Start, launchWindow: Width,
                        hierarchy: Tree, ordered: order)))
                {
                    Add(hit.Sequence, hit.Path, hit);
                    Interlocked.Increment(ref Found);
                }
                lunar = SearchPerf.Now;
                Polish(token, first);
                var extraMoon = SearchPerf.Now - lunar;
                Perf.Moon += extraMoon;
                Perf.Third += extraMoon;
            }
            Message = $"{Results.Count}/{report.Tried + (Returns?.Total ?? 0)} {MgaLoc.T("sequências")}" + (report.Truncated ? MgaLoc.T(" (parcial)") : "") + (Results.Count == 0 ? " " + report.RejectedRoutes.FirstOrDefault() : "");
        }
    }
}
