// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Globalization;
using System.IO;
using UnityEngine;
using static UnityEngine.GUILayout;
using static MGA_PC.KSP.Human;

namespace MGA_PC.KSP
{
    internal sealed partial class NodeChain
    {
        // Presentation reads only. Never adopt a node based on UT alone.
        internal FlightPlan Tracked => source;
        internal bool Failed => blocked;
        internal bool Recognized(ManeuverNode node, out FlightNode step)
        {
            step = null;
            int i = owned.FindIndex(n => ReferenceEquals(n, node));
            if (node == null || i < 0 || i >= components.Count || scheduled == null || i >= scheduled.Length ||
                Math.Abs(node.UT - scheduled[i].ut) > .001 || (node.DeltaV - components[i]).magnitude > 1e-5)
                return false;
            step = scheduled[i];
            return true;
        }
    }
    public sealed partial class FlightHarness
    {
        string[] timeline = Array.Empty<string>();
        string countdown = "", activeTitle = "", burnHint = "", chainText = "", quote = "", quotedBudget = "";
        double needed, quoteUntil;
        bool canAdjust, recognizedAll;

        void ValidateRestored()
        {
            if (!layoutAvailable || nodes.Tracked == null)
            {
                notice = MgaLoc.T("Abra a nave do plano salvo e tente novamente.");
                failure = true;
                Debug.LogWarning("[MGA_PC] validate_restored skipped reason=no_tracked_plan");
                return;
            }
            double now = Planetarium.GetUniversalTime();
            var stage = RefreshStage(now, true);
            bool anyUnrecognized = layoutShip.patchedConicSolver.maneuverNodes.Any(n => n != null && n.UT > now && !nodes.IsProbe(n) && !nodes.Recognized(n, out _));
            Debug.Log(FormattableString.Invariant($"[MGA_PC] validate_restored unrecognized={anyUnrecognized} {stage?.Summary ?? "stage=none"}"));
            review = false;
            view.Invalidate();
            if (!string.IsNullOrEmpty(nodes.Incomplete))
            {
                failure=true;
                notice=nodes.Incomplete;
            }
            else if (stage != null && stage.NeedsReplan)
            {
                failure = true;
                notice = stage.Stage == FlightStage.MissedEjection ? ReviewPolicy.Missed : MgaLoc.T("Fora da rota planejada. Replaneje a partir da órbita atual.");
            }
            else if (anyUnrecognized || (stage != null && stage.ResidualOrEditedNodes))
            {
                failure = false;
                notice = MgaLoc.T("Plano restaurado com nós alterados ou ausentes. Use Re-sincronizar / TCM para reconstruir.");
            }
            else
            {
                failure = false;
                notice = MgaLoc.T("Plano salvo conferido com a nave ativa.");
            }
            GoTab(2);
        }
        // Keep the original seconds untouched until the player actually edits the field.
        string budgetDays;
        bool invalidBudget;
        void BudgetField()
        {
            if (budgetDays == null)
            {
                budgetDays = calendar.Days(budget);
                invalidBudget = budgetDays == null;
                if (invalidBudget) budgetDays = budget;
            }
            string before = budgetDays;
            Field(MgaLoc.T("Voo máximo (dias)"), ref budgetDays);
            if (before == budgetDays) return;
            string seconds = calendar.Seconds(budgetDays);
            invalidBudget = seconds == null;
            if (!invalidBudget) budget = seconds;
        }

        string arrivalReadout;
        bool arrivalMiss;
        void ReadAltitude(FlightPlan p)
        {
            var e = p.encounters.Last();
            var brake = p.Brake;
            double goal = p.CircleRadius > 0 ? p.CircleRadius : brake?.Pe ?? e.pe;
            double since = brake?.MoonPeUT ?? p.boundaries[p.boundaries.Length-2].ut;
            var orbit = NodeChain.Current(layoutShip.patchedConicSolver.flightPlan)
                .LastOrDefault(o=>o.referenceBody?.bodyName==e.body && o.StartUT>since &&
                    (p.CircleRadius<=0 || o.StartUT >= (brake?.PeUT ?? p.departure.epochs.Last())-5));
            if (orbit == null) return;
            double altitude = goal-orbit.referenceBody.Radius, delta = orbit.PeR-goal;
            arrivalMiss = !(Math.Abs(delta)<=TcmCheck.ArrivalTolerance(altitude));
            arrivalReadout = MgaLoc.Format("Altitude de Pe • desejada {0:F3} km • obtida {1:F3} km • desvio {2:F3} km",
                altitude/1000,(altitude+delta)/1000,delta/1000);
            if (arrivalMiss) arrivalReadout += MgaLoc.T(" • Fora da tolerância. Confira a órbita.");
        }

