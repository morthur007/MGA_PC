// SPDX-License-Identifier: MPL-2.0
using System;
using System.Globalization;

namespace MGA_PC.KSP
{
    internal static class ThemeGeometry
    {
        public const int Width = 557, Height = 669, FlybyLimit = 4;
        public const string Automatic = "auto";
        public static int Legs(string saved) => int.TryParse(saved, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
            ? Math.Min(FlybyLimit + 1, Math.Max(1, n)) : 3;
        public static string Window(string width) => double.TryParse(width, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) &&
            n > 0 && !double.IsInfinity(n) ? width : Automatic;
        public static bool Warn(int legs) => legs == FlybyLimit + 1;
        public const int MinList = 157;
        // Route viewport: as tall as the cards, capped by the room left in the window.
        public static float ListHeight(float content, float available)
        {
            float room = Math.Max(MinList, available);
            return content > 0 ? Math.Min(content, room) : room;
        }
        public static double Distance(double x, double y, double w, double h, double radius)
        {
            double a = Math.Abs(x-w/2) - w/2 + radius, b = Math.Abs(y-h/2) - h/2 + radius;
            double u = Math.Max(a,0), v = Math.Max(b,0);
            return Math.Min(Math.Max(a,b),0) + Math.Sqrt(u*u+v*v) - radius;
        }
    }
}
