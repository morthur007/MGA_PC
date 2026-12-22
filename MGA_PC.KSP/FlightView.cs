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
                return;
            }
            double now = Planetarium.GetUniversalTime();
            if (layoutShip.patchedConicSolver.maneuverNodes.Any(n => n != null && n.UT > now && !nodes.Recognized(n, out _)))
            {
                notice = MgaLoc.T("Há nós externos ou editados. Revise-os no mapa antes de ajustar.");
                failure = true;
                return;
            }
            review = false;
            tick=-1;
            failure = false;
            notice = MgaLoc.T("Plano salvo conferido com a nave ativa.");
            GoTab(2);
        }
        void ReadFlight(double now)
        {
            timeline = Array.Empty<string>();
            activeTitle = "";
            chainText = "";
            countdown = "";
            burnHint = "";
            canAdjust = Flow.ShowFlight(review) && layoutAvailable && plan != null && nodes.Active(plan) && plan.boundaries?.Length > 0;
            if (!layoutAvailable)
                return;
            var list = layoutShip.patchedConicSolver.maneuverNodes;
            if (list == null)
                return;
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
                    lines.Add(name + "    " + TotalSpeed(EjectionPlan.Read(actual.burn).Norm) + " m/s" + (applied ? MgaLoc.T("    ✓ aplicado") : "") +
                        "\n" + Date(actual.ut, earth) + (double.IsNaN(pe) ? "" : "    Pe alt. " + Alt(pe, Radius(n.body))));
                    if (n.kind == "MoonAim" && plan.Brake != null)
                    {
                        var b = plan.Brake;
                        lines.Add(MgaLoc.T("Freio ") + b.Moon + MgaLoc.T(" • balístico, sem nó • ") + Date(b.MoonPeUT, earth) + " • Pe alt. " + Number(b.MoonPeAlt / 1000) + " km");
                        if (b.Ballistic && !plan.nodes.Any(x => x.kind == "Capture"))
                            lines.Add(MgaLoc.T("Captura balística em ") + b.Planet + " • " + Date(b.PeUT, earth));
                    }
                }
                timeline = lines.ToArray();
            }
            var lunar = nodes.Tracked?.Brake;
            if (tab == 2 && lunar != null && now >= lunar.AimUT && now < lunar.MoonPeUT && (active.Length == 0 || active[0].UT > lunar.MoonPeUT))
            {
                activeTitle = MgaLoc.T("Freio ") + lunar.Moon + MgaLoc.T(" • passagem balística");
                countdown = "T− " + Human.Time(lunar.MoonPeUT - now, earth);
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
            activeTitle = (known ? NodeName(next.kind,next.body,plan?.selectedMoon) : MgaLoc.T("Manobra")) + "    " + TotalSpeed(speed) + " m/s";
            countdown = "T− " + Human.Time(first.UT - now, earth);
            double duration = NodeChain.Duration(layoutShip, speed);
            burnHint = MathCompat.IsFinite(duration) ? MgaLoc.T("Iniciar queima (ref.) ") + Date(first.UT - duration / 2, earth) + ":" + ((long)Math.Max(0, first.UT - duration / 2) % 60).ToString("00", CultureInfo.InvariantCulture) + " • " + Number(duration) + " s" +
                (duration > .05 * layoutShip.orbit.period ? MgaLoc.T(" • queima longa") : "") : MgaLoc.T("Ative um motor para estimar o início da queima.");
        }
        string FinalError(FlightPlan p)
        {
            if (p.encounters == null || p.encounters.Length == 0)
                return "";
            if (p.CircleRadius > 0)
            {
                var final = Ship.patchedConicSolver.maneuverNodes.LastOrDefault()?.nextPatch;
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
                GoTab(1);
                return;
            }
            if (adjusting)
            {
                bool updated = nodes.Status.Contains("TCM " + p.departure.parent + " UT=") && nodes.Status.Contains("Δajuste=");
                if (updated)
                    Ux("ui_tcm_applied");
                notice = updated ? MgaLoc.T("Correção aplicada. Confira o próximo nó.") : nodes.Status.Contains("Sem patch") ? MgaLoc.T("Encontro ainda invisível. Reveja os trechos no mapa.") : MgaLoc.T("Revisão concluída sem nova TCM. Confira os próximos nós.");
            }
            else
            {
                notice = n + (n == 1 ? MgaLoc.T(" nó aplicado") : MgaLoc.T(" nós aplicados")) + (full ? FinalError(p) : "");
                if (full && p.Brake != null)
                {
                    try { moonError = LunarFlight.Verify(p.Brake, solver.flightPlan, p.CircleRadius); }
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
                Link(MgaLoc.T("Verificar órbita"), () => tick = -1);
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
                        if (reviewed != ReviewNow(Planetarium.GetUniversalTime()))
                        {
                            PreviewCorrection();
                            return;
                        }
                        bool rebuild = reviewed == ReviewAction.Rebuild;
                        Request(!rebuild, rebuild);
                        ResetActions();
                    }
                });
            else
                Primary(MgaLoc.T("Re-sincronizar / TCM"), PreviewCorrection);
        }
        ReviewAction ReviewNow(double now)
        {
            var v = Ship;
            if (v?.orbit == null || v.mainBody == null || v.patchedConicSolver?.maneuverNodes == null)
                throw new InvalidOperationException("Aguarde a órbita da nave.");
            return ReviewPolicy.Decide(plan.departure, now, v.patchedConicSolver.maneuverNodes.Count,
                v.mainBody.bodyName, v.orbit.eccentricity < 1 ? v.orbit.ApR : -1, v.mainBody.sphereOfInfluence);
        }
        ReviewAction reviewed;
        void PreviewCorrection()
        {
            if (Busy || !canAdjust || Ship != layoutShip)
                return;
            Ux("ui_tcm_requested");
            ResetActions();
            failure = false;
            notice = "";
            quotedBudget = maxTcm;
            var now = Planetarium.GetUniversalTime();
            reviewed = ReviewNow(now);
            if (reviewed == ReviewAction.Missed)
            {
                quote = ReviewPolicy.Missed;
                return;
            }
            if (reviewed == ReviewAction.Rebuild)
            {
                quote = MgaLoc.T("Não há nós no mapa. Recriar a cadeia completa antes da ejeção?");
                confirmAdjustment = plan;
                quoteUntil = now + 120;
                return;
            }
            var entry = plan.boundaries.FirstOrDefault(b => b.side == "entry" && plan.departure.epochs[b.leg] > now + 30);
            if (entry == null)
            {
                quote = MgaLoc.T("Sem encontro futuro. Escolha uma nova rota.");
                return;
            }
            var exit = plan.boundaries.Single(b => b.side == "exit" && b.leg == entry.leg);
            var solver = Ship.patchedConicSolver;
            double encounter = plan.departure.epochs[entry.leg];
            var target = bodies.Single(b => b.bodyName == entry.body);
            var live = solver.flightPlan.FirstOrDefault(o => o?.referenceBody == target && o.StartUT > exit.ut && o.StartUT < encounter && o.patchStartTransition != Orbit.PatchTransitionType.MANEUVER);
            double end = Math.Min(entry.ut, live?.StartUT ?? entry.ut);
            var prior = solver.maneuverNodes.FirstOrDefault(n => n != null && n.UT > Math.Max(now, exit.ut) && n.UT < entry.ut && nodes.Recognized(n, out var step) && step.kind == "TCM");
            var dsm = plan.nodes.LastOrDefault(n => n.kind == "DSM" && n.ut > exit.ut && n.ut < entry.ut);
            double begin = Math.Max(exit.ut, dsm == null ? exit.ut : dsm.ut + 1);
            double min = Math.Max(Minimum(), Num(floorTcm)), limit = Num(maxTcm), cheapest = double.PositiveInfinity;
            StateVector last = default;
            Vec3d? Evaluate(double ut)
            {
                var patch = solver.flightPlan.LastOrDefault(o => o?.referenceBody != null && o.referenceBody.bodyName == plan.departure.parent && o.StartUT < ut &&
                    (o.EndUT >= ut || o.patchEndTransition == Orbit.PatchTransitionType.FINAL));
                if (patch == null && Ship.orbit.referenceBody.bodyName == plan.departure.parent && Ship.orbit.StartUT < ut &&
                    (Ship.orbit.EndUT >= ut || Ship.orbit.patchEndTransition == Orbit.PatchTransitionType.FINAL))
                    patch = Ship.orbit;
                if (patch == null)
                    return null;
                last = KspOrbitAdapter.At(patch, ut);
                var dv = LiveTarget.AimEncounter(last, patch.referenceBody.gravParameter, ut, entry, target.gravParameter, encounter);
                if (dv.Norm >= min)
                    cheapest = Math.Min(cheapest, dv.Norm);
                return dv;
            }
            bool ok = CourseCorrection.Select(now, begin, end, limit, min, Evaluate, out var t, out var delta, out var why, prior?.UT);
            quotedBudget = maxTcm;
            if (!ok && MathCompat.IsFinite(cheapest) && cheapest > limit && !why.Contains("abaixo"))
            {
                needed = Math.Ceiling(cheapest * 100) / 100;
                quote = MgaLoc.T("Acima do orçamento • menor opção calculada ") + Number(cheapest, "#,0.##") + MgaLoc.T(" m/s para ") + entry.body;
                return;
            }
            if (ok)
            {
                double? pe = PreviewReadout.PredictedPe(KspBodySnapshot.Capture(target, t), last, delta, t, encounter);
                quote = "TCM " + (delta.Norm < 1 ? Speed(delta.Norm) : TotalSpeed(delta.Norm)) + MgaLoc.T(" m/s em ") + Date(t, earth) + MgaLoc.T(" • dentro do orçamento\n") + entry.body +
                    MgaLoc.T(" • Pe alt. prevista ") + (pe.HasValue ? Alt(pe.Value, target.Radius) : MgaLoc.T("indisponível")) +
                    MgaLoc.T(" • alvo ") + Alt(plan.encounters[entry.leg - 1].pe, target.Radius);
            }
            else
                quote = MgaLoc.Detail(why) + MgaLoc.T(". Verifique o encontro ou replaneje.");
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
            if (job != null && selected >= 0 && selected < job.Results.Count && job.Results[selected].BrakeDiagnostic != null)
                diagnostics.Add(MgaLoc.T("Sem corredor lunar seguro e viável. Use a captura direta."));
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
            bool useEarth = Toggle(earth, MgaLoc.T("Calendário terrestre (24 h)"));
            if (useEarth != earth)
                queue.Enqueue(() => { earth = useEarth; InvalidateCards(); });
            if (tab == 0)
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
                dsm = Toggle(dsm, MgaLoc.T("Uma manobra em trânsito por perna"));
                multi = Toggle(multi, MgaLoc.T("Várias sementes de busca"));
                Link(MgaLoc.T("Tempo e margens automáticos"), () => width = budget = margin = "auto");
                Field(MgaLoc.T("Partida mínima (+s)"), ref start);
                Field(MgaLoc.T("Janela (s)"), ref width);
                Field(MgaLoc.T("Voo máximo (s)"), ref budget);
                Field(MgaLoc.T("Busca (ms)"), ref milliseconds);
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
