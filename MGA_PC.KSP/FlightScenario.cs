// SPDX-License-Identifier: MPL-2.0
using System;
namespace MGA_PC.KSP
{
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.TRACKSTATION, GameScenes.SPACECENTER)]
    public sealed class FlightScenario : ScenarioModule
    {
        internal static FlightScenario Current;
        internal static Func<FlightMemory> Read;
        internal readonly FlightStore Store = new FlightStore();
        internal int Revision;
        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            Store.Load(node);
            Current = this;
            Revision++;
        }
        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            Store.Save(node, Current == this ? Read?.Invoke() : null);
        }
        void OnDestroy()
        {
            if (Current == this)
                Current = null;
        }
    }
}
