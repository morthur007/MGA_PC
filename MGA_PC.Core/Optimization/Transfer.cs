// SPDX-License-Identifier: MPL-2.0
using System;
using System.Threading;
namespace MGA_PC
{
    public struct Impulse
    {
        public double Offset;
        public StateVector Before;
        public Vec3d Burn;
        public StateVector After => new StateVector(Before.R, Before.V + Burn);
    }
    public sealed partial class MgaProblem
    {
        readonly int[] offsets;
        internal bool Enabled(int leg) => offsets[leg] != 0;
        internal readonly MgaProblem Ballistic;

        // Local coordinates around the unbroken Lambert arc. Three independent
        // launch velocity increments and one coast fraction for each enabled leg.
        internal SolverStatus Transfer(int i, double[] x, Vec3d a, Vec3d b, double dt, out LambertArc arc, out Impulse impulse)
        {
            impulse = default;
            var status = LambertIzzo.Single(a, b, Mu, dt, out arc);
            int k = offsets[i];
            if (k == 0 || status != SolverStatus.Success)
                return status;
            if (!(x[k] > 0 && x[k] < 1))
                return SolverStatus.InvalidInput;
            // The exact origin of the resonant perturbation is the unsplit incumbent.
            if (PairIndex != 0 && x[k+1] == 0 && x[k+2] == 0 && x[k+3] == 0)
                return status;
            var velocity = arc.V0 + new Vec3d(x[k + 1], x[k + 2], x[k + 3]);
            impulse.Offset = x[k] * dt;
            status = KeplerPropagator.Propagate(new StateVector(a, velocity), Mu, impulse.Offset, out impulse.Before);
            if (status != SolverStatus.Success)
                return status;
            status = LambertIzzo.Single(impulse.Before.R, b, Mu, dt - impulse.Offset, out var final);
            if (status != SolverStatus.Success)
                return status;
            impulse.Burn = final.V0 - impulse.Before.V;
            arc = new LambertArc(velocity, final.V1, final.X, 0);
            return SolverStatus.Success;
        }
    }
    public sealed class Porkchop
    {
        public readonly int Size;
        public readonly double[] Cost, Departure, Duration;
        public Porkchop(MgaProblem p, int size, CancellationToken token = default, double? min = null, double? max = null)
        {
            if (p.Lower.Length != 2 || size < 2 || size > 1024)
                throw new ArgumentException("Grade direta balística 2..1024");
            double low = min ?? p.Lower[1], high = max ?? Math.Min(p.Budget, p.Upper[1]);
            if (!(low > 0 && high > low && MathCompat.IsFinite(high)))
                throw new ArgumentException("TOF inválido");
            Size = size;
            Cost = new double[size * size];
            Departure = new double[size];
            Duration = new double[size];
            var x = new double[2];
            for (int j = 0; j < size; j++)
            {
                token.ThrowIfCancellationRequested();
                Duration[j] = x[1] = low + (high - low) * j / (size - 1);
                for (int i = 0; i < size; i++)
                {
                    Departure[i] = x[0] = p.Lower[0] + (p.Upper[0] - p.Lower[0]) * i / (size - 1);
                    var score = p.Evaluate(x, token);
                    Cost[j * size + i] = score.Valid ? score.DeltaV : double.PositiveInfinity;
                }
            }
        }
    }
}
