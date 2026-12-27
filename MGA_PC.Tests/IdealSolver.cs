// SPDX-License-Identifier: MPL-2.0
// Test-only substitutes for the public KSP surface. Link the actual node adapter and chain.
namespace UnityEngine
{
    internal static class Debug
    {
        public static readonly List<string> Lines = new();
        public static void Log(string s) => Lines.Add(s);
        public static void LogWarning(string s) => Lines.Add(s);
    }
    internal static class Application
    {
        public static string unityVersion => "ideal";
    }
    internal static class JsonUtility
    {
        static readonly System.Text.Json.JsonSerializerOptions options = new() { IncludeFields = true };
        public static T FromJson<T>(string s) => System.Text.Json.JsonSerializer.Deserialize<T>(s, options);
        public static string ToJson(object value) => System.Text.Json.JsonSerializer.Serialize(value, options);
    }
}
namespace MGA_PC.KSP
{
    internal static class KSPUtil
    {
        public static string ApplicationRootPath => "";
    }
    internal static class Planetarium
    {
        public static double Now;
        public static double GetUniversalTime() => Now;
    }
    internal static class FlightExport
    {
        public static string Version => "ideal";
    }
    internal static class KspBodySnapshot
    {
        public static BodySnapshot Capture(Body b, double t) => b.Data;
    }
    public record Body(BodySnapshot Data)
    {
        public string bodyName => Data.Name;
        public double gravParameter => Data.Mu;
        public double Radius => Data.Radius;
        public bool atmosphere => Data.Atmosphere > 0;
        public double atmosphereDepth => Data.Atmosphere;
        public double sphereOfInfluence => Data.Soi;
        public Body referenceBody => this;
    }
    internal static class FlightGlobals
    {
        public static Vessel ActiveVessel
        {
            get; set;
        }
        public static Body[] Bodies => ActiveVessel.patchedConicSolver.Sequence.Select(b => new Body(b)).ToArray();
    }
    internal static class ManualEjection
    {
        public static bool Armed => true;
        public static bool Waiting => false;
        public static Action<double, StateVector> OnExit
        {
            get; set;
        }
        public static void CheckPatch()
        {
        }
        public static void Record(Vessel vessel, int axis, double error)
        {
        }
        public static EjectionPlan CreateOne(EjectionPlan p)
        {
            ManeuverNodeAdapter.Add(FlightGlobals.ActiveVessel, p.ut, EjectionPlan.Read(p.burn));
            return p;
        }
    }
    public record struct Vector3d(double x, double y, double z)
    {
        public Vec3d V => new(x, y, z);
        public double magnitude => V.Norm;
        public static Vector3d operator -(Vector3d a, Vector3d b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3d From(Vec3d v) => new(v.X, v.Y, v.Z);
    }
    public sealed class FlightCtrlState
    {
        public float mainThrottle;
    }
    public record ModuleEngines(bool isOperational, bool EngineIgnited, double realIsp, double maxThrust, double thrustPercentage);
    public record Vessel(Orbit orbit, IdealSolver patchedConicSolver)
    {
        public bool packed { get; init; } = true;
        public FlightCtrlState ctrlState { get; } = new();
        public string vesselName => "ideal";
        public T[] FindPartModulesImplementing<T>() => Array.Empty<T>();
        public double GetTotalMass() => 1;
    }
    public sealed record Orbit(Body referenceBody, double StartUT, double EndUT, double PeR, StateVector Initial, bool post = false)
    {
        public Orbit nextPatch
        {
            get; set;
        }
        public enum PatchTransitionType
        {
            FINAL, MANEUVER, ENCOUNTER, INITIAL, ESCAPE
        }
        public PatchTransitionType patchStartTransition { get; init; } = post ? PatchTransitionType.MANEUVER : PatchTransitionType.ENCOUNTER;
        public PatchTransitionType patchEndTransition { get; init; } = PatchTransitionType.ENCOUNTER;
        public double eccentricity { get; init; } = 1.2;
        public double epoch => EndUT; public double meanAnomalyAtEpoch => 0; public double meanMotion => 1; public double period { get; init; } = 1000;
        public double inclination => 0;
        public double semiMajorAxis { get; set; }
        public double LAN => 0;
        public double argumentOfPeriapsis => 0;
        public StateVector State(double ut)
        {
            if (KeplerPropagator.Propagate(Initial, referenceBody.gravParameter, ut - StartUT, out var s) != SolverStatus.Success)
                throw new ArithmeticException();
            return s;
        }
        public Vector3d getRelativePositionAtUT(double ut) => Vector3d.From(State(ut).R);
        public Vector3d getOrbitalVelocityAtUT(double ut) => Vector3d.From(State(ut).V);
    }
    public class ManeuverNode(IdealSolver solver, double ut)
    {
        public double UT { get; private set; } = ut;
        public void OnGizmoUpdated(Vector3d vector, double time)
        {
            DeltaV = vector;
            UT = time;
        }
        public Vector3d DeltaV;
        public Orbit patch, nextPatch;
        public Vector3d GetBurnVector(Orbit current)
        {
            if (!ReferenceEquals(current, patch))
                throw new InvalidOperationException("stale patch");
            return KspOrbitAdapter.ToWorld(nextPatch.State(UT).V - current.State(UT).V);
        }
        public void RemoveSelf()
        {
            solver.maneuverNodes.Remove(this);
            solver.UpdateFlightPlan();
        }
    }
    public sealed class IdealSolver(BodySnapshot[] bodies, Trajectory tr)
    {
        public BodySnapshot[] Sequence => bodies;
        public readonly List<ManeuverNode> maneuverNodes = new();
        public readonly List<Orbit> flightPlan = new();
        public double InjectPe;
        public Action Rebuild;
        public bool HideKerbin;
        public int ProbeAdds;
        public ManeuverNode AddManeuverNode(double ut)
        {
            var n = new ManeuverNode(this, ut);
            if (HideKerbin && ut>tr.Tau[1]+bodies[0].ReferenceUT+1 && ut<tr.Tau[2]+bodies[0].ReferenceUT-100000)
                ProbeAdds++;
            maneuverNodes.Add(n);
            UpdateFlightPlan();
            return n;
        }
        // Replay the actual applied impulses. Rebuild through the next incoming orbit.
        public void UpdateFlightPlan()
        {
            flightPlan.Clear();
            if (Rebuild != null)
            {
                Rebuild();
                return;
            }
            double epoch = bodies[0].ReferenceUT;
            var real = maneuverNodes.Where(n=>!HideKerbin || n.UT<=epoch+tr.Tau[1]+1 || n.UT>=epoch+tr.Tau[2]-100000).ToArray();
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                double burn = epoch + tr.Tau[i];
                Orbit o;
                if (i == 0)
                    o = new Orbit(new Body(b), burn, burn, tr.Periapsis[0], tr.SynchronizedDeparture.Value.Before);
                else
                {
                    var entry = BallisticReplay.Run(bodies, tr)[i - 1] ?? throw new ArithmeticException("Missed entry");
                    var last = flightPlan.Last();
                    var escape = last.State(last.EndUT);
                    var planet = bodies[i - 1].At(last.EndUT - epoch);
                    var solar = new StateVector(planet.R + escape.R, planet.V + escape.V);
                    var sun = new BodySnapshot("Sun", b.CentralMu, b.CentralRadius, 0, 1e14, solar, b.CentralMu, b.CentralRadius);
                    flightPlan.Add(new Orbit(new Body(sun), last.EndUT, epoch + entry.EntryTime, 0, solar) { patchStartTransition=Orbit.PatchTransitionType.ESCAPE });
                    o = new Orbit(new Body(b), epoch + entry.EntryTime, burn, tr.Periapsis[i] + entry.PeError + (i == 1 && maneuverNodes.Count >= 2 ? InjectPe : 0), entry.LocalEntry);
                }
                if (HideKerbin && i==2)
                {
                    var probe=maneuverNodes.Except(real).SingleOrDefault();
                    if (probe!=null) probe.patch=flightPlan.Last();
                    else if (real.Length==2) break;
                }
                flightPlan.Add(o);
                if (i == real.Length)
                    break;
                var n = real[i];
                n.patch = o;
                var state = o.State(n.UT);
                var dv = new NodeFrame(state).Decode(n.DeltaV.V);
                tr.Burns[i] = dv;
                var post = new StateVector(state.R, state.V + dv);
                if (i == 0)
                    tr.Ejection = post;
                n.nextPatch = new Orbit(o.referenceBody, burn, i == bodies.Length - 1 ? burn + 1 : epoch + tr.OutTime[i], o.PeR, post, true);
                flightPlan.Add(n.nextPatch);
                if (n.DeltaV.magnitude == 0)
                    break;
            }
        }
    }
}

