// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public readonly struct Score : IComparable<Score>
    {
        public readonly double Violation, DeltaV;
        public bool Valid => Violation == 0 && MathCompat.IsFinite(DeltaV);
        public Score(double violation, double dv)
        {
            Violation = violation;
            DeltaV = dv;
        }
        public static Score Bad => new Score(double.PositiveInfinity, double.PositiveInfinity);
        public int CompareTo(Score b)
        {
            if (Valid != b.Valid)
                return Valid ? -1 : 1;
            int order = Violation.CompareTo(b.Violation);
            return order == 0 ? DeltaV.CompareTo(b.DeltaV) : order;
        }
    }
    public sealed class Candidate : IComparable<Candidate>
    {
        public readonly double[] X; public Score Score; internal double F = .5, Cr = .9;
        public Candidate(double[] x, Score score)
        {
            X = x;
            Score = score;
        }
        public int CompareTo(Candidate b) => Score.CompareTo(b.Score);
    }
}
