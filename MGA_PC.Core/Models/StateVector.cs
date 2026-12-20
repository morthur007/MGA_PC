// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public readonly struct StateVector
    {
        public readonly Vec3d R, V;
        public StateVector(Vec3d r, Vec3d v)
        {
            R = r;
            V = v;
        }
    }
}
