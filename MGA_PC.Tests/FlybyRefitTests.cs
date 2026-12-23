// SPDX-License-Identifier: MPL-2.0
using NUnit.Framework;
using MGA_PC.Cli;
using System.Globalization;
namespace MGA_PC;
public partial class Cases
{
    // Field report: Jool arrives with Pe ~30 km high (and late); refitting to the
    // nominal SOI exit position left -1324 km at Sarnus, then +371,260 km at Jool.
    // Jool flybys at the reported error, then whole chains with an error sized
    // for the small first body (every later leg starts from the refitted one).
    [TestCase("6674743", 2, 30000, 2250)]
    [TestCase("6674743", 2, -30000, -2250)]
    [TestCase("9444392", 3, 30000, 2250)]
    [TestCase("9444392", 1, 500, 5)]
    [TestCase("7885511", 1, 500, 5)]
    [TestCase("6674743", 1, -500, -5)]
    public void FlybyRefitClosesDownstream(string id, int start, double dPe, double late)
    {
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var seq = plan.departure.sequence.Select(n => data.Find(n).Snapshot(data.Find(plan.departure.parent), data.Ut.Value, false)).ToArray();
        var entry = plan.boundaries[2 * start - 1];
        var body = seq[start];
        double ut = plan.departure.epochs[start];
        // Arrive |late| s off and with a shifted periapsis.
        var at = Go(new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV)), body.Mu, ut - entry.ut - late);
        var incoming = new StateVector(at.R + dPe * at.R.Normalized(), at.V);
        for (int i = start; i < seq.Length - 1; i++)
        {
            var exit = plan.boundaries[2 * i];
            var next = plan.boundaries[2 * i + 1];
            var nominal = EjectionPlan.Read(plan.nodes[i].burn);
            double node = plan.departure.epochs[i], peri = plan.departure.epochs[i + 1];
            var fit = FlybyRefit.Solve(incoming, node, nominal, seq[i], null, 0, 0, exit.ut, next, seq[i + 1].Mu, peri);
            // Previous behaviour, for comparison: hit only the nominal exit position.
            double oldPe = double.NaN;
            if (i == start)
                oldPe = Arrive(incoming, LiveTarget.Aim(incoming, seq[i].Mu, EjectionPlan.Read(exit.localR), exit.ut - node), i).pe;
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "REFIT {0} leg={1} {2} converged={3} iters={4} residual={5:G3} dv={6:F3} delta={7:F3} nextDtS={8:F3} nextDrM={9:F1} nextDPeM={10:F1} | oldNextDPeM={11:F1}",
                id, i, seq[i].Name, fit.Converged, fit.Iterations, fit.ResidualMps, fit.Burn.Norm, (fit.Burn - nominal).Norm,
                fit.NextDtS, fit.NextDrM, fit.NextDPeM, oldPe));
            Assert.That(fit.Converged, Is.True);
            Near(fit.NextDPeM, 0, 1000);
            // Independent check of the same leg, not using the solver's own report.
            var arrived = Arrive(incoming, fit.Burn, i);
            Near(arrived.pe, 0, 1000);
            if (i == start)
                Assert.That(Math.Abs(oldPe), Is.GreaterThan(100000), "old exit-position aim should miss");
            incoming = arrived.atNode;
        }

        (StateVector atNode, double pe) Arrive(StateVector from, Vec3d dv, int i)
        {
            var target = seq[i + 1];
            var next = plan.boundaries[2 * i + 1];
            var solar = CourseCorrection.Escape(new StateVector(from.R, from.V + dv), plan.departure.epochs[i], seq[i], null, 0, 0, plan.boundaries[2 * i].ut, out var exit);
            double t = next.ut;
            StateVector local = default;
            for (int k = 0; k < 20; k++)
            {
                var s = Go(solar, target.CentralMu, t - exit);
                var p = target.At(t - target.ReferenceUT);
                local = new StateVector(s.R - p.R, s.V - p.V);
                double miss = local.R.Norm - target.Soi;
                if (Math.Abs(miss) < .01)
                    break;
                t -= miss / local.R.Normalized().Dot(local.V);
            }
            var h = local.R.Cross(local.V);
            double pe = h.NormSq / target.Mu / (1 + (local.V.Cross(h) / target.Mu - local.R.Normalized()).Norm);
            return (Go(local, target.Mu, plan.departure.epochs[i + 1] - t), pe - plan.encounters[i].pe);
        }
    }

    // Late arrival: at the planned node time the correction is far over budget,
    // at the measured periapsis it is small and still closes the next encounter.
    [TestCase("6674743", 2, 30000, 2250)]
    [TestCase("9444392", 3, 30000, 2250)]
    public void LateFlybyIsCheaperAtTheMeasuredPeriapsis(string id, int leg, double dPe, double late)
    {
        var plan = Recorded(id);
        var data = FlightData.Load(Path.Combine(DumpPath(id), "01-state.json"));
        var seq = plan.departure.sequence.Select(n => data.Find(n).Snapshot(data.Find(plan.departure.parent), data.Ut.Value, false)).ToArray();
        var entry = plan.boundaries[2 * leg - 1];
        double planned = plan.departure.epochs[leg];
        var at = Go(new StateVector(EjectionPlan.Read(entry.localR), EjectionPlan.Read(entry.localV)), seq[leg].Mu, planned - entry.ut);
        var peri = new StateVector(at.R + dPe * at.R.Normalized(), at.V);
        var nominal = EjectionPlan.Read(plan.nodes[leg].burn);
        FlybyFit Fit(double ut) => FlybyRefit.Solve(Go(peri, seq[leg].Mu, ut - (planned + late)), ut, nominal, seq[leg], null, 0, 0,
            plan.boundaries[2 * leg].ut, plan.boundaries[2 * leg + 1], seq[leg + 1].Mu, plan.departure.epochs[leg + 1]);
        var atPlanned = Fit(planned);
        var atPe = Fit(planned + late);
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "LATE {0} planned={1:F3} atPe={2:F3}",
            id, (atPlanned.Burn - nominal).Norm, (atPe.Burn - nominal).Norm));
        Assert.That((atPlanned.Burn - nominal).Norm, Is.GreaterThan(10));
        Assert.That(atPe.Converged, Is.True);
        // What is left is the price of the periapsis error alone (about 1 m/s on
        // 6674743, 15 m/s on 9444392, so it can still exceed a 10 m/s budget).
        Assert.That((atPe.Burn - nominal).Norm, Is.LessThan((atPlanned.Burn - nominal).Norm / 10));
        Near(atPe.NextDPeM, 0, 1000);
    }
    // Karen margin: floor 20 m under the nominal pass and an arrival that drifted.
    [TestCase(500, 0, 0)]
    [TestCase(0, -500, 0)]
    [TestCase(0, 0, 500)]
    [TestCase(-2000, 1000, 0)]
    public void DriftedMoonAimIsResolvedToASafePass(double x, double y, double z)
    {
        var plan = Recorded("7075682");
        var b = plan.Brake;
        var data = FlightData.Load(Path.Combine(DumpPath("7075682"), "01-state.json"));
        var planet = data.Find(b.Planet);
        var moon = data.Find(b.Moon).Snapshot(planet, data.Ut.Value, false);
        var target = planet.Snapshot(data.Find(planet.Parent), data.Ut.Value, false);
        var edge = plan.boundaries.Last();
        var start = Go(new StateVector(EjectionPlan.Read(edge.localR), EjectionPlan.Read(edge.localV)), target.Mu, b.AimUT - edge.ut);
        var from = new StateVector(start.R + 100 * new Vec3d(x, y, z), start.V);
        double floor = b.MoonPe - 20;
        var plain = MGA_PC.Search.MoonBrake.Retarget(from, b.AimUT, moon, b);
        var before = MGA_PC.Search.LunarPolicy.Find(moon, new StateVector(from.R, from.V + plain), b.AimUT, b.MoonPeUT - b.AimUT);
        bool ok = MGA_PC.Search.MoonBrake.TryRetargetPe(from, b.AimUT, moon, b, floor, b.MoonPe, out var dv, out var pe, out var iters);
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "MOON before={0:F1} after={1:F1} iters={2} dv={3:F4}",
            (before?.PeR ?? double.NaN) - b.MoonPe, pe - b.MoonPe, iters, (dv - plain).Norm));
        Assert.That(ok, Is.True);
        Assert.That(pe, Is.GreaterThan(floor));
        Near(pe, b.MoonPe, 1);
        var check = MGA_PC.Search.LunarPolicy.Find(moon, new StateVector(from.R, from.V + dv), b.AimUT, b.MoonPeUT - b.AimUT);
        Near(check.PeR, b.MoonPe, 1);
    }
}
