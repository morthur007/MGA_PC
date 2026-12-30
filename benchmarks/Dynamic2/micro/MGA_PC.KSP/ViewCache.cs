// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;

namespace MGA_PC.KSP
{
    // Compare orbital elements, not the position along the orbit. On rails only
    // the latter advances with UT. Retain node values because KSP edits in place.
    internal sealed class ViewCache
    {
        int tick = -1;
        public void Invalidate() => tick = -1;
        Vessel vessel;
        Orbit orbit;
        double axis, eccentricity, inclination, lan, argument;
        bool packed;
        readonly List<(ManeuverNode node, double ut, Vector3d dv)> saved =
            new List<(ManeuverNode, double, Vector3d)>();

        public bool Refresh(float realtime, Vessel ship, Orbit path, List<ManeuverNode> nodes)
        {
            bool onRails = ship != null && ship.packed;
            double a = path?.semiMajorAxis ?? 0, e = path?.eccentricity ?? 0, inc = path?.inclination ?? 0;
            double longitude = path?.LAN ?? 0, periapsis = path?.argumentOfPeriapsis ?? 0;
            int nextTick = (int)(realtime * 3);
            int count = nodes?.Count ?? 0;
            bool changed = tick != nextTick || !ReferenceEquals(vessel, ship) || !ReferenceEquals(orbit, path) ||
                packed != onRails || saved.Count != count || Math.Abs(axis-a) > .01 ||
                Math.Abs(eccentricity-e) > 1e-9 || Math.Abs(inclination-inc) > 1e-6 ||
                Math.Abs(lan-longitude) > 1e-6 || Math.Abs(argument-periapsis) > 1e-6;
            for (int i = 0; !changed && i < count; i++)
            {
                var n = nodes[i];
                var old = saved[i];
                changed = !ReferenceEquals(n, old.node) || (n != null &&
                    (old.ut != n.UT || (old.dv - n.DeltaV).magnitude > 1e-6));
            }
            if (!changed) return false;
            tick = nextTick;
            vessel = ship;
            orbit = path;
            packed = onRails;
            axis = a;
            eccentricity = e;
            inclination = inc;
            lan = longitude;
            argument = periapsis;
            saved.Clear();
            for (int i = 0; i < count; i++)
            {
                var n = nodes[i];
                saved.Add((n, n?.UT ?? 0, n?.DeltaV ?? default));
            }
            return true;
        }
    }
}
