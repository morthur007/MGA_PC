// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Globalization;
using static System.Math;

namespace MGA_PC
{
    public enum FlightStage
    {
        OffRoute,
        PreEjection,
        MissedEjection,
        EscapingOrigin,
        Transfer,
        FlybySoi,
        TargetSoi
    }

    public sealed class StageNodeSnapshot
    {
        public readonly double UT;
        public readonly bool MatchedPlan;
        public readonly double DeltaV;
        public readonly double NominalDeltaV;
        public readonly string Kind;

        public StageNodeSnapshot(double ut, bool matchedPlan, double deltaV, double nominalDeltaV = 0, string kind = "")
        {
            UT = ut;
            MatchedPlan = matchedPlan;
            DeltaV = deltaV;
            NominalDeltaV = nominalDeltaV;
            Kind = kind ?? "";
        }
    }

    public sealed class StageReport
    {
        public FlightStage Stage { get; internal set; }
        public int LegIndex { get; internal set; }
        public string Body { get; internal set; } = "";
        public string ExpectedBody { get; internal set; } = "";
        public string Phase { get; internal set; } = "";
        public int NextStepIndex { get; internal set; }
        public bool NeedsReplan { get; internal set; }
        public bool ResidualOrEditedNodes { get; internal set; }
        public bool HasFutureBurn { get; internal set; }
        public string Summary { get; internal set; } = "";
    }

    public static class TcmCheck
    {
        public const double ExtremeSensitivityMPerMps = 1e7;

        public static double ArrivalTolerance(double altitude) => Max(1000, .001 * altitude);

        // Only an additional trim of an already safe arrival is optional.
        public static bool OptionalTrim(string kind, bool final, bool existing, double? livePe, double safePe) =>
            kind == "TCM" && final && !existing && livePe.HasValue && MathCompat.IsFinite(livePe.Value) && livePe.Value >= safePe;

        public static bool ImprovesArrival(double current, double predicted, double target, double radius, bool planeMismatch)
        {
            double error = Abs(predicted-target);
            return error < Abs(current-target) || planeMismatch && error <= ArrivalTolerance(target-radius);
        }

        public static bool SkipTrim(bool optional, double dv) => optional && dv < .1;

        public static double DeadbandMeters(double bodyRadius) =>
            Max(1000.0, 0.01 * Max(0.0, bodyRadius));

        public static bool IsOnTarget(double actualPeR, double targetPeR, double safePeR, double bodyRadius, out double missMeters, bool arrival = false)
        {
            missMeters = actualPeR - targetPeR;
            if (!MathCompat.IsFinite(actualPeR) || !MathCompat.IsFinite(targetPeR) || !MathCompat.IsFinite(safePeR))
                return false;
            if (actualPeR < safePeR)
                return false;
            double tol = arrival ? ArrivalTolerance(targetPeR-bodyRadius) : DeadbandMeters(bodyRadius);
            return Abs(missMeters) <= tol;
        }

        public static double EstimateSensitivity(Func<double, double> evalPe, double delta = 0.01)
        {
            if (evalPe == null || !(delta > 0 && MathCompat.IsFinite(delta)))
                return double.NaN;
            double p0 = evalPe(0);
            double p1 = evalPe(delta);
            if (!MathCompat.IsFinite(p0) || !MathCompat.IsFinite(p1))
                return double.NaN;
            return Abs(p1 - p0) / delta;
        }
    }

