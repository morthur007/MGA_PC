// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using static UnityEngine.GUILayout;
using static MGA_PC.KSP.Human;
namespace MGA_PC.KSP
{
    public sealed partial class FlightHarness
    {
        static string[] Tabs = { MgaLoc.T("Planejar"), MgaLoc.T("Inspecionar"), MgaLoc.T("Voar") };
        static string[] Counts = { "0", "1", "2", "3", "4" };
        static string[] Windows = { MgaLoc.T("Automática"), MgaLoc.T("Curta"), MgaLoc.T("Padrão"), MgaLoc.T("Longa") };
        static readonly string[] Span = ThemeGeometry.Spans;
        int planeMode;
        bool retrograde;
        string planeDegrees = "30";
        static string[] PlaneModes() => new[] { MgaLoc.T("Livre"), MgaLoc.T("Equatorial"), MgaLoc.T("Polar"), MgaLoc.T("Personalizada") };
        static string[] Senses() => new[] { MgaLoc.T("Prógrada"), MgaLoc.T("Retrógrada") };
        static string[] planes=PlaneModes(), senses=Senses();
        static string[] Captures = { MgaLoc.T("Passagem"), MgaLoc.T("Circular baixa"), MgaLoc.T("Elíptica (mín. Δv)"), MgaLoc.T("Circular alta") };
        static string[] Orders = { MgaLoc.T("Menor Δv total"), MgaLoc.T("Menor Δv ida"), MgaLoc.T("Mais rápida") };
        static string[] Headings = { MgaLoc.T("Ida + flybys"), MgaLoc.T("Chegada"), MgaLoc.T("Total (m/s)"), MgaLoc.T("Duração") };
        // Meaning only: Tint maps these to the OK, warning and error styles.
        static readonly Color Plain=Color.white, Green=Color.green, Amber=Color.yellow, Red=Color.red;
        bool quoteVisible, confirmVisible, compactLayout;
        bool minimized, advanced, wide, clean, pick, chooseWindow, customVia, previewMoon = true, review, focusBest, searched, failure;
        int sort, liveCount, shown;
        float openedAt, searchAt = -1;
        // Heights measured on Repaint and applied on the next Layout.
        float maxHeight, bodyHeight, listContent, listHeight, listChrome = 400; // first-frame estimate
        string title = "", notice = "", refit = "", badge = "", progress = "", block = "", warning = "", moonBlock = "";
        string[] destinationNames = Array.Empty<string>();
        CelestialBody[] family = Array.Empty<CelestialBody>(), destinations = Array.Empty<CelestialBody>();
        CelestialBody origin;
        PlanningJob pendingJob;
        Card[] cards, ranked;
        Card Current => cards != null && selected >= 0 && selected < cards.Length ? cards[selected] : null;
        readonly Queue<string> history = new Queue<string>();
        void Ux(string key, string extra = "")
        {
            float t = UnityEngine.Time.realtimeSinceStartup;
            var line = FormattableString.Invariant($"{key} openMs={(t - openedAt) * 1000:F0} searchMs={(searchAt < 0 ? -1 : (t - searchAt) * 1000):F0} {extra}");
            Debug.Log("[MGA_PC][UX] " + line);
            if (history.Count == 10)
                history.Dequeue();
            history.Enqueue(line);
        }
        void ResetActions()
        {
            confirmAdjustment = null;
            apply.CancelConfirmation();
            quote = "";
            needed = 0;
            clear = false;
        }
        static void SetLanguage(string language)
        {
            MgaLoc.Select(language);
            Tabs = new string[] { MgaLoc.T("Planejar"), MgaLoc.T("Inspecionar"), MgaLoc.T("Voar") };
            Windows = new string[] { MgaLoc.T("Automática"), MgaLoc.T("Curta"), MgaLoc.T("Padrão"), MgaLoc.T("Longa") };
            planes=PlaneModes(); senses=Senses();
            Captures = new string[] { MgaLoc.T("Passagem"), MgaLoc.T("Circular baixa"), MgaLoc.T("Elíptica (mín. Δv)"), MgaLoc.T("Circular alta") };
            Orders = new string[] { MgaLoc.T("Menor Δv total"), MgaLoc.T("Menor Δv ida"), MgaLoc.T("Mais rápida") };
            Headings = new string[] { MgaLoc.T("Ida + flybys"), MgaLoc.T("Chegada"), MgaLoc.T("Total (m/s)"), MgaLoc.T("Duração") };
            MidHint=new GUIContent(MgaLoc.T("Média"),MgaLoc.T("0 usa a média geométrica entre o Pe seguro e a SOI."));
            AutoHint=new GUIContent("Auto",MgaLoc.T("0 usa o periastro seguro."));
        }
        void ResetView()
        {
            SetLanguage("en");
            pickingFlyby = false;
            width = ThemeGeometry.Automatic;
            legs = "3";
            origin = null;
            family = destinations = Array.Empty<CelestialBody>();
            destinationNames = Array.Empty<string>();
            history.Clear();
            notice = refit = moonBlock = block = warning = progress = "";
            searchAt = -1;
            pendingJob = null;
            displayedRate = -1;
            displayedPacked = false;
            applyDisplay = null;
            view.Invalidate();
            failure = minimized = advanced = wide = clean = pick = chooseWindow = customVia = autoSelect = review = focusBest = searched = false;
            previewMoon = true;
            sort = 0;
            ResetActions();
            InvalidateCards();
        }
        void InvalidateCards()
        {
            cards = ranked = null;
            cardRects.Clear();
            shown = 6;
            view.Invalidate();
        }
        void ResetSearch()
        {
            EndStream(false);
            if (work != null)
                work.Cancel();
            grid = false;
            pendingMap = null;
            job = null;
            plan = null;
            cachedResults = null;
            summaries = null;
            selected = 0;
            autoSelect = focusBest = false;
            notice = moonBlock = refit = "";
            failure = searched = false;
            ResetActions();
            InvalidateCards();
        }
        void GoTab(int target)
        {
            if(target==Flow.Fly&&runningSearch!=null)EndStream(true);
            ResetActions();
            tab = target;
            scroll = Vector2.zero;
            view.Invalidate();
            if (tab == Flow.Fly && !tracking && nodes.Tracked != null)
            {
                if (cachedResults == null || !cachedResults.Contains(nodes.Tracked))
                {
                    cachedResults = (cachedResults ?? Array.Empty<FlightPlan>()).Concat(new[] { nodes.Tracked }).ToArray();
                    InvalidateCards();
                }
                int active = Array.FindIndex(cachedResults, p => p != null && nodes.Active(p));
                if (active >= 0)
                {
                    selected = active;
                    plan = cachedResults[active];
                }
            }
        }
        void SelectRoute(int i, bool inspect)
        {
            if(i<0 || i>=(cachedResults?.Length ?? job?.Results.Count ?? 0))return;
            synchronizationRequest=synchronizationOffer=null;
            if(selected!=i)newVersion=-1;
            selected = i;
            plan = cachedResults != null ? cachedResults[i] : job?.Results[i].Plan ?? plan;
            if(plan!=null)Debug.Log(FormattableString.Invariant($"[MGA_PC] select version={plan.searchVersion} phase={plan.searchPhase} seed={plan.returnSeed} total={plan.departure.total:R} moon={plan.selectedMoon}"));
            nodes.SwitchingRoute(plan);
            notice = moonBlock = "";
            failure = false;
            ResetActions();
            view.Invalidate();
            if (inspect)
                GoTab(Flow.After(false, true));
            Ux("ui_route_selected", "index=" + i + " route=" + Search.RefitFailure.RouteOf(plan) + " reason=manual");
        }
        GameCalendar calendar;
        IDateTimeFormatter formatter;
        string orderLabel, orderWindow, orderWait, orderWarning;
        void CacheOrder(double now)
        {
            orderWindow = orderWait = orderWarning = null;
            if (!exactOrder || origin == null || destinations.Length == 0) return;
            orderLabel = origin.bodyName + " → " + (flybyOrder.Count == 0 ? "" : string.Join(" → ", flybyOrder) + " → ") +
                destinationNames[to % destinations.Length];
            int count = plan?.RequiredEncounters ?? (flybyOrder.Count + 1);
            orderLabel += " • " + (plan != null && plan.resonantPair > 0
                ? MgaLoc.Format("Retorno ressonante {0}:1 • {1} encontros",plan.returnYears,count)
                : MgaLoc.Format("Encontros necessários: {0}",count));
            int limit = Math.Min(6, (int)GameSettings.CONIC_PATCH_LIMIT);
            if (count > limit) orderWarning = PlanningJob.PatchWarning(count, limit);
            if (job?.Ordered != null && job.Ordered.Searched > 0)
                orderWindow = MgaLoc.T("Janela pesquisada: ") + calendar.Duration(job.Start) + " – " +
                    calendar.Duration(job.Start + job.Ordered.Searched);
            var departure = plan?.departure?.ut;
            if (!departure.HasValue && job?.Ordered != null && job.Results.Count > 0)
                departure = job.Results[0].Path.Tau[0] + job.From.ReferenceUT;
            if (departure.HasValue)
                orderWait = (departure.Value > now ? MgaLoc.T("Espera até a partida: ") + calendar.Duration(departure.Value - now) :
                    MgaLoc.T("Partida anterior")) + " • " + calendar.Date(departure.Value);
        }

