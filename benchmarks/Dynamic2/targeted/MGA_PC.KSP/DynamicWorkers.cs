// SPDX-License-Identifier: MPL-2.0
using System;
using System.Runtime.InteropServices;
namespace MGA_PC.KSP
{
    internal static class WorkerPolicy
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool GetProcessAffinityMask(IntPtr process,out UIntPtr mask,out UIntPtr system);
        [DllImport("kernel32.dll")] static extern bool IsProcessInJob(IntPtr process,IntPtr job,out bool inside);
        [DllImport("kernel32.dll")] static extern bool QueryInformationJobObject(IntPtr job,int kind,out RateInfo info,int size,IntPtr actual);
        [StructLayout(LayoutKind.Sequential)] struct RateInfo { public uint flags, rate; }
        internal static readonly int Logical=Math.Max(1,Environment.ProcessorCount);
        internal static readonly int Available=Detect();
        internal static string Quota {get;private set;}
        static int Detect(){
            int n=Logical;
            Quota="unknown";
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return n;
            var proc=GetCurrentProcess();
            if(GetProcessAffinityMask(proc,out var bits,out _)){
                int count=0;
                for(ulong value=bits.ToUInt64();value!=0;value &= value-1)count++;
                if(count>0)n=Math.Min(count,n);
            }
            if(IsProcessInJob(proc,IntPtr.Zero,out var inside)){
                if(!inside)Quota="no-job";
                else if(QueryInformationJobObject(IntPtr.Zero,15,out var rate,8,IntPtr.Zero)){
                    Quota="flags="+rate.flags+",rate="+rate.rate;
                    uint cap=(rate.flags&4)!=0?rate.rate:(rate.flags&16)!=0?rate.rate>>16:0;
                    if((rate.flags&1)!=0 && cap>0)n=Math.Min(n,(int)Math.Ceiling(Logical*cap/10000.0));
                }
            }
            return Math.Max(1,n);
        }
        internal static int Count(int mode,int custom,int n){
            n=Math.Max(n,1);
            int value=mode==1?n/4:mode==2?n/2:mode==3?n-2:mode==4?n:
                mode==5?custom:Math.Min(3*n/4,n-2);
            return Math.Max(1,Math.Min(n,value));
        }
    }
}
