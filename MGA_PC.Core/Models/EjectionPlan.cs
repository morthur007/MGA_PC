// SPDX-License-Identifier: MPL-2.0
using System;
namespace MGA_PC
{
    // Flat fields for Unity JsonUtility; only the first impulse is executable.
    [Serializable]
    public sealed class EjectionPlan
    {
        public int schema;
        public string frame, vessel, body, parent;
        public string[] sequence;
        public double[] epochs, position, velocity, burn, exitPosition, exitVelocity;
        public double ut, exitUT, mu, soi, total;
        internal EjectionPlan Copy()
        {
            var q = (EjectionPlan)MemberwiseClone();
            q.epochs = (double[])epochs.Clone();
            return q;
        }
        public static Vec3d Read(double[] a)
        {
            if (a == null || a.Length != 3)
                throw new ArgumentException("Vetor ausente");
            var v = new Vec3d(a[0], a[1], a[2]);
            if (!MathCompat.IsFinite(v.Norm))
                throw new ArgumentException("Vetor inválido");
            return v;
        }
        public void Check(string vesselName, string bodyName, string parentName, double now, double gm, double radius)
        {
            void Require(bool ok, string key, string cause)
            {
                if (!ok)
                    throw new ArgumentException(key + " — " + cause, key);
            }
            Require(schema == 1, "schema", "esperado 1");
            Require(frame == "Orbit.xyz", "frame", "esperado Orbit.xyz");
            Require(vessel == vesselName, "vessel", "nave ativa " + vesselName);
            Require(body == bodyName, "body", "origem " + bodyName);
            Require(parent == parentName, "parent", "primário " + parentName);
            Require(sequence != null && sequence.Length >= 2 && sequence[0] == body, "sequence", "sequência incompleta ou origem incompatível");
            Require(epochs != null && epochs.Length == sequence.Length && epochs[0] == ut, "epochs", "comprimento ou UT inicial incompatível");
            for (int i = 1; i < epochs.Length; i++)
                Require(epochs[i] > epochs[i - 1] && MathCompat.IsFinite(epochs[i]), "epochs", "épocas devem crescer");
            Require(ut > now + 30, "ut", "queima precisa de mais de 30 s de antecedência");
            Require(exitUT > ut && exitUT < epochs[1], "exitUT", "saída fora da primeira perna");
            Require(Math.Abs(mu / gm - 1) < 1e-9, "mu", "gravParameter diferente");
            Require(Math.Abs(soi / radius - 1) < 1e-8, "soi", "esfera de influência diferente");
            Require(MathCompat.IsFinite(total), "total", "custo não finito");
            var dv = Read(burn);
            var exit = Read(exitPosition);
            Require(dv.Norm > 0 && dv.Norm <= total + 1e-8, "burn", "norma nula ou maior que o total");
            Require(Math.Abs(exit.Norm - radius) < 1, "exitPosition", "raio difere da SOI em pelo menos 1 m");
            Require(exit.Dot(Read(exitVelocity)) > 0, "exitVelocity", "velocidade não aponta para fora");
            var state = new StateVector(Read(position), Read(velocity) + dv);
            if (KeplerPropagator.Propagate(state, gm, exitUT - ut, out var actual) != SolverStatus.Success ||
               !((actual.R - exit).Norm < 1 && (actual.V - Read(exitVelocity)).Norm < .01))
                throw new ArgumentException("burn — propagação não reproduz a SOI", "burn");
        }
        public void CheckState(StateVector state)
        {
            if (!((state.R - Read(position)).Norm <= 10 && (state.V - Read(velocity)).Norm <= .05))
                throw new ArgumentException("Órbita mudou. Exporte novo snapshot.");
        }
    }
}
