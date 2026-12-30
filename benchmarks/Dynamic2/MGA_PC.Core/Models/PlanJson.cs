// SPDX-License-Identifier: MPL-2.0
using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace MGA_PC
{
    // Preflight the two field-only wire schemas before Unity silently defaults missing fields.
    public sealed class PlanJson
    {
        static readonly Regex Token = new Regex(@"\G(?:""(?:[^""\\\x00-\x1f]|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*""|-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[Ee][+-]?\d+)?|[\[\]{}:,])");
        readonly string text, path;
        int pos;
        string field = "$";
        PlanJson(string data, string file)
        {
            text = data;
            path = file;
        }
        InvalidDataException Error(string reason)
        {
            int n = 1;
            for (int j = 0; j < pos; j++)
                if (text[j] == '\n')
                    n++;
            return new InvalidDataException($"{path} linha {n}, {field} — {reason}");
        }
        char Peek()
        {
            while (pos < text.Length && " \r\n\t".IndexOf(text[pos]) >= 0)
                pos++;
            return pos < text.Length ? text[pos] : '\0';
        }
        string Take()
        {
            Peek();
            var m = Token.Match(text, pos);
            if (!m.Success)
                throw Error(pos == text.Length ? "fim inesperado" : "token inválido " + text[pos]);
            pos += m.Length;
            return m.Value;
        }
        void Expect(char c)
        {
            if (Peek() != c)
                throw Error("esperado " + c);
            pos++;
        }
        void Value(Type t, string name)
        {
            field = name;
            if (name == "$.searchVersion" || name == "$.searchPhase" || name == "$.directNodes" || name == "$.selectedMoon" || name == "$.directCapture" || name == "$.brakeOptions")
            {
                if (Peek() == 'n' && text.Substring(pos).StartsWith("null", StringComparison.Ordinal))
                {
                    pos += 4;
                    return;
                }
            }
            if (t == typeof(Search.CaptureAssistMode))
            {
                var value = Take();
                if (value != "0" && value != "1")
                    throw Error("modo de captura inválido");
                return;
            }
            if (t == typeof(string))
            {
                if (Peek() != '"' || Take().Length == 2 && name != "$.selectedMoon" && name != "$.searchVersion" && name != "$.searchPhase")
                    throw Error("texto não vazio obrigatório");
                return;
            }
            if (t == typeof(double) || t == typeof(int))
            {
                var value = Take();
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || !MathCompat.IsFinite(d) || (t == typeof(int) && !int.TryParse(value, out _)))
                    throw Error("número inválido " + value);
                if (name.EndsWith(".schema") && d != 1 || name.EndsWith(".version") && d != 2)
                    throw Error("versão incompatível " + value);
                return;
            }
            if (t.IsArray)
            {
                if ((name == "$.altitudes" || name == "$.seed" || name == "$.returnArc" || name == "$.returnSolution" || name == "$.secondaryMoonEncounters") && Peek() == 'n' && text.Substring(pos).StartsWith("null", StringComparison.Ordinal))
                {
                    pos += 4;
                    return;
                }
                Expect('[');
                int n = 0;
                if (Peek() != ']')
                    while (true)
                    {
                        if (n >= 256)
                            throw Error("array excede 256 itens");
                        Value(t.GetElementType(), name + "[" + (n++) + "]");
                        if (Peek() != ',')
                            break;
                        pos++;
                    }
                field = name;
                Expect(']');
                if (t == typeof(double[]) && !name.EndsWith(".epochs") && name != "$.altitudes" && name != "$.seed" && name != "$.returnArc" && name != "$.returnSolution" && n != 3)
                    throw Error("vetor requer 3 números");
                return;
            }
            Expect('{');
            var seen = new HashSet<string>();
            if (Peek() != '}')
                while (true)
                {
                    var key = Take().Trim('"');
                    field = name + "." + key;
                    var f = t.GetField(key);
                    if (f == null || !seen.Add(key))
                        throw Error("campo desconhecido ou duplicado");
                    Expect(':');
                    Value(f.FieldType, field);
                    if (Peek() != ',')
                        break;
                    pos++;
                }
            foreach (var f in t.GetFields())
                if (!seen.Contains(f.Name) && !(t == typeof(Search.BrakePlan) && f.Name == "MoonMargin") &&
                    !(t == typeof(FlightPlan) && (f.Name == "directNodes" || f.Name == "directPlane" || f.Name == "plane" || f.Name == "resonantPair" || f.Name == "returnYears" ||
                        f.Name == "searchVersion" || f.Name == "searchPhase" || f.Name == "returnBranch" || f.Name == "returnSeed" || f.Name == "returnArc" || f.Name == "returnSolution" ||
                        f.Name == "parkingRadius" || f.Name == "arrivalMu")) &&
                    !(t == typeof(FlightNode) && f.Name == "closedLoopCorrectionDv") && !(t == typeof(FlightPlan) && (f.Name == "directCapture" || f.Name == "selectedMoon" || f.Name == "captureMode" || f.Name == "brakeOptions" || f.Name == "seed" || f.Name == "altitudes" || f.Name == "secondaryMoonEncounters" || f.Name == "captureApo" || f.Name == "boundaries" || f.Name == "gateCResidual" || f.Name == "initialResidual" || f.Name == "iterations")))
                {
                    field = name + "." + f.Name;
                    throw Error("campo ausente");
                }
            field = name;
            Expect('}');
        }
        public static void Validate(string data, string file, bool legacy)
        {
            var reader = new PlanJson(data, file);
            reader.Value(legacy ? typeof(EjectionPlan) : typeof(FlightPlan), "$");
            reader.Peek();
            if (reader.pos != data.Length)
                throw reader.Error("texto excedente");
        }
    }
}
