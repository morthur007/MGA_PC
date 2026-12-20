// SPDX-License-Identifier: MPL-2.0
namespace MGA_PC.KSP
{
    public static class ManeuverNodeAdapter
    {
        public static Vector3d Components(StateVector state, Vec3d burn)
        {
            var c = new NodeFrame(state).Encode(burn);
            return new Vector3d(c.X, c.Y, c.Z);
        }

        public static ManeuverNode Add(Vessel vessel, double ut, Vec3d burn, Orbit patch = null)
        {
            var body = (patch ?? vessel.orbit).referenceBody;
            var solver = vessel.patchedConicSolver;
            // Public AddManeuverNode may already have rebuilt the flight plan.
            var node = solver.AddManeuverNode(ut);
            try
            {
                Orbit incoming = patch == null ? vessel.orbit : node.patch;
                if (incoming == null || incoming.referenceBody != body)
                    throw new System.InvalidOperationException("Patch de entrada inválido após AddManeuverNode");
                node.DeltaV = Components(KspOrbitAdapter.At(incoming, ut), burn);
                solver.UpdateFlightPlan();
                return node;
            }
            catch
            {
                if (solver.maneuverNodes.Contains(node))
                    node.RemoveSelf();
                throw;
            }
        }

        // Run once per axis on a clean orbit, without executing the burn.
        public static ManeuverNode Diagnose(int axis)
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (axis < 0 || axis > 2)
                throw new System.ArgumentOutOfRangeException(nameof(axis));
            if (vessel.patchedConicSolver == null || vessel.patchedConicSolver.maneuverNodes.Count != 0)
                throw new System.InvalidOperationException("Use uma órbita sem nós com patched conics habilitado.");
            double ut = Planetarium.GetUniversalTime() + 120;
            var s = KspOrbitAdapter.At(vessel.orbit, ut);
            var p = s.V.Normalized();
            var n = s.R.Cross(p).Normalized();
            var axes = new[] { p.Cross(n), n, p };
            var node = Add(vessel, ut, axes[axis]);
            var raw = node.GetBurnVector(vessel.orbit);
            var actual = KspOrbitAdapter.FromWorld(raw);
            UnityEngine.Debug.Log("[MGA_PC] " + Json.Obj("axis", Json.Number(axis),
                "ksp", Json.Quote(FlightExport.Version), "unity", Json.Quote(UnityEngine.Application.unityVersion),
                "eccentricity", Json.Number(vessel.orbit.eccentricity),
                "inclinationDeg", Json.Number(vessel.orbit.inclination), "ut", Json.Number(ut),
                "expectedRH", Json.Vector(axes[axis]), "GetBurnVector", Json.Vector(new Vec3d(raw.x, raw.y, raw.z)),
                "readRH", Json.Vector(actual), "errorMps", Json.Number((actual - axes[axis]).Norm)));
            ManualEjection.Record(vessel, axis, (actual - axes[axis]).Norm);
            return node;
        }
    }
}
