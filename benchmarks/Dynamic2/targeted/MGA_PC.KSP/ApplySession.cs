// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;

namespace MGA_PC.KSP
{
    // Live operations only. The session decides when each one is allowed.
    internal interface IApplyFlight
    {
        bool IsCurrent(FlightPlan plan);
        ManeuverNode[] LiveNodes();
        StageReport Freeze(FlightPlan plan, out double now);
        FlightPlan Refit(FlightPlan plan);
        void Adopt(FlightPlan revised);
        bool TryUpdate(FlightPlan original, FlightPlan revised, double threshold);
        void Reconcile(FlightPlan plan, StageReport stage, double threshold, double limit, int patches);
        void Adjust(FlightPlan plan, double threshold);
        void CheckDeparture(FlightPlan plan, double now);
        void Clear(ManeuverNode[] nodes);
        void Insert(FlightPlan plan, bool all, bool correction, double threshold);
        void Refresh();
    }

    internal sealed class ApplySession
    {
        internal enum Phase { Idle, Confirm, Waiting, Ready, Inserting }
        internal enum Readiness { Wait, Imminent, Timeout, Ready, Unpacked }
        internal Phase State { get; private set; }
        internal bool Busy => State == Phase.Waiting || State == Phase.Ready || State == Phase.Inserting;
        internal FlightPlan Plan { get; private set; }
        internal FlightPlan Confirming => State == Phase.Confirm ? Plan : null;
        internal readonly WarpSession Warp = new WarpSession();
        internal bool Adjusting { get; private set; }
        internal bool Full { get; private set; }

        IApplyFlight flight;
        ManeuverNode[] existing;
        double[] times;
        Vector3d[] vectors;
        bool correction;
        double threshold, limit;
        int patches;

        // Compare handles before reading any node that could have been deleted.
        bool Matches(ManeuverNode[] live) =>
            existing.SequenceEqual(live) && !live.Where((n,i) => n == null ||
                n.UT != times[i] || (n.DeltaV - vectors[i]).magnitude > 1e-6).Any();

        internal void CancelConfirmation()
        {
            if (State == Phase.Confirm) Reset();
        }

        void Reset()
        {
            State = Phase.Idle;
            Plan = null;
            existing = null;
            times = null;
            vectors = null;
            flight = null;
        }

        internal bool Prepare(IApplyFlight context, FlightPlan plan, ManeuverNode[] live,
            bool adjust, bool all, bool tcm, double minimum, double budget, int patchLimit)
        {
            if (Busy) throw new InvalidOperationException();
            bool prompt = all && live.Length > 0 && (Confirming != plan || !Matches(live));
            existing = live;
            times = live.Select(n => n.UT).ToArray();
            vectors = live.Select(n => n.DeltaV).ToArray();
            Plan = plan;
            if (prompt)
            {
                State = Phase.Confirm;
                return false;
            }
            flight = context;
            Adjusting = adjust;
            Full = all;
            correction = tcm;
            threshold = minimum;
            limit = budget;
            patches = patchLimit;
            State = Phase.Waiting;
            return true;
        }

        internal Readiness Poll(bool packed, bool matched, bool imminent, Action<int> rate)
        {
            if (State != Phase.Waiting) throw new InvalidOperationException();
            if (Warp.Requested && imminent) return Readiness.Imminent;
            if (!Warp.Ready(packed, matched)) return Readiness.Wait;
            if (Warp.TimedOut)
            {
                if (!Adjusting) return Readiness.Timeout;
                Warp.Finish(matched, false, rate);
                State = Phase.Ready;
                return Readiness.Unpacked;
            }
            State = Phase.Ready;
            return Readiness.Ready;
        }

        internal void Execute()
        {
            if (State != Phase.Ready) throw new InvalidOperationException();
            State = Phase.Inserting;
            if (!flight.IsCurrent(Plan)) throw new InvalidOperationException("Plano ou nave mudou");
            var stage = flight.Freeze(Plan, out var now);
            if (Adjusting)
            {
                if (stage != null && stage.NeedsReplan)
                    throw new InvalidOperationException(stage.Stage == FlightStage.MissedEjection ? ReviewPolicy.Missed :
                        MgaLoc.T("Fora da rota planejada. Replaneje a partir da órbita atual."));
                if (stage != null && stage.Stage != FlightStage.PreEjection)
                {
                    flight.Reconcile(Plan, stage, threshold, limit, patches);
                    flight.Refresh();
                    return;
                }
                if (stage == null && Plan.departure.ut <= now)
                {
                    flight.Adjust(Plan, threshold);
                    return;
                }
            }
            if (!Adjusting && !Full && existing.Length > 0)
            {
                flight.Insert(Plan, false, correction, threshold);
                return;
            }

            var revised = Plan;
            if (Plan.boundaries != null && Plan.boundaries.Length > 0)
            {
                revised = flight.Refit(Plan);
                if (Adjusting)
                {
                    bool updated = flight.TryUpdate(Plan, revised, threshold);
                    Adopt(revised);
                    if (!updated)
                    {
                        flight.Clear(flight.LiveNodes());
                        flight.Insert(Plan, true, correction, threshold);
                    }
                    flight.Refresh();
                    return;
                }
            }
            if (Full && existing.Length > 0)
            {
                if (!Adjusting && !Matches(flight.LiveNodes()))
                    throw new InvalidOperationException("Nós alterados durante warp. Confirme novamente.");
                flight.CheckDeparture(revised, now);
            }
            if (revised != Plan) Adopt(revised);
            if (Full && existing.Length > 0) flight.Clear(existing);
            flight.Insert(Plan, Full, correction, threshold);
        }

        void Adopt(FlightPlan revised)
        {
            flight.Adopt(revised);
            Plan = revised;
        }

        internal void Finish(bool matched, bool keep, Action<int> rate)
        {
            if (!Busy) return;
            Reset();
            Warp.Finish(matched, keep, rate);
        }
    }
}
