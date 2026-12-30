// SPDX-License-Identifier: MPL-2.0
using System;
using System.Globalization;
using static System.Math;

namespace MGA_PC.Search
{
    public sealed class RefitFailure : Exception
    {
        public readonly string Route, Field, Received, Expected, Hint;
        public static string RouteOf(FlightPlan plan)
        {
            var seq = plan?.departure?.sequence;
            if (seq == null) return "?";
            return string.Join("→", seq) + (string.IsNullOrEmpty(plan.selectedMoon) ? "" : "→" + plan.selectedMoon);
        }
        public string Reason => Field.Replace(' ', '_');
        internal static string Value(object x) => x is double v ? v.ToString("R", CultureInfo.InvariantCulture)
            : Convert.ToString(x, CultureInfo.InvariantCulture) ?? "null";
        internal RefitFailure(FlightPlan plan, string field, object value, string expected, string hint)
            : base($"selectedRefit route={RouteOf(plan)} seed.{field}={Value(value)} expected={expected}")
        {
            Route = RouteOf(plan);
            Field = field;
            Received = Value(value);
            Expected = expected;
            Hint = hint + " Tente outra rota ou replaneje.";
        }

        // Replay the failed Gate B test on the cold path only. Gate C is unchanged.
        internal static RefitFailure Explain(FlightPlan plan, MgaProblem p, double[] x, StateVector ship)
        {
            var seq = p.Bodies;
            double t = x[0];
            var a = seq[0].At(t);
            Vec3d vin = default;
            for (int i = 1; i < seq.Length; ++i)
            {
                var body = seq[i-1];
                var b = seq[i].At(t += x[i]);
                var status = p.Transfer(i-1, x, a.R, b.R, x[i], out var arc, out _);
                if (status != SolverStatus.Success)
                    return new RefitFailure(plan, $"Leg[{i}].Transfer", status, "Success; ToF=" + Value(x[i]), $"A transferência da perna {i} ficou inviável.");
                var vout = arc.V0 - a.V;
                if (i == 1)
                {
                    var estimate = new ParkingEstimate(ship, body, p.MinRadius(0)).Estimate(vout);
                    if (!estimate.Valid)
                        return new RefitFailure(plan, "Leg[1].ParkingViolation", estimate.Violation, "0; vInf=" + Value(vout.Norm), "A órbita atual não permite esta direção de saída.");
                }
                else
                {
                    double min = p.MinRadius(i-1);
                    var check = Flyby.Constraints(vin, vout, body.Mu, min, out _, out _, out _);
                    string field = $"Flyby[{i-2}]";
                    if (check != SolverStatus.Success)
                        return new RefitFailure(plan, field+".VInf", Value(vin.Norm)+","+Value(vout.Norm), "positive finite, constraints=Success", "Velocidade de passagem inválida em " + body.Name + ".");
                    Flyby.Radius(vin, vout, body.Mu, min, body.Soi, out double miss);
                    if (miss > 0)
                    {
                        double Turn(double r) => Flyby.Half(vin.Norm, body.Mu, r) + Flyby.Half(vout.Norm, body.Mu, r);
                        return new RefitFailure(plan, field+".TurnRad", Atan2(vin.Cross(vout).Norm, vin.Dot(vout)),
                            "[" + Value(Turn(body.Soi)) + "," + Value(Turn(min)) + "] PeR=[" + Value(min) + "," + Value(body.Soi) + "]",
                            "A curva exigida em " + body.Name + " ficou fora do corredor seguro.");
                    }
                }
                vin = arc.V1 - b.V;
                a = b;
            }
            var score = p.Evaluate(x);
            return new RefitFailure(plan, $"Leg[{seq.Length-1}].Score", Value(score.DeltaV)+","+Value(score.Violation),
                "finite,0", "O custo da chegada não pôde ser validado.");
        }
    }
}
