// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class TimeEncoding
    {
        public static double[] Alpha(double[] times, out double total)
        {
            total = 0;
            foreach (double t in times)
            {
                if (!(t > 0))
                    throw new ArgumentException();
                total += t;
            }
            var a = new double[times.Length];
            for (int i = 0; i < a.Length; i++)
                a[i] = Exp(-times[i] / total);
            return a;
        }
        public static double[] FromAlpha(double[] a, double total)
        {
            double sum = 0;
            foreach (double x in a)
            {
                if (!(x > 0 && x < 1 && total > 0))
                    throw new ArgumentException();
                sum += Log(x);
            }
            return Array.ConvertAll(a, x => total * (Log(x) / sum));
        }
        // Algebraic transform alone permits eta > 1. Budget belongs to evaluation.
        public static double[] Eta(double[] times, double remaining) => ConvertEta(times, remaining, true);
        public static double[] FromEta(double[] eta, double remaining) => ConvertEta(eta, remaining, false);
        static double[] ConvertEta(double[] input, double left, bool encode)
        {
            var output = new double[input.Length];
            for (int i = 0; i < input.Length; i++)
            {
                if (encode && left == 0)
                    throw new ArgumentException();
                output[i] = encode ? input[i] / left : input[i] * left;
                left -= encode ? input[i] : output[i];
            }
            return output;
        }
    }
}
