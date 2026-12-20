// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class Synthetic
    {
        public static MgaProblem Route(bool rss)
        {
            double mu = rss ? 1.3271244e20 : 1.1723328e18;
            BodySnapshot Body(string name, double gm, double r, double atm, double soi, double axis, double phase)
            {
                var u = new Vec3d(Cos(phase), Sin(phase));
                return new BodySnapshot(name, gm, r, atm, soi, new StateVector(axis * u, Sqrt(mu / axis) * new Vec3d(-u.Y, u.X)), mu, rss ? 696340000 : 261600000);
            }
            return new MgaProblem(rss ? new[]{
Body("Terra",3.986004418e14,6371000,140000,924000000,149597870700,0),
Body("Vênus",3.24859e14,6051800,250000,616000000,108208000000,1.2),
Body("Marte",4.28284e13,3389500,125000,577000000,227939000000,3.4)} : new[]{
Body("Kerbin",3.5316e12,600000,70000,84159286,13599840256,0),
Body("Eve",8.17173e12,700000,90000,85109365,9832684544,1.2),
Body("Jool",2.82528e14,6000000,200000,2455985200,68773560320,3.4)}, altitudeMeters: rss ? new double[] { 458550, 250000, 294475 } : new double[] { 100000, 90000, 500000 });
        }
    }
}
