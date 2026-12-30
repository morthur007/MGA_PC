# MGA_PC

**English** · [Português brasileiro](README.pt-BR.md) · ![Release candidate](https://img.shields.io/badge/version-1.0.0--rc.1-167f99)

Plan interplanetary flights in Kerbal Space Program from your vessel’s current orbit. Compare departure dates, flight times and maneuver costs. MGA_PC builds maneuver nodes and checks the trajectory KSP predicts. You fly the vessel and execute the burns.

## Features

- Compare direct transfers and routes with up to four gravity assists.
- Inspect routes as the search runs. A better solution for the same sequence leaves your selected version intact.
- Explore 1:1 and 2:1 returns, deep space maneuvers and lunar braking.
- Choose an arrival orbit, resynchronize departure and correct the trajectory in flight.

## Install

Close KSP and back up your save and mod folder. Choose **one** ZIP. Multi supports Classic 1.12.5 and Retooled 1.13.0. Single-version packages are also available. When upgrading, remove the old MGA_PC Plugins directory after backing it up. Copy GameData into the KSP root. Check for `GameData/MGA_PC/Plugins`. Keep PluginData. Avoid mixing manual and CKAN installations.

## First flight

Start in stable Kerbin orbit. Open MGA_PC from the toolbar, choose Duna, zero flybys and an automatic window. Select capture and click **Search routes**. Inspect arrival, stop and keep results, apply the plan and check the nodes in map view before warping.

## Manual

[First mission](docs/QuickStart.md) · [Flight guide](docs/UserGuide.md) · [Advanced settings](docs/Advanced.md) · [Troubleshooting](docs/TROUBLESHOOTING.md) · [Technical model](docs/Technical.md) · [Compatibility](docs/Compatibility.md) · [Examples](docs/Examples.md)

## Limits and support

Requires KSP patched conics. Principia is unsupported. Long burns, orbital changes and encounter limits can require corrections. Estimated cost does not guarantee sufficient fuel. Check the compatibility matrix before committing to a long flight.

For bug reports include the KSP build, planet pack, settings, route, reproduction steps and expected outcome. Review KSP.log and the relevant dump for personal information before attaching them. See [third-party notices](THIRD_PARTY_NOTICES.md) for credits and numerical references. Source licensed under [MPL 2.0](LICENSE).

[Releases](https://github.com/morthur007/MGA_PC/releases) · [SpaceDock](https://spacedock.info/mod/5002/MGA_PC) · [KSP Forum](https://forum.kerbalspaceprogram.com/topic/232384-1125-retooled-1130-mga_pc-v090-beta-in-game-multi-gravity-assist-planner-stock-opm/) · [Issues](https://github.com/morthur007/MGA_PC/issues) · CKAN: `MGAPC`