    public static class StageDetector
    {
        public static StageReport Reconcile(
            FlightPlan plan,
            string body,
            string parentBody,
            double ut,
            double ecc,
            double apoR,
            double periR,
            double soiR,
            double radialSpeed,
            double targetParkingR,
            IReadOnlyList<StageNodeSnapshot> liveNodes,
            int? overrideLeg = null)
        {
            var report = new StageReport
            {
                Body = body ?? "",
                Stage = FlightStage.OffRoute,
                Phase = "off_route",
                NeedsReplan = true
            };

            if (plan == null || plan.departure == null || plan.departure.sequence == null ||
                plan.departure.sequence.Length < 2 || plan.departure.epochs == null ||
                plan.departure.epochs.Length != plan.departure.sequence.Length ||
                plan.nodes == null || !MathCompat.IsFinite(ut))
            {
                report.Summary = "stage=OffRoute reason=invalid_plan";
                return report;
            }

            var seq = plan.departure.sequence;
            var epochs = plan.departure.epochs;
            var nodes = plan.nodes;
            int n = seq.Length;
            string origin = seq[0];
            string target = seq[n - 1];
            string parent = plan.departure.parent ?? parentBody ?? "";
            string moon = plan.Brake != null ? plan.Brake.Moon : null;
            bool bound = ecc >= 0 && ecc < 1 && apoR > 0 && (soiR <= 0 || apoR < soiR);
            bool residualOrEdited = HasResidualOrEdited(nodes, liveNodes, ut);
            report.ResidualOrEditedNodes = residualOrEdited;

            if (overrideLeg.HasValue && overrideLeg.Value >= 0 && overrideLeg.Value < n)
            {
                int k = overrideLeg.Value;
                report.LegIndex = k;
                report.ExpectedBody = k == 0 ? origin : seq[k];
                if (k == 0)
                {
                    report.Stage = bound ? (ut < plan.departure.ut ? FlightStage.PreEjection : FlightStage.MissedEjection) : FlightStage.EscapingOrigin;
                    report.Phase = report.Stage == FlightStage.PreEjection ? "parking" : report.Stage == FlightStage.EscapingOrigin ? "escaping" : "missed";
                    report.NeedsReplan = report.Stage == FlightStage.MissedEjection;
                    report.NextStepIndex = report.Stage == FlightStage.EscapingOrigin ? FirstNodeAfter(nodes, plan.departure.ut) : 0;
                }
                else if (k == n - 1 && body == target)
                {
                    ClassifyTarget(report, plan, nodes, ut, bound, apoR, periR, radialSpeed, epochs[n - 1], targetParkingR, target);
                }
                else if (body == seq[k] && k < n - 1)
                {
                    ClassifyFlyby(report, nodes, k, seq[k], seq[k + 1], ut, epochs[k], radialSpeed);
                }
                else
                {
                    report.Stage = FlightStage.Transfer;
                    report.Phase = HasBurnOnLeg(nodes, liveNodes, ut, k == 1 ? plan.departure.ut : epochs[k - 1], epochs[k]) ? "before_burn" : "coast";
                    report.NeedsReplan = false;
                    report.NextStepIndex = FirstNodeAfter(nodes, ut);
                }
                report.HasFutureBurn = HasFutureLiveBurn(liveNodes, ut);
                report.Summary = FormatSummary(report, ut, true);
                return report;
            }

            // 1. Inside departure body SOI.
            // Note: a route may revisit the origin body as a later flyby (e.g., Earth-Earth).
            if (body == origin)
            {
                int revisit = FindClosestLeg(seq, epochs, origin, ut, 1, n - 2);
                if (revisit >= 1 && ut > plan.departure.exitUT && Abs(ut - epochs[revisit]) < Abs(ut - plan.departure.ut))
                {
                    ClassifyFlyby(report, nodes, revisit, origin, seq[revisit + 1], ut, epochs[revisit], radialSpeed);
                    report.HasFutureBurn = HasFutureLiveBurn(liveNodes, ut);
                    report.Summary = FormatSummary(report, ut, false);
                    return report;
                }

                bool ejectionDone = !bound || ut >= plan.departure.exitUT;
                if (!bound)
                {
                    report.Stage = FlightStage.EscapingOrigin;
                    report.LegIndex = 1;
                    report.ExpectedBody = seq[1];
                    report.Phase = "escaping";
                    report.NeedsReplan = false;
                    report.NextStepIndex = FirstNodeAfter(nodes, plan.departure.ut);
                }
                else if (ut < plan.departure.ut)
                {
                    report.Stage = FlightStage.PreEjection;
                    report.LegIndex = 0;
                    report.ExpectedBody = origin;
                    report.Phase = "parking";
                    report.NeedsReplan = false;
                    report.NextStepIndex = 0;
                }
                else if (!ejectionDone)
                {
                    report.Stage = FlightStage.MissedEjection;
                    report.LegIndex = 0;
                    report.ExpectedBody = origin;
                    report.Phase = "missed";
                    report.NeedsReplan = true;
                    report.NextStepIndex = 0;
                }
                else
                {
                    report.Stage = FlightStage.MissedEjection;
                    report.LegIndex = 0;
                    report.ExpectedBody = origin;
                    report.Phase = "missed";
                    report.NeedsReplan = true;
                    report.NextStepIndex = 0;
                }
                report.HasFutureBurn = HasFutureLiveBurn(liveNodes, ut);
                report.Summary = FormatSummary(report, ut, false);
                return report;
            }

            // 2. Inside lunar-brake moon SOI for the target body.
            if (!string.IsNullOrEmpty(moon) && body == moon && plan.Brake != null)
            {
                report.Stage = FlightStage.TargetSoi;
                report.LegIndex = n - 1;
                report.ExpectedBody = target;
                report.Phase = radialSpeed < 0 ? "lunar_inbound" : "lunar_outbound";
                report.NeedsReplan = false;
                report.NextStepIndex = FirstNodeAtOrAfterKind(nodes, ut, "Capture", "Circularize");
                report.HasFutureBurn = HasFutureLiveBurn(liveNodes, ut);
                report.Summary = FormatSummary(report, ut, false);
                return report;
            }

            // 3. Inside target body SOI.
            if (body == target)
            {
                report.LegIndex = n - 1;
                ClassifyTarget(report, plan, nodes, ut, bound, apoR, periR, radialSpeed, epochs[n - 1], targetParkingR, target);
                report.HasFutureBurn = HasFutureLiveBurn(liveNodes, ut);
                report.Summary = FormatSummary(report, ut, false);
                return report;
            }

            // 4. Inside an intermediate flyby body SOI (handles revisited bodies by closest epoch).
            int flybyLeg = FindClosestLeg(seq, epochs, body, ut, 1, n - 2);
            if (flybyLeg >= 1)
            {
                ClassifyFlyby(report, nodes, flybyLeg, seq[flybyLeg], seq[flybyLeg + 1], ut, epochs[flybyLeg], radialSpeed);
                report.HasFutureBurn = HasFutureLiveBurn(liveNodes, ut);
                report.Summary = FormatSummary(report, ut, false);
                return report;
            }

            // 5. Heliocentric transfer leg.
            if (body == parent)
            {
                int leg = -1;
                for (int k = 1; k < n; k++)
                {
                    if (ut <= epochs[k] + 30.0)
                    {
                        leg = k;
                        break;
                    }
                }
                if (leg < 1)
                {
                    report.Stage = FlightStage.OffRoute;
                    report.LegIndex = n - 1;
                    report.ExpectedBody = target;
                    report.Phase = "missed_window";
                    report.NeedsReplan = true;
                    report.NextStepIndex = nodes.Length;
                }
                else
                {
                    double legStart = leg == 1 ? plan.departure.ut : epochs[leg - 1];
                    bool hasPendingLegBurn = HasBurnOnLeg(nodes, liveNodes, ut, legStart, epochs[leg]);
                    report.Stage = FlightStage.Transfer;
                    report.LegIndex = leg;
                    report.ExpectedBody = seq[leg];
                    report.Phase = hasPendingLegBurn ? "before_burn" : "after_burn";
                    report.NeedsReplan = false;
                    report.NextStepIndex = FirstNodeAfter(nodes, ut);
                }
                report.HasFutureBurn = HasFutureLiveBurn(liveNodes, ut);
                report.Summary = FormatSummary(report, ut, false);
                return report;
            }

            // 6. Unknown / wrong SOI.
            report.Stage = FlightStage.OffRoute;
            report.LegIndex = 0;
            report.ExpectedBody = target;
            report.Phase = "wrong_soi";
            report.NeedsReplan = true;
            report.NextStepIndex = nodes.Length;
            report.HasFutureBurn = HasFutureLiveBurn(liveNodes, ut);
            report.Summary = FormatSummary(report, ut, false);
            return report;
        }

