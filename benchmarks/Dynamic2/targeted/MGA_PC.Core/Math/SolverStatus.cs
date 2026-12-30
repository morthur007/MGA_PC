// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public enum SolverStatus
    {
        InvalidInput, Success, DegenerateGeometry, NoSolution, NonConvergence, NumericalFailure, Cancelled
    }
}
