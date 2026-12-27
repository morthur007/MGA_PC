// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    static void ProbeLaythe(FlightPlan plan,Orbit aim,Orbit moon,Orbit back)
    {
        var previous=FlightGlobals.ActiveVessel;
        double time=Planetarium.Now;
        var chain=new NodeChain();
        try
        {
            Planetarium.Now=plan.Brake.AimUT+1;
            var solver=new IdealSolver(new[]{aim.referenceBody.Data,moon.referenceBody.Data},null);
            var ship=FlightGlobals.ActiveVessel=new Vessel(aim,solver);
            solver.Rebuild=()=>{
                solver.flightPlan.Add(aim);
                if (solver.maneuverNodes.Count==0) return;
                solver.maneuverNodes[0].patch=aim;
                solver.flightPlan.Add(moon);
                solver.flightPlan.Add(back);
            };
            solver.UpdateFlightPlan();
            Assert.Throws<InvalidOperationException>(()=>LunarFlight.Return(plan.Brake,solver.flightPlan));
            chain.Rebind(new FlightMemory{id="v",tracked=plan,watchEncounters=true,steps=Array.Empty<SavedStep>()},ship,"v",Planetarium.Now);
            for(int i=0;i<10;i++)chain.Tick();
            Assert.That(chain.Incomplete,Is.Null);
            That(chain.HasProbes,Is.True);
            That(LunarFlight.Return(plan.Brake,solver.flightPlan),Is.SameAs(back));
            chain.Stop();
            That(solver.maneuverNodes.Count,Is.Zero);
        }
        finally { chain.Stop(); FlightGlobals.ActiveVessel=previous; Planetarium.Now=time; }
    }

    [TestCase("recover")]
    [TestCase("cancel")]
    [TestCase("never")]
    [TestCase("unsafe")]
    [TestCase("unsafeSecond")]
    [TestCase("expire")]
    [TestCase("edited")]
    [TestCase("reload")]
    [TestCase("lost")]
    [TestCase("keep")]
    [TestCase("timeout")]
    [NonParallelizable]
    public void EncounterProbe(string scenario)
    {
        var previous=FlightGlobals.ActiveVessel;
        double time=Planetarium.Now;
        var chain=new NodeChain();
        try
        {
            Planetarium.Now=200;
            var catalog=StockCatalog();
            var earth=catalog.Single(b=>b.Name=="Kerbin");
            var sun=new BodySnapshot("Sun",earth.CentralMu,earth.CentralRadius,0,1e14,
                earth.Epoch,earth.CentralMu,earth.CentralRadius);
            var solar=new Orbit(new Body(sun),180,1200,1e10,earth.Epoch);
            var first=new Orbit(new Body(earth),100,180,800000,default);
            var pass=new Orbit(new Body(earth),1000,1100,scenario=="unsafe"?630000:800000,default);
            var plan=new FlightPlan { resonantPair=1, departure=new EjectionPlan {
                parent="Sun",epochs=new[]{0d,140,1050},sequence=new[]{"Eve","Kerbin","Kerbin"}},
                nodes=Array.Empty<FlightNode>(),encounters=new[]{new Encounter{body="Kerbin",ut=100},
                    new Encounter{body="Kerbin",ut=1000}} };
            var solver=new IdealSolver(new[]{sun,earth},null);
            var ship=FlightGlobals.ActiveVessel=new Vessel(solar,solver);
            var manual=new ManeuverNode(solver,240){patch=solar};
            solver.maneuverNodes.Add(manual);
            var attempts=new HashSet<double>();
            solver.Rebuild=()=>{
                solver.flightPlan.AddRange(new[]{first,solar});
                foreach (var n in solver.maneuverNodes.Where(n=>n!=manual))
                {
                    n.patch=solar;
                    attempts.Add(n.UT);
                    if (scenario!="never" && n.UT<1000) solver.flightPlan.Add(pass);
                    if (scenario=="unsafeSecond")
                        solver.flightPlan.Add(new Orbit(new Body(catalog.Single(b=>b.Name=="Eve")),1300,1400,690000,default));
                }
            };
            solver.UpdateFlightPlan();
            chain.Rebind(new FlightMemory{id="v",tracked=plan,watchEncounters=true},ship,"v",200);
            chain.Tick();chain.Tick();
            That(chain.Probing,Is.True);
            var probe=solver.maneuverNodes.Single(n=>n!=manual);
            That(chain.IsProbe(probe),Is.True);
            That(chain.ImminentNode(probe,probe.UT-1,5),Is.False);
            That(chain.ImminentNode(manual,239,5),Is.True);
            That(chain.Schedule.Length,Is.Zero);
            if (scenario=="cancel") chain.CancelProbe();
            if (scenario=="timeout") typeof(NodeChain).GetField("deadline",System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).SetValue(chain, -1d);
            for(int i=0;i<40;i++) chain.Tick();
            That(solver.maneuverNodes.Contains(manual),Is.True);
            if (scenario is "never" or "unsafe" or "unsafeSecond" or "cancel" or "timeout")
            {
                if (scenario=="unsafeSecond") That(chain.Incomplete,Does.Contain("Eve"));
                That(chain.Incomplete,Does.Contain("Kerbin"));
                That(chain.Busy,Is.False);
                That(attempts.Count,Is.EqualTo(scenario=="never"?5:1));
                That(solver.maneuverNodes.Count,Is.EqualTo(1));
                return;
            }
            That(chain.Incomplete,Is.Null);
            That(chain.HasProbes,Is.True);
            if (scenario=="reload")
            {
                var mem=new FlightMemory{id="v"};
                chain.Snapshot(mem,200);
                var json=UnityEngine.JsonUtility.ToJson(mem);
                var restored=UnityEngine.JsonUtility.FromJson<FlightMemory>(json);
                chain=new NodeChain();
                chain.Rebind(restored,ship,"v",200);
                That(chain.IsProbe(probe),Is.True);
                That(chain.Schedule.Length,Is.Zero);
            }
            if (scenario=="keep")
            {
                var memory=new FlightMemory{id="v"};
                chain.Snapshot(memory,200);
                var burn=new ManeuverNode(solver,1050){patch=pass,DeltaV=new Vector3d(1,0,0)};
                solver.maneuverNodes.Add(burn);
                memory.steps=new[]{new SavedStep{step=new FlightNode{kind="Capture",ut=1050,body="Kerbin",burn=new[]{1d,0,0}},
                    signature=new[]{1d,0,0},status="live"}};
                chain=new NodeChain();
                chain.Rebind(memory,ship,"v",200);
                for(int i=0;i<15;i++)chain.Tick();
                That(chain.Incomplete,Is.Null);
                That(chain.Probing,Is.False);
                That(chain.HasProbes,Is.True);
                That(solver.maneuverNodes.Contains(probe),Is.False);
                That(solver.maneuverNodes.Contains(burn),Is.True);
                That(solver.maneuverNodes.Single(chain.IsProbe).UT,Is.EqualTo(probe.UT));
            }
            if (scenario=="edited") probe.OnGizmoUpdated(default,probe.UT+4);
            if (scenario=="lost") probe.RemoveSelf();
            if (scenario=="expire") Planetarium.Now=probe.UT-5;
            if (scenario is "lost" or "expire")
            {
                for(int i=0;i<10;i++)chain.Tick();
                That(solver.maneuverNodes.Contains(probe),Is.False);
                That(solver.maneuverNodes.Any(n=>chain.IsProbe(n) && (scenario=="lost" || n.UT>probe.UT)),Is.True);
            }
            chain.Stop();
            That(solver.maneuverNodes.Contains(manual),Is.True);
            That(solver.maneuverNodes.Contains(probe),Is.EqualTo(scenario=="edited"));
        }
        finally {chain.Stop();FlightGlobals.ActiveVessel=previous;Planetarium.Now=time;}
    }
}
