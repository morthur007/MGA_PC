// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using static MGA_PC.KSP.Json;
namespace MGA_PC.KSP
{
    internal static class FlightExport
    {
        public static string Version => Versioning.version_major + "." + Versioning.version_minor + "." + Versioning.Revision;
        internal static string State(Orbit orbit, double ut)
        {
            var state = KspOrbitAdapter.At(orbit, ut);
            return Obj("r", Vector(state.R), "v", Vector(state.V));
        }
        internal static string OrbitData(Orbit o, double ut, bool check)
        {
            var samples = new List<string>();
            bool periodic = o.eccentricity < 1 && o.period > 0 && MathCompat.IsFinite(o.period);
            if (check)
            {
                double scale = periodic ? o.period : 3600;
                foreach (double fraction in new[] { .01, .125, .25, .5, .875, 1.0, 1.25, 2.125 })
                {
                    double t = ut + fraction * scale;
                    samples.Add(Obj("ut", Number(t), "dt", Number(t - ut), "state", State(o, t)));
                }
            }
            return Obj("state", State(o, ut), "semiMajorAxis", Number(o.semiMajorAxis),
                "eccentricity", Number(o.eccentricity), "inclinationDeg", Number(o.inclination),
                "lanDeg", Number(o.LAN), "argumentOfPeriapsisDeg", Number(o.argumentOfPeriapsis),
                "meanAnomalyAtEpochRad", Number(o.meanAnomalyAtEpoch), "epoch", Number(o.epoch),
                "period", periodic ? Number(o.period) : "null", "samples", "[" + string.Join(",", samples) + "]");
        }
        internal static string Capture(bool check, double ut)
        {
            var vessel = FlightGlobals.ActiveVessel;

            var bodies = new List<string>();
            foreach (var b in FlightGlobals.Bodies)
            {
                var parent = b.referenceBody;
                bool root = parent == null || parent == b || b.orbit == null;
                bodies.Add(Obj("name", Quote(b.bodyName), "parent", root ? "null" : Quote(parent.bodyName),
                    "gravParameter", Number(b.gravParameter), "Radius", Number(b.Radius),
                    "terrainRadius", Number(b.pqsController == null ? b.Radius : b.pqsController.radiusMax),
                    "sphereOfInfluence", Number(b.sphereOfInfluence), "atmosphere", b.atmosphere ? "true" : "false",
                    "atmosphereDepth", Number(b.atmosphereDepth), "orbit", root ? "null" : OrbitData(b.orbit, ut, check)));
            }
            string kind = check ? "orbit-check" : "snapshot";
            return Obj("CONIC_PATCH_LIMIT", Number(GameSettings.CONIC_PATCH_LIMIT), "schema", "1", "kind", Quote(kind), "ut", Number(ut), "ksp", Quote(Version),
                "unity", Quote(UnityEngine.Application.unityVersion), "frame", Quote("Orbit.xyz"),
                "bodies", "[" + string.Join(",\n", bodies) + "]",
                "vessel", Obj("name", Quote(vessel.vesselName), "parent", Quote(vessel.orbit.referenceBody.bodyName),
                    "orbit", OrbitData(vessel.orbit, ut, check)));
        }
        public static string Write(bool check)
        {
            string data = Capture(check, Planetarium.GetUniversalTime());
            string kind = check ? "orbit-check" : "snapshot";
            string dir = Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "MGA_PC", "snapshots");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, kind + "-" + Version + "-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, data, new UTF8Encoding(false));
            UnityEngine.Debug.Log("[MGA_PC] export " + path);
            return kind + " OK";
        }
    }
}
