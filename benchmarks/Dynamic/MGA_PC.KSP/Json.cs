// SPDX-License-Identifier: MPL-2.0
using System;
using System.Globalization;
using System.Text;
namespace MGA_PC.KSP
{
    internal static class Json
    {
        public static string Number(double x) => MathCompat.IsFinite(x) ? x.ToString("R", CultureInfo.InvariantCulture) : "null";
        public static string Quote(string s)
        {
            if (s == null)
                return "null";
            var b = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\')
                    b.Append('\\').Append(c);
                else if (c < ' ' || char.IsSurrogate(c))
                    b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else
                    b.Append(c);
            }
            return b.Append('"').ToString();
        }
        public static string Vector(Vec3d v) => "[" + Number(v.X) + "," + Number(v.Y) + "," + Number(v.Z) + "]";
        // Values must already be JSON tokens.
        public static string Obj(params string[] fields)
        {
            var b = new StringBuilder("{");
            for (int i = 0; i < fields.Length; i += 2)
            {
                if (i > 0)
                    b.Append(',');
                b.Append(Quote(fields[i])).Append(':').Append(fields[i + 1]);
            }
            return b.Append('}').ToString();
        }
    }
}
