// SPDX-License-Identifier: MPL-2.0
using System;
namespace MGA_PC.KSP
{
    internal sealed class WarpSession
    {
        public static int Lowest(float[] rates)
        {
            int best = -1;
            if (rates != null)
                for (int i = 1; i < rates.Length; i++)
                    if (rates[i] > 1 && !float.IsInfinity(rates[i]) && (best < 0 || rates[i] < rates[best]))
                        best = i;
            return best;
        }
        public static bool Imminent(double now, double ut, float rate) =>
            ut > now && ut - now <= Math.Max(CourseCorrection.Lead, 10.0 * rate);

        public int Index { get; private set; }
        public float Multiplier { get; private set; }
        public bool Requested => requested;
        public bool TimedOut { get; private set; }
        string label;
        bool requested;
        int waits;
        public string Message { get; private set; } = "";
        public void Begin(string unavailable, Action<int> rate, int index = 1, float multiplier = 5)
        {
            Index = index;
            Multiplier = multiplier;
            label = multiplier.ToString("G", System.Globalization.CultureInfo.InvariantCulture) + "x";
            TimedOut = false;
            stable = 0;
            waits = 0;
            requested = false;
            if (unavailable != null)
            {
                Message = "autoWarp: " + unavailable;
                return;
            }
            try
            {
                rate(Index);
                requested = true;
                Message = "autoWarp: 1x->" + label;
            }
            catch (Exception e) { Message = "autoWarp: indisponível • " + e.Message; }
        }
        int stable;
        public bool Ready(bool packed, bool matched)
        {
            if (!packed || !matched)
                stable = 0;
            if (!requested || packed && matched && ++stable >= 2)
                return true;
            if (++waits < 30)
                return false;
            TimedOut = true;
            Message = "autoWarp: timeout " + label + " packed=" + packed + " matched=" + matched;
            return true;
        }
        public void Finish(bool matched, bool keep, Action<int> rate)
        {
            if (requested && matched)
            {
                if (keep)
                    Message = "autoWarp: kept " + label;
                else
                {
                    rate(0);
                    Message = "autoWarp: 1x->" + label + "->1x";
                }
            }
            requested = false;
        }
    }
}
