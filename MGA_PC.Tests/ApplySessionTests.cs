// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using NUnit.Framework;
using static NUnit.Framework.Assert;
using static MGA_PC.KSP.ApplySession;

namespace MGA_PC;

public class ApplySessionTests
{
    sealed class Flight : IApplyFlight
    {
        public FlightPlan Selected = new() { boundaries = new[] { new Boundary() } };
        public readonly FlightPlan Revised = new() { seed = new[] { 123d }, initialResidual = 42 };
        public FlightPlan Inserted;
        public ManeuverNode[] Live = { new(null, 1234) };
        public readonly List<string> Events = new();
        public bool SameShip = true, RejectRefit, Updated;
        public StageReport Stage = new() { Stage = FlightStage.PreEjection };

        public bool IsCurrent(FlightPlan plan) => Selected == plan && SameShip;
        public ManeuverNode[] LiveNodes() => Live.ToArray();
        public StageReport Freeze(FlightPlan plan, out double now)
        {
            now = 20;
            Events.Add("freeze");
            return Stage;
        }
        public FlightPlan Refit(FlightPlan plan)
        {
            Events.Add("refit");
            if (RejectRefit) throw new InvalidOperationException("refit");
            return Revised;
        }
        public void Adopt(FlightPlan plan) { Events.Add("adopt"); Selected = plan; }
        public bool TryUpdate(FlightPlan original, FlightPlan revised, double threshold)
        {
            Events.Add("update");
            That(original, Is.SameAs(Selected));
            That(revised, Is.SameAs(Revised));
            return Updated;
        }
        public void Reconcile(FlightPlan plan, StageReport stage, double threshold, double limit, int patches)
        {
            Events.Add("reconcile");
            That((threshold, limit, patches), Is.EqualTo((.05, 10d, 6)));
        }
        public void Refresh() => Events.Add("refresh");
        public void Adjust(FlightPlan plan, double threshold) => Events.Add("adjust");
        public void CheckDeparture(FlightPlan plan, double now)
        {
            That(now, Is.EqualTo(20));
            That(plan, Is.SameAs(Revised));
            Events.Add("check");
        }
        public void Clear(ManeuverNode[] nodes)
        {
            That(nodes, Is.EqualTo(Live));
            Events.Add("clear");
            Live = Array.Empty<ManeuverNode>();
        }
        public void Insert(FlightPlan plan, bool all, bool correction, double threshold)
        {
            That(plan, Is.SameAs(Selected));
            That(correction, Is.True);
            That(threshold, Is.EqualTo(.05));
            Inserted = plan;
            Events.Add(all ? "all" : "next");
        }
    }

    Flight flight;
    ApplySession session;
    List<int> rates;

    [SetUp]
    public void Reset()
    {
        flight = new Flight();
        session = new ApplySession();
        rates = new List<int>();
    }

    bool Request(bool adjust=false, bool all=true) =>
        session.Prepare(flight, flight.Selected, flight.LiveNodes(), adjust, all, true, .05, 10, 6);

    void Ready(bool adjust=false, bool all=true)
    {
        if (all && flight.Live.Length>0) That(Request(adjust, all), Is.False);
        That(Request(adjust, all), Is.True);
        session.Warp.Begin(null, rates.Add, 2, 10);
        That(session.Poll(true, true, false, rates.Add), Is.EqualTo(Readiness.Wait));
        That(session.Poll(true, true, false, rates.Add), Is.EqualTo(Readiness.Ready));
    }

    [Test]
    public void ConfirmAgainAfterEditOrCancel()
    {
        That(Request(), Is.False);
        That(session.Confirming, Is.SameAs(flight.Selected));
        flight.Live[0].OnGizmoUpdated(new Vector3d(2,0,0), 1234);
        That(Request(), Is.False);
        session.CancelConfirmation();
        That(session.State, Is.EqualTo(Phase.Idle));
        That(Request(), Is.False);
        That(Request(), Is.True);
        Throws<InvalidOperationException>(session.Execute);
        That(flight.Events, Is.Empty);
    }

    [Test]
    public void ReplacementUsesTheWholeRefitAndRestoresWarp()
    {
        Ready();
        session.Execute();
        That(session.Plan, Is.SameAs(flight.Revised));
        That(flight.Inserted, Is.SameAs(flight.Revised));
        That(flight.Events, Is.EqualTo(new[] {"freeze","refit","check","adopt","clear","all"}));
        session.Finish(true, false, rates.Add);
        That(session.Busy, Is.False);
        That(rates, Is.EqualTo(new[] {2,0}));
    }

