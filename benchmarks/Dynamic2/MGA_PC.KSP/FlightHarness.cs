// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KSP.UI.Screens;
using UnityEngine;
using static UnityEngine.GUILayout;

namespace MGA_PC.KSP
{
    [KSPAddon(KSPAddon.Startup.EveryScene, false)]
    public sealed partial class FlightHarness : MonoBehaviour
    {
        ApplicationLauncherButton button;
        Texture2D icon, map;
        Rect window = new Rect(40, 80, ThemeGeometry.Width, ThemeGeometry.Height);
        Vector2 scroll;
        bool autoDump;
        string lastDump = MgaLoc.T("Nenhum dump salvo nesta sessão"), dumpStatus = "";
        void SetAutoDump(bool value)
        {
            if (value)
            {
                dumpStatus = MgaLoc.T("Dump automático ativo • ") + FlightDump.EnsureDirectory();
            }
            else
                dumpStatus = MgaLoc.T("Dump automático desligado");
            autoDump = value;
        }
        string minimum = "0.01";
        double Minimum() => tcm ? double.Parse(minimum.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture) : NodeFrame.DefaultThreshold;
        void SaveDump(FlightPlan p)
        {
            try
            {
                lastDump = message = FlightDump.Save(p, nodes, tcm, autoDump, job?.Dsm ?? false, job?.Multi ?? false, job?.Grid ?? false);
                dumpStatus = autoDump ? MgaLoc.T("Dump automático ativo") : MgaLoc.T("Dump manual salvo");
            }
            catch (Exception e) { dumpStatus = MgaLoc.T("Erro no dump — ") + e.Message; Fail(e); }
        }
        bool open, grid, multi = true, dsm, tcm, clear, tracking;
        int tab, capture = 1, selected, from, to;
        const string DefaultSearchMilliseconds = "10000";
        string start = "120", width = ThemeGeometry.Automatic, budget = "auto", milliseconds = DefaultSearchMilliseconds, margin = "10", legs = "3", apo = "95%";
        string message = "", file = "";
        bool exactOrder, pickingFlyby;
        readonly List<string> flybyOrder = new List<string>();
        readonly HashSet<string> via = new HashSet<string>();
        readonly ConcurrentQueue<Action> queue = new ConcurrentQueue<Action>();
        readonly NodeChain nodes = new NodeChain();
        CancellationTokenSource work;
        PlanningJob job;
        FlightPlan plan, confirmAdjustment;
        Vessel Ship => tracking ? null : FlightGlobals.ActiveVessel;
        void Start()
        {
            LoadWorkers();
            SetLanguage("en");
            nodes.Dump = p => { if (autoDump) SaveDump(p); };
            tracking = HighLogic.LoadedScene == GameScenes.TRACKSTATION;
            if (!tracking && !HighLogic.LoadedSceneIsFlight)
            {
                enabled = false;
                return;
            }
            Listen();
            icon = new Texture2D(38, 38);
            for (int y = 0; y < 38; y++)
                for (int x = 0; x < 38; x++)
                {
                    double r = Math.Sqrt(Math.Pow(x - 18, 2) + Math.Pow(y - 19, 2));
                    icon.SetPixel(x, y, r < 6 ? Color.cyan : Math.Abs(r - 14) < 1.3 || (x - 32) * (x - 32) + (y - 19) * (y - 19) < 13 ? Color.white : Color.clear);
                }
            icon.Apply();
        }
        void OnDestroy()
        {
            if(sampleFrames)ToggleSample();
            if(dirtyPrefs)PlayerPrefs.Save();
            EndStream(false);
            if (!subscribed && icon == null)
                return;
            Unlisten();
            try
            {
                if (scenario != null)
                    scenario.Store.Put(Snapshot());
            }
            catch (Exception e) { Fail(e); }
            finally { CancelOld(); }
            if (button != null && ApplicationLauncher.Instance != null)
                ApplicationLauncher.Instance.RemoveModApplication(button);
            if (icon != null)
                Destroy(icon);
            theme = null;
            if (map != null)
                Destroy(map);
        }
        void Fail(Exception e)
        {
            message = e.Message;
            notice = e is FormatException || e is ArgumentException || e is OverflowException
                ? MgaLoc.T("Valor inválido. Confira a janela, a margem e os limites em Avançado.")
                : e is IOException || e is InvalidDataException ? MgaLoc.T("Falha no arquivo. Confira o caminho no diagnóstico.")
                : message.Contains("externo") || message.Contains("editado") ? MgaLoc.T("Nós alterados. Confira o mapa e substitua a cadeia se necessário.")
                : (message.Contains("Sem patch") || message.Contains("No game patch for ")) ? MgaLoc.T("Encontro fora do alcance. Verifique o limite de trechos no jogo.")
                : message.Contains("órbita") || message.Contains("Órbita") ? MgaLoc.T("A órbita mudou. Busque uma rota a partir da posição atual.")
                : MgaLoc.T("Plano indisponível. Veja o motivo no diagnóstico ou busque outra rota.");
            failure = true;
            Debug.LogError("[MGA_PC] " + e);
        }
        void Update()
        {
            SampleFrame();
            var skin = HighLogic.Skin;
            if (skin != null && (theme == null || theme.Skin != skin))
                theme = new MgaTheme(skin);
            if (button == null && ApplicationLauncher.Ready && ApplicationLauncher.Instance != null)
                button = ApplicationLauncher.Instance.AddModApplication(() => open = true, () => open = false, null, null, null, null, ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW | ApplicationLauncher.AppScenes.TRACKSTATION, icon);
            try
            {

                if (!tracking)
                {
                    Bind();
                    if (boundId != null)
                        Process();
                }
                if (pendingMap != null)
                {
                    var request = pendingMap;
                    pendingMap = null;
                    if (request == job)
                        BuildMap(request);
                }
            }
            catch (Exception e) { Finish(false); nodes.Stop(); Fail(e); }
        }
        bool visible, layoutBusy, layoutAvailable;
        PlanningJob pendingMap;
        CelestialBody[] bodies;
        Vessel layoutShip;
        // Commit structural changes only at Layout. Worker completion cannot replace rows mid-pass.
        void DrawMeasuredWindow()
        {
            if (Event.current.type == EventType.Layout)
            {
                if (open && !visible)
                    openedAt = Time.realtimeSinceStartup;
                while (queue.TryDequeue(out var done))
                {
                    try
                    {
                        done();
                    }
                    catch (Exception e) { Fail(e); }
                }
                if(!open&&runningSearch!=null)EndStream(true);
                visible = open;
                if (visible)
                {
                    layoutBusy = Busy;
                    quoteVisible = quote.Length > 0 && quotedBudget == maxTcm;
                    confirmVisible = confirmAdjustment != null && confirmAdjustment == plan && quoteVisible && Planetarium.GetUniversalTime() < quoteUntil;

                    layoutShip = Ship;
                    layoutAvailable = layoutShip != null && layoutShip.orbit != null && layoutShip.patchedConicSolver != null;
                    if (bodies == null)
                        bodies = FlightGlobals.Bodies.Where(b => b != null && b.orbit != null && b.referenceBody != null && b != b.referenceBody).ToArray();
                    try
                    {
                        long pumpStart=sampleFrames?Ticks():0;
                        PumpStream();
                        if(sampleFrames)samplePump+=Ticks()-pumpStart;
                        ReadView();
                    }
                    catch (Exception e) { Fail(e); }
                }
            }
            if (!visible || theme == null)
                return;
            float widthNeeded = wide ? 684 : ThemeGeometry.Width;
            float scale = Mathf.Min(Mathf.Clamp(GameSettings.UI_SCALE,.75f,2f),Screen.width/widthNeeded);
            if (scale <= 0) return;
            var matrix = GUI.matrix;
            var skin = GUI.skin;
            maxHeight = Mathf.Min(wide ? 750 : ThemeGeometry.Height, Screen.height/scale);
            if (Event.current.type == EventType.Layout)
                PlanLayout();
            // The minimized and Plan views take the height of their content; the others are fixed.
            bool fit = minimized || compactLayout;
            window.width = widthNeeded;
            if (!fit)
                window.height = maxHeight;
            else if (Event.current.type == EventType.Layout)
                window.height = 0;
            float shownHeight = fit ? bodyHeight + theme.Window.padding.vertical : maxHeight;
            window.x = Mathf.Clamp(window.x, 0, Mathf.Max(0, Screen.width/scale - window.width));
            window.y = Mathf.Clamp(window.y, 0, Mathf.Max(0, Screen.height/scale - shownHeight));
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                GUI.matrix = matrix * Matrix4x4.Scale(new Vector3(scale,scale,1));
                GUI.skin = theme.Skin;
                window = Window(0x4D474150, window, Draw, minimized ? "MGA_PC" : fullTitle, theme.Window,
                    Width(window.width), fit ? ExpandHeight(false) : Height(maxHeight));
            }
            finally { GUI.skin = skin; GUI.matrix = matrix; CultureInfo.CurrentCulture = culture; }
        }
        static double Num(string text) => double.Parse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
        void Field(string label, ref string value)
        {
            BeginHorizontal();
            GUILayout.Label(label, theme.Caption, Width(207));
            value = TextField(value);
            EndHorizontal();
        }
        void ClearAll()
        {
            clear = false;
            if (Busy || Ship == null || Ship.patchedConicSolver == null || Ship != layoutShip)
                throw new InvalidOperationException("Aguarde a nave ativa");
            ResetActions();
            nodes.BeforeClear();
            if (nodes.Tracked == null) review = false;
            moonBlock = "";
            failure = false;
            foreach (var node in Ship.patchedConicSolver.maneuverNodes.ToArray())
                if (node != null && Ship.patchedConicSolver.maneuverNodes.Contains(node))
                    node.RemoveSelf();
            notice = MgaLoc.T("Nós removidos. Escolha uma rota para aplicar.");
        }
        void Planner(bool submit = false)
        {

            if (bodies.Length == 0 || (!tracking && (layoutShip == null || layoutShip.orbit == null)))
            {
                if (!submit)
                    Label(MgaLoc.T("Aguardando órbitas. Selecione uma nave em órbita."));
                return;
            }
            var a = tracking ? bodies[from % bodies.Length] : layoutShip.orbit.referenceBody;
            if (!submit)
            {
                BeginHorizontal();
                if (tracking)
                {
                    CachePlannerLabels(a.bodyName,lastDestination);
                    if (Button(originDisplay))
                    {
                        queue.Enqueue(() => { from++; to = 0; ResetSearch(); });
                    }
                }
                else
                    {
                    GUILayout.Label(MgaLoc.T("Origem"),theme.Prefix);
                    GUILayout.Label(a.bodyName,theme.Heading,MinWidth(64));
                }
            }
            if (destinations.Length == 0 || !family.Contains(a))
            {
                if (!submit)
                {
                    EndHorizontal();
                    Label(MgaLoc.T("Sem destino irmão. Selecione outra origem ou nave."));
                }
                return;
            }
            var z = destinations[to % destinations.Length];
            if (!submit)
            {
                CachePlannerLabels(a.bodyName,z.bodyName);
                if (Button(destinationDisplay))
                {
                    queue.Enqueue(() => pick = !pick);
                }
                EndHorizontal();
                if (pick)
                {
                    int dest = SelectionGrid(-1, destinationNames, 3, theme.Neutral);
                    if (dest >= 0)
                        queue.Enqueue(() => { to = dest; pick = false; ResetSearch(); });
                }
                BeginHorizontal();
                GUILayout.Label(MgaLoc.T("Máx. flybys"),theme.Prefix);
                int old = ThemeGeometry.Legs(legs) - 1;
                int n = Toolbar(old, Counts);
                if (n != old)
                    queue.Enqueue(() =>
                    {
                        legs = (n + 1).ToString(CultureInfo.InvariantCulture);
                        if (exactOrder) ResetSearch();
                    });
                if (Button(windowDisplay))
                    queue.Enqueue(() => chooseWindow = !chooseWindow);
                EndHorizontal();
                if (ThemeGeometry.Warn(old+1))
                    Tint(MgaLoc.T("4 flybys levam mais tempo. Com freio lunar, são 6 encontros."),Amber);
                if (chooseWindow)
                {
                    int k = Toolbar(Array.IndexOf(Span,width), Windows);
                    if (k >= 0 && width != Span[k])
                        queue.Enqueue(() => { width = Span[k]; chooseWindow = false; });
                }
                ArrivalControls(false);

                if (exactOrder)
                {
                    Label(orderLabel);
                    if (orderWarning != null) Tint(orderWarning, Amber);
                    if (orderWindow != null) Label(orderWindow);
                    if (orderWait != null) Label(orderWait);
                }
                CompareCards();
            }
            if (submit)
            {
                if (!tracking && (Ship == null || layoutShip != Ship || Ship.orbit == null))
                    throw new InvalidOperationException("Aguarde a nave ativa");
                if (invalidBudget) throw new FormatException();
                double epoch = Planetarium.GetUniversalTime();
                var catalog = family.Select(b => KspBodySnapshot.Capture(b, epoch)).ToArray();
                var tree = new Search.Hierarchy();
                foreach (var item in catalog)
                    tree.Add(a.referenceBody.bodyName, item);
                foreach (var moon in bodies.Where(x => family.Contains(x.referenceBody)))
                    tree.Add(moon.referenceBody.bodyName, KspBodySnapshot.Capture(moon, epoch));
                var task = new PlanningJob
                {
                    From = catalog.Single(b => b.Name == a.bodyName),
                    To = catalog.Single(b => b.Name == z.bodyName),
                    Tree = tree,
                    Catalog = catalog,
                    Via = catalog.Where(b => b.Name != z.bodyName && (!customVia || via.Contains(b.Name))).ToArray(),
                    PreviewMoon = previewMoon,
                    EncounterLimit = Math.Min(6, (int)GameSettings.CONIC_PATCH_LIMIT),
                    Name = Ship?.vesselName,
                    Parent = a.referenceBody.bodyName,
                    Vessel = tracking ? (StateVector?)null : KspOrbitAdapter.At(Ship.orbit, epoch),
                    Grid = grid && !exactOrder,
                    Start = Num(start),
                    AutomaticBudget = budget == "auto",
                    Budget = budget == "auto" ? 0 : Num(budget),
                    Margin = margin == "auto" ? 0 : 1000 * Num(margin),
                    Legs = ThemeGeometry.Legs(legs),
                    Milliseconds = unlimited&&!exactOrder&&!grid?10000:int.Parse(milliseconds, CultureInfo.InvariantCulture),
                    Dsm = dsm,
                    Multi = multi,
                    Capture = capture != 0
                };
                if (planeMode != 0)
                {
                    if (!task.Vessel.HasValue) throw new InvalidOperationException(MgaLoc.T("Selecione uma nave para orientar a chegada."));
                    double angle = planeMode == 1 ? 0 : planeMode == 2 ? 90 : Num(planeDegrees);
                    if (!(angle >= 0 && angle <= 90)) throw new ArgumentException(MgaLoc.T("Digite uma inclinação de 0° a 90° e escolha o sentido."));
                    task.Inclination = retrograde ? 180 - angle : angle;
                }
                if (exactOrder)
                {
                    string issue = task.SetOrder(flybyOrder, width == "auto");
                    if (issue != null)
                    {
                        ResetSearch();
                        notice = issue;
                        failure = true;
                        return;
                    }
                }
                if (budget == "auto")
                    task.Budget = task.Ordered?.Budget ?? Search.Arrival.Budget(task.From, task.To, task.Legs);
                task.Width = ThemeGeometry.WindowSeconds(width, Search.Arrival.Window(task.From, task.To));
                if (margin == "auto")
                {
                    task.AutoMargin = true;
                    task.Margin = Search.Arrival.Margin(task.To);
                }
                if (capture == 3 || capture==1)
                {
                    double km = string.IsNullOrWhiteSpace(parkingKm) ? 0 : Num(parkingKm);
                    var r=Search.PeriapsisSafety.CircularRadius(task.To,task.Margin,km,capture==3,out bool clamped);
                    Debug.Log(FormattableString.Invariant($"[MGA_PC][ARRIVAL] target={task.To.Name} high={capture==3} requestedKm={km:R} radiusM={r:R} clamped={clamped} lunar={task.PreviewMoon}"));
                    if(capture==3) task.Apo=task.Parking=r;
                    else task.FixedCircle=r;
                }
                if (capture == 2)
                    task.Apo = apo.EndsWith("%") ? Num(apo.TrimEnd('%')) * .01 * z.sphereOfInfluence : Num(apo);
                Launch(task);
                return;
            }
            if (grid && !layoutBusy && work == null && map != null && job?.Map != null)
            {
                Label(mapCaption);
                var rect = GUILayoutUtility.GetRect(300, 250);
                GUI.DrawTexture(rect, map);
                var pt = Event.current.mousePosition;
                string hover = MgaLoc.T("Mova o cursor sobre o mapa");
                if (rect.Contains(pt))
                {
                    int x = Mathf.Clamp((int)(64 * (pt.x - rect.x) / rect.width), 0, 63), y = Mathf.Clamp((int)(64 * (1 - (pt.y - rect.y) / rect.height)), 0, 63);
                    hover = MgaLoc.T("Partida em ") + calendar.Duration(job.Map.Departure[x]) + MgaLoc.T(" • voo ") + calendar.Duration(job.Map.Duration[y]) + " • " + Human.Speed(job.Map.Cost[x + 64 * y]) + " m/s";
                    if (Event.current.type == EventType.MouseDown)
                    {
                        Event.current.Use();
                        var current = job;
                        queue.Enqueue(() => { if (job == current && grid) Launch(current, x + 64 * y); });
                    }
                }
                Label(hover);
            }
        }
        void Launch(PlanningJob request, int cell = -1)
        {
            if (runningSearch!=null || work != null || Busy || Time.realtimeSinceStartup - lastClick < .5f)
                return;
            if(searchTask!=null&&!searchTask.IsCompleted){
                notice=MgaLoc.T("Encerrando a busca anterior. Tente novamente em instantes.");
                return;
            }
            lastClick = Time.realtimeSinceStartup;
            searchAt = lastClick;
            if (!tracking && nodes.ReleaseDeletedPreview(Planetarium.GetUniversalTime()))
                review = false;
            pendingJob = request;
            Ux("ui_search_start");
            notice = moonBlock = refit = "";
            failure = false;
            searched = false;
            InvalidateCards();
            ResetActions();
            int ticket = ++generation;
            cachedResults = null;
            summaries = null;
            confirmAdjustment = null;
            if (map != null)
                Destroy(map);
            map = null;
            pendingMap = null;
            var dispatch = Search.SearchPerf.Now;
            EndStream(false);
            if(unlimited&&!request.Grid&&request.Ordered==null){
                job=null;plan=null;file="";
                StartStream(request);
                return;
            }
            var cts = work = new CancellationTokenSource();
            message = MgaLoc.T("Calculando…");
            plan = null;
            job = null;
            file = "";
            Task.Run(() =>
            {
                Exception error = null;
                try
                {
                    request.Run(cts.Token, cell);
                }
                catch (Exception e) { error = e; }
                queue.Enqueue(() =>
                {
                    var elapsed = Search.SearchPerf.Now-dispatch;
                    Debug.Log(request.Metrics+FormattableString.Invariant($" dispatchMs={Search.SearchPerf.Ms(elapsed-request.Perf.Total):F2} cancelled={cts.IsCancellationRequested} error={error!=null}"));
                    if (ticket == generation)
                    {
                        pendingJob = null;
                        Ux("ui_search_done", "routes=" + request.Results.Count + " cancelled=" + cts.IsCancellationRequested + " error=" + (error != null));
                    }
                    bool stale = ticket != generation || work != cts || cts.IsCancellationRequested;
                    if (work == cts)
                        work = null;
                    cts.Dispose();
                    if (stale)
                    {
                        if (ticket == generation)
                            message = notice = MgaLoc.T("Busca cancelada. Ajuste a janela e tente novamente.");
                        return;
                    }
                    if (error is OperationCanceledException)
                    {
                        message = notice = MgaLoc.T("Busca cancelada. Ajuste a janela e tente novamente.");
                        return;
                    }
                    if (error != null)
                    {
                        Fail(error);
                        return;
                    }
                    searched = !request.Grid || cell >= 0;
                    job = request;
                    InvalidateCards();
                    selected = 0;
                    message = job.Message;
                    if (job.Results.Count > 0)
                    {
                        plan = job.Results[0].Plan;
                        cachedResults = job.Results.Select(x => x.Plan).ToArray();
                        summaries = job.Results.Select(x => FormattableString.Invariant($"{x.Path.DeltaV:F1} m/s   ") + string.Join(" → ", x.Bodies.Select(b => b.Name))).ToArray();
                        tab = Flow.Plan;
                        scroll = Vector2.zero;
                        focusBest = autoSelect = true;
                    }
                    if (job.Grid && cell < 0)
                    {
                        pendingMap = job;
                    }
                });
            });
        }
        string mapCaption = "";
        void BuildMap(PlanningJob request)
        {
            if (map != null)
                Destroy(map);
            map = new Texture2D(64, 64);
            map.filterMode = FilterMode.Point;
            var low = request.Map.Cost.Min();
            mapCaption = request.From.Name + " → " + request.To.Name + MgaLoc.T(" • mínimo ") + Human.Speed(low) + MgaLoc.T(" m/s • clique no mapa");
            for (int i = 0; i < 4096; i++)
            {
                var cost = request.Map.Cost[i];
                map.SetPixel(i % 64, i / 64, double.IsInfinity(cost) ? Color.black : Color.Lerp(Color.cyan, Color.red, (float)(cost / low - 1)));
            }
            map.Apply();
        }
        void Import(bool legacy)
        {
            if (Busy)
                return;
            EndStream(false);
            generation++;
            work?.Cancel();
            InvalidateCards();
            cachedResults = null;
            summaries = null;
            confirmAdjustment = null;
            file = NodeChain.FileName(legacy);
            plan = null;
            job = null;
            try
            {
                plan = NodeChain.Load(legacy);
                selected = 0;
                InvalidateCards();
                ResetActions();
                tab = 1;
                message = file;
            }
            catch { tab = 2; throw; }
        }
    }
}
