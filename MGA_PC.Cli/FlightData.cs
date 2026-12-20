// SPDX-License-Identifier: MPL-2.0
using System.Text.Json;
using static System.Math;
namespace MGA_PC.Cli;

internal sealed record Cartesian(double[] R, double[] V)
{
    public StateVector State(bool swap = false)
    {
        Vec3d Read(double[] a)
        {
            if (a == null || a.Length != 3 || !a.All(double.IsFinite))
                throw new InvalidDataException("Vetor inválido");
            var v = new Vec3d(a[0], a[1], a[2]);
            return swap ? CoordinateFrame.Xzy(v) : v;
        }
        return new StateVector(Read(R), Read(V));
    }
}
internal sealed record Sample(double Ut, double Dt, Cartesian State);
internal sealed record Elements(Cartesian State, double? InclinationDeg, double? Period, Sample[] Samples, double? Eccentricity = null);
internal sealed record Entry(string Name, string Parent, double GravParameter, double Radius, double? SphereOfInfluence, bool Atmosphere, double AtmosphereDepth, Elements Orbit, double? TerrainRadius=null)
{
    public BodySnapshot Snapshot(Entry parent, double ut, bool swap)
    {
        if (Parent != parent.Name || Orbit?.State == null || SphereOfInfluence == null)
            throw new InvalidDataException("Órbita ou primário inválido: " + Name);
        return new BodySnapshot(Name, GravParameter, Radius, Atmosphere ? AtmosphereDepth : 0, SphereOfInfluence.Value, Orbit.State.State(swap), parent.GravParameter, parent.Radius, ut,TerrainRadius??Radius);
    }
}
internal sealed record FlightData(int Schema, string Kind, double? Ut, string Frame, Entry[] Bodies, Entry Vessel)
{
    public static FlightData Load(string path)
    {
        var data = JsonSerializer.Deserialize<FlightData>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (data?.Schema != 1 || data.Ut == null || data.Frame != "Orbit.xyz" || data.Bodies == null || data.Bodies.Length == 0 || data.Kind is not ("snapshot" or "orbit-check"))
            throw new InvalidDataException("Esperado snapshot ou orbit-check schema 1, Orbit.xyz");
        return data;
    }
    public Entry Find(string name) => Bodies.SingleOrDefault(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidDataException($"Corpo '{name}' ausente. Nomes: {string.Join(", ", Bodies.Select(b => b.Name))}");
    internal static (double dr, double dv, double di) Errors(Entry b, double mu, bool swap)
    {
        var o = b.Orbit;
        var s = o.State.State(swap);
        double dr = 0, dv = 0;
        double expected = o.InclinationDeg ?? throw new InvalidDataException("Falta inclinationDeg");
        double InclinationError(StateVector state)
        {
            var h = state.R.Cross(state.V).Normalized();
            return Abs(Atan2(Sqrt(h.X * h.X + h.Y * h.Y), h.Z) * 180 / PI - expected);
        }
        double di = InclinationError(s);
        foreach (var sample in o.Samples)
        {
            if (KeplerPropagator.Propagate(s, mu, sample.Dt, out var p) != SolverStatus.Success)
                throw new ArithmeticException("Propagação falhou: " + b.Name);
            var k = sample.State.State(swap);
            di = Max(di, Max(InclinationError(k), InclinationError(p)));
            dr = Max(dr, (p.R - k.R).Norm);
            dv = Max(dv, (p.V - k.V).Norm);
        }
        return (dr, dv, di);
    }
    public int Check()
    {
        if (Kind != "orbit-check" || Vessel?.Orbit == null)
            throw new InvalidDataException("Exporte Orbit Check JSON com nave ativa.");
        Console.WriteLine("Objeto | N | dt_max/P | XYZ max dr(m) dv(m/s) di(°) | XZY max dr(m) dv(m/s) di(°) | inclinação");
        bool xyz = true, xzy = true;
        foreach (var b in Bodies.Where(b => b.Parent != null).Append(Vessel))
        {
            var o = b.Orbit;
            if (o?.Samples == null || o.Samples.Length < 2 || o.Samples.Any(a => a.Dt <= 0 || Abs(a.Ut - Ut.Value - a.Dt) > 1e-6 || a.State == null) ||
                (o.Period is double period && !(period > 0 && o.Samples.Any(a => a.Dt < period) && o.Samples.Any(a => a.Dt > period))))
                throw new InvalidDataException("Amostras incompletas ou incoerentes: " + b.Name);
            var mu = Find(b.Parent).GravParameter;
            var a = Errors(b, mu, false);
            var c = Errors(b, mu, true);
            string order = Abs(a.di - c.di) < 1e-7 ? "ambígua" : a.di < c.di ? "XYZ" : "XZY";
            Console.WriteLine($"{b.Name} | {o.Samples.Length} | {o.Samples.Max(s => s.Dt) / o.Period:F3} | {a.dr:G6} {a.dv:G6} {a.di:G5} | {c.dr:G6} {c.dv:G6} {c.di:G5} | {order}");
            xyz &= a.dr <= 1 && a.dv <= .001 && a.di <= 1e-4;
            xzy &= c.dr <= 1 && c.dv <= .001 && c.di <= 1e-4;
        }
        Console.WriteLine("Troca consistente é simetria da propagação. A inclinação é a referência independente. Confirme sinais com Diagnose.");
        Console.WriteLine(xyz && xzy ? "Ambíguo" : xyz ? "Compatível XYZ" : xzy ? "Compatível XZY" : "Sem convenção global dentro das tolerâncias");
        return (xyz || xzy) ? 0 : 2;
    }
}