        static void ClassifyFlyby(StageReport report, FlightNode[] nodes, int leg, string body, string nextBody, double ut, double encUT, double radialSpeed)
        {
            report.Stage = FlightStage.FlybySoi;
            report.LegIndex = leg;
            report.ExpectedBody = radialSpeed >= 0 && ut > encUT + 60.0 ? nextBody : body;
            report.NeedsReplan = false;
            if (radialSpeed < 0)
            {
                report.Phase = "inbound";
                report.NextStepIndex = FirstNodeAtOrAfter(nodes, encUT - 1.0);
            }
            else if (ut <= encUT + 60.0)
            {
                report.Phase = "post_pe";
                report.NextStepIndex = FirstNodeAfter(nodes, encUT + 1.0);
            }
            else
            {
                report.Phase = "outbound";
                report.NextStepIndex = FirstNodeAfter(nodes, encUT + 1.0);
            }
        }

        static void ClassifyTarget(StageReport report, FlightPlan plan, FlightNode[] nodes, double ut, bool bound,
            double apoR, double periR, double radialSpeed, double encUT, double targetParkingR, string target)
        {
            report.Stage = FlightStage.TargetSoi;
            report.ExpectedBody = target;
            report.NeedsReplan = false;
            bool hasCapture = false, hasCircle = false;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i] == null) continue;
                if (nodes[i].kind == "Capture") hasCapture = true;
                else if (nodes[i].kind == "Circularize") hasCircle = true;
            }
            if (!bound)
            {
                double peEpoch = plan.Brake != null ? plan.Brake.PeUT : encUT;
                if (radialSpeed <= 0 || ut <= peEpoch + 60.0)
                {
                    report.Phase = "inbound";
                    report.NextStepIndex = FirstNodeAtOrAfterKind(nodes, ut, "MoonAim", "Capture", "Circularize");
                }
                else
                {
                    report.Phase = "outbound";
                    report.NeedsReplan = hasCapture || plan.Brake != null;
                    report.NextStepIndex = nodes.Length;
                }
                return;
            }

            double refR = targetParkingR > 0 ? targetParkingR : plan.CircleRadius;
            bool nearCircular = refR > 0 && Abs(apoR - refR) <= Max(1000.0, 0.02 * refR) && Abs(periR - refR) <= Max(1000.0, 0.02 * refR);
            if (hasCircle && !nearCircular)
            {
                report.Phase = "awaiting_circularization";
                report.NextStepIndex = FirstNodeAtOrAfterKind(nodes, ut - 1.0, "Circularize");
            }
            else if (nearCircular || (!hasCircle && !hasCapture))
            {
                report.Phase = "complete";
                report.NextStepIndex = nodes.Length;
            }
            else
            {
                report.Phase = "post_capture";
                report.NextStepIndex = FirstNodeAfter(nodes, ut);
            }
        }

        static int FindClosestLeg(string[] seq, double[] epochs, string body, double ut, int start, int end)
        {
            int best = -1;
            double bestDt = double.PositiveInfinity;
            for (int i = start; i <= end && i < seq.Length; i++)
            {
                if (seq[i] != body) continue;
                double dt = Abs(ut - epochs[i]);
                if (dt < bestDt)
                {
                    bestDt = dt;
                    best = i;
                }
            }
            return best;
        }

        static int FirstNodeAfter(FlightNode[] nodes, double ut)
        {
            for (int i = 0; i < nodes.Length; i++)
                if (nodes[i] != null && nodes[i].ut > ut)
                    return i;
            return nodes.Length;
        }

        static int FirstNodeAtOrAfter(FlightNode[] nodes, double ut)
        {
            for (int i = 0; i < nodes.Length; i++)
                if (nodes[i] != null && nodes[i].ut >= ut)
                    return i;
            return nodes.Length;
        }

        static int FirstNodeAtOrAfterKind(FlightNode[] nodes, double ut, string kindA, string kindB = null, string kindC = null)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                if (n == null || n.ut < ut) continue;
                if (n.kind == kindA || (kindB != null && n.kind == kindB) || (kindC != null && n.kind == kindC))
                    return i;
            }
            return nodes.Length;
        }

        static bool HasBurnOnLeg(FlightNode[] nodes, IReadOnlyList<StageNodeSnapshot> liveNodes, double ut, double startUT, double endUT)
        {
            if (liveNodes != null)
            {
                for (int i = 0; i < liveNodes.Count; i++)
                {
                    var ln = liveNodes[i];
                    if (ln != null && ln.UT > ut && ln.UT > startUT && ln.UT < endUT && (ln.Kind == "DSM" || ln.Kind == "TCM" || ln.Kind == "MoonAim"))
                        return true;
                }
            }
            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                if (n != null && n.ut > ut && n.ut > startUT && n.ut < endUT && (n.kind == "DSM" || n.kind == "TCM" || n.kind == "MoonAim"))
                    return true;
            }
            return false;
        }

        static bool HasFutureLiveBurn(IReadOnlyList<StageNodeSnapshot> liveNodes, double ut)
        {
            if (liveNodes == null) return false;
            for (int i = 0; i < liveNodes.Count; i++)
                if (liveNodes[i] != null && liveNodes[i].UT > ut)
                    return true;
            return false;
        }

        static bool HasResidualOrEdited(FlightNode[] nodes, IReadOnlyList<StageNodeSnapshot> liveNodes, double ut)
        {
            if (liveNodes == null) return false;
            int futurePlanned = 0;
            for (int i = 0; i < nodes.Length; i++)
                if (nodes[i] != null && nodes[i].ut > ut)
                    futurePlanned++;

            int futureLive = 0;
            for (int i = 0; i < liveNodes.Count; i++)
            {
                var n = liveNodes[i];
                if (n == null) continue;
                if (n.UT <= ut) return true;
                if (!n.MatchedPlan) return true;
                futureLive++;
            }
            return futureLive < futurePlanned;
        }

        static string FormatSummary(StageReport r, double ut, bool overridden) =>
            string.Format(CultureInfo.InvariantCulture,
                "stage={0} leg={1} body={2} next={3} phase={4} nextStep={5} edited={6} replan={7} override={8} ut={9:F1}",
                r.Stage, r.LegIndex, r.Body, r.ExpectedBody, r.Phase, r.NextStepIndex, r.ResidualOrEditedNodes, r.NeedsReplan, overridden, ut);
    }
}
