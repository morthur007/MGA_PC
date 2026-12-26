# MGA_PC

**Plan multi-gravity-assist routes and build closed-loop maneuver nodes inside Kerbal Space Program.**

![Beta version](https://img.shields.io/badge/version-0.9.3--beta-167f99)
![Classic compatibility](https://img.shields.io/badge/KSP-1.12.5-345069)
![Retooled compatibility](https://img.shields.io/badge/Retooled-1.13.0-345069)
[![License](https://img.shields.io/badge/license-MPL--2.0-497e63)](LICENSE)

[Releases](https://github.com/morthur007/MGA_PC/releases) · [SpaceDock](https://spacedock.info/mod/5002/MGA_PC) · [KSP Forum](https://forum.kerbalspaceprogram.com/topic/232384-1125-retooled-1130-mga_pc-v090-beta-in-game-multi-gravity-assist-planner-stock-opm/) · [Issues](https://github.com/morthur007/MGA_PC/issues) · CKAN: `MGAPC`

> **0.9.3-beta is unreleased.** These instructions describe the local candidate. Published downloads and CKAN still provide earlier builds. See the [pending flight checks](CHANGELOG.md) before testing.

## Overview

MGA_PC searches for multi-gravity-assist trajectories directly from your vessel’s current orbit—no Alt-Tab, no MATLAB runtime, no external web app. Its closed-loop node builder reads back the patched conics KSP predicts after each maneuver and refits downstream nodes to match the plan. Bodies are discovered from the loaded solar system, so the same search runs on Stock, Outer Planets Mod (OPM), JNSQ, Real Solar System (RSS) and other Kopernicus packs that use KSP’s patched conics.

## Key features

- **Up to 4 flybys in parallel:** stratified search alternates energy-based and transfer-time-aware sequence rankings so shorter inner-system chains are not crowded out by multi-decade outer detours.
- **Separate trip and arrival Δv:** choose **Flyby**, **Low circular**, **Ellipse (min Δv)** or **High circular**. Circular objectives schedule and verify both the capture/apsis-setting burn and the final circularization burn, including after lunar braking.
- **Moon braking at arrival:** compares direct capture against braking flybys of major moons (such as Laythe/Tylo/Vall at Jool, Karen at Plock, and Ganymede/Callisto in RSS) with terrain and atmosphere clearance margins (`pqsController.radiusMax`).
- **Closed-loop node builder:** uses an iterative next-encounter flyby refit, guards against orbit drift across dynamic on-rails warp, handles in-place node updates, and adds `MoonAim` recovery warnings when upstream residuals shift a lunar pass.
- **Stock KSP-inspired UI (`MgaTheme`):** compact built-in IMGUI interface with **Plan**, **Inspect** and **Fly** tabs, collapsible **Advanced / Diagnostics**, no external UI dependencies, and full English / PT-BR localization.

## Screenshots

**Plan** — Routes ranked by trip cost, arrival cost and duration (stock KSP, Low circular at 15,000 km). `Kerbin → Duna → Kerbin → Jool` is selected with **Brake at Laythe −1,353.3 m/s** compared to direct capture (`3,406.8 m/s`).

![Plan tab with a selected route](docs/images/plan-v0921.png)

**Inspect** — Direct capture (`1,765.6 m/s`) vs. braking at Laythe (`412.4 m/s`: `8.7 m/s` aim + `403.7 m/s` capture + `0.0 m/s` circularization) for the same 15,000 km Low circular objective (`2,053.5 m/s` total route, `4y 266d`).

![Inspect tab with the arrival comparison](docs/images/inspect-v0921.png)

**Fly** — Next burn (`1,636.3 m/s` Kerbin ejection) and full 6-node progress for `Kerbin → Duna → Kerbin → Jool → Laythe → Jool` applied with sub-mm periapsis error.

![Fly tab with upcoming maneuvers](docs/images/fly-v0921.png)

## Compatibility and downloads

One multiversioned archive covers both **KSP 1.12.5 Classic** and **KSP1 Retooled 1.13.0** via Retooled plugin multiversioning.

| Platform | Download / Install | Notes |
| --- | --- | --- |
| KSP 1.12.5 Classic & Retooled 1.13.0 | `MGA_PC-0.9.3-beta.zip` | Local test build for both editions, pending in-game validation |
| KSP 1.12.5 Classic & Retooled 1.13.0 (CKAN) | Identifier: `MGAPC` | Starting with `0.9.2.2-beta` (synced from SpaceDock) |

`GameData/MGA_PC/Plugins/` ships three native `net472` assemblies (no `netstandard` dependencies): `MGA_PC.Core.dll`, `MGA_PC.KSP.dll` and `MGA_PC.KSP.zRetooled.dll`. Classic 1.12.5 skips `.zRetooled.dll` (requires `KSP 1.13.0`), while Retooled 1.13.0 selects it automatically.

Previous builds were tested in-game on Stock, OPM (end-to-end to Plock), JNSQ and RSS (including Earth-return trajectories). Other Kopernicus packs depend on their orbital and terrain data. **Patched conics only** — Principia is unsupported.

## Installation

### Via CKAN (KSP 1.12.5 Classic & Retooled 1.13.0)
Search for **`MGAPC`** in CKAN and install it normally (CKAN covers Retooled 1.13.0 starting with `0.9.2.2-beta`).

### Manual installation (Classic 1.12.5 & Retooled 1.13.0)
1. Back up your save and close the game.
2. On upgrade, move the previous `GameData/MGA_PC` folder out of the game first (keep any dumps/exports you want).
3. Extract `MGA_PC-0.9.3-beta.zip` into the game root so `GameData/MGA_PC/Plugins/` contains all three DLLs: `MGA_PC.Core.dll`, `MGA_PC.KSP.dll` and `MGA_PC.KSP.zRetooled.dll`.
4. Load your vessel and open MGA_PC from the toolbar. Plans and preferences are stored in the save. After restoring a quicksave (F5/F9), open **Fly**, click **Validate saved nodes** and check the map before burning.

## Quick start

1. **Plan** from a stable orbit with the throttle closed. Pick a destination orbiting the same parent and leave the window on Automatic. Try **Max flybys** set to **0** first for a direct transfer, then raise it up to **4**.
2. Choose an **Arrival objective** and set **Altitude (km)** (`0` uses the safe floor for **Low circular**, or the geometric-mean altitude between safe periapsis and SOI for **High circular**). Enable **Lunar braking** to check every eligible capture route. A saving above 1 m/s selects the best moon automatically. High circular schedules the transfer and final circularization burns as needed.
3. Click **Search routes**, then open **Inspect** to compare direct capture against available moons, periapsis margins and any warnings. Switching back to direct capture updates the burns, displayed total and ranking. Changing the objective or altitude resets the search to **Plan**.
4. **Apply** the chain and confirm any replacement. Eligible vessels briefly enter the lowest available on-rails warp rate above `1×` (`5×` in Stock/OPM, `10×` in RSS, or your pack’s lowest rate) while MGA_PC refits the sequence. Check the map before burning.
5. **Fly** the burns manually (or with MechJeb2 / SAS). **After entering or exiting an SOI, click Re-sync** to realign the remaining maneuvers with the new trajectory (lowering warp across SOI crossings reduces drift; remove expired past nodes before re-syncing).

## Timing and search limits

- Dates follow the active KSP calendar, including RSS with Kronometer. Durations use its day and year lengths. **Max flight (days)** accepts fractional days. Saved limits retain their original duration in seconds.
- **Automatic** adapts to the orbital periods of the selected bodies. Short, Standard and Long use 0.1875×, 0.75× and 2.25× that window. Older numeric windows remain custom widths in seconds.
- New searches default to a 10-second budget (10,000 ms). Existing settings are preserved. Lunar braking runs afterward, so the full search can take longer. You can cancel it.
- During steady warp the flight display refreshes expensive data three times per real second. Orbit, maneuver, selection and language changes trigger an earlier refresh.

## Language

English is the default. Switch to **Brazilian Portuguese (PT-BR)** under **Advanced / Diagnostics → Language**. Each save stores UI preferences for up to 32 vessels using a `systemKey` (KSP/Unity version and each body’s name, gravitational parameter and radius); updating the game or planet pack can reset the preference to English. Decimals accept either a dot or comma (omit thousands separators).

![MGA_PC UI in Brazilian Portuguese](docs/images/ptbr-v0921.png)

## Beta limitations

- **Patched-conic limit:** lunar braking requires one extra encounter. If the route exceeds the game limit or the plugin maximum of six, the route keeps direct capture and shows the required and available counts. Increase the game limit if possible or choose fewer flybys.
- **Final-approach sensitivity:** the final leg just before outer-body SOIs (such as Plock) is very sensitive to timing and warp drift. Avoid high time-warp directly across SOI boundaries and use **Re-sync** after transitions.
- **Exact arrival altitude:** target arrival orbits are currently enforced at an exact altitude (e.g., exact `150 km` at Plock), which is difficult to match literally in-game; relaxed tolerances are planned for v1.0.
- **Instantaneous burns & manual flight:** finite-burn length and timing errors can shift downstream encounters. With an operational, ignited engine, **Fly** warns if ejection will take more than 5% of the parking orbit period. The node time stays unchanged. Consider a TCM after escape.
- **Terrain bounds:** clearance checks use `pqsController.radiusMax` when available rather than sampling the ground track. Leave extra margin around small airless worlds.
- **Bounded search & CLI language:** the search is bounded and can miss better routes; `MGA_PC.Cli diff-dump` prints in Portuguese for now.

## CLI diagnostics

Save a dump from **Advanced / Diagnostics → Save dump** (stored under `GameData/MGA_PC/PluginData/dumps/`). Dumps record warp/packed state, rebuild generation, live-vs-rebuild orbital deltas and `flyby_refit` / `flyby_after` / `frame_check` log fields. From the source root, pass the dump directory containing all four JSON files to the .NET 8 CLI:

```sh
dotnet run --project MGA_PC.Cli -c Release -- diff-dump "$DUMP_DIR"
```

See [Troubleshooting](docs/TROUBLESHOOTING.md) for verdicts, recovery steps and what to attach to an issue.

## Building and packaging

```sh
# Unit tests (no game DLLs required)
dotnet test -c Release
python3 release/check_ui.py

# Classic 1.12.5 build
dotnet build MGA_PC.KSP -c Release -t:Rebuild -warnaserror -p:KSP_DIR="$KSP_CLASSIC"

# Retooled 1.13.0 variant (rename output to MGA_PC.KSP.zRetooled.dll when staging)
dotnet build MGA_PC.KSP -c Release -t:Rebuild -warnaserror -p:KSP_DIR="$KSP_RETOOLED" -p:MgaTarget=Retooled

# Build the multiversioned release zip and clean MPL-2.0 source archive
python3 release/package.py
```

See [Building](https://github.com/morthur007/MGA_PC/blob/main/docs/BUILDING.md), [Architecture](https://github.com/morthur007/MGA_PC/blob/main/docs/ARCHITECTURE.md) and [Performance](https://github.com/morthur007/MGA_PC/blob/main/docs/PERFORMANCE.md).

## License and source

MGA_PC is licensed under the [Mozilla Public License 2.0](LICENSE). Local packaging produces matching source as `MGA_PC-0.9.3-beta-source.zip`. See [third-party notices](THIRD_PARTY_NOTICES.md), [changelog](CHANGELOG.md) and the [contribution guide](https://github.com/morthur007/MGA_PC/blob/main/CONTRIBUTING.md). Report bugs and test reports on [GitHub Issues](https://github.com/morthur007/MGA_PC/issues) or in the [KSP Forum thread](https://forum.kerbalspaceprogram.com/topic/232384-1125-retooled-1130-mga_pc-v090-beta-in-game-multi-gravity-assist-planner-stock-opm/).