// SPDX-License-Identifier: MPL-2.0
using System;
using System.Globalization;

namespace MGA_PC.KSP
{
    internal static class ThemeGeometry
    {
        public const int Width = 557, Height = 669, FlybyLimit = Search.OrderedSearch.MaxFlybys;
        public const string Automatic = "auto";
        public static double NonNegative(string text)
        {
            if (!double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
                || !(n >= 0) || double.IsInfinity(n)) throw new FormatException();
            return n;
        }
        public static int Legs(string saved) => int.TryParse(saved, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
            ? Math.Min(FlybyLimit + 1, Math.Max(1, n)) : 3;
        public static readonly string[] Spans = { Automatic, "short", "standard", "long" };
        public static string Window(string width) => Array.IndexOf(Spans, width) >= 0 ||
            double.TryParse(width?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) &&
            n > 0 && !double.IsInfinity(n) ? width : Automatic;
        public static double WindowSeconds(string width, double automatic)
        {
            switch (width)
            {
                case Automatic: return automatic;
                case "short": return automatic * .1875;
                case "standard": return automatic * .75;
                case "long": return automatic * 2.25;
                default: return NonNegative(width);
            }
        }
        public static bool Warn(int legs) => legs == FlybyLimit + 1;
        public const int MinList = 157;
        // Route viewport: as tall as the cards, capped by the room left in the window.
        public static float ListHeight(float content, float available)
        {
            float room = Math.Max(MinList, available);
            return content > 0 ? Math.Min(content, room) : room;
        }
        // Width of scroll content, always leaving room for the vertical bar.
        public static float ScrollContent(float window, float windowPadding, float viewPadding, float bar) =>
            (float)Math.Floor(window - windowPadding - viewPadding - bar);
        public static float Cell(float content, float chrome, float gap, int count) =>
            (float)Math.Floor((content - chrome - (count - 1) * gap) / count);
        // Equal-width buttons in one row if the widest label fits, otherwise two per row.
        public static int Columns(float widest, int count, float gap, float room) =>
            count * widest + (count - 1) * gap <= room ? count : Math.Min(2, count);
        public static double Distance(double x, double y, double w, double h, double radius)
        {
            double a = Math.Abs(x-w/2) - w/2 + radius, b = Math.Abs(y-h/2) - h/2 + radius;
            double u = Math.Max(a,0), v = Math.Max(b,0);
            return Math.Min(Math.Max(a,b),0) + Math.Sqrt(u*u+v*v) - radius;
        }
    }
}
