// SPDX-License-Identifier: MPL-2.0
using MGA_PC.Search;
using MGA_PC.KSP;
using NUnit.Framework;
using static System.Math;

namespace MGA_PC;
public partial class Cases
{
    const double ParkingMu = 4e14, FirstRadius = 8e6, ParkingUT = 2.6e9;

    // A synthetic planar encounter rotated away from the coordinate axes.
    static FlightPlan ParkingFixture(double speed, double target, bool lunar)
    {
        var s = new StateVector(new Vec3d(0,FirstRadius), new Vec3d(0,0,speed));
        var incoming = Go(s,ParkingMu,-100);
        double limit = target > 0 ? target : 4e7;
        var capture = MoonBrake.Capture(s,ParkingMu,limit);
        var p = new FlightPlan {
            arrivalMu=ParkingMu, parkingRadius=target, captureApo=limit,
            departure=new EjectionPlan { sequence=new[]{"A","B"}, epochs=new[]{1d,ParkingUT}, ut=1 },
            nodes=new[] {
                new FlightNode {kind="Ejection",body="A",ut=1,burn=new[]{1d,0,0}},
                new FlightNode {kind="Capture",body="B",ut=ParkingUT,burn=FlightPlan.V(capture)}
            },
            encounters=new[] {new Encounter {body="B",pe=FirstRadius,ut=ParkingUT-100,
                position=FlightPlan.V(incoming.R),velocity=FlightPlan.V(incoming.V)}}
        };
        if (!lunar) return p.Choose(null);
        double boundAp = speed*speed < 2*ParkingMu/FirstRadius ?
            2/(2/FirstRadius-speed*speed/ParkingMu)-FirstRadius : double.PositiveInfinity;
        bool free = boundAp <= limit;
        p.brakeOptions = new[] {new BrakePlan {
            Planet="B", Moon="M", AimUT=ParkingUT-500, EntryUT=ParkingUT-200,
            ExitUT=ParkingUT-100,PeUT=ParkingUT, Pe=FirstRadius,Ap=Min(boundAp,limit),
            ReturnR=FlightPlan.V(incoming.R), ReturnV=FlightPlan.V(incoming.V),
            Aim=new[]{1d,0,0}, Burn=FlightPlan.V(free?default:capture), AimDv=1,
            CaptureDv=free?0:capture.Norm, MoonAssistedEllipticalCaptureDv=1+(free?0:capture.Norm)
        }};
        return p.Choose("M");
    }

    [TestCase(false,12000d)]
    [TestCase(true,12000d)]
    [TestCase(true,9500d)]
    [TestCase(true,8000d)]
    public void ParkingBurnPair(bool lunar,double speed)
    {
        const double r=24e6;
        var plan=ParkingFixture(speed,r,lunar);
        var first=plan.nodes[^2];
        var final=plan.nodes[^1];
        That(first.kind,Is.EqualTo("Capture"));
        That(final.kind,Is.EqualTo("Circularize"));
        double a=(FirstRadius+r)/2;
        Near(final.ut,ParkingUT+PI*Sqrt(a*a*a/ParkingMu),1e-6);
        var impulse=EjectionPlan.Read(first.burn);
        double v=Sqrt(ParkingMu*(2/FirstRadius-1/a));
        Near(impulse.Z,v-speed,1e-7);
        That(impulse.Z>0,Is.EqualTo(speed==8000));
        var post=new StateVector(new Vec3d(0,FirstRadius),new Vec3d(0,0,speed)+impulse);
        var opposite=Go(post,ParkingMu,final.ut-first.ut);
        var dv=EjectionPlan.Read(final.burn);
        That(dv.Dot(opposite.V),Is.GreaterThan(0));
        var end=opposite.V+dv;
        var h=opposite.R.Cross(end);
        double e=(end.Cross(h)/ParkingMu-opposite.R.Normalized()).Norm;
        That(e,Is.LessThan(1e-9));
        Near(h.NormSq/ParkingMu/(1+e),r,.01);
        Near(h.NormSq/ParkingMu/(1-e),r,.01);
        double expected=Abs(v-speed)+Sqrt(ParkingMu/r)-Sqrt(ParkingMu*(2/r-1/a));
        Near(plan.departure.total,1+(lunar?1:0)+expected,1e-6);
        Near(new Card(0,plan,KerbinCalendar).Capture,(lunar?1:0)+expected,1e-6);
        Near(plan.Choose(null).nodes.Count(n=>n.kind=="Circularize"),1);
        var body=new Body(new BodySnapshot("B",ParkingMu,6e6,0,1e9,
            new StateVector(new Vec3d(1e11,0),new Vec3d(0,3e4)),1e20,1e8));
        var patch=new Orbit(body,first.ut,final.ut+1,FirstRadius,post,true){eccentricity=.5};
        var actual=LunarFlight.Circularize(plan,final,patch,first.ut);
        Check(EjectionPlan.Read(actual.burn),dv,.00001);
        Assert.Throws<InvalidOperationException>(()=>LunarFlight.Circularize(plan,final,
            patch with { EndUT=final.ut-100 },first.ut));
        That(LunarFlight.CircleIssue(patch,r),Is.Not.Null);
        That(LunarFlight.CircleIssue(patch with { PeR=r,eccentricity=0 },r),Is.Null);
        That(LunarFlight.CircleIssue(patch with { PeR=r+100000,eccentricity=0 },r),Is.Null);
        That(LunarFlight.CircleIssue(patch with { PeR=5e6,eccentricity=0 },r),Is.Not.Null);
    }

    [Test]
    public void LowerCircleAfterLunarPass()
    {
        var p=ParkingFixture(12000,0,true);
        p.captureApo=0;
        p.encounters.Last().pe=FirstRadius-7000;
        var q=p.Choose("M");
        var first=q.nodes[^2];
        var last=q.nodes[^1];
        var s=new StateVector(new Vec3d(0,FirstRadius),new Vec3d(0,0,12000)+EjectionPlan.Read(first.burn));
        var at=Go(s,ParkingMu,last.ut-first.ut);
        var burn=EjectionPlan.Read(last.burn);
        That(burn.Dot(at.V),Is.LessThan(0));
        Near(at.R.Norm,FirstRadius-7000,.001);
        Check(burn,Arrival.CircularBurn(at,ParkingMu),1e-6);
    }

    [Test]
    public void NoExtraBurnOnEllipseOrAlreadyCircular()
    {
        foreach (bool moon in new[]{true,false})
        foreach (double r in new[]{0d,FirstRadius})
        {
            var p=ParkingFixture(12000,r,moon);
            That(p.nodes.Count(n=>n.kind=="Capture"),Is.EqualTo(1));
            That(p.nodes.Any(n=>n.kind=="Circularize"),Is.False);
        }
    }
}
