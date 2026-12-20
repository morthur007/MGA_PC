// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    // Osculating ellipse in inertial coordinates. Epoch is immaterial until Gate C.
    internal readonly struct ParkingEstimate
    {
        readonly Vec3d normal, ecc;
        readonly double mu, p, scale, minimum;
        public ParkingEstimate(StateVector s, BodySnapshot b, double floor)
        {
            var h = s.R.Cross(s.V);
            normal = h.Normalized();
            mu = b.Mu;
            ecc = s.V.Cross(h) / mu - s.R.Normalized();
            scale = mu / h.Norm;
            p = h.NormSq / mu;
            minimum = floor;
            if (!(ecc.Norm < 1 && p / (1 + ecc.Norm) >= b.Safe && p / (1 - ecc.Norm) < b.Soi && p / (1 - ecc.Norm) >= floor))
                throw new ArgumentException("Órbita de espera incompatível com corpo, atmosfera ou altitude mínima.");
        }
        public Score Estimate(Vec3d excess)
        {
            double speed = excess.Norm;
            if (!(speed > 0))
                return Score.Bad;
            var u = excess / speed;
            var projected = u - u.Dot(normal) * normal;
            double length = projected.Norm;
            if (length < 1e-12)
                return Score.Bad;
            var x = projected / length;
            var y = normal.Cross(x);
            var best = Score.Bad;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                double r = p, c = 0;
                Vec3d radial = default;
                // Closed form for a circle. Update the conic radius for an ellipse.
                for (int j = 0; j < 6; j++)
                {
                    c = Max(-1, -1 / (length * (1 + r * speed * speed / mu)));
                    radial = c * x + (sign * Sqrt(1 - c * c)) * y;
                    double next = p / (1 + ecc.Dot(radial));
                    if (Abs(next - r) < 1e-8 * r)
                    {
                        r = next;
                        break;
                    }
                    r = next;
                }
                double dot = u.Dot(radial);
                double miss = Max(0, Abs(dot + 1 / (1 + r * speed * speed / mu)) - 1e-6) + Max(0, 1 - r / minimum);
                var tangent = u - dot * radial;
                if (tangent.Norm < 1e-12)
                    continue;
                var before = scale * normal.Cross(ecc + radial);
                var after = Flyby.Peri(speed, mu, r) * tangent.Normalized();
                var score = new Score(miss, (after - before).Norm);
                if (score.CompareTo(best) < 0)
                    best = score;
            }
            return best;
        }
    }
}
