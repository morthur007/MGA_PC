// SPDX-License-Identifier: MPL-2.0
using static System.Math;
namespace MGA_PC.Search
{
    public static class Arrival
    {
        // Apsidal transfer from a bound ellipse (p,a) to the circle r.
        // Use whichever apsis costs less. All three radii must be safe.
        static double V(double mu, double x, double y) => Sqrt(2*mu*y/(x*(x+y)));
        // Price the actual departure from the first periapsis. A bound
        // incoming orbit may require raising, rather than lowering, its Ap.
        public static double ViaPe(double mu, double p, double a, double r) =>
            Abs(V(mu,p,r)-V(mu,p,a)) + Abs(Sqrt(mu/r)-V(mu,r,p));
        public static double HalfPeriod(double mu, double p, double r)
        {
            double a = (p+r)*.5;
            return PI*a*Sqrt(a/mu);
        }
        public static Vec3d CircularBurn(StateVector s, double mu) =>
            Sqrt(mu/s.R.Norm)*s.R.Cross(s.V).Cross(s.R).Normalized()-s.V;

        public static double Remaining(double mu, double p, double a, double r)
        {
            if (!(mu>0 && p>0 && a>=p && r>0)) throw new System.ArgumentOutOfRangeException();
            double Via(double x, double y) => Abs(V(mu,x,r)-V(mu,x,y))+Abs(Sqrt(mu/r)-V(mu,r,x));
            return Min(Via(p,a),Via(a,p));
        }
        public static double Parking(BodySnapshot target, double margin, double km)
        {
            double low=target.Radius+PeriapsisSafety.PlannedAltitude(target,margin);
            double r=km==0 ? Sqrt(low*target.Soi) : target.Radius+1000*km;
            if (!(km>=0 && r>low && r<target.Soi))
                throw new System.ArgumentException("Escolha altitude acima do Pe seguro e dentro da SOI.");
            return r;
        }
        public static double Period(BodySnapshot b) => 2*PI*Sqrt(Pow(b.Axis,3)/b.CentralMu);
        public static double Window(BodySnapshot a, BodySnapshot b)
        {
            double pa=Period(a), pb=Period(b);
            return Max(2*pa, Min(4*Max(pa,pb),2/Abs(1/pa-1/pb)));
        }
        public static double Budget(BodySnapshot a, BodySnapshot b,int legs)
        {
            double h=PI*Sqrt(Pow((a.Axis+b.Axis)/2,3)/a.CentralMu);
            return Max(2*h,Max(Period(a),Period(b)))*Max(1,legs);
        }
        public static double Margin(BodySnapshot b) => Max(.001*b.Radius,.05*b.Atmosphere);
    }
}
