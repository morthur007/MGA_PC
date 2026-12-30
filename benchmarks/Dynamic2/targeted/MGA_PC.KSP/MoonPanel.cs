// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using UnityEngine;
using static UnityEngine.GUILayout;
using static MGA_PC.KSP.Human;
namespace MGA_PC.KSP
{
    public sealed partial class FlightHarness
    {
        bool autoSelect;
        double moonError;
        void MoonFailure(string reason)
        {
            Ux("ui_apply_failed", "route=" + Search.RefitFailure.RouteOf(plan) + " reason=moon_guard");
            Debug.LogWarning("[MGA_PC] Freio lunar interrompido • " + reason);
            var failedPlan = plan;
            int ticket = generation;
            queue.Enqueue(() =>
            {
                if (ticket != generation || failedPlan != plan) return;
                moonBlock = MgaLoc.T("Freio interrompido • ") + MgaLoc.Detail(reason);
                if (MgaLoc.Secondary(reason))
                    Ux("ui_apply_blocked_moon");
                notice = "";
                failure = false;
                GoTab(1);
            });
        }
        void SwitchBrake(string name, bool fallback = false)
        {
            if (Busy || plan == null || !ReviewPolicy.Changed(plan, name))
                return;
            plan = plan.Choose(name);
            if (cachedResults != null)
                cachedResults[selected] = plan;
            else
            {
                cachedResults = new[] { plan };
                selected = 0;
            }
            if (job != null && selected < job.Results.Count)
                job.Results[selected].Plan = plan;
            ResetActions();
            InvalidateCards();
            moonBlock = notice = "";
            failure = false;
            Ux("ui_capture_mode_changed", name == null ? "direct" : "moon body=" + name);
            if (fallback)
            {
                Ux("ui_apply_moon_fallback_direct");
                notice = MgaLoc.T("Captura direta selecionada. Confira os nós já inseridos antes de substituir.");
            }
        }
        static GUIContent MidHint;
        static GUIContent AutoHint;
        string altitudeWarning, hint="",lastKm,lastMargin,lastLanguage;
        int lastMode;
        CelestialBody hintTarget;
        string parkingKm = "0";
        string parkLabel,parkMoon,parkLanguage;
        void ArrivalControls(bool inspect)
        {
            GUILayout.Label(MgaLoc.T("Objetivo de chegada"),theme.Caption);
            int mode = Toolbar(capture, Captures);
            if (mode != capture && !Busy)
                queue.Enqueue(() => { parkingKm="0"; capture = mode; ResetSearch(); GoTab(0); notice = MgaLoc.T("Busque novamente para comparar este objetivo."); });
            if (!inspect && capture == 2)
                Field(MgaLoc.T("Apoastro (raio em m ou % da SOI)"), ref apo);
            if (!inspect && (capture == 3 || capture==1))
            {
                BeginHorizontal();
                GUILayout.Label(MgaLoc.T("Altitude (km)"),theme.Prefix);
                var previous=parkingKm;
                parkingKm=TextField(parkingKm);
                if(GUILayout.Button(capture==3?MidHint:AutoHint,theme.Compact,MinWidth(62))) parkingKm="0";
                if(previous!=parkingKm && !Busy) queue.Enqueue(ResetSearch);
                EndHorizontal();
                if(destinations.Length>0)
                {
                    var body=destinations[to%destinations.Length];
                    if(body!=hintTarget || lastKm!=parkingKm || lastMode!=capture || lastMargin!=margin || lastLanguage!=MgaLoc.Language)
                    {
                        hintTarget=body;lastKm=parkingKm;lastMode=capture;lastMargin=margin;lastLanguage=MgaLoc.Language;
                    altitudeWarning = null;
                    try {
                        var target=KspBodySnapshot.Capture(destinations[to%destinations.Length],Planetarium.GetUniversalTime());
                        double m=margin=="auto"?Search.Arrival.Margin(target):1000*Num(margin);
                        double km = string.IsNullOrWhiteSpace(parkingKm) ? 0 : Num(parkingKm);
                        double r=Search.PeriapsisSafety.CircularRadius(target,m,km,capture==3,out bool limited);
                        altitudeWarning = CaptureWarning(target,m,km,capture==3,r);
                        hint=(limited?MgaLoc.T("Ajustado • "):"")+(capture==3?MgaLoc.T("Nó direto até elipse • Ap "):MgaLoc.T("Nó direto circular • Pe "))+Alt(r,target.Radius)+(capture==3?MgaLoc.T(" • Nó de circularização no Ap"):"");
                    } catch(Exception) { hint=MgaLoc.T("Confira a altitude e a margem."); }
                    }
                    GUILayout.Label(hint,theme.Caption);
                    if (altitudeWarning != null) Tint(altitudeWarning, Amber);
                }
            }
            if (!inspect)
            {
                return;
            }
            if (plan == null || plan.encounters.Length == 0) return;
            var e = plan.encounters.Last();
            if (plan.Brake != null)
            {
                var sat = bodies.FirstOrDefault(b => b.bodyName == plan.selectedMoon);
                if (sat?.orbit != null)
                {
                    if(parkMoon!=sat.bodyName || parkLanguage!=MgaLoc.Language)
                    {
                        parkMoon=sat.bodyName;
                        parkLanguage=MgaLoc.Language;
                        parkLabel=ParkLabel(parkMoon);
                    }
                    Link(parkLabel, () =>
                    {
                        parkingKm = ((sat.orbit.semiMajorAxis - e.radius)/1000).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                        capture = 3;
                        ResetSearch();
                        GoTab(0);
                    });
                }
            }
            if (plan.parkingRadius > 0)
                Label(MgaLoc.T("Circular alta a ") + Alt(plan.parkingRadius,e.radius) + " • " +
                    MgaLoc.T("Circularização incluída"));
            else if (plan.captureApo > 0 && plan.arrivalMu > 0)
                Label(MgaLoc.T("Só a elipse entra no total. Circular baixa depois ≈ ") +
                    TotalSpeed(plan.Brake?.PostCaptureCircularizationDv ?? Search.Arrival.Remaining(plan.arrivalMu,e.pe,plan.captureApo,e.pe)) + " m/s.");
        }
        Search.BrakePlan shownCache;
        FlightPlan planCache;
        string moonCode,moonAction;
        string[] parkingColumns;
        string[] parkingValues;
        string comparisonTitle;
        string[] captureColumns;
        string[] ellipseValues;
        string[] circularValues;
        string altitudes;
        string clearanceLabel;
        string aimLabel;
        string circularLabel;
        string savingsLabel;
        string appliedMode, inclinedTotals;
        void MoonPanel()
        {
            if (plan?.brakeOptions == null || plan.brakeOptions.Length == 0)
                return;
            var active = plan.Brake;
            var shown = active ?? plan.brakeOptions[0];
            if (shown.MoonPeAlt < Search.MoonBrake.MinimumBuffer)
            {
                Tint(MgaLoc.T("Plano antigo com passagem lunar muito baixa. Faça nova busca."),Red);
                if(active!=null) Link(MgaLoc.T("Usar captura direta"),()=>SwitchBrake(null,true));
                return;
            }
            if(!ReferenceEquals(shown,shownCache) || !ReferenceEquals(plan,planCache) || moonCode!=MgaLoc.Language)
            {
                shownCache=shown;planCache=plan;moonCode=MgaLoc.Language;
                moonAction=MgaLoc.T("Freio em ")+shown.Moon;
                if (plan.parkingRadius > 0)
                {
                    double lunar = shown.MoonAssistedEllipticalCaptureDv + plan.ParkingCost(shown);
                    parkingColumns=new[] { MgaLoc.T("Circular alta"), MgaLoc.T("Direta"), shown.Moon, MgaLoc.T("Economia") };
                    parkingValues=new[] { MgaLoc.T("Total m/s"), TotalSpeed(lunar + plan.ArrivalSaving(shown)), TotalSpeed(lunar), TotalSpeed(plan.ArrivalSaving(shown)) };
                }
                comparisonTitle=MgaLoc.T("Mesmo Ap • ") + Alt(shown.Ap, Radius(shown.Planet)) + MgaLoc.T(" de altitude   |   Δv em m/s");
                captureColumns=new[] { MgaLoc.T("Objetivo"), MgaLoc.T("Direta"), shown.Moon, MgaLoc.T("Economia") };
                ellipseValues=new[] { MgaLoc.T("Elíptica"), TotalSpeed(shown.DirectEllipticalCaptureDv), TotalSpeed(shown.MoonAssistedEllipticalCaptureDv), TotalSpeed(shown.EllipseSaving) };
                circularValues=new[] { MgaLoc.T("Circular baixa"), TotalSpeed(shown.DirectLowCircularDv), TotalSpeed(shown.MoonAssistedLowCircularDv), TotalSpeed(shown.CircularSaving) };
                altitudes="Pe alt. " + shown.Moon + " " + Number(shown.MoonPeAlt / 1000) + " km • " + shown.Planet + " " + Number(shown.TargetPeAlt / 1000) + " km";
                clearanceLabel=MgaLoc.T("Margem lunar planejada acima da atmosfera • ") + Number(shown.Clearance / 1000) + " km";
                aimLabel=MgaLoc.T("Mira ") + TotalSpeed(shown.AimDv) + " m/s  +  " + (shown.Ballistic ? MgaLoc.T("Captura balística • 0,0 m/s") : MgaLoc.T("captura ") + TotalSpeed(shown.CaptureDv) + " m/s");
                circularLabel=MgaLoc.T("Circular baixa depois • ") + TotalSpeed(shown.PostCaptureCircularizationDv) + " m/s";
                if (active != null && plan.CircleRadius > 0)
                {
                    double Cost(string kind) => plan.nodes.Where(n => n.kind == kind).Sum(n => EjectionPlan.Read(n.burn).Norm);
                    aimLabel = MgaLoc.T("Mira ") + TotalSpeed(shown.AimDv) + " m/s  +  " + MgaLoc.T("captura ") + TotalSpeed(Cost("Capture")) + " m/s";
                    circularLabel = MgaLoc.T("Circularização") + " • " + TotalSpeed(Cost("Circularize")) + " m/s";
                }
                double gain = plan.ArrivalSaving(shown);
                if (plan.plane.Active())
                {
                    double direct = active==null ? plan.departure.total : plan.departure.total+gain;
                    inclinedTotals = MgaLoc.Format("Com inclinação • direta {0:F2} m/s • via {1} {2:F2} m/s",
                        direct,shown.Moon,direct-gain);
                }
                savingsLabel=gain > 1 ? MgaLoc.T("Economia no objetivo • ") + TotalSpeed(gain) + " m/s" : MgaLoc.T("Sem economia relevante no objetivo.");
                appliedMode=plan.CircleRadius > 0 ? MgaLoc.T("Transferência e circularização incluídas") : active == null ? MgaLoc.T("Aplicação direta • ") + (plan.captureApo > 0 ? MgaLoc.T("elipse solicitada") : MgaLoc.T("circular baixa")) : MgaLoc.T("O freio termina na elipse. A circularização fica para depois.");
            }
            BeginHorizontal();
            Link(MgaLoc.T("Captura direta"), () => SwitchBrake(null),active==null ? theme.Active : theme.Neutral);
            Link(moonAction, () => SwitchBrake(shown.Moon),active!=null ? theme.Active : theme.Neutral);
            EndHorizontal();
            if (plan.brakeOptions.Length > 1)
            {
                BeginHorizontal();
                foreach (var item in plan.brakeOptions)
                {
                    var option = item;
                    Link(option.Moon, () => SwitchBrake(option.Moon),active==option ? theme.Active : theme.Neutral);
                }
                EndHorizontal();
            }
            if (plan.plane.Active())
            {
                Label(inclinedTotals);
                Label(altitudes);
                GUILayout.Label(clearanceLabel,theme.Caption);
                Tint(savingsLabel,plan.ArrivalSaving(shown)>1?Green:Amber);
                return;
            }
            if(plan.parkingRadius>0){ Table(parkingColumns); Table(parkingValues); }
            Label(comparisonTitle);
            Table(captureColumns); Table(ellipseValues); Table(circularValues);
            Label(altitudes);
            GUILayout.Label(clearanceLabel,theme.Caption);
            Label(aimLabel);
            Label(circularLabel);
            Tint(savingsLabel,plan.ArrivalSaving(shown)>1?Green:Amber);
            Label(appliedMode);
        }
    }
}
