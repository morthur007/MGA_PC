// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
namespace MGA_PC.Cli;

internal static class DumpDiff
{
    sealed record Patch(string Body, double StartUT, double? EndUT, Cartesian Start, Cartesian End, double PeR, Elements Orbit, string StartTransition);
    sealed record Node(double UT, double[] ReadRH);
    sealed record Dump(FlightPlan Plan, EjectionPlan Aligned, FlightNode[] Scheduled, JsonElement LastInsertion);
    public static int Run(string dir, TextWriter output)
    {
        string FileAt(string name) => Path.Combine(dir, name + ".json");
        var options = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true };
        T Load<T>(string key) => JsonSerializer.Deserialize<T>(File.ReadAllText(FileAt(key)), options);
        var d = FlightData.Load(FileAt("01-state"));
        var dump = Load<Dump>("02-plan");
        var nodes = Load<Node[]>("03-ksp-nodes");
        var patches = Load<Patch[]>("04-ksp-patches").OrderBy(o => o.StartUT).ToArray();
        var plan = dump.Plan;
        var p = plan.departure;
        var aligned = dump.Aligned ?? p;
        var parent = d.Find(p.parent);
        string first = null;
        bool missing = false, finalOk = false;
        bool corrected = dump.Scheduled?.Any(n => n.kind == "Flyby" && n.closedLoopCorrectionDv > 0) == true;
        Vec3d V(double[] a) => EjectionPlan.Read(a);
        void Compare(string stage, double dt, Vec3d dr, Vec3d dv, bool advisory = false)
        {
            output.WriteLine($"{stage} dtS={dt:G9} drM={dr.Norm:G9} dvMps={dv.Norm:G9}");
            if (advisory)
            {
                output.WriteLine("  informativo • encontro dentro de 10 m");
                return;
            }
            if (Math.Abs(dt) > 1e-5 || dr.Norm > .01 || dv.Norm > 1e-5)
                first ??= stage;
        }
        output.WriteLine($"Gate C {plan.gateCResidual:G9} m/s | {nodes.Length} nós | {patches.Length} patches");
        foreach (var n in dump.Scheduled?.Length > 0 ? dump.Scheduled : plan.nodes)
        {
            var live = nodes.FirstOrDefault(a => Math.Abs(a.UT - n.ut) < .001);
            if (dump.Scheduled?.Length > 0 && live == null)
            {
                if (dump.LastInsertion.ValueKind != JsonValueKind.Undefined || n.kind != "Capture")
                    missing = true;
                else
                    output.WriteLine("Registro legado anterior à captura. Avaliando somente a chegada.");
            }
            output.WriteLine($"{n.kind} UT={n.ut:R} " + (live?.ReadRH == null ? "ausente ou sem leitura" : $"presente leitura tardia erro={(V(live.ReadRH) - V(n.burn)).Norm:G9} m/s"));
        }
        var post = patches.FirstOrDefault(o => o.Body == aligned.body && Math.Abs(o.StartUT - aligned.ut) < .001);
        if (post?.Start != null)
            output.WriteLine($"Ejection estado pós-impulso vs alinhado dvMps={(post.Start.State().V - V(aligned.velocity) - V(aligned.burn)).Norm:G9}");
        foreach (var o in patches.Where(x => x.Body != parent.Name && !p.sequence.Contains(x.Body)))
            output.WriteLine((o.Body == plan.Brake?.Moon && Math.Abs(o.StartUT - plan.Brake.EntryUT) < 1 ? "Freio planejado" : "Patch secundário") + $" {o.Body} UT={o.StartUT:R} PeR={o.PeR:R}");
        if (plan.boundaries == null || plan.boundaries.Length == 0)
            throw new InvalidDataException("Plano legado sem fronteiras. Recalcule a rota.");
        bool unsafeArc=false;
        // Old snapshots do not include a terrain ceiling. Check every non-primary
        // patch, including the post-maneuver ellipse, independently of dr/dPe.
        foreach(var o in patches.Where(x=>x.Body!=parent.Name && x.StartUT>aligned.ut && (x.StartUT>aligned.exitUT || x.Body!=aligned.body)))
        {
            var data=d.Find(o.Body);
            var body=data.Snapshot(d.Find(data.Parent),d.Ut.Value,false);
            bool lunar=o.Body==plan.Brake?.Moon;
            var issue=Search.PeriapsisSafety.Issue(body,o.PeR,o.StartUT,lunar);
            output.WriteLine($"{o.Body} {o.StartTransition} actualPeAlt={o.PeR-body.Radius:F3} m minSafeAlt={Search.PeriapsisSafety.ComputeSafePeriapsisRadius(body,lunar)-body.Radius:F3} m");
            if(issue!=null){unsafeArc=true;output.WriteLine(issue);}
        }
        double after = p.ut;
        bool Good(int leg)
        {
            var target = plan.encounters[leg - 1];
            var patch = patches.FirstOrDefault(o => o.Body == target.body && o.StartUT > after);
            return patch?.Start != null && Math.Abs(patch.PeR - target.pe) < 10 && (patch.Start.State().R - V(target.position)).Norm < 10;
        }
        foreach (var b in plan.boundaries)
        {
            if (b.side == "exit")
            {
                var body = d.Find(b.body).Snapshot(parent, d.Ut.Value, false);
                var local = patches.Where(o => o.Body == b.body && o.EndUT > after && o.End != null).OrderBy(o => Math.Abs(o.EndUT.Value - b.ut)).FirstOrDefault();
                if (local == null)
                {
                    output.WriteLine(b.body + " exit ausente");
                    missing = true;
                }
                else
                {
                    var s = local.End.State();
                    double ut = local.EndUT.Value;
                    var expected = b.leg == 1 ? new StateVector(V(aligned.exitPosition), V(aligned.exitVelocity)) : new StateVector(V(b.localR), V(b.localV));
                    Compare(b.body + " exit", ut - (b.leg == 1 ? aligned.exitUT : b.ut), s.R - expected.R, s.V - expected.V);
                    var solar = patches.FirstOrDefault(o => o.Body == parent.Name && o.StartUT >= ut - .1);
                    if (solar?.Start != null)
                    {
                        var at = body.At(ut - d.Ut.Value);
                        var start = solar.Start.State();
                        Compare(parent.Name + " patch StartUT", solar.StartUT - ut, start.R - (at.R + s.R), start.V - (at.V + s.V));
                        var nominal = new StateVector(V(b.lambertR), V(b.lambertV));
                        if (KeplerPropagator.Propagate(nominal, parent.GravParameter, solar.StartUT - b.ut, out var shifted) != SolverStatus.Success)
                            throw new ArithmeticException();
                        double dt = solar.StartUT - b.ut;
                        var dr = start.R - shifted.R;
                        var dv = start.V - shifted.V;
                        Compare("Lambert start vs KSP (mesmo UT)", dt, dr, dv, Math.Abs(dt) < .001 && dr.Norm < 1 && dv.Norm <= 1e-5 && Good(b.leg));
                    }
                    else
                    {
                        missing = true;
                        output.WriteLine(parent.Name + " patch ausente");
                    }
                }
            }
            Compare($"Core {b.body} {b.side} vs Lambert", 0, V(b.primaryR) - V(b.lambertR), V(b.primaryV) - V(b.lambertV));
            if (b.side == "entry")
            {
                var encounter = patches.FirstOrDefault(o => o.Body == b.body && o.StartUT > after);
                if (encounter?.Start == null)
                {
                    missing = true;
                    output.WriteLine(b.body + " encounter ausente");
                    break;
                }
                var s = encounter.Start.State();
                Compare(b.body + " encounter", encounter.StartUT - b.ut, s.R - V(b.localR), s.V - V(b.localV), Good(b.leg) && (s.V - V(b.localV)).Norm < 1e-5 && Math.Abs(encounter.StartUT - b.ut) < .01);
                double radius=d.Find(b.body).Radius;
                output.WriteLine($"expectedPeAlt={plan.encounters[b.leg-1].pe-radius:F3} m actualPeAlt={encounter.PeR-radius:F3} m");
                output.WriteLine($"dPe={encounter.PeR - plan.encounters[b.leg - 1].pe:G9} m");
                if (b.leg == plan.encounters.Length)
                    finalOk = Good(b.leg) && (s.V - V(b.localV)).Norm < 1e-5 && Math.Abs(encounter.StartUT - b.ut) < .01;
                after = encounter.StartUT;
            }
        }
        if (plan.Brake is { } brake)
        {
            var moon = patches.FirstOrDefault(o => o.Body == brake.Moon && Math.Abs(o.StartUT - brake.EntryUT) < 1);
            var final = patches.FirstOrDefault(o => o.Body == brake.Planet && o.StartUT > brake.MoonPeUT &&
                (brake.Ballistic ? o.StartTransition != "MANEUVER" : o.StartTransition == "MANEUVER" && Math.Abs(o.StartUT - brake.PeUT) < 5));
            if (moon == null || final?.Orbit?.Eccentricity == null)
            {
                output.WriteLine("Freio lunar ou retorno ausente");
                missing = true;
            }
            else
            {
                double e = final.Orbit.Eccentricity.Value;
                double da = final.PeR * (1 + e) / (1 - e) - brake.Ap, dp = final.PeR - brake.Pe;
                bool unexpected = patches.Any(o => o.StartUT > brake.AimUT && o.StartUT < brake.PeUT && o != moon && o.Body != brake.Planet);
                output.WriteLine($"Freio {brake.Moon} dPe={moon.PeR - brake.MoonPe:G9} m • {brake.Planet} pós-lua dPe={dp:G9} m dAp={da:G9} m");
                finalOk &= !unexpected && e < 1 && Math.Abs(moon.PeR - brake.MoonPe) < 5 && Math.Abs(dp) < 5 && Math.Abs(da) < Math.Max(10, 1e-7 * brake.Ap);
            }
        }
        var capture=plan.nodes.LastOrDefault(n=>n.kind=="Capture");
        if(capture!=null && plan.Brake==null)
        {
            var final=patches.LastOrDefault(o=>o.Body==capture.body && o.StartTransition=="MANEUVER" && o.StartUT>plan.encounters.Last().ut-10);
            if(final?.Orbit?.Eccentricity is double e)
            {
                var b=d.Find(capture.body);
                double pe=plan.encounters.Last().pe;
                double ap=plan.captureApo>0?plan.captureApo:pe;
                double actualAp=final.PeR*(1+e)/(1-e);
                output.WriteLine($"Captura {b.Name} expectedPeAlt={pe-b.Radius:F3} m actualPeAlt={final.PeR-b.Radius:F3} m expectedApAlt={ap-b.Radius:F3} m actualApAlt={actualAp-b.Radius:F3} m");
                if(plan.parkingRadius>0) output.WriteLine($"Circularização posterior estimada a {(plan.parkingRadius-b.Radius)/1000:F3} km, sem nó.");
                finalOk &= e>=0 && e<1 && actualAp<b.SphereOfInfluence && Math.Abs(final.PeR-pe)<10 && Math.Abs(actualAp-ap)<Math.Max(10,1e-6*ap);
            }
            else if(nodes.Any(n=>Math.Abs(n.UT-capture.ut)<5))
            {
                missing=true;
                output.WriteLine("Falta patch verificável após captura.");
            }
        }
        finalOk &= !unsafeArc;
        if (!missing && finalOk && corrected && first != null)
            output.WriteLine($"Desvio intermediário em relação ao plano pré-correção — {first}. Malha fechada ativa.");
        else
            output.WriteLine("Primeira divergência observada — " + (first ?? "nenhuma acima dos limiares") + (missing ? " (cadeia incompleta)" : ""));
        output.WriteLine(missing ? "Cadeia incompleta — confira o primeiro nó ou encontro ausente." :
            finalOk ? "Destino dentro da tolerância." : "Divergência final — " + p.sequence.Last());
        return missing ? 2 : finalOk ? 0 : 1;
    }
}
