// SPDX-License-Identifier: MPL-2.0
using System;
using System.Globalization;
using System.Linq;
using MGA_PC.Search;

namespace MGA_PC.KSP
{
    internal static class Human
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string Number(double x, string format = "#,0.#") =>
            MgaLoc.English ? x.ToString(format,Inv) : x.ToString(format, Inv).Replace(',', ' ').Replace('.', ',').Replace(' ', '.');
        public static string TotalSpeed(double x) => Number(x,"#,0.0");
        public static string Speed(double x) => x > 0 && x < .01 ? (MgaLoc.English?"< 0.01":"< 0,01") : Number(x, x < 1 ? "0.##" : "#,0.#");
        public static string Alt(double pe, double radius) => Number((pe - radius) / 1000, "#,0.##") + " km";
        public static string CaptureWarning(BodySnapshot body, double margin, double km, bool high, double radius)
        {
            if (km <= 0) return null;
            double altitude = radius - body.Radius;
            if (km * 1000 > altitude + .001)
                return MgaLoc.Format("{0}: limite da SOI. Altitude efetiva: {1}.", body.Name, Alt(radius, body.Radius));
            double automatic = PeriapsisSafety.CircularRadius(body, margin, 0, high, out _);
            if (altitude >= 3 * (automatic - body.Radius))
                return MgaLoc.Format("{0}: altitude efetiva {1}, muito acima da automática ({2}).",
                    body.Name, Alt(radius, body.Radius), Alt(automatic, body.Radius));
            return null;
        }
        public static string Error(double x)
        {
            double a = Math.Abs(x);
            if (a < .00005)
                return "Sub-mm";
            var sign = x < 0 ? "−" : "+";
            return sign + (a < 1 ? Number(a * 1000) + " mm" : a < 1000 ? Number(a) + " m" : Number(a / 1000) + " km");
        }
        public static bool LongBurn(double duration, double period) =>
            MathCompat.IsFinite(duration) && MathCompat.IsFinite(period) && period > 0 && duration > .05 * period;
        public static string NodeName(string kind,string body,string moon,int? flyby=null)
        {
            if(kind=="MoonAim" && !string.IsNullOrWhiteSpace(moon))
                return string.Format(Inv,MgaLoc.T("Mira lunar • {0} (em {1})"),moon,body);
            string suffix=kind=="Flyby" && flyby.HasValue ? " "+flyby.Value.ToString(Inv) : "";
            return Kind(kind)+suffix+" • "+body;
        }
        public static string ParkLabel(string moon) =>
            string.Format(Inv,MgaLoc.T("Estacionar na altitude orbital de {0} • nova busca"),moon);
        public static string Kind(string k) => k == "Circularize" ? MgaLoc.T("Circularização") : k == "MoonAim" ? MgaLoc.T("Mira lunar") : k == "Ejection" ? MgaLoc.T("Ejeção") : k == "Capture" ? MgaLoc.T("Captura") : k == "DSM" ? MgaLoc.T("Manobra em trânsito") : k == "TCM" ? MgaLoc.T("Correção") : k;
    }

    // Read the first SOI crossing of a proposed coast. No maneuver is created.
    internal static class PreviewReadout
    {
        public static double? PredictedPe(BodySnapshot target, StateVector before, Vec3d correction, double start, double encounter)
        {
            var coast = new StateVector(before.R, before.V + correction);
            var crossing = LunarPolicy.Find(target, coast, start, encounter - start);
            return crossing?.PeR;
        }
    }

    internal enum RouteTone { Neutral, Hover, Selected }
    internal static class RouteAppearance
    {
        internal const int SelectedFill=0x13242c, SelectedEdge=0x3ca7c7, HoverFill=0x1c252c, HoverEdge=0x4b5f6f;
        internal static RouteTone Tone(bool active,bool hover) => active ? RouteTone.Selected : hover ? RouteTone.Hover : RouteTone.Neutral;
        internal const int BadgeGap=10;
        internal static string Mark(bool active) => active ? "●" : "○";
    }
    internal sealed class Card
    {
        public readonly int Index;
        public readonly string TopLabel, StatusLabel, ApplyLabel, ShortRoute, Suffix, Route, Duration, Badge, MoonBadge;
        public readonly string[] Columns;
        public readonly double Outbound, Capture, Total, Seconds;
        public readonly SecondaryMoonEncounter[] Risks;
        public readonly CaptureMetrics Preview;
        public bool Clean => Risks.Length == 0;
        public Card(int index, FlightPlan p, GameCalendar calendar, PlanningJob.Result r = null)
        {
            Index = index;
            Preview = r?.Preview;
            Risks = p?.secondaryMoonEncounters ?? r?.Risks ?? Array.Empty<SecondaryMoonEncounter>();
            Badge = Clean ? MgaLoc.T("Limpa") : MgaLoc.T("Lua • ") + Risks[0].Body;
            if (p != null)
            {
                var lunar = p.Brake;
                double gain = lunar == null ? 0 : p.ArrivalSaving(lunar);
                string goal = p.parkingRadius > 0 ? MgaLoc.T("estacionamento") : p.captureApo > 0 ? MgaLoc.T("elipse") : MgaLoc.T("circular baixa");
                MoonBadge = lunar == null ? "" : gain > 1 ? MgaLoc.T(" • Freio ") + lunar.Moon + " −" + Human.TotalSpeed(gain) + MgaLoc.T(" m/s até ") + goal : MgaLoc.T(" • Lua sem ganho relevante");
                ShortRoute=string.Join(" → ",p.departure.sequence);
                Suffix=p.Brake == null ? null : MgaLoc.T("Freio ") + p.selectedMoon;
                Route = string.Join(" → ", p.departure.sequence) + (p.Brake == null ? "" : " → " + p.selectedMoon + " → " + p.Brake.Planet);
                Seconds = (p.departure.epochs?.LastOrDefault() ?? p.departure.ut) - p.departure.ut;
                if (p.Brake != null)
                    Seconds = p.Brake.PeUT - p.departure.ut;
                bool complete = p.nodes.Any(n => n.kind == "Circularize");
                if (complete) Seconds = p.nodes.Last().ut - p.departure.ut;
                Capture = complete ? 0 : p.ParkingCost(p.Brake);
                if (!complete && p.Brake != null && p.captureApo <= 0 && p.CircleRadius == 0)
                    Capture += p.Brake.PostCaptureCircularizationDv;
                foreach (var n in p.nodes)
                    if (n.kind == "Capture" || n.kind == "MoonAim" || n.kind == "Circularize")
                        Capture += EjectionPlan.Read(n.burn).Norm;
                    else
                        Outbound += EjectionPlan.Read(n.burn).Norm;
            }
            else
            {
                ShortRoute = Route = string.Join(" → ", r.Bodies.Select(b => b.Name));
                Seconds = r.Path.Tau.Last() - r.Path.Tau[0];
                Capture = r.Path.Burns.Last().Norm;
                Outbound = r.Path.DeltaV - Capture;
                Capture += r.ParkingExtra;
            }
            Total = Outbound + Capture;
            StatusLabel=Badge+MoonBadge;
            TopLabel=MgaLoc.T("Recomendada   •   ")+StatusLabel;
            ApplyLabel=MgaLoc.T("Aplicar ")+(p?.nodes?.Length??0)+MgaLoc.T(" nós");
            Duration = calendar.Duration(Seconds);
            Columns = new[] { Human.TotalSpeed(Outbound), Human.TotalSpeed(Capture), Human.TotalSpeed(Total), Duration };
        }
        public static Card[] Rank(Card[] all, int sort, bool clean) => all.Where(x => !clean || x.Clean)
            .OrderBy(x => sort == 1 ? x.Outbound : sort == 2 ? x.Seconds : x.Total).ThenBy(x => x.Risks.Length).ThenBy(x => x.Index).ToArray();
        public string Alert(SecondaryMoonEncounter h, double radius, string body) =>
            MgaLoc.T("Passagem pela SOI de ") + h.Body + " • Pe alt. " + Human.Alt(h.PeR, radius) + (h.Index == 0 ? MgaLoc.T(" após sair de ") : MgaLoc.T(" antes do nó em ")) + body;
    }

    internal enum ScreenState
    {
        Start, Empty, Unsafe, Replace, Moon, Budget, Restore, Ready
    }
    internal enum ReviewAction { Refit, Rebuild, AdjustFlight, Missed }
    internal static class ReviewPolicy
    {
        public static string Missed => MgaLoc.T("Ejeção anterior passou sem execução — replaneje a partir da órbita atual.");
        public static ReviewAction Decide(EjectionPlan departure, double now, int live, string body, double apo, double soi)
        {
            if (now < departure.ut)
                return live == 0 ? ReviewAction.Rebuild : ReviewAction.Refit;
            // A spent node alone says nothing about execution. Check for a trapped orbit
            // before the first planned escape, not a later return to the same planet.
            return now < departure.exitUT && body == departure.body && apo > 0 && apo < soi
                ? ReviewAction.Missed : ReviewAction.AdjustFlight;
        }
        public static string Excess(FlightPlan plan, double now, string kind, double delta)
        {
            if (kind == "TCM" || !(delta > 100)) return null;
            var last = plan.nodes.LastOrDefault(n => n.ut < now && (n.kind == "Ejection" || n.kind == "Flyby" || n.kind == "DSM"));
            return last == null ? null : Human.Kind(last.kind) + MgaLoc.T(" anterior passou. A trajetória exige ") +
                Human.Speed(delta) + MgaLoc.T(" m/s de ajuste. Confira a queima e replaneje a partir da órbita atual.");
        }
        public static bool Changed(FlightPlan p, string moon) =>
            !string.Equals(p.Brake?.Moon ?? "", moon ?? "", StringComparison.Ordinal);
    }

    internal static class Flow
    {
        public static bool ShowFlight(bool review) => !review;
        public static string ReviewBadge => MgaLoc.T("Plano salvo • validação pendente");
        public static bool LogApply(bool all, bool adjust, bool confirmation) => all && !adjust && !confirmation;
        public static bool LogSelection(bool fromSearch, bool hasSearch, bool hasResults) => fromSearch && hasSearch && hasResults;
        public const int Plan = 0, Inspect = 1, Fly = 2;
        public static int After(bool applied, bool inspect) => applied ? Fly : inspect ? Inspect : Plan;
        public static ScreenState State(bool searched, bool hasRoute, bool unsafeOrbit, bool replace, bool moon, bool over, bool restore)
            => moon ? ScreenState.Moon : over ? ScreenState.Budget : restore ? ScreenState.Restore : unsafeOrbit ? ScreenState.Unsafe :
                replace ? ScreenState.Replace : hasRoute ? ScreenState.Ready : searched ? ScreenState.Empty : ScreenState.Start;
        public static string Action(ScreenState s, int count, bool existing)
        {
            switch (s)
            {
                case ScreenState.Start:
                    return MgaLoc.T("Buscar rotas");
                case ScreenState.Empty:
                    return MgaLoc.T("Ampliar janela");
                case ScreenState.Unsafe:
                    return MgaLoc.T("Verificar órbita");
                case ScreenState.Replace:
                    return MgaLoc.T("Confirmar substituição dos nós");
                case ScreenState.Moon:
                    return MgaLoc.T("Ver próxima rota limpa");
                case ScreenState.Budget:
                    return MgaLoc.T("Ajustar orçamento");
                case ScreenState.Restore:
                    return MgaLoc.T("Validar nós salvos");
                default:
                    return existing ? MgaLoc.T("Substituir nós e aplicar (") + count + ")" : MgaLoc.T("Aplicar ") + count + (count == 1 ? MgaLoc.T(" nó") : MgaLoc.T(" nós")) + MgaLoc.T(" no voo");
            }
        }
    }
}