        void ReadFlight(double now)
        {
            timeline = Array.Empty<string>();
            activeTitle = "";
            chainText = "";
            countdown = "";
            burnHint = "";
            canAdjust = Flow.ShowFlight(review) && layoutAvailable && plan != null && (nodes.Active(plan) || plan.departure?.sequence?.Length >= 2) && plan.boundaries?.Length > 0;
            arrivalReadout = null;
            if (!layoutAvailable)
                return;
            if (canAdjust && plan.encounters?.Length>0 && plan.boundaries.Length>=2 && layoutShip.patchedConicSolver!=null) ReadAltitude(plan);
            var list = layoutShip.patchedConicSolver.maneuverNodes?.Where(n=>!nodes.IsProbe(n)).ToList();
            if (list == null)
                return;
            if (plan != null)
            {
                var st = RefreshStage(now, false);
                stageLabel = st == null ? "" : FormatStageBadge(st);
            }
            else
                stageLabel = "";
            var active = list.Where(n => n != null && n.UT > now).OrderBy(n => n.UT).ToArray();
            recognizedAll = list.All(n => n != null && nodes.Recognized(n, out _));
            if (plan != null && tab == 1)
            {
                var lines = new System.Collections.Generic.List<string>();
                int leg = 0;
                foreach (var n in plan.nodes)
                {
                    bool applied = false;
                    var actual = n;
                    foreach (var node in active)
                        if (nodes.Active(plan) && nodes.Recognized(node, out var step) && step.kind == n.kind && step.body == n.body &&
                            (n.kind == "Circularize" || n.kind == "Capture" || n.kind == "Ejection" || Math.Abs(n.ut - step.ut) < .001))
                        {
                            actual = step;
                            applied = true;
                            break;
                        }
                    double pe = double.NaN;
                    if (n.kind == "Ejection")
                        pe = EjectionPlan.Read(plan.departure.position).Norm;
                    if (n.kind == "Capture" || n.kind == "Flyby")
                    {
                        leg = Array.FindIndex(plan.departure.epochs, t => Math.Abs(t - n.ut) < .001);
                        if (leg > 0 && leg <= plan.encounters.Length)
                            pe = plan.encounters[leg - 1].pe;
                    }
                    if (n.kind == "Capture" && plan.Brake != null)
                        pe = plan.Brake.Pe;
                    if (n.kind == "Circularize") pe = plan.CircleRadius;
                    string name = NodeName(n.kind,n.body,plan.selectedMoon,leg);
                    lines.Add(name + "    " + (n.kind=="Flyby" ? Speed(EjectionPlan.Read(actual.burn).Norm) : TotalSpeed(EjectionPlan.Read(actual.burn).Norm)) + " m/s" + (applied ? MgaLoc.T("    ✓ aplicado") : "") +
                        "\n" + calendar.Date(actual.ut) + (double.IsNaN(pe) ? "" : "    Pe alt. " + Alt(pe, Radius(n.body))));
                    if (n.kind == "MoonAim" && plan.Brake != null)
                    {
                        var b = plan.Brake;
                        lines.Add(MgaLoc.T("Freio ") + b.Moon + MgaLoc.T(" • balístico, sem nó • ") + calendar.Date(b.MoonPeUT) + " • Pe alt. " + Number(b.MoonPeAlt / 1000) + " km");
                        if (b.Ballistic && !plan.nodes.Any(x => x.kind == "Capture"))
                            lines.Add(MgaLoc.T("Captura balística em ") + b.Planet + " • " + calendar.Date(b.PeUT));
                    }
                }
                timeline = lines.ToArray();
            }
            var lunar = nodes.Tracked?.Brake;
            if (tab == 2 && lunar != null && now >= lunar.AimUT && now < lunar.MoonPeUT && (active.Length == 0 || active[0].UT > lunar.MoonPeUT))
            {
                activeTitle = MgaLoc.T("Freio ") + lunar.Moon + MgaLoc.T(" • passagem balística");
                countdown = "T− " + calendar.Duration(lunar.MoonPeUT - now);
                burnHint = MgaLoc.T("Sem queima na lua. Confira a altitude de passagem.");
                chainText = lunar.Ballistic && !nodes.Tracked.nodes.Any(x => x.kind == "Capture") ? MgaLoc.T("Captura balística prevista") : MgaLoc.T("Próxima queima no periastro de ") + lunar.Planet;
                return;
            }
            if (tab != 2 || active.Length == 0)
                return;
            var first = active[0];
            bool known = nodes.Recognized(first, out var next);
            var steps = nodes.Schedule;
            int elapsed = steps?.Count(n => n.ut <= now) ?? 0;
            chainText = known ? MgaLoc.T("Etapa ") + (1 + steps.Count(n => n.ut < first.UT)) + "/" + steps.Length + "   •   " + elapsed + MgaLoc.T(" passadas   •   ") + (active.Length - 1) + MgaLoc.T(" seguintes   •   rastreado") : MgaLoc.T("Nó externo ou editado • confira no mapa");
            double speed = first.DeltaV.magnitude;
            activeTitle = (known ? NodeName(next.kind,next.body,plan?.selectedMoon) : MgaLoc.T("Manobra")) + "    " + (known && next.kind=="Flyby" ? Speed(speed) : TotalSpeed(speed)) + " m/s";
            countdown = "T− " + calendar.Duration(first.UT - now);
            if (known && next.kind=="Flyby" && speed==0)
            {
                burnHint=MgaLoc.T("Passagem balística. Confira o próximo encontro no mapa.");
                return;
            }
            double duration = NodeChain.Duration(layoutShip, speed);
            if (!MathCompat.IsFinite(duration) || duration <= 0)
            {
                burnHint = MgaLoc.T("Ative um motor para estimar o início da queima.");
                return;
            }
            burnHint = MgaLoc.T("Iniciar queima (ref.) ") + calendar.Date(first.UT - duration / 2, true) +
                " • " + Number(duration) + " s";
            if (known && next.kind == "Ejection" && LongBurn(duration, layoutShip.orbit.period))
                burnHint += MgaLoc.T(" • Queima longa. Considere uma TCM após o escape.");
        }
        string FinalError(FlightPlan p)
        {
            if (p.encounters == null || p.encounters.Length == 0)
                return "";
            if (p.CircleRadius > 0)
            {
                var final = Ship.patchedConicSolver.maneuverNodes.LastOrDefault(n=>!nodes.IsProbe(n))?.nextPatch;
                if (final?.referenceBody?.bodyName == p.encounters.Last().body)
                    return MgaLoc.T(" • Erro de Pe em ") + final.referenceBody.bodyName + " " + Human.Error(final.PeR - p.CircleRadius);
                return MgaLoc.T(" • chegada fora dos trechos visíveis");
            }
            int j = 0;
            foreach (var o in Ship.patchedConicSolver.flightPlan)
            {
                var e = p.encounters[j];
                if (o?.referenceBody == null || o.StartUT <= p.departure.exitUT || o.referenceBody.bodyName != e.body ||
                    o.patchStartTransition == Orbit.PatchTransitionType.MANEUVER)
                    continue;
                if (++j == p.encounters.Length)
                    return MgaLoc.T(" • Erro de Pe em ") + e.body + " " + Human.Error(o.PeR - e.pe);
            }
            return MgaLoc.T(" • chegada fora dos trechos visíveis");
        }
        void ReportAction(FlightPlan p)
        {
            InvalidateCards();
            ResetActions();
            review = false;
            if (Ship == null || !nodes.Active(p))
                return;
            var solver = Ship.patchedConicSolver;
            int n = solver.maneuverNodes.Count(m => nodes.Recognized(m, out _));
            if (MgaLoc.Secondary(nodes.Status) && !adjusting)
            {
                var moon = solver.flightPlan.FirstOrDefault(o => o?.referenceBody != null && o.StartUT > p.departure.ut && (nodes.Status.Contains("SOI secundária " + o.referenceBody.bodyName + " UT=") || nodes.Status.Contains("Secondary SOI " + o.referenceBody.bodyName + " UT=")) &&
                    o.referenceBody.bodyName != p.departure.parent && !p.departure.sequence.Contains(o.referenceBody.bodyName));
                moonBlock = moon == null ? MgaLoc.T("Lua no caminho. Confira a passagem no diagnóstico.") : MgaLoc.T("Lua no caminho • ") + moon.referenceBody.bodyName +
                    " • Pe alt. " + Alt(moon.PeR, moon.referenceBody.Radius) + " • UT " + Json.Number(moon.StartUT);
                Ux("ui_apply_blocked_moon");
                GoTab(1);
                return;
            }
            if(nodes.Status.Contains("[COLISÃO"))
            {
                failure=true;
                notice=MgaLoc.Detail(nodes.Status.Substring(nodes.Status.IndexOf("[COLISÃO",StringComparison.Ordinal)).Split('|')[0]);
                GoTab(1);
                return;
            }
            if (nodes.Failed || (!adjusting && (n == 0 || full && n != nodes.Schedule.Length)))
            {
                failure = true;
                notice = nodes.Drifted ? MgaLoc.T("Órbita mudou entre nós. Use warp orbital e reaplique a cadeia.") : MgaLoc.T("Cadeia incompleta. Confira as manobras e o limite de encontros.");
                if (p.resonantPair > 0 && nodes.Failed)
                    notice += " " + nodes.Status.Split('|').Last().Trim();
                GoTab(1);
                return;
            }
            if (adjusting)
            {
                if (lastReconcile != null)
                {
                    if (lastReconcile.TcmApplied)
                        Ux("ui_tcm_applied");
                    var text = MgaLoc.T("Reconciliação concluída • ") + lastReconcile.NodesUpdated + MgaLoc.T(" nós atualizados");
                    if (lastReconcile.TcmApplied)
                        text += MgaLoc.T(" • TCM ") + (lastReconcile.TcmDv < 1 ? Speed(lastReconcile.TcmDv) : TotalSpeed(lastReconcile.TcmDv)) + " m/s";
                    else if (lastReconcile.OnTarget)
                        text += MgaLoc.T(" • no alvo");
                    if (!string.IsNullOrEmpty(lastReconcile.Warning))
                    {
                        failure = false;
                        text += " • " + lastReconcile.Warning;
                    }
                    notice = text;
                }
                else
                {
                    bool updated = nodes.Status.Contains("TCM " + p.departure.parent + " UT=") && nodes.Status.Contains("Δajuste=");
                    if (updated)
                        Ux("ui_tcm_applied");
                    notice = updated ? MgaLoc.T("Correção aplicada. Confira o próximo nó.") : nodes.Status.Contains("Sem patch") ? MgaLoc.T("Encontro ainda invisível. Reveja os trechos no mapa.") : MgaLoc.T("Revisão concluída sem nova TCM. Confira os próximos nós.");
                }
            }
            else
            {
                notice = n + (n == 1 ? MgaLoc.T(" nó aplicado") : MgaLoc.T(" nós aplicados")) + (full ? FinalError(p) : "");
                if (full && p.Brake != null)
                {
                    try { moonError = LunarFlight.Verify(p.Brake, solver.flightPlan, p.CircleRadius, p.plane); }
                    catch (Exception ex) { MoonFailure(ex.Message); return; }
                    notice = n + MgaLoc.T(" nós aplicados • Freio ") + p.selectedMoon + MgaLoc.T(" • erro de Pe ") + Human.Error(moonError);
                    Ux("ui_apply_moon_ok", "moon=" + p.selectedMoon);
                }
                Ux("ui_apply_ok", "nodes=" + n);
            }
            GoTab(Flow.After(true, false));
        }
        void Fly()
        {
            if (!Flow.ShowFlight(review)) return;
            if (activeTitle.Length == 0)
                Label(canAdjust ? MgaLoc.T("Sem nó futuro. Calcule uma correção para o próximo encontro.") : MgaLoc.T("Nenhum nó ativo. Escolha e aplique uma rota."));
            else
            {
                BeginVertical(theme.Card);
                GUILayout.Label(activeTitle,theme.Heading);
                GUILayout.Label(countdown,theme.Clock);
                GUILayout.Label(burnHint,theme.Caption);
                GUILayout.Label(chainText,theme.Body);
                GUILayout.Label(flyBadge,theme.Caption);
                EndVertical();
            }
            if (!canAdjust)
                return;
            if (arrivalReadout != null) Tint(arrivalReadout,arrivalMiss ? Amber : Plain);
            if (stageLabel.Length > 0)
                Tint(stageLabel, currentStage != null && currentStage.NeedsReplan ? Red : currentStage != null && currentStage.ResidualOrEditedNodes ? Amber : Plain);
            if (plan != null && plan.plane.Active() && Ship?.orbit?.referenceBody?.bodyName == plan.departure.sequence.Last()
                && Planetarium.GetUniversalTime() >= plan.boundaries.Last().ut - 60)
            {
                double actual=Ship.orbit.inclination;
                Tint(MgaLoc.Format("Inclinação desejada {0:F2}° • obtida {1:F2}° • desvio {2:F2}°",plan.plane.requested,actual,actual-plan.plane.requested),
                    plan.plane.OnTarget(actual) ? Plain : Amber);
            }
            if(nodes.Schedule != null && nodes.Schedule.Length>0)
            {
                BeginVertical(theme.Card);
                for(int i=0;i<scheduleLabels.Length;i++)
                    GUILayout.Label(scheduleLabels[i],i<nextIndex?theme.Caption:i==nextIndex?theme.Heading:theme.Body);
                EndVertical();
            }
            if (block.Length > 0 && plan.departure.ut > currentSecond)
                Tint(block, Amber);
            else if (warning.Length > 0)
                Tint(warning, Amber);
            Daily();
            if (quoteVisible)
            {
                Tint(quote, quote==ReviewPolicy.Missed ? Red : needed > 0 || !confirmVisible ? Amber : Green);
                if (needed == 0 && confirmVisible)
                    Label(MgaLoc.T("A confirmação recalcula o próximo trecho antes de alterar os nós."));
                Link(MgaLoc.T("Voltar a Planejar"), () => GoTab(0));
            }
        }
        void FlyFooter()
        {
            if (review)
            {
                Link(MgaLoc.T("Rever plano salvo"), () => scroll = Vector2.zero);
                return;
            }
            if (!canAdjust)
            {
                Primary(plan != null ? MgaLoc.T("Inspecionar plano") : MgaLoc.T("Voltar a Planejar"), () => GoTab(plan == null ? 0 : 1));
                return;
            }
            if (block.Length > 0 && plan.departure.ut > currentSecond)
            {
                Link(MgaLoc.T("Verificar órbita"), () => view.Invalidate());
                return;
            }
            if (quoteVisible && quote == ReviewPolicy.Missed)
            {
                Primary(MgaLoc.T("Replanejar"), () => GoTab(0));
                return;
            }
            if (needed > 0 && quoteVisible)
            {
                Primary(MgaLoc.T("Ajustar para ") + Number(needed, "#,0.##") + " m/s", () =>
                {
                    maxTcm = needed.ToString("R", CultureInfo.InvariantCulture);
                    PreviewCorrection();
                });
                return;
            }
            if (confirmVisible)
                Primary(reviewed == ReviewAction.Rebuild ? MgaLoc.T("Confirmar reconstrução") : MgaLoc.T("Confirmar ajuste"), () =>
                {
                    if (confirmAdjustment == plan && quotedBudget == maxTcm && Planetarium.GetUniversalTime() < quoteUntil)
                    {
                        bool rebuild = reviewed == ReviewAction.Rebuild;
                        Debug.Log(FormattableString.Invariant($"[MGA_PC] resync confirmed rebuild={rebuild} {currentStage?.Summary ?? "stage=none"} maxTcm={maxTcm}"));
                        Request(!rebuild, rebuild);
                        ResetActions();
                    }
                    else
                    {
                        Debug.LogWarning("[MGA_PC] resync confirm expired or changed; refreshing preview");
                        PreviewCorrection();
                    }
                });
            else
                Primary(MgaLoc.T("Re-sincronizar / TCM"), PreviewCorrection);
        }
        static string FormatStageBadge(StageReport s)
        {
            string info = MgaLoc.T("Estágio detectado • ");
            if (s.Stage == FlightStage.TargetSoi)
                info += MgaLoc.T("Dentro da SOI de ") + s.Body + (s.Phase == "awaiting_circularization" ? MgaLoc.T(" • aguardando circularização") : s.Phase == "complete" ? MgaLoc.T(" • missão concluída") : s.Phase == "outbound" ? MgaLoc.T(" • saída de captura perdida") : "");
            else if (s.Stage == FlightStage.FlybySoi)
                info += MgaLoc.T("Dentro da SOI de ") + s.Body + " (" + s.Phase + ")";
            else if (s.Stage == FlightStage.Transfer)
                info += MgaLoc.T("Perna ") + s.LegIndex + ": " + s.Body + " → " + s.ExpectedBody + " (" + s.Phase + ")";
            else
                info += s.Stage + " (" + s.Body + " • " + s.Phase + ")";
            if (s.ResidualOrEditedNodes)
                info += " • " + MgaLoc.T("Nós alterados/residuais detectados (ex.: MechJeb2).");
            return info;
        }
        ReviewAction ReviewNow(double now)
        {
            var v = Ship;
            if (v?.orbit == null || v.mainBody == null || v.patchedConicSolver?.maneuverNodes == null)
                throw new InvalidOperationException("Aguarde a órbita da nave.");
            return ReviewPolicy.Decide(plan.departure, now, v.patchedConicSolver.maneuverNodes.Count(n=>!nodes.IsProbe(n)),
                v.mainBody.bodyName, v.orbit.eccentricity < 1 ? v.orbit.ApR : -1, v.mainBody.sphereOfInfluence);
        }
        ReviewAction reviewed;
        void PreviewCorrection()
        {
            if (Busy || !canAdjust || Ship != layoutShip || plan == null)
            {
                Debug.LogWarning(FormattableString.Invariant($"[MGA_PC] tcm_preview skipped busy={Busy} canAdjust={canAdjust} sameShip={Ship == layoutShip} hasPlan={plan != null}"));
                if (!canAdjust && plan != null && layoutAvailable)
                    notice = MgaLoc.T("Abra a nave do plano salvo e tente novamente.");
                return;
            }
            Ux("ui_tcm_requested");
            ResetActions();
            failure = false;
            notice = "";
            quotedBudget = maxTcm;
            var now = Planetarium.GetUniversalTime();
            var stage = RefreshStage(now, true);
            reviewed = ReviewNow(now);
            Debug.Log(FormattableString.Invariant($"[MGA_PC] tcm_preview {stage?.Summary ?? "stage=none"} reviewed={reviewed} live={Ship.patchedConicSolver.maneuverNodes.Count} maxTcm={maxTcm} floorTcm={floorTcm}"));
            if (stage != null && stage.NeedsReplan)
            {
                quote = stage.Stage == FlightStage.MissedEjection ? ReviewPolicy.Missed : MgaLoc.T("Fora da rota planejada. Replaneje a partir da órbita atual.");
                Debug.LogWarning("[MGA_PC] tcm_preview needs_replan " + stage.Summary);
                return;
            }
            if (stage != null && stage.Stage == FlightStage.PreEjection)
            {
                if (Ship.patchedConicSolver.maneuverNodes.Count(n=>!nodes.IsProbe(n)) == 0)
                {
                    reviewed = ReviewAction.Rebuild;
                    quote = MgaLoc.T("Não há nós no mapa. Recriar a cadeia completa antes da ejeção?");
                }
                else
                {
                    reviewed = ReviewAction.Refit;
                    quote = stage.Body + MgaLoc.T(" pré-ejeção: recalcular partida e reconstruir nós a partir da órbita atual?");
                }
                confirmAdjustment = plan;
                quoteUntil = now + 120;
                return;
            }
            if (stage != null && (stage.Stage == FlightStage.TargetSoi || stage.Stage == FlightStage.FlybySoi))
            {
                reviewed = ReviewAction.AdjustFlight;
                quote = MgaLoc.T("Aguardando próxima etapa no corpo atual.");
                confirmAdjustment = plan;
                quoteUntil = now + 120;
                return;
            }
            int activeLeg = Math.Max(1, stage != null ? stage.LegIndex : 1);
            var entry = plan.boundaries.FirstOrDefault(b => b.side == "entry" && b.leg >= activeLeg && plan.departure.epochs[b.leg] > now + 30);
            if (entry == null)
            {
                quote = MgaLoc.T("Sem encontro futuro. Escolha uma nova rota.");
                Debug.LogWarning("[MGA_PC] tcm_preview no_future_encounter activeLeg=" + activeLeg);
                return;
            }
            var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == entry.leg);
            var solver = Ship.patchedConicSolver;
            double encounter = plan.departure.epochs[entry.leg];
            var target = bodies.Single(b => b.bodyName == entry.body);
            var live = NodeChain.Current(solver.flightPlan).FirstOrDefault(o => o?.referenceBody == target && o.StartUT > exit.ut && o.StartUT < encounter && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
            double targetPe = plan.encounters[entry.leg - 1].pe;
            double safePe = Search.PeriapsisSafety.ComputeSafePeriapsisRadius(KspBodySnapshot.Capture(target, now));
            if (live != null && NodeChain.MatchesPlane(plan,entry.leg,live) && TcmCheck.IsOnTarget(live.PeR, targetPe, safePe, target.Radius, out double missM,entry.leg==plan.encounters.Length))
            {
                quote = MgaLoc.T("No alvo — nenhuma correção necessária.") + " " + entry.body + " ΔPe=" + Human.Error(missM);
                Debug.Log(FormattableString.Invariant($"[MGA_PC] tcm_preview on_target body={entry.body} actualPe={live.PeR:F1} targetPe={targetPe:F1} missM={missM:F1}"));
                confirmAdjustment = plan;
                quoteUntil = now + 120;
                return;
            }
            double end = Math.Min(entry.ut, live?.StartUT ?? entry.ut);
            var dsm = plan.nodes.LastOrDefault(n => n.kind == "DSM" && n.ut > exit.ut && n.ut < entry.ut);
            double begin = Math.Max(exit.ut, dsm == null ? exit.ut : dsm.ut + 1);
            bool existing = nodes.Schedule?.Any(n=>n.kind=="TCM" && n.ut>exit.ut && n.ut<entry.ut)==true;
            bool optional = TcmCheck.OptionalTrim("TCM",entry.leg==plan.encounters.Length,existing,live?.PeR,safePe);
            double min = Math.Max(Minimum(), Num(floorTcm)), limit = Num(maxTcm), cheapest = double.PositiveInfinity;
            bool avoidExitBoundary = stage != null && stage.Stage == FlightStage.EscapingOrigin;
            StateVector last = default;
            double chosenUT = 0;
            // Prefer the pre-TCM natural patch on this leg so an existing TCM doesn't distort previews.
            var targetSnapCheck = KspBodySnapshot.Capture(target, now);
            Vec3d? Evaluate(double ut)
            {
                var patch = solver.flightPlan.FirstOrDefault(o => o?.referenceBody != null && o.referenceBody.bodyName == plan.departure.parent &&
                    o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER && o.StartUT < ut &&
                    (o.EndUT >= ut || o.patchEndTransition == Orbit.PatchTransitionType.FINAL));
                if (patch == null)
                    patch = solver.flightPlan.LastOrDefault(o => o?.referenceBody != null && o.referenceBody.bodyName == plan.departure.parent && o.StartUT < ut &&
                        (o.EndUT >= ut || o.patchEndTransition == Orbit.PatchTransitionType.FINAL));
                if (patch == null && Ship.orbit.referenceBody.bodyName == plan.departure.parent && Ship.orbit.StartUT < ut &&
                    (Ship.orbit.EndUT >= ut || Ship.orbit.patchEndTransition == Orbit.PatchTransitionType.FINAL))
                    patch = Ship.orbit;
                if (patch == null)
                    return null;
                last = KspOrbitAdapter.At(patch, ut);
                chosenUT = ut;
                var dv = plan.IsReturn(entry.leg)
                    ? LiveTarget.AimReturn(last, patch.referenceBody.gravParameter, ut, entry, target.gravParameter, targetPe,plan)
                    : plan.plane.Aim(plan, last, patch.referenceBody.gravParameter, ut, entry, target.gravParameter, encounter);
                // Reject candidates that do not yield a finite safe encounter Pe (e.g., pe=NaN / reversed orbit).
                double? predPe = PreviewReadout.PredictedPe(targetSnapCheck, last, dv, ut, encounter);
                if (!predPe.HasValue || !MathCompat.IsFinite(predPe.Value) || predPe.Value < safePe)
                    return null;
                if (optional && !TcmCheck.ImprovesArrival(live.PeR,predPe.Value,targetPe,target.Radius,!NodeChain.MatchesPlane(plan,entry.leg,live)))
                    return null;
                if (dv.Norm >= min)
                    cheapest = Math.Min(cheapest, dv.Norm);
                return dv;
            }
            double EvalSens(double ut, Vec3d dv)
            {
                var targetSnap = KspBodySnapshot.Capture(target, ut);
                var unit = dv.Norm > 0 ? dv.Normalized() : new Vec3d(1, 0, 0);
                return TcmCheck.EstimateSensitivity(d =>
                {
                    var p = PreviewReadout.PredictedPe(targetSnap, last, dv + d * unit, ut, encounter);
                    return p.HasValue ? p.Value : double.NaN;
                });
            }
            bool ok = CourseCorrection.SelectBest(now, begin, end, limit, optional ? 0 : min, Evaluate, EvalSens, out var t, out var delta, out double sens, out bool belowMin, out var why, avoidExitBoundary);
            quotedBudget = maxTcm;
            if (optional && (belowMin || ok && (TcmCheck.SkipTrim(true,delta.Norm) || delta.Norm < min)))
            {
                quote = MgaLoc.T("Ajuste de chegada abaixo do mínimo. Confira a órbita.");
                confirmAdjustment = plan;
                quoteUntil = now + 120;
                return;
            }
            if (!ok && belowMin)
            {
                if (live==null || !(live.PeR>=safePe) || plan.resonantPair > 0 || plan.plane.Applies(entry.leg,plan))
                {
                    quote = live != null && !(live.PeR >= safePe)
                        ? MgaLoc.Format("Periastro inseguro no encontro {0} com {1}. Não execute a próxima queima. Revise a TCM.",entry.leg,entry.body)
                        : MgaLoc.T("Correção abaixo do mínimo. Confira o periastro e o limite de queima.");
                    return;
                }
                quote = MgaLoc.T("No alvo — nenhuma correção necessária.") + " " + entry.body + " (Δv < " + floorTcm + " m/s)";
                Debug.Log(FormattableString.Invariant($"[MGA_PC] tcm_preview below_floor_on_target body={entry.body} floorTcm={floorTcm}"));
                confirmAdjustment = plan;
                quoteUntil = now + 120;
                return;
            }
            if (!ok && MathCompat.IsFinite(cheapest) && cheapest > limit)
            {
                needed = Math.Ceiling(cheapest * 100) / 100;
                quote = MgaLoc.T("Acima do orçamento • menor opção calculada ") + Number(cheapest, "#,0.##") + MgaLoc.T(" m/s para ") + entry.body;
                Debug.Log(FormattableString.Invariant($"[MGA_PC] tcm_preview over_budget body={entry.body} cheapest={cheapest:F3} limit={limit:F3}"));
                return;
            }
            if (ok)
            {
                Evaluate(t);
                var targetSnap = KspBodySnapshot.Capture(target, t);
                double? pe = PreviewReadout.PredictedPe(targetSnap, last, delta, t, encounter);
                if (!pe.HasValue || !MathCompat.IsFinite(pe.Value))
                {
                    quote = MgaLoc.T("Fora da rota planejada. Replaneje a partir da órbita atual.");
                    Debug.LogWarning(FormattableString.Invariant($"[MGA_PC] tcm_preview rejected_nan_pe body={entry.body} UT={t:F1} dv={delta.Norm:G5}"));
                    return;
                }
                quote = "TCM " + (delta.Norm < 1 ? Speed(delta.Norm) : TotalSpeed(delta.Norm)) + MgaLoc.T(" m/s em ") + calendar.Date(t) + MgaLoc.T(" • dentro do orçamento\n") + entry.body +
                    MgaLoc.T(" • Pe alt. prevista ") + Alt(pe.Value, target.Radius) +
                    MgaLoc.T(" • alvo ") + Alt(targetPe, target.Radius);
                if (MathCompat.IsFinite(sens) && sens > TcmCheck.ExtremeSensitivityMPerMps)
                    quote += "\n" + MgaLoc.T("Sensibilidade alta • 1 m/s altera Pe em ~") + Number(sens / 1e6, "0.#") + " Mm";
                Debug.Log(FormattableString.Invariant($"[MGA_PC] tcm_preview ok body={entry.body} UT={t:F1} dv={delta.Norm:G5} pe={pe.Value:F1} sens={sens:G4}"));
            }
            else
            {
                quote = live == null ? MgaLoc.T("Sem patch de encontro visível. Confirme para reconciliar os nós disponíveis.") : MgaLoc.Detail(why) + MgaLoc.T(". Verifique o encontro ou replaneje.");
                Debug.LogWarning(FormattableString.Invariant($"[MGA_PC] tcm_preview no_solution body={entry.body} why={why} hasLive={live != null} chosenUT={chosenUT:F1}"));
            }
            confirmAdjustment = plan;
            quoteUntil = now + 120;
        }
        static readonly string[] Languages={"English","Português"};
        readonly System.Collections.Generic.List<string> diagnostics=new System.Collections.Generic.List<string>();
        void CacheDiagnostics()
        {
            diagnostics.Clear();
            diagnostics.Add("KSP " + FlightExport.Version + " • Unity " + Application.unityVersion);
            diagnostics.Add(dumpStatus + " " + lastDump);
            diagnostics.Add(file + " " + MgaLoc.Detail(message));
            diagnostics.Add(MgaLoc.Warp(warpInfo));
            if (job?.Ordered != null)
            {
                if (job.WinningSeed.HasValue)
                    diagnostics.Add(MgaLoc.T("Semente vencedora: ") + job.WinningSeed.Value);
                diagnostics.Add(job.OrderMetrics);
            }
            if (job != null && selected >= 0 && selected < job.Results.Count && job.Results[selected].BrakeDiagnostic != null)
                diagnostics.Add(job.Results[selected].BrakeDiagnostic);
            if (plan != null)
            {
                diagnostics.Add(FormattableString.Invariant($"Gate C {plan.gateCResidual:G6} m/s • selectedRefit {refit} • {MgaLoc.T("iterações")} {plan.iterations}"));
                foreach (var n in nodes.Active(plan) ? nodes.Schedule ?? plan.nodes : plan.nodes)
                    diagnostics.Add(FormattableString.Invariant($"{n.kind} {n.body} UT {n.ut:R} closedLoopCorrectionDv {n.closedLoopCorrectionDv:G6}"));
                if (plan.encounters != null)
                    foreach (var e in plan.encounters)
                        diagnostics.Add(FormattableString.Invariant($"{e.body} PeR {e.pe:R} m"));
                if (Current != null)
                    foreach (var h in Current.Risks)
                        diagnostics.Add(FormattableString.Invariant($"{h.Body} UT {h.UT:R} PeR {h.PeR:R}"));
            }
            if(!string.IsNullOrEmpty(nodes.Status)) diagnostics.Add(MgaLoc.English ? (nodes.Failed?MgaLoc.Detail(nodes.Status):MgaLoc.T("Detalhes dos nós no KSP.log")) : nodes.Status);
        }
        bool HasReturn => flybyOrder.Skip(1).Where((s,i) => s == flybyOrder[i]).Any();
        void FlybyEditor()
        {
            if (flybyOrder.Count < ThemeGeometry.Legs(legs) - 1)
            {
                Link(MgaLoc.T("Adicionar flyby"), () => pickingFlyby = !pickingFlyby);
                if (pickingFlyby)
                {
                    string last = flybyOrder.Count == 0 ? origin?.bodyName : flybyOrder.Last();
                    foreach (var body in family)
                    {
                        string name = body.bodyName;
                        if (name == last && (flybyOrder.Count == 0 ||
                            HasReturn)) continue;
                        Link(name, () => { flybyOrder.Add(name); pickingFlyby = false; ResetSearch(); });
                    }
                }
            }
            else if (flybyOrder.Count < ThemeGeometry.FlybyLimit)
                Label(MgaLoc.T("Aumente Máx. flybys para adicionar outro corpo."));
            if (flybyOrder.Count == 0) return;
            BeginHorizontal();
            Link(MgaLoc.T("Remover último"), () =>
            {
                flybyOrder.RemoveAt(flybyOrder.Count - 1);
                pickingFlyby = false;
                ResetSearch();
            });
            Link(MgaLoc.T("Limpar sequência"), () => { flybyOrder.Clear(); pickingFlyby = false; ResetSearch(); });
            EndHorizontal();
        }

