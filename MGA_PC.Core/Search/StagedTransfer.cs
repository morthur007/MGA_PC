// SPDX-License-Identifier: MPL-2.0
using System;
using System.Linq;
using System.Threading;
namespace MGA_PC.Search
{
    // A powered interface keeps the independent reference frames explicit.
    public sealed class LocalStage
    {
        public double BodyUT, BoundaryUT;
        public Vec3d InterfaceImpulse, BodyExcess;
    }
    public sealed class StagedTransfer
    {
        public RouteHit Central;
        public LocalStage Escape, Arrival;
        public static StagedTransfer Solve(Hierarchy tree, string from, string to, CancellationToken token = default)
        {
            var stages = tree.Stages(from, to);
            var mid = stages.Single(s => s.Parent != s.From && s.Parent != s.To);
            if (stages.Length > 3 || stages.Count(s => s.From == s.Parent) > 1 || stages.Count(s => s.To == s.Parent) > 1)
                throw new NotSupportedException("One local layer per side");
            var a = mid.Family.Single(b => b.Name == mid.From);
            var z = mid.Family.Single(b => b.Name == mid.To);
            var report = RouteSearcher.Run(a, z, mid.Family.Where(b => b != a && b != z).ToArray(), mid.Family, b => b.Atmosphere + 10000,
            maxLegs: 2, capture: false, token: token);
            foreach (var hit in report.Ranked)
            {
                var tr = hit.Path;
                int n = hit.Sequence.Length - 1;
                LocalStage Link(bool inbound)
                {
                    var central = inbound ? z : a;
                    var stage = inbound ? stages.Last() : stages.First();
                    if (stage == mid)
                        return null;
                    var body = stage.Family.Single(b => b.Name == (inbound ? to : from));
                    double boundary = central.ReferenceUT + (inbound ? tr.InTime[n] : tr.OutTime[0]);
                    var edge = inbound ? tr.LocalEntry[n] : tr.LocalExit[0];
                    LocalStage best = null;
                    double cost = double.PositiveInfinity;
                    double scale = central.Soi / edge.V.Norm;
                    for (int i = 1; i <= 256; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        double dt = scale * i / 128;
                        double time = boundary + (inbound ? dt : -dt);
                        if (time < body.ReferenceUT)
                            continue;
                        var s = body.At(time - body.ReferenceUT);
                        if (LambertIzzo.Single(inbound ? edge.R : s.R, inbound ? s.R : edge.R, central.Mu, dt, out var arc) != SolverStatus.Success)
                            continue;
                        var initial = new StateVector(inbound ? edge.R : s.R, arc.V0);
                        var final = new StateVector(inbound ? s.R : edge.R, arc.V1);
                        if (EncounterScanner.Central(new Leg { Departure = initial, Arrival = final }, central.Mu, central.Safe))
                            continue;
                        var link = inbound ? arc.V0 - edge.V : edge.V - arc.V1;
                        var excess = (inbound ? arc.V1 : arc.V0) - s.V;
                        if (link.Norm + excess.Norm < cost)
                        {
                            cost = link.Norm + excess.Norm;
                            best = new LocalStage { BodyUT = time, BoundaryUT = boundary, InterfaceImpulse = link, BodyExcess = excess };
                        }
                    }
                    return best;
                }
                var left = Link(false);
                var right = Link(true);
                if ((mid == stages.First() || left != null) && (mid == stages.Last() || right != null))
                    return new StagedTransfer { Central = hit, Escape = left, Arrival = right };
            }
            return null;
        }
    }
}
