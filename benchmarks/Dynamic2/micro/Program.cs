using MGA_PC.KSP;
using MGA_PC.Search;
using System.Diagnostics;
using static System.Math;
namespace MGA_PC;
static partial class Study
{
    static string Name(BodySnapshot[] seq) => string.Join("-", seq.Select(b => b.Name));
    static double Cost(PlanningJob.Result r) => r.Plan.nodes.Sum(n => EjectionPlan.Read(n.burn).Norm);
    static PlanningJob Make(string dest, double dt,bool opm)
    {
        var raw = new Hierarchy();
        if(opm) Opm(raw); else Load(raw);
        var tree = new Hierarchy();
        foreach (var parent in new[] { "Sun" }.Concat(raw.Children("Sun").Select(b => b.Name)))
            foreach (var b in raw.Children(parent))
                tree.Add(parent, dt == 0 ? b : new BodySnapshot(b.Name, b.Mu, b.Radius, b.Atmosphere, b.Soi, b.At(dt), b.CentralMu, b.CentralRadius, b.ReferenceUT + dt, b.TerrainRadius));
        var cat = tree.Children("Sun");
        var to = cat.Single(b => b.Name == dest);
        var from = cat.Single(b => b.Name == "Kerbin");
        KeplerPropagator.Propagate(Ship, from.Mu, dt, out var v);
        var job = new PlanningJob { From = from, To = to, Catalog = cat, Via = cat.Where(b => b != to).ToArray(), Tree = tree, Name = "Stock", Parent = "Sun", Vessel = dt == 0 ? (opm ? OpmShip : Ship) : v, Apo = null, Grid = false, Dsm = false, AutomaticBudget = true, Start = 120, AutoMargin = true, Margin = Arrival.Margin(to), Capture = true, Workers = 8, Multi = true, Legs = 5, EncounterLimit = 6, Milliseconds = int.MaxValue };
        job.FixedCircle = PeriapsisSafety.CircularRadius(to, job.Margin, dest == "Jool" ? 15000 : 0, false, out _);
        job.Budget = Arrival.Budget(from, to, 5);
        job.Width = Arrival.Window(from, to);
        return job;
    }
    static PlanningJob job;
    static double Height(BodySnapshot b) => b==job.To ? job.FixedCircle-b.Radius : PeriapsisSafety.PlannedAltitude(b,Arrival.Margin(b));
    static void Main()
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
        ThreadPool.SetMinThreads(10,10);
        var input=Console.ReadLine().Split();
        job=Make(input[1],int.Parse(input[2]),input[3]=="opm");
        if(input[0]=="current"||input[0]=="gold"){
            if(input[0]=="current")job.Milliseconds=10000;
            job.Run(default);
            Console.WriteLine(job.Metrics); Console.WriteLine($"GOLD {job.Returns.Completed}/{job.Returns.Total}");
            foreach(var r in job.Results.OrderBy(Cost))
                Console.WriteLine($"{(r.Plan.returnYears==0?"B":"G")} {Name(r.Bodies)} {Cost(r):R} {r.Plan.returnYears} {r.Plan.returnSeed} {r.Plan.selectedMoon} {r.Risks?.Length}");
        } else Run(input);
        Console.Out.Flush();
    }
    static partial void Run(string[] input);
}
