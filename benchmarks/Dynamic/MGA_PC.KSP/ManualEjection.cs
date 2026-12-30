// SPDX-License-Identifier: MPL-2.0
using System;
using System.IO;
using UnityEngine;
using static MGA_PC.KSP.Json;
namespace MGA_PC.KSP
{
    internal static class ManualEjection
    {
        static Vessel tested;
        static int mask;

        static ManeuverNode pending;
        static EjectionPlan plan;
        static int frames;
        internal static void Reset()
        {
            tested = null;
            mask = 0;

            pending = null;
            plan = null;
            OnExit = null;
        }
        internal static void Record(Vessel vessel, int axis, double error)
        {
            if (tested != vessel)
                Reset();
            tested = vessel;

            if (error < 1e-6)
                mask |= 1 << axis;
            else
                mask &= ~(1 << axis);
        }
        internal static bool Ready => tested != null && tested == FlightGlobals.ActiveVessel && mask == 7;
        internal static bool VerifiedFor(string id) => tested != null && tested.id.ToString() == id && mask == 7;
        internal static bool Armed => FlightGlobals.ActiveVessel != null;
        internal static void RestoreChecks(Vessel v)
        {
            Reset();
            tested = v;
            mask = 7;
        }
        // Only called on the explicit GUI click. No node creation in Update.
        internal static EjectionPlan CreateOne(EjectionPlan data)
        {
            if (!Armed || pending != null)
                throw new InvalidOperationException("Aguarde a nave e a manobra pendente.");
            var v = FlightGlobals.ActiveVessel;
            if (v.patchedConicSolver == null || v.patchedConicSolver.maneuverNodes.Count != 0 || v.LandedOrSplashed)
                throw new InvalidOperationException("Use Apply Chain para confirmar a substituição dos nós.");
            var b = v.orbit.referenceBody;
            data.Check(v.vesselName, b.bodyName, b.referenceBody.bodyName, Planetarium.GetUniversalTime(), b.gravParameter, b.sphereOfInfluence);
            data = Resync.Align(data, KspBodySnapshot.Capture(b, Planetarium.GetUniversalTime()), KspOrbitAdapter.At(v.orbit, data.ut), m => Debug.Log("[MGA_PC] " + m));
            if (!(data.ut > Planetarium.GetUniversalTime() + 10))
                throw new ArgumentException("UT impulsivo inválido");
            var dv = EjectionPlan.Read(data.burn);
            tested = v;
            plan = data;
            pending = ManeuverNodeAdapter.Add(v, data.ut, dv);
            frames = 0;
            ReportBurn();
            return data;
        }
        static void ReportBurn()
        {
            var raw = pending.GetBurnVector(tested.orbit);
            var actual = KspOrbitAdapter.FromWorld(raw);
            var expected = EjectionPlan.Read(plan.burn);
            Debug.Log("[MGA_PC] ejection " + Obj("ksp", Quote(FlightExport.Version), "ut", Number(pending.UT),
                "expectedRH", Vector(expected), "GetBurnVector", Vector(new Vec3d(raw.x, raw.y, raw.z)),
                "readRH", Vector(actual), "errorMps", Number((actual - expected).Norm)));
        }
        internal static bool Waiting => pending != null;
        internal static Action<double, StateVector> OnExit;
        internal static void CheckPatch()
        {
            if (tested != null && tested != FlightGlobals.ActiveVessel)
            {
                Reset();
                return;
            }
            if (pending == null)
                return;
            try
            {
                if (tested == null || tested.orbit == null || tested.patchedConicSolver == null || !tested.patchedConicSolver.maneuverNodes.Contains(pending))
                {
                    pending = null;
                    Debug.LogWarning("[MGA_PC] Nó pendente removido");
                    return;
                }
                if (++frames < 3)
                    return;
                var orbit = pending.nextPatch;
                if (orbit == null || orbit.nextPatch == null || orbit.referenceBody != tested.orbit.referenceBody ||
                   orbit.nextPatch.referenceBody != tested.orbit.referenceBody.referenceBody)
                {
                    if (frames < 120)
                        return;
                    Debug.LogWarning("[MGA_PC] saída SOI indisponível ou encontro intermediário; confira patches e remova o nó.");
                    pending = null;
                    return;
                }
                double end = orbit.EndUT;
                var state = KspOrbitAdapter.At(orbit, end);
                var expectedR = EjectionPlan.Read(plan.exitPosition);
                var expectedV = EjectionPlan.Read(plan.exitVelocity);
                Debug.Log("[MGA_PC] exit " + Obj("body", Quote(orbit.referenceBody.bodyName),
                    "next", Quote(orbit.nextPatch.referenceBody.bodyName),
                    "expectedUT", Number(plan.exitUT), "actualUT", Number(end), "dtS", Number(end - plan.exitUT),
                    "expectedR", Vector(expectedR), "actualR", Vector(state.R), "drM", Number((state.R - expectedR).Norm),
                    "expectedV", Vector(expectedV), "actualV", Vector(state.V), "dvMps", Number((state.V - expectedV).Norm)));
                pending = null;
                OnExit?.Invoke(end, state);
            }
            catch (Exception e) { pending = null; Debug.LogError("[MGA_PC] patch " + e); }
        }
    }
}
