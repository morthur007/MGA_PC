// SPDX-License-Identifier: MPL-2.0
using System;
using System.Diagnostics;
using System.Threading;
namespace MGA_PC.Search
{
    public sealed class SearchPerf
    {
        public volatile int Generated, Stage, MaxDepth; public int Finished;
        public int[] ByDepth=new int[0];
        public int Pruned, MoonCandidates;
        public long Evaluations, First, Second, Generation, Third, Moon, Total;
        public static long Now => Stopwatch.GetTimestamp();
        public static double Ms(long ticks) => ticks * 1000d / Stopwatch.Frequency;
        public string Line(string target,int flies,int workers,int routes) =>
            FormattableString.Invariant($"[MGA_PC][PERF] target={Uri.EscapeDataString(target)} maxFlybys={flies} workers={workers} seq={Ms(Generation):F2} m1={Ms(First):F2} m2={Ms(Second):F2} m3={Ms(Third):F2} moon={Ms(Moon):F2} total={Ms(Total):F2} seqs={Finished-Pruned}/{Generated} pruned={Pruned} evals={Evaluations} routes={routes} moonCandidates={MoonCandidates} depth={MaxDepth} byDepth={string.Join("/",ByDepth)}");
    }
}
