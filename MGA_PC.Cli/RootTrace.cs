// SPDX-License-Identifier: MPL-2.0
using static System.Math;
namespace MGA_PC.Cli;
internal static class RootTrace
{
    public static void Print(MgaProblem p, double[] times, Trajectory tr, StateVector ship, double window)
    {
        var body = p.Bodies[0];
        var start = body.At(times[0]);
        var finish = p.Bodies[1].At(times[0] + times[1]);
        if (LambertIzzo.Single(start.R, finish.R, p.Mu, times[1], out var arc) != SolverStatus.Success)
            throw new ArithmeticException();
        const double deg = 180 / PI;
        var normal = ship.R.Cross(ship.V).Normalized();
        void Trace(string stage, Vec3d a, Vec3d b, Vec3d v, double dt, Vec3d excess)
        {
            var h = a.Cross(v).Normalized();
            double angle = Atan2(a.Cross(b).Dot(h), a.Dot(b));
            Console.WriteLine($"{stage} tof={dt:F6}s transfer={(angle < 0 ? angle + 2 * PI : angle) * deg:F8}° iLambert={Acos(MathCompat.Unit(h.Z)) * deg:F8}° vinf={excess.Norm:F6}m/s latitude={Asin(MathCompat.Unit(normal.Dot(excess.Normalized()))) * deg:F8}°");
            foreach (int count in new[] { 128, 32768 })
            {
                var extent = count == 128 ? window : Max(window, 30000);
                DepartureSync.Solve(ship, body, excess, p.MinRadius(0), times[0], Max(0, times[0] - extent), times[0] + extent, out _, trace: d =>
                {
                    Console.WriteLine($"N={count} ±{extent:F0}s dt={d.Tau - times[0]:F6} r={d.Before.R.Norm:F3}m inclin={EjectionSolver.PlaneResidual(d.Before, d.After) * deg:F6}° dv={d.Burn.Norm:F6}m/s");
                }, cells: count);
            }
        }
        Trace("B", start.R, finish.R, arc.V0, times[1], arc.V0 - start.V);
        var leg = tr.Legs[0];
        var s = tr.Ejection;
        double speed = Sqrt(s.V.NormSq - 2 * body.Mu / s.R.Norm);
        double half = Flyby.Half(speed, body.Mu, s.R.Norm);
        Trace("C", leg.Departure.R, leg.Arrival.R, leg.Departure.V, leg.End - leg.Start,
            speed * (Cos(half) * s.V.Normalized() - Sin(half) * s.R.Normalized()));
    }
}
