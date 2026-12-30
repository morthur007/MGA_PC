// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public static class CoordinateFrame
    {
        public static Vec3d Xzy(Vec3d v) => new Vec3d(v.X, v.Z, v.Y);
    }
}
