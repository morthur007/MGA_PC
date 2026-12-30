// SPDX-License-Identifier: MPL-2.0
using System;
using static System.Math;
namespace MGA_PC
{
    public sealed class Leg
    {
        public Impulse Dsm;
        public Leg[] Segments()
        {
            if (Dsm.Offset == 0)
                return new[] { this };
            return new[]{new Leg{Start=Start,End=Start+Dsm.Offset,Departure=Departure,Arrival=Dsm.Before},
                new Leg{Start=Start+Dsm.Offset,End=End,Departure=Dsm.After,Arrival=Arrival}};
        }
        public double Start, End;
        public StateVector Departure, Arrival;
        public double ExitResidual, EntryResidual, PositionResidual;
    }
    public sealed class Trajectory
    {
        internal int Pair, Years, Branch;
        internal double[] Solution;
        internal ReturnArc Split;
        public SolverStatus Status;
        public StateVector Ejection;
        public Departure? SynchronizedDeparture;
        public double EscapePositionError, EscapeVelocityError;
        public double ArrivalSavings;
        public int Iterations;
        public double InitialResidual, Residual, DeltaV;
        public string Hazard;
        public readonly Leg[] Legs;
        public readonly StateVector[] LocalExit, LocalEntry;
        public readonly Vec3d[] Burns;
        public readonly double[] Periapsis, Tau, InTime, OutTime;
        public Trajectory(int n)
        {
            Legs = new Leg[n - 1];
            LocalExit = new StateVector[n];
            LocalEntry = new StateVector[n];
            Burns = new Vec3d[n];
            Periapsis = new double[n];
            Tau = new double[n];
            InTime = new double[n];
            OutTime = new double[n];
        }
    }
}