        void ReadView()
        {
            var activeCalendar = KSPUtil.dateTimeFormatter;
            if (formatter != activeCalendar || calendar == null ||
                calendar.Day != activeCalendar.Day || calendar.Year != activeCalendar.Year)
            {
                calendar = new GameCalendar(activeCalendar.Day, activeCalendar.Year, activeCalendar.PrintDateCompact);
                formatter = activeCalendar;
                budgetDays = null;
                InvalidateCards();
            }
            var a = tracking ? (bodies.Length > 0 ? bodies[from % bodies.Length] : null) : layoutShip?.orbit?.referenceBody;
            if (origin != a)
            {
                view.Invalidate();
                origin = a;
                family = a == null ? Array.Empty<CelestialBody>() : bodies.Where(b => b.referenceBody == a.referenceBody).ToArray();
                destinations = family.Where(b => b != a).ToArray();
                destinationNames = destinations.Select(b => b.bodyName).ToArray();
            }
            if (cards == null)
            {
                int n = cachedResults?.Length ?? job?.Results.Count ?? (plan == null ? 0 : 1);
                cards = new Card[n];
                for (int i = 0; i < n; i++)
                    cards[i] = new Card(i, cachedResults != null ? cachedResults[i] : job == null ? plan : null, calendar, job != null && i < job.Results.Count ? job.Results[i] : null);
                ranked = Card.Rank(hiddenPin<0?cards:cards.Where(x=>x.Index!=hiddenPin).ToArray(), sort, clean);
                if (focusBest && ranked.Length > 0)
                {
                    var best = ranked[0];
                    selected = best.Index;
                    plan = cachedResults?[selected];
                    if (Flow.LogSelection(autoSelect, searchAt >= 0, job != null))
                        Ux("ui_route_selected", "auto=true index=" + selected + " route=" + Search.RefitFailure.RouteOf(plan) + " reason=rank");
                    shown = Math.Max(shown, Array.IndexOf(ranked, best) + 1);
                }
                autoSelect = focusBest = false;
            }
            double now = Planetarium.GetUniversalTime();
            currentSecond = (long)now;
            var orbit = layoutAvailable ? layoutShip.orbit : null;
            var live = layoutAvailable ? layoutShip.patchedConicSolver.maneuverNodes : null;
            if (!view.Refresh(UnityEngine.Time.realtimeSinceStartup, layoutShip, orbit, live))
                return;
            int total = live?.Count(n=>!nodes.IsProbe(n)) ?? 0;
            liveCount = total;
            CacheOrder(now);
            title = Current?.Route ?? (destinations.Length > 0 ? origin.bodyName + " → " + destinationNames[to % destinations.Length] : MgaLoc.T("Escolha uma órbita"));
            if (title.Length > 48)
                title = title.Substring(0, 20) + " … " + title.Substring(title.Length - 22);
            badge = tracking ? MgaLoc.T("Estação de rastreamento") : TimeWarp.CurrentRate.ToString("0.#", CultureInfo.InvariantCulture) + "x     " + (total > 0 ? MgaLoc.T("Plano ativo • ") + total + MgaLoc.T(" nós") : MgaLoc.T("Sem plano ativo"));
            if(review && !tracking) badge=Flow.ReviewBadge;
            int index = RailIndex;
            bool packed = layoutAvailable && layoutShip.packed;
            float detected = packed ? TimeWarp.CurrentRate : index < 0 ? 0 : TimeWarp.fetch.warpRates[index];
            if (detected != displayedRate || packed != displayedPacked || rateLanguage != MgaLoc.Language)
            {
                displayedRate = detected;
                displayedPacked = packed;
                rateLanguage = MgaLoc.Language;
                railLabel = detected.ToString("G", CultureInfo.InvariantCulture) + "x";
                keepLabel = detected > 1 ? MgaLoc.Format("Manter {0} após aplicar", railLabel) : MgaLoc.T("Manter warp após aplicar");
                applyDisplay = null;
            }
            block = warning = "";
            if (layoutAvailable)
            {
                var v = layoutShip;
                block = ApplyBlock(v);
                if (v.mainBody.atmosphere && v.altitude <= v.mainBody.atmosphereDepth)
                    badge += MgaLoc.T(" • Em atmosfera");
                if (block.Length == 0 && !v.packed)
                {
                    if (plan != null && detected > 1 && Imminent(v, plan, detected))
                        warning = MgaLoc.T("Manobra próxima. Confira o horário e reaplique em 1x.");
                    else if (WarpReason(v) != null)
                        warning = MgaLoc.T("Warp orbital indisponível. Use warp orbital ou prossiga em 1x.");
                }
            }
            if (pendingJob == null) progress = "";
            else
            {
                var perf=pendingJob.Perf;
                var stage=pendingJob.Ordered != null && perf.Stage == 1 ?
                    MgaLoc.T("Janela pesquisada: ") + calendar.Duration(pendingJob.Ordered.Searched) :
                    perf.Stage==3 ? MgaLoc.T("Marcha 3 • chegada") : perf.Stage==1 ?
                    MgaLoc.T("Marchas 1 e 2 (")+System.Threading.Volatile.Read(ref perf.Finished)+"/"+perf.Generated+MgaLoc.T(" seq.)") : MgaLoc.T("Preparando");
                progress=MgaLoc.T("Buscando • ")+stage+" • "+Number(UnityEngine.Time.realtimeSinceStartup-searchAt,"0.0")+" s";
            }
            if (!minimized)
                ReadFlight(now);
            fullTitle="MGA_PC: " + title;
            flyBadge=badge+(plan?.Brake==null?"":"\n"+MgaLoc.T("  •  Freio ").TrimStart(' ','•')+plan.selectedMoon);
            CacheSteps();
            if(advanced) CacheDiagnostics();
        }
        readonly ViewCache view = new ViewCache();
        long currentSecond;
        static string ApplyBlock(Vessel v)
        {
            if (v.mainBody.atmosphere && v.altitude <= v.mainBody.atmosphereDepth)
                return MgaLoc.T("Em atmosfera. Suba acima dela antes de aplicar.");
            if (v.ctrlState.mainThrottle > 0 || v.FindPartModulesImplementing<ModuleEngines>().Any(e => e.finalThrust > 0))
                return MgaLoc.T("Motor ativo. Zere o acelerador e aguarde o fim do empuxo.");
            if (v.situation != Vessel.Situations.ORBITING || v.orbit.PeA <= v.mainBody.atmosphereDepth)
                return MgaLoc.T("Órbita instável. Eleve o periastro antes de aplicar.");
            return "";
        }
        string WindowName()
        {
            int i = Array.IndexOf(Span, width);
            return i < 0 ? MgaLoc.T("Personalizada") : Windows[i];
        }
        void Tint(string s, Color c) => GUILayout.Label(s,c==Red ? theme.Alert : c==Amber ? theme.Caution : c==Green ? theme.Success : theme.Body);
        void Link(string text, Action run, GUIStyle style=null)
        {
            if (GUILayout.Button(text,style ?? theme.Neutral))
                queue.Enqueue(run);
        }
        void Primary(string text, Action run)
        {
            var style = replacePlan != null && replacePlan==plan && tab==1 ? theme.Danger : theme.Main;
            if (GUILayout.Button(text,style,ExpandWidth(true)))
                queue.Enqueue(run);
        }
        string fullTitle = "MGA_PC", flyBadge;
        string originDisplay, destinationDisplay, windowDisplay, applyDisplay, warpDisplay;
        string lastOrigin, lastDestination, lastWindow, lastCode;
        string[] scheduleLabels=Array.Empty<string>();
        int nextIndex;
        void CachePlannerLabels(string a,string b)
        {
            if(lastOrigin==a && lastDestination==b && lastWindow==width && lastCode==MgaLoc.Language) return;
            lastOrigin=a; lastDestination=b; lastWindow=width; lastCode=MgaLoc.Language;
            originDisplay=MgaLoc.T("Origem › ")+a;
            destinationDisplay=MgaLoc.T("Destino • ")+b;
            windowDisplay=MgaLoc.T("Janela • ")+WindowName();
        }
        FlightNode[] orderedSteps=Array.Empty<FlightNode>();
        static readonly Comparison<FlightNode> ByUT=(a,b)=>a.ut.CompareTo(b.ut);
        void CacheSteps()
        {
            var list=nodes.Schedule;
            if(!Flow.ShowFlight(review) || !canAdjust || list==null) {scheduleLabels=Array.Empty<string>();return;}
            if(orderedSteps.Length!=list.Length) orderedSteps=new FlightNode[list.Length];
            Array.Copy(list,orderedSteps,list.Length);
            Array.Sort(orderedSteps,ByUT);
            list=orderedSteps;
            if(scheduleLabels.Length!=list.Length) scheduleLabels=new string[list.Length];
            nextIndex=Array.FindIndex(list,x=>x.ut>currentSecond);
            if(nextIndex<0) nextIndex=list.Length;
            for(int i=0;i<list.Length;i++)
            {
                var step=list[i];
                string state=i<nextIndex ? MgaLoc.T("Passada") : i==nextIndex ? MgaLoc.T("Próxima") : MgaLoc.T("Pendente");
                scheduleLabels[i]=state+":   "+NodeName(step.kind,step.body,plan?.selectedMoon)+"     "+calendar.Date(step.ut);
            }
        }
        // Decided once per Layout pass so every later event sees the same controls and heights.
        void PlanLayout()
        {
            compactLayout = !minimized && tab==0 && !advanced && !exactOrder && !pick && !chooseWindow && !grid && !review &&
                !failure && notice.Length==0 && moonBlock.Length==0 && maxHeight>=ThemeGeometry.Height && !ThemeGeometry.Warn(ThemeGeometry.Legs(legs));
            listHeight = ThemeGeometry.ListHeight(listContent, maxHeight - theme.Window.padding.vertical - listChrome);
        }
        void Draw(int id)
        {
            BeginVertical();
            try { DrawBody(); }
            finally
            {
                EndVertical();
                if (Event.current.type == EventType.Repaint)
                {
                    bodyHeight = GUILayoutUtility.GetLastRect().height;
                    // Everything except the route viewport.
                    if (compactLayout && ranked != null && ranked.Length > 1)
                        listChrome = bodyHeight - listHeight;
                }
            }
        }
        void DrawBody()
        {
            BeginHorizontal();
            GUILayout.Label(badge,theme.Caption,Height(29));
            if (Narrow(minimized ? MgaLoc.T("Abrir") : MgaLoc.T("Recolher"), 76))
                queue.Enqueue(() => minimized = !minimized);
            if (Narrow("×", 30))
            {
                open = false;
                if (button != null)
                    button.SetFalse(false);
            }
            EndHorizontal();
            // The buttons above consume their own clicks first.
            GUI.DragWindow(new Rect(0, 0, window.width, theme.Window.padding.top + 29));
            if (minimized)
                return;
            Rule();
            int desired = Toolbar(tab, Tabs);
            if (desired != tab && !layoutBusy && work == null)
                queue.Enqueue(() => GoTab(desired));
            bool compact = compactLayout;
            if (!compact)
            {
                scroll = BeginScrollView(scroll, false, false, ExpandHeight(true));
                BeginVertical(theme.Content, Width(InnerWidth));
            }
            try
            {
                if (review && !tracking)
                {
                    Tint(Flow.ReviewBadge, Amber);
                    Link(Flow.Action(ScreenState.Restore, 0, false), ValidateRestored);
                }
                if (nodes.Probing)
                {
                    Tint(MgaLoc.T("Sondando encontros…"),Amber);
                    Link(MgaLoc.T("Cancelar sondagem"),nodes.CancelProbe);
                }
                if (nodes.Active(plan) && nodes.EncounterWarning!=null) Tint(nodes.EncounterWarning,Amber);
                if (nodes.HasProbes) Tint(MgaLoc.T("Sonda de trajetória de 0 m/s — não executar."),Amber);
                if (!string.IsNullOrEmpty(nodes.Incomplete)) Tint(nodes.Incomplete,Red);
                bool enabledBefore = GUI.enabled;
                GUI.enabled = !layoutBusy && work == null;
                try
                {
                    if(newVersion>=0&&displayed!=null&&selected==hiddenPin){
                        int upgrade=newVersion;var owner=displayed;
                        if(tab==0)Link(MgaLoc.T("Inspecionar versão mantida"),()=>GoTab(1));
                        Tint(MgaLoc.T("Há uma versão melhor da rota selecionada."),Amber);
                        Link(MgaLoc.T("Selecionar nova versão"),()=>{if(displayed==owner)SelectRoute(upgrade,false);});
                    }
                    if(tab==0&&runningSearch!=null)CompareCards();
                    else if (tab == 0)
                        Planner();
                    else if (tab == 1)
                        Inspect();
                    else
                        Fly();
                }
                finally { GUI.enabled = enabledBefore; }
                Link(advanced ? MgaLoc.T("−  Avançado / Diagnóstico") : MgaLoc.T("+  Avançado / Diagnóstico"), () => advanced = !advanced,theme.Drawer);
                if (advanced)
                {
                    BeginVertical(theme.Card);
                    try { Drawer(); } finally { EndVertical(); }
                }
            }
            catch (Exception e) { Fail(e); }
            if (!compact)
            {
                EndVertical();
                EndScrollView();
            }
            Rule();
            if (clear)
            {
                BeginHorizontal();
                Link(MgaLoc.T("Manter nós"), () => clear = false);
                Link(MgaLoc.T("Remover todos os nós"), ClearAll,theme.Danger);
                EndHorizontal();
                return;
            }
            if(runningSearch!=null){StreamFooter();return;}
            if (work != null)
            {
                Label(progress);
                Primary(MgaLoc.T("Cancelar busca"), () => work?.Cancel());
                return;
            }
            if (layoutBusy)
            {
                Label(MgaLoc.T("Aguarde a verificação das manobras…"));
                return;
            }
            if (failure)
            {
                Tint(notice, Red);
                BeginHorizontal();
                if (ranked?.Length > 1) NextClean();
                Link(MgaLoc.T("Ver diagnóstico"), () => { advanced = true; scroll.y = 100000; });
                Link(MgaLoc.T("Replanejar"), () => { failure = false; notice = ""; GoTab(0); });
                EndHorizontal();
            }
            else if (notice.Length > 0)
                Tint(notice, Green);
            if (moonBlock.Length > 0)
            {
                Tint(moonBlock, Red);
                if(plan!=null && synchronizationOffer==plan){
                    Tint(MgaLoc.T("A órbita mudou. A ressincronização ajusta a partida e os encontros mantendo a lua e o ramo."),Red);
                    var selectedPlan=plan;
                    Link(MgaLoc.T("Ressincronizar e aplicar"),()=>{
                        if(plan!=selectedPlan || synchronizationOffer!=selectedPlan)return;
                        synchronizationRequest=plan;
                        moonBlock="";
                        ApplyAll();
                    });
                }
                if (plan?.Brake != null)
                    Link(MgaLoc.T("Usar captura direta"), () => SwitchBrake(null, true));
                NextClean();
                return;
            }
            if (tab == 0)
            {
                BeginHorizontal();
                if (Narrow(MgaLoc.T("Ir para Voar"),130)) queue.Enqueue(()=>GoTab(2));
                if (destinations.Length > 0 && family.Contains(origin))
                    Primary(grid ? MgaLoc.T("Gerar mapa de partidas") : Flow.Action(ScreenState.Start, 0, false), () => Planner(true));
                else
                    Link(MgaLoc.T("Rever origem"), () => { if (tracking) from++; origin = null; });
                EndHorizontal();
            }
            else if (tab == 1)
            {
                if (plan == null || !layoutAvailable)
                {
                    Primary(MgaLoc.T("Voltar a Planejar"), () => GoTab(0));
                    return;
                }
                if (nodes.Active(plan) && liveCount > 0 && !failure && recognizedAll && nodes.Schedule?.Length == liveCount)
                {
                    Primary(MgaLoc.T("Ir para Voar"), () => GoTab(2));
                    return;
                }
                ApplyFooter();
            }
            else
            {
                BeginHorizontal();
                if(Narrow(MgaLoc.T("Planejar"),70)) queue.Enqueue(()=>GoTab(0));
                if(Narrow(MgaLoc.T("Inspecionar"),83)) queue.Enqueue(()=>GoTab(1));
                if(liveCount>0 && GUILayout.Button(MgaLoc.T("Limpar nós"),theme.Danger,ExpandWidth(false))) queue.Enqueue(()=>clear=true);
                FlyFooter();
                EndHorizontal();
            }
        }
        float displayedRate;
        bool displayedPacked;
        string rateLanguage, keepLabel, railLabel;
        string footerCode;
        ScreenState lastState;
        int lastCount;
        bool lastExisting,lastKeep;
        void ApplyFooter()
        {
            var state = Flow.State(searched, plan != null, block.Length > 0, replacePlan == plan, false, false, false);
            if(applyDisplay==null || lastState!=state || lastCount!=plan.nodes.Length || lastExisting!=(liveCount>0) || lastKeep!=keep || footerCode!=MgaLoc.Language)
            {
                lastState=state; lastCount=plan.nodes.Length; lastExisting=liveCount>0; lastKeep=keep; footerCode=MgaLoc.Language;
                applyDisplay=Flow.Action(state,lastCount,lastExisting);
                warpDisplay = displayedPacked ? MgaLoc.Format("Já em trilhos → recalcula → aplica → mantém {0}", railLabel) :
                    MgaLoc.Format("Tenta {0} → recalcula → aplica → ", railLabel) +
                    (keep ? MgaLoc.Format("mantém {0}", railLabel) : MgaLoc.T("volta a 1x"));
            }
            if (state == ScreenState.Unsafe)
            {
                Tint(block, Amber);
                Link(Flow.Action(state, 0, false), () => view.Invalidate());
                return;
            }
            if (replacePlan == plan) Tint(MgaLoc.T("Os nós atuais serão apagados. Confirme para continuar."),Red);
            else if (warning.Length > 0) Tint(warning,Amber);
            else Label(warpDisplay);
            BeginHorizontal();
            if (replacePlan == plan)
                Link(MgaLoc.T("Cancelar"), ResetActions);
            else if (Narrow(MgaLoc.T("Planejar"),130)) queue.Enqueue(()=>GoTab(0));
            Primary(applyDisplay, ApplyAll);
            EndHorizontal();
        }
        void ApplyAll()
        {
            if (Busy || plan == null || Ship != layoutShip || layoutShip?.orbit == null)
                return;
            block = ApplyBlock(layoutShip);
            view.Invalidate();
            if (block.Length > 0)
                return;

            Request(false, true);
        }
        // Every table sits in a card inside a content group.
        void Table(string[] cells,bool values=false)
        {
            int gap=Mathf.Max(theme.Body.margin.right,theme.Body.margin.left);
            float cell=ThemeGeometry.Cell(InnerWidth,theme.Content.padding.horizontal+theme.Card.margin.horizontal+
                theme.Card.padding.horizontal+theme.Body.margin.horizontal,gap,4);
            BeginHorizontal();
            for(int i=0;i<4;i++)
                GUILayout.Label(cells[i],cells==Headings ? theme.Caption : values && i==2 ? theme.Number : theme.Body,Width(cell));
            EndHorizontal();
        }
        Vector2 routeScroll;
        // Rectangles are in scroll-content coordinates. Only Repaint exposes
        // the final group bounds. Child buttons consume their own input first.
        readonly Dictionary<int,Rect> cardRects = new Dictionary<int,Rect>();
        void CompareCards()
        {
            if (work == null && job?.Unoriented > 0)
                Tint(MgaLoc.Format("{0} rota(s) sem solução de inclinação. Revise o ângulo ou use Livre.",job.Unoriented),Amber);
            if (planeMode != 0 && capture==0)
                Tint(MgaLoc.T("Inclinação de passagem via TCM."),Amber);
            else if(runningSearch==null) previewMoon = Toggle(previewMoon,MgaLoc.T("Freio lunar  <size=11><color=#8393A0>em todas as rotas</color></size>"));
            if (work == null && job?.Returns != null && job.Returns.Completed < job.Returns.Total)
                Tint(MgaLoc.Format("Busca parcial de ressonâncias: {0}/{1} sequências examinadas, {2} concluídas. Aumente o tempo de busca.",
                    job.Returns.Checked, job.Returns.Total, job.Returns.Completed), Amber);
            bool filtered = Toggle(clean,MgaLoc.T("Só rotas limpas"));
            int order=Toolbar(sort,Orders);
            if (order != sort || filtered != clean)
                queue.Enqueue(() => { sort = order; clean = filtered; focusBest = displayed==null; InvalidateCards(); routeScroll=Vector2.zero; });
            if (cards == null || cards.Length == 0)
            {
                if (runningSearch!=null || work != null || grid)
                    return;
                if (!searched)
                {
                    Label(MgaLoc.T("Escolha o destino. A busca compara ida e captura separadamente."));
                    return;
                }
                if (job?.Ordered != null)
                {
                    Tint(job.OrderFailure(), Amber);
                    return;
                }
                Tint(MgaLoc.T("Nenhuma rota viável. A janela ou o limite de flybys pode ser curto."), Amber);
                BeginHorizontal();
                Link(Flow.Action(ScreenState.Empty, 0, false), () => width = (ThemeGeometry.WindowSeconds(width, job == null ? 0 : Search.Arrival.Window(job.From, job.To)) * 2).ToString("R", CultureInfo.InvariantCulture));
                Link(MgaLoc.T("Permitir mais flybys"), () => { legs = "5"; customVia = false; });
                EndHorizontal();
                return;
            }
            if (ranked.Length == 0)
            {
                Link(MgaLoc.T("Nenhuma limpa • mostrar todas"), () => { clean = false; InvalidateCards(); });
                return;
            }
            bool many=compactLayout && ranked.Length>1;
            if(many)
            {
                routeScroll=BeginScrollView(routeScroll,false,false,Height(listHeight));
                BeginVertical(theme.Content, Width(InnerWidth));
            }
            for (int i = 0; i < Math.Min(shown, ranked.Length); i++)
            {
                var row = ranked[i];
                int idx = row.Index;
                bool active=selected==idx;
                cardRects.TryGetValue(idx,out Rect rect);
                var tone=RouteAppearance.Tone(active,rect.Contains(Event.current.mousePosition));
                BeginVertical(tone==RouteTone.Selected ? theme.SelectedCard : tone==RouteTone.Hover ? theme.HoverCard : theme.Card);
                BeginHorizontal();
                GUILayout.Label(RouteAppearance.Mark(active),active ? theme.Accent : theme.Caption,Width(17));
                GUILayout.Label(row.ShortRoute,theme.Heading);
                if(row.Suffix!=null) GUILayout.Label(row.Suffix,theme.Caption,ExpandWidth(false));
                GUILayout.Space(RouteAppearance.BadgeGap);
                GUILayout.FlexibleSpace();
                GUILayout.Label(active ? MgaLoc.T("Selecionada") : MgaLoc.T("Selecionar"),active ? theme.SelectedLabel : theme.SelectLabel,Width(83));
                EndHorizontal();
                Table(Headings);
                Table(row.Columns,true);
                Tint(i==0 && row.Clean ? row.TopLabel : row.StatusLabel, row.Clean ? Green : Amber);
                if (selected == idx)
                {
                    if (!exactOrder && plan != null && plan.resonantPair > 0)
                    {
                        int limit = Math.Min(6,(int)GameSettings.CONIC_PATCH_LIMIT);
                        Label(MgaLoc.Format("Retorno ressonante {0}:1 • {1} encontros",plan.returnYears,plan.RequiredEncounters));
                        if (plan.RequiredEncounters > limit) Tint(PlanningJob.PatchWarning(plan.RequiredEncounters,limit),Amber);
                    }
                    if (job != null && idx < job.Results.Count && job.Results[idx].BrakeDiagnostic != null)
                        Tint(job.Results[idx].BrakeDiagnostic, Amber);
                    BeginHorizontal();
                    Link(MgaLoc.T("Inspecionar"), () => SelectRoute(idx, true));
                    if (layoutAvailable && !layoutBusy && plan != null)
                    {
                        if (!row.Clean || block.Length > 0)
                            Link(MgaLoc.T("Ver alerta"), () => GoTab(1));
                        else if (nodes.Active(plan) && liveCount > 0)
                            Link(MgaLoc.T("Ir para Voar"), () => GoTab(2));
                        else
                            Link(liveCount > 0 ? MgaLoc.T("Rever substituição") : row.ApplyLabel, () => { GoTab(1); ApplyAll(); });
                    }
                    EndHorizontal();
                }
                EndVertical();
                if(Event.current.type==EventType.Repaint)
                    cardRects[idx]=rect=GUILayoutUtility.GetLastRect();
                if(!active && GUI.Button(rect,GUIContent.none,GUIStyle.none))
                    queue.Enqueue(()=>SelectRoute(idx,false));
            }
            if (shown < ranked.Length)
                Link(MgaLoc.T("Ver mais rotas"), () => shown += 6);
            if(many)
            {
                EndVertical();
                // The natural height of the list, with room for margins so no idle scrollbar appears.
                if(Event.current.type==EventType.Repaint)
                    listContent=GUILayoutUtility.GetLastRect().height+theme.Skin.scrollView.padding.vertical+8;
                EndScrollView();
            }
        }
        void NextClean()
        {
            var next = ranked?.FirstOrDefault(c => c.Clean && c.Index != selected);
            if (next != null)
                Link(Flow.Action(ScreenState.Moon, 0, false), () => SelectRoute(next.Index, true));
            else
                Link(MgaLoc.T("Voltar a Planejar"), () => { moonBlock = ""; GoTab(0); });
        }
        void Daily()
        {
            keep = Toggle(keep, keepLabel);
            Field(MgaLoc.T("Orçamento de TCM (m/s)"), ref maxTcm);
        }
        double Radius(string name) => bodies.FirstOrDefault(b => b.bodyName == name)?.Radius ?? double.NaN;
        void Inspect()
        {
            var c = Current;
            if (c == null)
            {
                Label(MgaLoc.T("Busque e selecione uma rota para ver as etapas."));
                return;
            }
            GUILayout.Label(c.Route,theme.Heading);
            if (plan != null && plan.plane.Active())
            {
                var a=plan.plane;
                Tint(MgaLoc.Format("Inclinação desejada {0:F2}° • prevista {1:F2}° • desvio {2:F2}°",a.requested,a.achieved,a.achieved-a.requested),
                    a.OnTarget(a.requested) ? Plain : Amber);
                if (plan.Brake == null && Math.Abs(a.Goal()-a.requested) > .001)
                    Tint(MgaLoc.Format("Faixa de chegada via TCM de {0:F2}° a {1:F2}°",a.minimum,180-a.minimum),Amber);
                Label(MgaLoc.Format("Δv adicional {0:F2} m/s • TCM {1:F2} • captura {2:F2} • circularização {3:F2}",
                    a.correction+a.captureExtra+a.circleExtra,a.correction,a.captureExtra,a.circleExtra));
            }
            if (plan != null && plan.resonantPair > 0)
            {
                Label(MgaLoc.Format("Retorno ressonante {0}:1 • {1} encontros",plan.returnYears,plan.RequiredEncounters));
                int limit = Math.Min(6,(int)GameSettings.CONIC_PATCH_LIMIT);
                if (plan.RequiredEncounters > limit) Tint(PlanningJob.PatchWarning(plan.RequiredEncounters,limit),Amber);
            }
            ArrivalControls(true);
            BeginVertical(theme.Card);
            MoonPanel();
            if (!c.Clean)
            {
                foreach (var h in c.Risks)
                {
                    string target = plan != null ? plan.departure.sequence[h.Index] : job.Results[selected].Bodies[h.Index].Name;
                    Tint(c.Alert(h, Radius(h.Body), target), Amber);
                    Label(MgaLoc.T("Desvio estimado • ") + TotalSpeed(h.EffectMps) + MgaLoc.T(" m/s. A aplicação pode parar aqui."));
                }
                NextClean();
            }
            Table(Headings);
            Table(c.Columns,true);
            EndVertical();
            if (!tracking)
                Daily();
            if (plan != null)
            {
                foreach (var line in timeline)
                {
                    if (line.Contains(MgaLoc.T("✓ aplicado")))
                        Tint(line, Green);
                    else
                        Label(line);
                }
                if (plan.Brake == null && !plan.nodes.Any(n => n.kind == "Capture") && plan.encounters?.Length > 0)
                    Label(MgaLoc.T("Passagem final • ") + plan.encounters.Last().body + " • Pe alt. " + Alt(plan.encounters.Last().pe, plan.encounters.Last().radius));
            }
            else if (job != null)
            {
                var r = job.Results[selected];
                for (int k = 0; k < r.Bodies.Length; k++)
                    Label(r.Bodies[k].Name + " • " + calendar.Date(r.Bodies[0].ReferenceUT + r.Path.Tau[k]) + " • Pe alt. " + Alt(r.Path.Periapsis[k], r.Bodies[k].Radius) + " • " + TotalSpeed(r.Path.Burns[k].Norm) + " m/s");
                Label(MgaLoc.T("Prévia sem nave. Abra o voo para planejar a ejeção real."));
            }
        }
    }
}
