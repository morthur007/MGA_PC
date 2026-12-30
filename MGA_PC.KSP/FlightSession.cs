// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using UnityEngine;
namespace MGA_PC.KSP
{
    public sealed partial class FlightHarness
    {
        string boundId, systemKey, maxTcm = "10", floorTcm = "0.05";
        int generation, revision;
        bool refresh, keep, subscribed;
        FlightScenario scenario;
        FlightMemory restored;
        FlightPlan[] cachedResults;
        string[] summaries;
        readonly ApplySession apply = new ApplySession();
        WarpSession warp => apply.Warp;
        FlightPlan replacePlan => apply.Confirming;
        bool adjusting => apply.Adjusting;
        bool full => apply.Full;
        string warpInfo = "";
        float lastClick = -2;
        bool Busy => apply.Busy || nodes.Busy;
        static int RailIndex => TimeWarp.fetch == null ? -1 : WarpSession.Lowest(TimeWarp.fetch.warpRates);
        bool AtRequestedRate => TimeWarp.fetch != null && TimeWarp.WarpMode == TimeWarp.Modes.HIGH &&
            TimeWarp.CurrentRateIndex == warp.Index && TimeWarp.CurrentRate == warp.Multiplier;
        bool Imminent(Vessel v, FlightPlan p, float rate)
        {
            double now = Planetarium.GetUniversalTime();
            if (p?.nodes != null)
                foreach (var n in p.nodes)
                    if (WarpSession.Imminent(now, n.ut, rate)) return true;
            if (v.patchedConicSolver != null)
                foreach (var n in v.patchedConicSolver.maneuverNodes)
                    if (nodes.ImminentNode(n,now,rate)) return true;
            return false;
        }
        static void Rate(int index) => TimeWarp.SetRate(index, true);
        static string WarpReason(Vessel v)
        {
            if (v.packed)
                return "nave já em trilhos";
            if (TimeWarp.fetch == null) return "no TimeWarp controller";
            if (TimeWarp.CurrentRateIndex != 0 || TimeWarp.CurrentRate != 1f) return "current rate is not 1x";
            if (TimeWarp.WarpMode != TimeWarp.Modes.HIGH) return "physics warp mode";
            if (RailIndex < 0) return "no finite HIGH rate above 1x";
            if (v.situation != Vessel.Situations.ORBITING || v.orbit.PeA <= v.mainBody.atmosphereDepth ||
                v.altitude <= v.mainBody.atmosphereDepth || v.LandedOrSplashed)
                return "órbita sem margem para warp";
            if (v.ctrlState.mainThrottle > 0 || v.FindPartModulesImplementing<ModuleEngines>().Any(e => e.finalThrust > 0))
                return "motor ou acelerador ativo";
            return null;
        }
        StageReport currentStage;
        int? manualLegOverride;
        string lastStageSummary = "", stageLabel = "";
        NodeChain.ReconcileResult lastReconcile;
        StageReport RefreshStage(double now, bool logIfChanged = true)
        {
            var v = Ship;
            if (v?.orbit == null || v.mainBody == null || plan?.departure?.sequence == null || plan.departure.epochs == null)
            {
                currentStage = null;
                return null;
            }
            var liveNodes = nodes.Active(plan) ? nodes.SnapshotLiveNodes(now) :
                (v.patchedConicSolver?.maneuverNodes ?? new System.Collections.Generic.List<ManeuverNode>())
                .Where(n => n != null && !nodes.IsProbe(n))
                .Select(n => new StageNodeSnapshot(n.UT, false, n.DeltaV.magnitude))
                .ToArray();
            var s = KspOrbitAdapter.At(v.orbit, now);
            double radialSpeed = s.R.Norm > 0 ? s.R.Normalized().Dot(s.V) : 0;
            double apoR = v.orbit.eccentricity < 1 ? v.orbit.ApR : -1;
            double periR = v.orbit.PeR;
            double parkingR = plan.CircleRadius > 0 ? plan.CircleRadius : (plan.parkingRadius > 0 ? plan.parkingRadius : 0);
            var report = StageDetector.Reconcile(plan, v.mainBody.bodyName, v.mainBody.referenceBody?.bodyName,
                now, v.orbit.eccentricity, apoR, periR, v.mainBody.sphereOfInfluence, radialSpeed,
                parkingR, liveNodes, manualLegOverride);
            currentStage = report;
            if (logIfChanged && report.Summary != lastStageSummary)
            {
                lastStageSummary = report.Summary;
                Debug.Log("[MGA_PC] " + report.Summary);
            }
            return report;
        }
        void Request(bool adjust, bool all)
        {
            if (Busy || work != null || Time.realtimeSinceStartup - lastClick < .5f)
            {
                Debug.Log(FormattableString.Invariant($"[MGA_PC] request skipped busy={Busy} work={work != null} adjust={adjust} all={all}"));
                return;
            }
            var v = Ship;
            if (v == null || v.orbit == null || v.patchedConicSolver == null || plan == null || v.id.ToString() != boundId)
                throw new InvalidOperationException("Aguarde a nave ativa.");
            double limit = Num(maxTcm), lower = Num(floorTcm), threshold = Minimum();
            if (!(limit > 0 && MathCompat.IsFinite(limit) && lower >= 0 && lower <= limit && threshold >= 0 && threshold <= limit && threshold <= 10))
                throw new ArgumentException("Revise orçamento, mínimo e limiar técnico.");
            if(runningSearch!=null)EndStream(true);
            lastClick = Time.realtimeSinceStartup;
            lastReconcile = null;
            var current = plan;
            var existing = v.patchedConicSolver.maneuverNodes.Where(n=>!nodes.IsProbe(n)).ToArray();
            if (Flow.LogApply(all, adjust, replacePlan == plan))
            {
                Ux("ui_apply_clicked", "nodes=" + plan.nodes.Length);
                var last = plan.encounters?.LastOrDefault();
                if (last != null)
                    Debug.Log(FormattableString.Invariant($"[MGA_PC][ARRIVAL] apply={last.body} peM={last.pe:R} apoM={plan.captureApo:R} parkingM={plan.parkingRadius:R} options={plan.brakeOptions?.Length ?? 0} selected={plan.selectedMoon ?? "-"} live={existing.Length}"));
            }
            int patchLimit = Math.Min(6, (int)GameSettings.CONIC_PATCH_LIMIT);
            if (current.Brake != null && current.encounters.Length + 1 > patchLimit)
            {
                MoonFailure(MgaLoc.T("Aumente o limite de encontros ou use captura direta."));
                return;
            }
            var flight = new ApplyFlight(this, v, adjust, existing.Length);
            if (!apply.Prepare(flight, current, existing, adjust, all, tcm, threshold, limit, patchLimit))
            {
                Ux("ui_replace_prompted");
                message = MgaLoc.T("Aplicar substituirá todos os nós. Clique novamente para confirmar.");
                return;
            }
            if (all && existing.Length > 0)
                Ux("ui_replace_confirmed");
            notice = "";
            failure = false;
            nodes.TcmBudget = limit;
            nodes.MinBurnable = lower;
            string reason;
            try
            {
                reason = WarpReason(v);
            }
            catch (Exception e) { reason = e.Message; }
            int index = RailIndex;
            float rate = index < 0 || TimeWarp.fetch?.warpRates == null ? 1 : TimeWarp.fetch.warpRates[index];
            if (reason == null && Imminent(v, current, rate)) reason = "imminent maneuver";
            warp.Begin(reason, Rate, index, rate);
            Debug.Log("[MGA_PC] " + (warpInfo = warp.Message));
        }
        void Finish(bool success)
        {
            if (!apply.Busy) return;
            var p = apply.Plan;
            try
            {
                apply.Finish(AtRequestedRate, success && !nodes.Failed && keep, Rate);
            }
            catch (Exception e) { Fail(e); }
            Debug.Log("[MGA_PC] " + (warpInfo = warp.Message));
            if (success && p != null)
                queue.Enqueue(() => { if (p == plan) ReportAction(p); });
        }
        void Process()
        {
            if (apply.State == ApplySession.Phase.Waiting)
            {
                if (Ship == null)
                {
                    Finish(false);
                    return;
                }
                var ready = apply.Poll(Ship.packed, AtRequestedRate,
                    warp.Requested && Imminent(Ship, apply.Plan, warp.Multiplier), Rate);
                if (ready == ApplySession.Readiness.Wait) return;
                if (ready == ApplySession.Readiness.Imminent)
                {
                    Finish(false);
                    Fail(new InvalidOperationException(MgaLoc.T("Manobra próxima. Confira o horário e reaplique em 1x.")));
                    return;
                }
                if (warpInfo != warp.Message)
                    Debug.LogWarning("[MGA_PC] " + (warpInfo = warp.Message));
                if (ready == ApplySession.Readiness.Timeout)
                {
                    Finish(false);
                    Fail(new InvalidOperationException(MgaLoc.T("Warp instável. Entre em trilhos e tente novamente.")));
                    return;
                }
                if (ready == ApplySession.Readiness.Unpacked || !Ship.packed)
                {
                    Finish(false);
                    Fail(new InvalidOperationException(MgaLoc.T("Aguarde o warp orbital antes de inserir nós.")));
                    return;
                }
                try
                {
                    apply.Execute();
                }
                catch (Exception e)
                {
                    Finish(false);
                    if (e is Search.RefitFailure rejected)
                    {
                        Debug.LogWarning("[MGA_PC] " + rejected.Message);
                        Ux("ui_apply_failed", "route=" + rejected.Route + " reason=" + rejected.Reason);
                        if (rejected.Field.StartsWith("Moon.", StringComparison.Ordinal))
                            MoonFailure(rejected.Hint);
                        else
                            queue.Enqueue(() => { GoTab(1); message = rejected.Message; notice = MgaLoc.English ? rejected.Field+" • "+MgaLoc.T("Rota inválida. Tente outra rota ou refaça a busca.") : rejected.Hint; failure = true; });
                        return;
                    }
                    if (adjusting)
                    {
                        Debug.LogWarning("[MGA_PC] Revisão interrompida • " + e.Message);
                        quotedBudget = maxTcm;
                        quote = MgaLoc.Detail(e.Message);
                        confirmAdjustment = null;
                        needed = 0;
                    }
                    else if (plan?.Brake != null) MoonFailure(e.Message);
                    else Fail(e);
                    return;
                }
            }
            var asked = apply.Plan;
            bool running = apply.State == ApplySession.Phase.Inserting;
            if (running && warp.Requested && Ship != null && Imminent(Ship, asked, warp.Multiplier))
                warp.Finish(AtRequestedRate, false, Rate);
            nodes.Tick();
            if (running && !nodes.Busy)
            {
                if (nodes.Incomplete!=null)
                {
                    Finish(false);
                    failure=true;
                    notice=message=nodes.Incomplete;
                    return;
                }
                if (asked?.Brake != null && full && !adjusting && !nodes.Drifted)
                {
                    try
                    {
                        if (nodes.Failed || nodes.Schedule.Length != Ship.patchedConicSolver.maneuverNodes.Count(n=>!nodes.IsProbe(n)))
                            throw new InvalidOperationException(nodes.Status.Split('|').Last().Trim());
                        moonError = LunarFlight.Verify(asked.Brake, Ship.patchedConicSolver.flightPlan, asked.CircleRadius, asked.plane);
                    }
                    catch (Exception e)
                    {
                        Finish(false);
                        MoonFailure(e.Message);
                        return;
                    }
                }
                Finish(true);
            }
        }
        void Listen()
        {
            if (subscribed || tracking)
                return;
            subscribed = true;
            GameEvents.onGameStateLoad.Add(Loaded);
            GameEvents.onFlightReady.Add(Ready);
            GameEvents.onVesselChange.Add(Changed);
            FlightScenario.Read = Snapshot;
        }
        void Unlisten()
        {
            if (!subscribed)
                return;
            subscribed = false;
            GameEvents.onGameStateLoad.Remove(Loaded);
            GameEvents.onFlightReady.Remove(Ready);
            GameEvents.onVesselChange.Remove(Changed);
            if (FlightScenario.Read == Snapshot)
                FlightScenario.Read = null;
        }
        void Loaded(ConfigNode ignored)
        {
            refresh = true;
            EndStream(false);
            generation++;
            work?.Cancel();
        }
        void Ready()
        {
            refresh = true;
        }
        void Changed(Vessel ignored)
        {
            refresh = true;
            EndStream(false);
            generation++;
            work?.Cancel();
        }
        FlightMemory Snapshot()
        {
            if (boundId == null || scenario == null || scenario != FlightScenario.Current || revision != scenario.Revision)
                return null;
            var m = new FlightMemory
            {
                id = boundId,
                system = systemKey,
                positioned = true,
                windowX = window.x,
                windowY = window.y,
                minimized = minimized,
                language=MgaLoc.Language,
                expanded = advanced,
                wide = wide,
                order = sort,
                clean = clean,
                customVia = customVia,
                exactOrder = exactOrder,
                flybyOrder = flybyOrder.ToArray(),
                previewMoon = previewMoon,
                tab = tab,
                selected = selected,
                to = to,
                capture = capture,
                planeMode = planeMode, planeDegrees = planeDegrees, retrograde = retrograde,
                parkingKm = parkingKm,
                open = open,
                tcm = tcm,
                autoDump = autoDump,
                keep = keep,
                max = maxTcm,
                floor = floorTcm,
                threshold = minimum,
                start = start,
                width = width,
                budget = budget,
                margin = margin,
                apo = apo,
                legs = legs,
                ms = milliseconds,
                via = via.ToArray(),
                timedSearch = !unlimited,
                multi = multi,
                dsm = dsm,
                grid = grid,
                verified = ManualEjection.VerifiedFor(boundId),
                results = cachedResults ?? (plan == null ? null : new[] { plan }),
                summaries = summaries
            };
            nodes.Snapshot(m, Planetarium.GetUniversalTime());
            return m;
        }
        void CancelOld()
        {
            EndStream(false);
            generation++;
            work?.Cancel();
            work = null;
            while (queue.TryDequeue(out _))
            {
            }
            Finish(false);
            nodes.Stop();
            ManualEjection.Reset();
            apply.CancelConfirmation();
            plan = confirmAdjustment = null;
            job = null;
            layoutShip = null;
            bodies = null;
            cachedResults = null;
            summaries = null;
            restored = null;
            if (map != null)
                Destroy(map);
            map = null;
            pendingMap = null;
            visible = false;
            clear = false;
            boundId = null;
            selected = 0;
            tab = 0;
            message = "";
            currentStage = null;
            manualLegOverride = null;
            lastStageSummary = "";
            stageLabel = "";
            lastReconcile = null;
            via.Clear();
            flybyOrder.Clear();
            exactOrder = false;
            ResetView();
        }
        void Bind()
        {
            var current = FlightScenario.Current;
            var vessel = Ship;
            string id = vessel == null ? null : vessel.id.ToString();
            if (current == null || vessel == null || vessel.orbit == null || vessel.patchedConicSolver == null || vessel.patchedConicSolver.maneuverNodes == null)
            {
                if (boundId != null)
                {
                    if (scenario != null)
                        scenario.Store.Put(Snapshot());
                    CancelOld();
                }
                return;
            }
            if (!refresh && scenario == current && revision == current.Revision && id == boundId && (layoutShip == null || layoutShip == vessel))
            {
                if (nodes.RebindPending && restored != null && vessel.patchedConicSolver.maneuverNodes.Count > 0)
                {
                    double nowRetry = Planetarium.GetUniversalTime();
                    nodes.Rebind(restored, vessel, id, nowRetry);
                    var retryStage = RefreshStage(nowRetry, true);
                    review = restored.tracked != null && retryStage != null && retryStage.Stage == FlightStage.PreEjection && retryStage.ResidualOrEditedNodes;
                    InvalidateCards();
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] bind deferred_rebind_done vessel={id} liveNodes={vessel.patchedConicSolver.maneuverNodes.Count} {retryStage?.Summary ?? "stage=none"}"));
                }
                return;
            }
            if (!refresh && !nodes.RebindPending && scenario == current && revision == current.Revision)
                current.Store.Put(Snapshot());
            CancelOld();
            refresh = false;
            scenario = current;
            revision = current.Revision;
            boundId = id;
            systemKey = FlightExport.Version + "/" + Application.unityVersion + "/" + string.Join("|", FlightGlobals.Bodies.Select(b => b.bodyName + "@" + Json.Number(b.gravParameter) + "@" + Json.Number(b.Radius)));
            var rates = TimeWarp.fetch?.warpRates;
            int lowIdx = WarpSession.Lowest(rates);
            string ratesInfo = rates == null ? "null" : rates.Length + " lowest=" + (lowIdx < 0 ? "none" : rates[lowIdx].ToString("G", System.Globalization.CultureInfo.InvariantCulture) + "x");
            var m = current.Store.Find(id);
            if (m == null)
            {
                Debug.Log(FormattableString.Invariant($"[MGA_PC] bind vessel={id} body={vessel.mainBody?.bodyName ?? "?"} memory=none warpRates={ratesInfo}"));
                return;
            }
            if (m.system != systemKey)
            {
                Debug.LogWarning(FormattableString.Invariant($"[MGA_PC] bind vessel={id} memory=system_mismatch saved={m.system} current={systemKey} warpRates={ratesInfo}"));
                return;
            }
            restored = m;
            if (m.positioned && MathCompat.IsFinite(m.windowX) && MathCompat.IsFinite(m.windowY))
            {
                window.x = m.windowX;
                window.y = m.windowY;
            }
            minimized = m.minimized;
            SetLanguage(m.language);
            if(string.IsNullOrEmpty(lastDump) || !System.IO.Path.IsPathRooted(lastDump)) lastDump=MgaLoc.T("Nenhum dump salvo nesta sessão");
            advanced = m.expanded;
            wide = m.wide;
            sort = Math.Max(0,Math.Min(Orders.Length-1,m.order));
            clean = m.clean;
            customVia = m.customVia || (!m.positioned && m.via?.Length > 0);
            previewMoon = m.previewMoon;
            tab = Math.Max(0,Math.Min(2,m.tab));
            to = Math.Max(0,m.to);
            capture = m.capture >= 0 && m.capture <= 3 ? m.capture : 1;
            planeMode = Math.Max(0,Math.Min(3,m.planeMode));
            planeDegrees = m.planeDegrees ?? "30";
            retrograde = m.retrograde;
            parkingKm = m.parkingKm ?? "0";
            open = m.open;
            keep = m.keep;
            autoDump = m.autoDump;
            unlimited = !m.timedSearch;
            multi = m.multi;
            exactOrder = m.exactOrder;
            if (m.flybyOrder != null) flybyOrder.AddRange(m.flybyOrder);
            grid = m.grid && !exactOrder;
            dsm = m.dsm;
            tcm = m.tcm;
            maxTcm = m.max ?? "10";
            floorTcm = m.floor ?? "0.05";
            minimum = m.threshold ?? "0.01";
            start = string.IsNullOrWhiteSpace(m.start) ? "120" : m.start;
            width = ThemeGeometry.Window(m.width);
            budget = string.IsNullOrWhiteSpace(m.budget) ? "auto" : m.budget;
            budgetDays = null;
            invalidBudget = false;
            margin = string.IsNullOrWhiteSpace(m.margin) ? "10" : m.margin;
            apo = string.IsNullOrWhiteSpace(m.apo) ? "95%" : m.apo;
            legs = ThemeGeometry.Legs(m.legs).ToString(System.Globalization.CultureInfo.InvariantCulture);
            milliseconds = string.IsNullOrWhiteSpace(m.ms) ? DefaultSearchMilliseconds : m.ms;
            if (m.via != null)
                via.UnionWith(m.via);
            cachedResults = m.results;
            // Before a cached result may stand in for tracked: turn saved plans into the live axes.
            try
            {
                nodes.AlignMemory(m);
                foreach (var result in cachedResults ?? new FlightPlan[0])
                    if (result?.departure != null)
                        nodes.AlignFrame(result);
            }
            catch (Exception e) { Debug.LogWarning("[MGA_PC] bind " + e.Message); }
            summaries = m.summaries;
            if (cachedResults != null && cachedResults.Length > 0)
            {
                selected = Math.Max(0, Math.Min(cachedResults.Length - 1, m.selected));
                plan = cachedResults[selected];
                if (m.tracked?.departure?.epochs != null)
                    for (int i = 0; i < cachedResults.Length; i++)
                        if (FlightMemory.SameRoute(cachedResults[i], m.tracked))
                            m.tracked = cachedResults[i];
            }
            if (m.tracked?.departure?.epochs != null && m.tracked.departure.epochs.Length > 0 &&
                (cachedResults == null || !cachedResults.Contains(m.tracked)))
            {
                cachedResults = (cachedResults ?? new FlightPlan[0]).Concat(new[] { m.tracked }).ToArray();
                if (plan == null)
                {
                    selected = cachedResults.Length - 1;
                    plan = m.tracked;
                }
            }
            if (m.verified)
                ManualEjection.RestoreChecks(vessel);
            nodes.Rebind(m, vessel, id, Planetarium.GetUniversalTime());
            var boundStage = RefreshStage(Planetarium.GetUniversalTime(), true);
            // Keep Fly/Resync directly accessible when a saved plan reconciles cleanly or is already in flight.
            review = m.tracked != null && boundStage != null && boundStage.Stage == FlightStage.PreEjection && boundStage.ResidualOrEditedNodes;
            InvalidateCards();
            message = MgaLoc.T("Sessão restaurada. Confira o plano e os nós.");
            Debug.Log(FormattableString.Invariant($"[MGA_PC] bind restored vessel={id} tab={tab} results={cachedResults?.Length ?? 0} tracked={m.tracked != null} liveNodes={vessel.patchedConicSolver.maneuverNodes.Count} review={review} rebindPending={nodes.RebindPending} warpRates={ratesInfo} {boundStage?.Summary ?? "stage=none"}"));
        }
    }
}
