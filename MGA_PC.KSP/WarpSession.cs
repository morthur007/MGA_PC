// SPDX-License-Identifier: MPL-2.0
using System;
namespace MGA_PC.KSP
{
    internal sealed class WarpSession
    {
        bool requested;
        int waits;
        public string Message { get; private set; } = "";
        public void Begin(string unavailable, Action<int> rate)
        {
            stable = 0;
            waits = 0;
            requested = false;
            if (unavailable != null)
            {
                Message = "autoWarp: " + unavailable;
                return;
            }
            try
            {
                rate(1);
                requested = true;
                Message = "autoWarp: 1x->5x";
            }
            catch (Exception e) { Message = "autoWarp: indisponível • " + e.Message; }
        }
        int stable;
        public bool Ready(bool packed, bool five)
        {
            if (!packed || !five)
                stable = 0;
            if (!requested || packed && five && ++stable >= 2)
                return true;
            if (++waits < 30)
                return false;
            Message = "autoWarp: 5x indisponível, continuando na taxa atual";
            return true;
        }
        public void Finish(bool five, bool keep, Action<int> rate)
        {
            if (requested && five)
            {
                if (keep)
                    Message = "autoWarp: kept 5x";
                else
                {
                    rate(0);
                    Message = "autoWarp: 1x->5x->1x";
                }
            }
            requested = false;
        }
    }
}