    [TestCase("deleted")]
    [TestCase("changed")]
    [TestCase("time")]
    [TestCase("replaced")]
    [TestCase("vessel")]
    [TestCase("plan")]
    [TestCase("refit")]
    public void AbortDoesNotDeleteNodes(string change)
    {
        Ready();
        switch(change)
        {
            case "deleted": flight.Live = Array.Empty<ManeuverNode>(); break;
            case "changed": flight.Live[0].DeltaV = new Vector3d(0,.01,0); break;
            case "time": flight.Live[0].OnGizmoUpdated(default, 1240); break;
            case "replaced": flight.Live[0] = new ManeuverNode(null,1234); break;
            case "vessel": flight.SameShip = false; break;
            case "plan": flight.Selected = new FlightPlan(); break;
            case "refit": flight.RejectRefit = true; break;
        }
        Throws<InvalidOperationException>(session.Execute);
        That(flight.Events, Does.Not.Contain("clear"));
        That(flight.Events, Does.Not.Contain("adopt"));
        That(flight.Inserted, Is.Null);
        session.Finish(true, false, rates.Add);
        That(rates, Is.EqualTo(new[] {2,0}));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PreEjectionUpdateOrRebuild(bool updated)
    {
        flight.Updated = updated;
        Ready(true, false);
        session.Execute();
        That(flight.Selected, Is.SameAs(flight.Revised));
        That(flight.Events, Is.EqualTo(updated
            ? new[] {"freeze","refit","update","adopt","refresh"}
            : new[] {"freeze","refit","update","adopt","clear","all","refresh"}));
    }

    [Test]
    public void PostEjectionReconcilesWithoutRefit()
    {
        flight.Stage.Stage = FlightStage.Transfer;
        Ready(true, false);
        session.Execute();
        That(flight.Events, Is.EqualTo(new[] {"freeze","reconcile","refresh"}));
    }

    [Test]
    public void SingleStepContinuesExistingChain()
    {
        Ready(false, false);
        session.Execute();
        That(flight.Events, Is.EqualTo(new[] {"freeze","next"}));
        session.Finish(true, true, rates.Add);
        That(rates, Is.EqualTo(new[] {2}));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void WarpTimeoutOnlyAllowsResync(bool adjust)
    {
        flight.Live = Array.Empty<ManeuverNode>();
        That(Request(adjust), Is.True);
        session.Warp.Begin(null, rates.Add);
        for(int i=0;i<29;i++) That(session.Poll(false,true,false,rates.Add), Is.EqualTo(Readiness.Wait));
        That(session.Poll(false,true,false,rates.Add), Is.EqualTo(adjust ? Readiness.Unpacked : Readiness.Timeout));
        if (adjust) session.Execute();
        else Throws<InvalidOperationException>(session.Execute);
        session.Finish(true,false,rates.Add);
        That(rates, Is.EqualTo(new[] {1,0}));
    }

    [Test]
    public void NoWarpAndNoExistingNodesApplyImmediately()
    {
        flight.Live = Array.Empty<ManeuverNode>();
        That(Request(), Is.True);
        session.Warp.Begin("already packed", rates.Add);
        That(session.Poll(true,false,false,rates.Add), Is.EqualTo(Readiness.Ready));
        session.Execute();
        That(flight.Events, Is.EqualTo(new[] {"freeze","refit","adopt","all"}));
        session.Finish(false,false,rates.Add);
        That(rates, Is.Empty);
    }

    [Test]
    public void MissedDepartureDoesNotRebuildTheChain()
    {
        flight.Stage.Stage = FlightStage.MissedEjection;
        flight.Stage.NeedsReplan = true;
        Ready(true, false);
        Throws<InvalidOperationException>(session.Execute);
        That(flight.Events, Is.EqualTo(new[] {"freeze"}));
    }

    [Test]
    public void ImminentBurnStopsWarpBeforeRefit()
    {
        That(Request(false,false), Is.True);
        session.Warp.Begin(null, rates.Add);
        That(session.Poll(true,true,true,rates.Add), Is.EqualTo(Readiness.Imminent));
        session.Finish(true,false,rates.Add);
        That(flight.Events, Is.Empty);
        That(rates, Is.EqualTo(new[] {1,0}));
    }
}
