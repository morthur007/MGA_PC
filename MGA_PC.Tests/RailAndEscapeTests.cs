// SPDX-License-Identifier: MPL-2.0
using MGA_PC.KSP;
using MGA_PC.Search;
using NUnit.Framework;

namespace MGA_PC;
public partial class Cases
{
    [TestCase(5f)]
    [TestCase(10f)]
    [TestCase(2.5f)]
    public void LowestRailRateAndRestore(float first)
    {
        float[] rates = { 1, 100, float.NaN, first, float.PositiveInfinity, 1, 0 };
        int index = WarpSession.Lowest(rates);
        That(index, Is.EqualTo(3));
        var calls = new List<int>();
        var w = new WarpSession();
        w.Begin(null, calls.Add, index, rates[index]);
        That(w.Ready(true, false), Is.False);
        That(w.Ready(true, true), Is.False);
        That(w.Ready(true, true), Is.True);
        w.Finish(true, false, calls.Add);
        That(calls, Is.EqualTo(new[] { index, 0 }));
    }

    [Test]
    public void InvalidRatesAndImminentNode()
    {
        That(WarpSession.Lowest(null), Is.EqualTo(-1));
        That(WarpSession.Lowest(Array.Empty<float>()), Is.EqualTo(-1));
        That(WarpSession.Lowest(new[] { 1f, -1f, 1f, float.PositiveInfinity, float.NaN }), Is.EqualTo(-1));
        That(WarpSession.Imminent(100, 600, 100), Is.True);
        That(WarpSession.Imminent(100, 600, 5), Is.False);
        That(WarpSession.Imminent(100, 90, 100), Is.False);
    }

    [Test]
    public void TimeoutRestoresWarpAndKeepLeavesItAlone()
    {
        var w = new WarpSession();
        var calls = new List<int>();
        w.Begin(null, calls.Add, 2, 10);
        for (int i=0; i<29; ++i) That(w.Ready(false,true),Is.False);
        That(w.Ready(false,true) && w.TimedOut,Is.True);
        w.Finish(true,false,calls.Add);
        w.Begin(null, calls.Add, 2, 10);
        That(w.Ready(true,true),Is.False);
        That(w.Ready(true,true) && !w.TimedOut,Is.True);
        w.Finish(true,true,calls.Add);
        That(calls,Is.EqualTo(new[] { 2,0,2 }));
    }

    [Test]
    public void RejectChangedGenerationBeforeNextNode()
    {
        var state = new StateVector(new Vec3d(8e6,0),new Vec3d(0,7100));
        var shifted = new StateVector(state.R + new Vec3d(0,.046), state.V);
        PatchStamp[] PrefixAt(double pe) => new[] { new PatchStamp("p",10,pe,20,state,state,4e14) };
        var prefix = PrefixAt(8e6);
        That(NodeChain.SameGeneration(state,state,prefix,prefix,out _),Is.True);
        That(NodeChain.SameGeneration(state,shifted,prefix,prefix,out var why),Is.False);
        That(why,Does.Contain("departureDrM"));
        That(NodeChain.SameGeneration(state,state,prefix,PrefixAt(8e6+1),out _),Is.False);
        var displaced = new StateVector(state.R + new Vec3d(1,0), state.V);
        var changed = new[] { new PatchStamp("p",10,8e6,20,state,displaced,4e14) };
        That(NodeChain.SameGeneration(state,state,prefix,changed,out _),Is.False);
        That(NodeChain.SameGeneration(state,state,prefix,Array.Empty<PatchStamp>(),out _),Is.False);
    }

    [Test]
    public void ParentOnlyEscapeBetweenRepresentableUtValues()
    {
        const double epoch = 81900000, mu = 4e14, near = epoch + 59000;
        // Half an absolute-UT step moves the vehicle farther than 0.1 mm.
        var post = new StateVector(new Vec3d(8e6,0),new Vec3d(0,19000));
        double elapsed = near - epoch + (Math.BitIncrement(near) - near) / 2;
        var crossing = Go(post,mu,elapsed);
        That(Math.Abs(Go(post,mu,near-epoch).R.Norm-crossing.R.Norm),Is.GreaterThan(.0001));
        var body = new BodySnapshot("p",mu,6e6,0,crossing.R.Norm,
            new StateVector(new Vec3d(1e11,0),new Vec3d(0,30000)),1e20,1e8,epoch);
        var result = CourseCorrection.Escape(post,epoch,body,null,0,0,near,out double end);
        Check(result.R - body.At(end-epoch).R,crossing.R,.0001);
        That(Math.Abs(end-near),Is.LessThan(2e-8));
        Assert.Throws<ArithmeticException>(() => CourseCorrection.Escape(post,epoch,body,null,0,0,epoch-1,out _));
    }

    [Test]
    public void LeverageAtLowMassFraction()
    {
        BodySnapshot Child(double mu,double r,double a) => new BodySnapshot("satellite",mu,r,0,5*r,
            new StateVector(new Vec3d(a,0),new Vec3d(0,Math.Sqrt(1e17/a))),1e17,7e7);
        That(LunarPolicy.Massive(Child(7e12,2e6,1e9)),Is.True);
        That(LunarPolicy.Massive(Child(1e9,5e4,1e9)),Is.False);
        // A distant small moon can pass the speed ratio alone.
        That(LunarPolicy.Massive(Child(1e9,5e4,1e11)),Is.False);
    }
}