        void Drawer()
        {
            BeginHorizontal();
            GUILayout.Label(MgaLoc.T("Idioma"),theme.Caption,Width(80));
            int language=Toolbar(MgaLoc.English?0:1,Languages);
            EndHorizontal();
            if(language!=(MgaLoc.English?0:1)) queue.Enqueue(() =>
            {
                SetLanguage(language==0?"en":"pt-BR");
                notice=message=progress=dumpStatus="";
                if(!string.IsNullOrEmpty(moonBlock)) moonBlock=MgaLoc.T("Lua no caminho. Confira a passagem no diagnóstico.");
                if(!System.IO.Path.IsPathRooted(lastDump)) lastDump=MgaLoc.T("Nenhum dump salvo nesta sessão");
                if(quote==MgaLoc.Pairs[MgaLoc.MissedKey] || quote==MgaLoc.MissedKey) quote=ReviewPolicy.Missed;
                InvalidateCards();
            });
            Link(wide ? MgaLoc.T("Usar janela compacta") : MgaLoc.T("Ampliar janela"), () => wide = !wide);
            if (tab == 0)
            {
                Label(MgaLoc.T("Inclinação de chegada"));
                int mode = Toolbar(planeMode,planes);
                bool reverse = retrograde;
                string previous = planeDegrees;
                if (planeMode==1 || planeMode==3) reverse = Toolbar(retrograde ? 1 : 0,senses)==1;
                if (planeMode==3) Field(MgaLoc.T("Inclinação (0° a 90°)"),ref planeDegrees);
                if (mode!=planeMode || reverse!=retrograde || previous!=planeDegrees)
                    queue.Enqueue(() => { planeMode=mode; retrograde=reverse; ResetSearch(); });
                bool exact = Toggle(exactOrder, MgaLoc.T("Sequência exata de flybys"));
                if (exact != exactOrder)
                    queue.Enqueue(() => { exactOrder = exact; pickingFlyby = false; ResetSearch(); });
                if (exactOrder) FlybyEditor();
                else
                {
                    bool custom = Toggle(customVia, MgaLoc.T("Escolher corpos para flyby"));
                    if (custom != customVia)
                        queue.Enqueue(() => customVia = custom);
                    if (customVia)
                        foreach (var b in family)
                        {
                            if (destinations.Length > 0 && b == destinations[to % destinations.Length])
                                continue;
                            if (Toggle(via.Contains(b.bodyName), b.bodyName))
                                via.Add(b.bodyName);
                            else
                                via.Remove(b.bodyName);
                        }
                    bool nextGrid = Toggle(grid, MgaLoc.T("Mapa de partidas diretas"));
                    if (nextGrid != grid)
                        queue.Enqueue(() => grid = nextGrid);
                }
                if (exactOrder && HasReturn)
                    Label(MgaLoc.T("Retorno balístico automático (1:1 ou 2:1). Sem manobras em trânsito."));
                else dsm = Toggle(dsm, unlimited && !grid && !exactOrder ? MgaLoc.T("Manobras em trânsito (DSM) • até uma por rota ressonante") : MgaLoc.T("Uma manobra em trânsito por perna"));
                if (!exactOrder) multi = Toggle(multi, MgaLoc.T("Explorar mais soluções (mais lento)"));
                Link(MgaLoc.T("Tempo e margens automáticos"), () => { width = budget = margin = "auto"; budgetDays = null; invalidBudget = false; });
                Field(MgaLoc.T("Partida mínima (+s)"), ref start);
                bool preset = Array.IndexOf(Span, width) > 0;
                string customWidth = preset ? "" : width;
                string oldWidth = customWidth;
                Field(MgaLoc.T("Janela (s)") + (preset ? " • " + WindowName() : ""), ref customWidth);
                if (customWidth != oldWidth) width = customWidth;
                BudgetField();
                if(!grid&&!exactOrder)
                {
                    var progressive = Toggle(unlimited,MgaLoc.T("Busca progressiva sem limite de tempo"));
                    if(progressive!=unlimited)queue.Enqueue(()=>unlimited=progressive);
                }
                if(!grid&&!exactOrder&&unlimited)WorkerControls();
                if(grid||exactOrder||!unlimited)Field(MgaLoc.T("Busca (ms)"), ref milliseconds);
                Field(MgaLoc.T("Margem sobre atmosfera (km)"), ref margin);
            }
            if (tracking)
                return;
            bool requested = Toggle(autoDump, MgaLoc.T("Dump automático após cada nó"));
            if (requested != autoDump)
                queue.Enqueue(() => SetAutoDump(requested));
            tcm = Toggle(tcm, MgaLoc.T("Calcular TCM na saída"));
            Field(MgaLoc.T("Limiar técnico (m/s)"), ref minimum);
            Field(MgaLoc.T("Mínimo executável (m/s)"), ref floorTcm);
            if (plan?.departure?.sequence != null && plan.departure.sequence.Length >= 2)
            {
                BeginHorizontal();
                GUILayout.Label(MgaLoc.T("Etapa manual"), theme.Caption, Width(120));
                int maxIdx = plan.departure.sequence.Length - 1;
                if (Button(manualLegOverride.HasValue ? MgaLoc.T("Perna ") + manualLegOverride.Value + " (" + plan.departure.sequence[manualLegOverride.Value] + ")" : MgaLoc.T("Auto (detectado)")))
                    queue.Enqueue(() =>
                    {
                        manualLegOverride = !manualLegOverride.HasValue ? 0 : manualLegOverride.Value >= maxIdx ? (int?)null : manualLegOverride.Value + 1;
                        RefreshStage(Planetarium.GetUniversalTime(), true);
                    });
                EndHorizontal();
            }
            if (!layoutBusy && layoutAvailable)
            {
                BeginHorizontal();
                Link(MgaLoc.T("Importar plano"), () => Import(false));
                Link(MgaLoc.T("Importar ejeção"), () => Import(true));
                Link(MgaLoc.T("Limpar nós"), () => clear = true,theme.Danger);
                EndHorizontal();
                BeginHorizontal();
                Link(MgaLoc.T("Exportar sistema"), () => message = FlightExport.Write(false));
                Link(MgaLoc.T("Verificar órbitas"), () => message = FlightExport.Write(true));
                EndHorizontal();
                if (plan != null)
                {
                    BeginHorizontal();
                    Link(MgaLoc.T("Aplicar próximo"), () => Request(false, false));
                    Link(MgaLoc.T("Salvar dump"), () => SaveDump(plan));
                    Link(MgaLoc.T("Exportar plano"), () =>
                    {
                        file = NodeChain.FileName(false);
                        if (File.Exists(file))
                            File.Copy(file, file + ".bak", true);
                        File.WriteAllText(file, JsonUtility.ToJson(plan, true));
                        message = file;
                    });
                    EndHorizontal();
                }
            }
            Link(MgaLoc.T("Copiar resumo e caminho"), () => GUIUtility.systemCopyBuffer = title + "\n" + lastDump + "\n" + nodes.Status);
            foreach(var line in diagnostics) Label(line);
            foreach (var item in history)
                Label(item);
        }
    }
}