namespace MGA_PC.KSP
{
    public sealed class ConfigNode
    {
        readonly List<(string key, string value)> values = new();
        readonly List<(string key, ConfigNode node)> children = new();
        public ConfigNode AddNode(string name)
        {
            var child = new ConfigNode();
            children.Add((name, child));
            return child;
        }
        public void AddValue(string k, string v) => values.Add((k, v));
        public string GetValue(string k) => GetValues(k).FirstOrDefault();
        public string[] GetValues(string k) => values.Where(a => a.key == k).Select(a => a.value).ToArray();
        public ConfigNode[] GetNodes(string k) => children.Where(a => a.key == k).Select(a => a.node).ToArray();
    }
}
namespace MGA_PC.KSP
{
    public enum ScenarioCreationOptions
    {
        AddToAllGames
    }
    public enum GameScenes
    {
        FLIGHT, TRACKSTATION, SPACECENTER
    }
    public sealed class KSPScenarioAttribute : Attribute
    {
        public KSPScenarioAttribute(ScenarioCreationOptions opts, params GameScenes[] scenes)
        {
        }
    }
    public class ScenarioModule
    {
        public virtual void OnSave(ConfigNode n)
        {
        }
        public virtual void OnLoad(ConfigNode n)
        {
        }
    }
}
