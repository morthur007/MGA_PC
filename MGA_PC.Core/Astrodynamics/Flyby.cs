// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class Flyby
    {
        public static double Half(double speed, double mu, double rp) => Asin(1 / (1 + rp * speed * speed / mu));
        public static double Peri(double speed, double mu, double rp) => Sqrt(speed * speed + 2 * mu / rp);
        public static double Oberth(double a, double b, double mu, double rp) => Abs(Peri(a, mu, rp) - Peri(b, mu, rp));
        public static SolverStatus Constraints(Vec3d a, Vec3d b, double mu, double safe, out double equality, out double inequality, out double dv)
        {
            equality = a.NormSq - b.NormSq;
            inequality = dv = double.NaN;
            double u = a.Norm, v = b.Norm;
            if (!(u > 0 && v > 0 && mu > 0 && safe > 0 && MathCompat.IsFinite(u + v + mu + safe)))
                return SolverStatus.InvalidInput;
            double cos = MathCompat.Unit(a.Dot(b) / (u * v)), max = 2 * Half(u, mu, safe);
            inequality = Cos(max) - cos;
            double extra = Acos(cos) - max;
            dv = extra <= 0 ? Abs(u - v) : Sqrt((u - v) * (u - v) + 4 * u * v * Pow(Sin(extra / 2), 2));
            return MathCompat.IsFinite(dv) ? SolverStatus.Success : SolverStatus.NumericalFailure;
        }
        public static SolverStatus Vout(Vec3d incoming, Vec3d planet, double rp, double beta, double mu, out Vec3d result, double safe = 0)
        {
            result = default;
            var rel = incoming - planet;
            double u = rel.Norm;
            if (!(rp >= safe && rp > 0 && mu > 0 && u > 0 && MathCompat.IsFinite(u + mu + rp + Abs(beta))))
                return SolverStatus.InvalidInput;
            var i = rel / u;
            var normal = i.Cross(planet);
            if (!(normal.Norm > 1e-14 * planet.Norm))
                return SolverStatus.DegenerateGeometry;
            var j = normal.Normalized();
            double d = 2 * Half(u, mu, rp);
            result = planet + u * (Cos(d) * i + Sin(d) * (Cos(beta) * j + Sin(beta) * i.Cross(j)));
            return SolverStatus.Success;
        }
        // Same bracket and rounding as Radius. Compare cos(A+B) with cos(turn)
        // after squaring only when cos(turn)+sin(A)sin(B) is nonnegative.
        // Close calls always use the original trigonometric comparison.
        internal static double SearchRadius(Vec3d a, Vec3d b, double mu, double min, double soi, out double violation)
        {
            double angle = Atan2(a.Cross(b).Norm,a.Dot(b)), u=a.Norm,v=b.Norm;
            double over = angle-Half(u,mu,min)-Half(v,mu,min);
            double under = Half(u,mu,soi)+Half(v,mu,soi)-angle;
            violation = Max(0,Max(over,under))/PI;
            double lo=min,hi=soi;
            if (violation > 1e-13)
            {
                if (over>0) for(int i=0;i<50;i++) hi=(lo+hi)*.5;
                else for(int i=0;i<50;i++) lo=(lo+hi)*.5;
                return (lo+hi)*.5;
            }
            double c=Cos(angle), s=1-c*c;
            for(int i=0;i<50;i++)
            {
                double r=(lo+hi)*.5;
                double x=1/(1+r*u*u/mu), y=1/(1+r*v*v/mu);
                double d=s-x*x-y*y-2*c*x*y;
                bool greater = Abs(d)<1e-14 ? Half(u,mu,r)+Half(v,mu,r)>angle : c+x*y>0 && d<0;
                if(greater) lo=r; else hi=r;
            }
            return (lo+hi)*.5;
        }
        // Coplanar tangency requires theta = asin(1/e_in)+asin(1/e_out).
        public static double Radius(Vec3d a, Vec3d b, double mu, double min, double soi, out double violation)
        {
            double angle = Atan2(a.Cross(b).Norm, a.Dot(b)), u = a.Norm, v = b.Norm;
            double lo = min, hi = soi;
            violation = Max(0, Max(angle - Half(u, mu, min) - Half(v, mu, min), Half(u, mu, soi) + Half(v, mu, soi) - angle)) / PI;
            for (int i = 0; i < 50; i++)
            {
                double r = (lo + hi) / 2;
                if (Half(u, mu, r) + Half(v, mu, r) > angle)
                    lo = r;
                else
                    hi = r;
            }
            return (lo + hi) / 2;
        }
    }
}
