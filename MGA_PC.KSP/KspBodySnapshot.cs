// SPDX-License-Identifier: MPL-2.0
namespace MGA_PC.KSP
{
    public static class KspBodySnapshot
    {
        public static BodySnapshot Capture(CelestialBody body, double referenceUT)
        {
            var parent = body.orbit.referenceBody;
            return new BodySnapshot(body.bodyName, body.gravParameter, body.Radius,
                body.atmosphere ? body.atmosphereDepth : 0, body.sphereOfInfluence,
                KspOrbitAdapter.At(body.orbit, referenceUT), parent.gravParameter,
                parent.Radius, referenceUT, body.pqsController == null ? 0 : body.pqsController.radiusMax);
        }
    }
}
