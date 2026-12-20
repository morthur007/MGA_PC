// SPDX-License-Identifier: MPL-2.0
using System;
namespace MGA_PC.KSP
{
    internal sealed partial class NodeChain
    {
        public void UpdateDeparture(FlightPlan original, FlightPlan revised, double minimum)
        {
            if (source != original || ship != FlightGlobals.ActiveVessel || owned.Count == 0 || scheduled[0].kind != "Ejection")
                throw new InvalidOperationException("Selecione a cadeia rastreada");
            VerifyOwned();
            var d = revised.departure;
            var node = owned[0];
            var old = node.DeltaV;
            var initial = node.UT;
            var burn = EjectionPlan.Read(d.burn);
            var vector = ManeuverNodeAdapter.Components(KspOrbitAdapter.At(ship.orbit, d.ut), burn);
            if ((vector - old).magnitude > 10 || Math.Abs(d.ut - initial) > 30)
                throw new InvalidOperationException("Mudança grande de partida. Reaplique a cadeia.");
            var previous = scheduled[0];
            var aligned = Aligned;
            var floor = prefixFloor;
            try
            {
                node.OnGizmoUpdated(vector, d.ut);
                ship.patchedConicSolver.UpdateFlightPlan();
                if (!(Math.Abs(node.UT - d.ut) < .001 && (KspOrbitAdapter.FromWorld(node.GetBurnVector(ship.orbit)) - burn).Norm < .0001))
                    throw new InvalidOperationException("Erro na leitura da ejeção");
                components[0] = node.DeltaV;
                scheduled[0] = revised.nodes[0];
                Aligned = d;
                prefixFloor = d.ut - .001;
                // Commit the refit only after the next encounter has passed read-back.
                source = revised;
                Adjust(revised, minimum, true);
            }
            catch
            {
                components[0] = old;
                scheduled[0] = previous;
                prefixFloor = floor;
                Aligned = aligned;
                node.OnGizmoUpdated(old, initial);
                ship.patchedConicSolver.UpdateFlightPlan();
                throw;
            }
            finally { source = original; }
            original.brakeOptions = revised.brakeOptions;
            original.directCapture = revised.directCapture;
            original.departure = d;
            original.nodes = revised.nodes;
            original.boundaries = revised.boundaries;
            original.encounters = revised.encounters;
            original.gateCResidual = revised.gateCResidual;
            original.iterations = revised.iterations;
        }
    }
}
