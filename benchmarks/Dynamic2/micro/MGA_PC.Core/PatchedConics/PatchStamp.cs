// SPDX-License-Identifier: MPL-2.0
using static System.Math;
namespace MGA_PC
{
    // Only compare the part preceding the impulse. The containing arc is split at UT.
    public readonly struct PatchStamp
    {
        public readonly string Body;
        public readonly double Start, Pe, Until, Mu;
        public readonly StateVector Entry, Before;
        public PatchStamp(string body, double start, double pe, double until, StateVector entry, StateVector before, double mu)
        {
            Body = body;
            Mu = mu;
            Start = start;
            Pe = pe;
            Until = until;
            Entry = entry;
            Before = before;
        }
        public bool Matches(PatchStamp b, out string detail)
        {
            double start = Max(Start, b.Start), end = Min(Until, b.Until);
            detail = Body + " sem intervalo comum";
            if (b.Body != Body || Mu != b.Mu || start > end)
                return false;
            // Shift the nearer endpoint by the short boundary offset only.
            if (KeplerPropagator.Propagate(Entry, Mu, start - Start, out var a0) != SolverStatus.Success ||
               KeplerPropagator.Propagate(b.Entry, Mu, start - b.Start, out var b0) != SolverStatus.Success ||
               KeplerPropagator.Propagate(Before, Mu, end - Until, out var a1) != SolverStatus.Success ||
               KeplerPropagator.Propagate(b.Before, Mu, end - b.Until, out var b1) != SolverStatus.Success)
                return false;
            double dr = (a0.R - b0.R).Norm, dv = (a0.V - b0.V).Norm, endR = (a1.R - b1.R).Norm, endV = (a1.V - b1.V).Norm;
            detail = $"{Body} dtS={b.Start - Start:G7} endDtS={b.Until - Until:G7} dPeM={b.Pe - Pe:G7} dr_sameUT={dr:G7} dv_sameUT={dv:G7} endDr_sameUT={endR:G7} endDv_sameUT={endV:G7}";
            return Abs(Pe - b.Pe) <= 50 && dr <= 50 && dv <= .001 && endR <= 100 && endV <= .25;
        }
    }
}
