// SPDX-License-Identifier: MPL-2.0
using System;
using System.Globalization;

namespace MGA_PC.KSP
{
    // The game owns the epoch and date format, including custom calendars.
    internal sealed class GameCalendar
    {
        public readonly int Day, Year;
        readonly Func<double, bool, bool, string> printDate;

        public GameCalendar(int day, int year, Func<double, bool, bool, string> printDate)
        {
            if (day <= 0 || year < day) throw new ArgumentOutOfRangeException();
            Day = day;
            Year = year;
            this.printDate = printDate;
        }

        public string Date(double ut, bool seconds = false) => printDate(ut, true, seconds);

        public string Duration(double seconds)
        {
            long t = (long)Math.Max(0, seconds);
            if (t >= Year)
                return t / Year + MgaLoc.T("a ") + t % Year / Day + "d";
            if (t >= Day)
                return t / Day + "d " + t % Day / 3600 + "h";
            return (t / 3600 > 0 ? t / 3600 + "h " : "") + t % 3600 / 60 + "m " + t % 60 + "s";
        }

        public string Days(string savedSeconds) => ConvertUnits(savedSeconds, 1, Day);
        public string Seconds(string days) => ConvertUnits(days, Day, 1);

        static string ConvertUnits(string input, int multiply, int divide)
        {
            if (string.IsNullOrWhiteSpace(input)) return "auto";
            if (input == "auto") return input;
            if (!double.TryParse(input.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                return null;
            double result = value * multiply / divide;
            if (!MathCompat.IsFinite(result) || result <= 0) return null;
            return result.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
