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

        internal static void RequireRails(Vessel vessel)
        {
            if (vessel==null || !vessel.packed)
                throw new System.InvalidOperationException(MgaLoc.T("Aguarde o warp orbital antes de inserir nós."));
        }
        public static ManeuverNode Add(Vessel vessel, double ut, Vec3d burn, Orbit patch = null)
        {
            RequireRails(vessel);
            var body = (patch ?? vessel.orbit).referenceBody;
            var solver = vessel.patchedConicSolver;
            // Public AddManeuverNode may already have rebuilt the flight plan.
            var node = solver.AddManeuverNode(ut);
            try
            {
                Orbit incoming = patch == null ? vessel.orbit : node.patch;
                if (incoming == null || incoming.referenceBody != body)
                {
                    // Log before the node is removed, because removal rebuilds the flight plan.
                    LogRejected(solver.maneuverNodes, solver.flightPlan, node, ut, body.bodyName, incoming);
                    throw new System.InvalidOperationException("Patch de entrada inválido após AddManeuverNode");
                }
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

        static string Describe(Orbit o) => o == null ? "null" : System.FormattableString.Invariant(
            $"{{body={o.referenceBody?.bodyName} start={o.StartUT:F3} end={o.EndUT:F3} in={o.patchStartTransition} out={o.patchEndTransition} peR={o.PeR.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}}}");

        // Failure path only, so the allocations here never happen per frame.
        static void LogRejected(System.Collections.Generic.IEnumerable<ManeuverNode> nodes, System.Collections.Generic.IEnumerable<Orbit> patches, ManeuverNode node, double ut, string expected, Orbit entryPatch)
        {
            var text = new System.Text.StringBuilder(System.FormattableString.Invariant(
                $"[MGA_PC] add_node_rejected expected={expected} requestedUT={ut:F3} nodeUT={node.UT:F3} entryPatch={Describe(entryPatch)} nextPatch={Describe(node.nextPatch)}"));
            foreach (var n in nodes)
                if (n != null && !ReferenceEquals(n, node))
                    text.Append(System.FormattableString.Invariant($"\n  existing UT={n.UT:F3} dt={n.UT - ut:F3} dv={n.DeltaV.magnitude:G5} patch={Describe(n.patch)}"));
            int i = 0;
            foreach (var o in patches)
                text.Append("\n  patch[").Append(i++.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append("]=").Append(Describe(o));
            UnityEngine.Debug.LogWarning(text.ToString());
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
