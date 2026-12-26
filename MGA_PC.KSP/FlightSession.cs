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
        readonly WarpSession warp = new WarpSession();
        Action operation;
        bool running;
        string warpInfo = "";
        float lastClick = -2;
        bool Busy => running || operation != null || nodes.Busy;
        static int RailIndex => TimeWarp.fetch == null ? -1 : WarpSession.Lowest(TimeWarp.fetch.warpRates);
        bool AtRequestedRate => TimeWarp.fetch != null && TimeWarp.WarpMode == TimeWarp.Modes.HIGH &&
            TimeWarp.CurrentRateIndex == warp.Index && TimeWarp.CurrentRate == warp.Multiplier;
        static bool Imminent(Vessel v, FlightPlan p, float rate)
        {
            double now = Planetarium.GetUniversalTime();
            if (p?.nodes != null)
                foreach (var n in p.nodes)
                    if (WarpSession.Imminent(now, n.ut, rate)) return true;
            if (v.patchedConicSolver != null)
                foreach (var n in v.patchedConicSolver.maneuverNodes)
                    if (n != null && WarpSession.Imminent(now, n.UT, rate)) return true;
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
        FlightPlan replacePlan;
        ManeuverNode[] replacing;
        Vector3d[] replaceVectors;
        double[] replaceTimes;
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
                .Where(n => n != null)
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
            lastClick = Time.realtimeSinceStartup;
            lastReconcile = null;
            var current = plan;
            var existing = v.patchedConicSolver.maneuverNodes.ToArray();
            if (Flow.LogApply(all, adjust, replacePlan == plan))
            {
                Ux("ui_apply_clicked", "nodes=" + plan.nodes.Length);
                var last = plan.encounters?.LastOrDefault();
                if (last != null)
                    Debug.Log(FormattableString.Invariant($"[MGA_PC][ARRIVAL] apply={last.body} peM={last.pe:R} apoM={plan.captureApo:R} parkingM={plan.parkingRadius:R} options={plan.brakeOptions?.Length ?? 0} selected={plan.selectedMoon ?? "-"} live={existing.Length}"));
            }
            if (current.Brake != null && current.encounters.Length + 1 > Math.Min(6, (int)GameSettings.CONIC_PATCH_LIMIT))
            {
                MoonFailure(MgaLoc.T("Aumente o limite de encontros ou use captura direta."));
                return;
            }
            if (all && existing.Length > 0 && (replacePlan != plan || !existing.SequenceEqual(replacing) ||
                existing.Where((n, i) => n == null || n.UT != replaceTimes[i] || (n.DeltaV - replaceVectors[i]).magnitude > 1e-6).Any()))
            {
                Ux("ui_replace_prompted");
                replacing = existing;
                replacePlan = plan;
                replaceTimes = existing.Select(n => n.UT).ToArray();
                replaceVectors = existing.Select(n => n.DeltaV).ToArray();
                message = MgaLoc.T("Aplicar substituirá todos os nós. Clique novamente para confirmar.");
                return;
            }
            replacePlan = null;
            replacing = null;
            var expected = existing.Select(n => n.DeltaV).ToArray();
            var times = existing.Select(n => n.UT).ToArray();
            if (all && existing.Length > 0)
                Ux("ui_replace_confirmed");
            adjusting = adjust;
            full = all;
            asked = current;
            notice = "";
            failure = false;
            bool correction = tcm;
            nodes.TcmBudget = limit;
            nodes.MinBurnable = lower;
            int patchLimit = Math.Min(6, (int)GameSettings.CONIC_PATCH_LIMIT);
            operation = () =>
            {
                if (plan != current || Ship != v || v.patchedConicSolver == null)
                    throw new InvalidOperationException("Plano ou nave mudou");
                double now = Planetarium.GetUniversalTime();
                nodes.AlignFrame(current);
                var frozen = KspOrbitAdapter.At(v.orbit, now);
                var stage = RefreshStage(now, true);
                Debug.Log(FormattableString.Invariant($"[MGA_PC] frozen UT={now:R} packed={v.packed} stage={stage?.Stage.ToString() ?? "none"} leg={stage?.LegIndex ?? -1}"));
                if (adjust)
                {
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] TCM/Resync beforeWarp={existing.Length} packedCount={v.patchedConicSolver.maneuverNodes.Count} {stage?.Summary ?? "stage=none"}"));
                    if (stage != null && stage.NeedsReplan)
                        throw new InvalidOperationException(stage.Stage == FlightStage.MissedEjection ? ReviewPolicy.Missed : MgaLoc.T("Fora da rota planejada. Replaneje a partir da órbita atual."));
                    if (stage != null && stage.Stage != FlightStage.PreEjection)
                    {
                        lastReconcile = nodes.Reconcile(current, stage, threshold, limit, true, patchLimit);
                        RefreshStage(Planetarium.GetUniversalTime(), true);
                        return;
                    }
                    if (stage == null && current.departure.ut <= now)
                    {
                        nodes.Adjust(current, threshold, true);
                        return;
                    }
                }
                if (!adjust && !all && existing.Length > 0)
                {
                    nodes.Apply(current, false, correction, threshold);
                    return;
                }
                if (current.boundaries != null && current.boundaries.Length > 0)
                {
                    var seq = current.departure.sequence.Select(name => KspBodySnapshot.Capture(FlightGlobals.Bodies.Single(b => b.bodyName == name), now)).ToArray();
                    var children = current.Brake == null ? null : FlightGlobals.Bodies.Where(b => b != null && b.orbit != null && b.referenceBody != null && b.referenceBody.bodyName == seq.Last().Name && b != b.referenceBody).Select(b => KspBodySnapshot.Capture(b, now)).ToArray();
                    long refitStart = Search.SearchPerf.Now;
                    var revised = Search.SelectedRoute.Refit(current, seq, frozen, children,
                        line => Debug.Log("[MGA_PC] " + line));
                    refit = Json.Number(revised.gateCResidual);
                    Debug.Log(FormattableString.Invariant($"[MGA_PC] selectedRefit residual={revised.gateCResidual:R} refitMs={Search.SearchPerf.Ms(Search.SearchPerf.Now - refitStart):F2}"));

                    if (adjust)
                    {
                        bool tryUpdate = v.patchedConicSolver.maneuverNodes.Count > 0 && nodes.Active(current) &&
                            nodes.Schedule != null && nodes.Schedule.Length > 0 && nodes.Schedule[0].kind == "Ejection";
                        if (tryUpdate)
                        {
                            try
                            {
                                nodes.UpdateDeparture(current, revised, threshold);
                                RefreshStage(Planetarium.GetUniversalTime(), true);
                                return;
                            }
                            catch (Exception updateEx)
                            {
                                // Pre-ejection off-rails drift exceeded the small in-place edit guard:
                                // cleanly rebuild the remaining chain from the refitted departure.
                                Debug.LogWarning("[MGA_PC] pre-ejection update fallback to rebuild: " + updateEx.Message);
                            }
                        }
                        current.brakeOptions = revised.brakeOptions;
                        current.arrivalMu = revised.arrivalMu;
                        current.directCapture = revised.directCapture;
                        current.departure = revised.departure;
                        current.altitudes = revised.altitudes;
                        current.nodes = revised.nodes;
                        current.boundaries = revised.boundaries;
                        current.encounters = revised.encounters;
                        current.gateCResidual = revised.gateCResidual;
                        current.iterations = revised.iterations;
                        nodes.Stop();
                        foreach (var old in v.patchedConicSolver.maneuverNodes.ToArray())
                            if (old != null) old.RemoveSelf();
                        nodes.Apply(current, true, correction, threshold);
                        RefreshStage(Planetarium.GetUniversalTime(), true);
                        return;
                    }
                    current.brakeOptions = revised.brakeOptions;
                    current.arrivalMu = revised.arrivalMu;
                    current.directCapture = revised.directCapture;
                    current.departure = revised.departure;
                    current.altitudes = revised.altitudes;
                    current.nodes = revised.nodes;
                    current.boundaries = revised.boundaries;
                    current.encounters = revised.encounters;
                    current.gateCResidual = revised.gateCResidual;
                    current.iterations = revised.iterations;
                }
                if (all && existing.Length > 0)
                {
                    if (!adjust && (!existing.SequenceEqual(v.patchedConicSolver.maneuverNodes) || existing.Where((n, i) => n == null || n.UT != times[i] || (n.DeltaV - expected[i]).magnitude > 1e-6).Any()))
                        throw new InvalidOperationException("Nós alterados durante warp. Confirme novamente.");
                    current.departure.Check(v.vesselName, v.mainBody.bodyName, v.mainBody.referenceBody.bodyName, now, v.mainBody.gravParameter, v.mainBody.sphereOfInfluence);
                    nodes.Stop();
                    foreach (var old in existing)
                        if (old != null) old.RemoveSelf();
                }
                nodes.Apply(current, all, correction, threshold);
            };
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
            if (!running && operation == null)
                return;
            operation = null;
            running = false;
            try
            {
                warp.Finish(AtRequestedRate, success && !nodes.Failed && keep, Rate);
            }
            catch (Exception e) { Fail(e); }
            Debug.Log("[MGA_PC] " + (warpInfo = warp.Message));
            if (success && asked != null)
            {
                var p = asked;
                queue.Enqueue(() => { if (p == plan) ReportAction(p); });
            }
            asked = null;
        }
        void Process()
        {
            if (operation != null)
            {
                if (Ship == null)
                {
                    Finish(false);
                    return;
                }
                if (warp.Requested && Imminent(Ship, asked, warp.Multiplier))
                {
                    Finish(false);
                    Fail(new InvalidOperationException(MgaLoc.T("Manobra próxima. Confira o horário e reaplique em 1x.")));
                    return;
                }
                if (!warp.Ready(Ship.packed, AtRequestedRate))
                    return;
                if (warpInfo != warp.Message)
                    Debug.LogWarning("[MGA_PC] " + (warpInfo = warp.Message));
                if (warp.TimedOut)
                {
                    if (adjusting)
                    {
                        // Degrade gracefully when warp cannot engage (e.g., right after load or BetterTimeWarp).
                        Debug.LogWarning("[MGA_PC] " + (warpInfo = warp.Message + " (continuing unpacked for resync)"));
                        warp.Finish(AtRequestedRate, false, Rate);
                    }
                    else
                    {
                        Finish(false);
                        Fail(new InvalidOperationException(MgaLoc.T("Warp instável. Entre em trilhos e tente novamente.")));
                        return;
                    }
                }
                var run = operation;
                operation = null;
                running = true;
                try
                {
                    run();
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
            if (running && warp.Requested && Ship != null && Imminent(Ship, asked, warp.Multiplier))
                warp.Finish(AtRequestedRate, false, Rate);
            nodes.Tick();
            if (running && !nodes.Busy)
            {
                if (asked?.Brake != null && full && !adjusting && !nodes.Drifted)
                {
                    try
                    {
                        if (nodes.Failed || nodes.Schedule.Length != Ship.patchedConicSolver.maneuverNodes.Count)
                            throw new InvalidOperationException(nodes.Status.Split('|').Last().Trim());
                        moonError = LunarFlight.Verify(asked.Brake, Ship.patchedConicSolver.flightPlan, asked.CircleRadius);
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
            generation++;
            work?.Cancel();
            work = null;
            while (queue.TryDequeue(out _))
            {
            }
            Finish(false);
            nodes.Stop();
            ManualEjection.Reset();
            replacePlan = null;
            replacing = null;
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
            if (m.positioned)
            {
                window.x = m.windowX;
                window.y = m.windowY;
            }
            minimized = m.minimized;
            SetLanguage(m.language);
            if(string.IsNullOrEmpty(lastDump) || !System.IO.Path.IsPathRooted(lastDump)) lastDump=MgaLoc.T("Nenhum dump salvo nesta sessão");
            advanced = m.expanded;
            wide = m.wide;
            sort = m.order;
            clean = m.clean;
            customVia = m.customVia || (!m.positioned && m.via?.Length > 0);
            previewMoon = m.previewMoon;
            tab = m.tab;
            to = m.to;
            capture = m.capture;
            parkingKm = m.parkingKm ?? "0";
            open = m.open;
            keep = m.keep;
            autoDump = m.autoDump;
            multi = m.multi;
            exactOrder = m.exactOrder;
            if (m.flybyOrder != null) flybyOrder.AddRange(m.flybyOrder);
            grid = m.grid && !exactOrder;
            dsm = m.dsm;
            tcm = m.tcm;
            maxTcm = m.max;
            floorTcm = m.floor;
            minimum = m.threshold;
            start = m.start;
            width = ThemeGeometry.Window(m.width);
            budget = string.IsNullOrWhiteSpace(m.budget) ? "auto" : m.budget;
            budgetDays = null;
            invalidBudget = false;
            margin = m.margin;
            apo = m.apo;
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
