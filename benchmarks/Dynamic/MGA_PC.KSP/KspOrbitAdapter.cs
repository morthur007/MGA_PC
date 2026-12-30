// SPDX-License-Identifier: MPL-2.0
namespace MGA_PC.KSP
{
    public static class KspOrbitAdapter
    {
        // Orbit's packed orbital vectors are already in orbital (xyz) order.
        static Vec3d Orbital(Vector3d v) => new Vec3d(v.x, v.y, v.z);
        public static Vec3d FromWorld(Vector3d v) => CoordinateFrame.Xzy(Orbital(v));
        public static Vector3d ToWorld(Vec3d v) => new Vector3d(v.X, v.Z, v.Y);
        public static StateVector At(Orbit orbit, double ut) =>
            new StateVector(Orbital(orbit.getRelativePositionAtUT(ut)),
                            Orbital(orbit.getOrbitalVelocityAtUT(ut)));
    }
}
