// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public sealed class BodySnapshot
    {
        public readonly string Name;
        public readonly double Mu, Radius, Atmosphere, Soi, ReferenceUT, CentralMu, CentralRadius;
        public readonly StateVector Epoch;
        public readonly double TerrainRadius;
        public double Safe => Radius + Atmosphere;
        public BodySnapshot(string name, double mu, double radius, double atmosphere, double soi, StateVector epoch, double centralMu, double centralRadius, double referenceUT = 0, double terrainRadius = 0)
        {
            if (!(mu > 0 && radius > 0 && atmosphere >= 0 && soi > radius + atmosphere && centralMu > 0 && centralRadius > 0 && epoch.R.Norm > centralRadius && MathCompat.IsFinite(mu + soi + centralMu + epoch.R.Norm + epoch.V.Norm + Abs(referenceUT))))
                throw new ArgumentException();
            TerrainRadius = Max(radius, terrainRadius);
            Name = name;
            Mu = mu;
            Radius = radius;
            Atmosphere = atmosphere;
            Soi = soi;
            Epoch = epoch;
            CentralMu = centralMu;
            CentralRadius = centralRadius;
            ReferenceUT = referenceUT;
        }
        public StateVector At(double tau)
        {
            if (KeplerPropagator.Propagate(Epoch, CentralMu, tau, out var state) != SolverStatus.Success)
                throw new ArithmeticException();
            return state;
        }
        public double Axis => 1 / (2 / Epoch.R.Norm - Epoch.V.NormSq / CentralMu);
    }
}
