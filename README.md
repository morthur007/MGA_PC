# MGA_PC

**Plan gravity assists and build maneuver nodes in Kerbal Space Program.**

![Beta version](https://img.shields.io/badge/version-0.9.0.1--beta-167f99)
![Classic compatibility](https://img.shields.io/badge/KSP-1.12.5-345069)
![Retooled compatibility](https://img.shields.io/badge/Retooled-1.13.0-345069)
[![License](https://img.shields.io/badge/license-MPL--2.0-497e63)](LICENSE)

## Overview

MGA_PC searches for multi-gravity-assist trajectories from your vessel’s orbit. Its closed-loop node builder reads the patched conics KSP predicts after each maneuver and adjusts the next node to match the plan. It discovers bodies from the loaded system, so the same search works with stock bodies and planet packs such as Outer Planets Mod (OPM).

## Key features

- Compare direct transfers and routes with up to four flybys. A stratified search reserves work for deeper routes.
- Compare trip and arrival Δv separately. Choose a flyby, an elliptical capture, or a low or high circular orbit.
- Check for unwanted moon encounters along the way. At the destination, compare direct capture with a braking flyby of a large moon.
- Inspect altitude margins, flight time and burns. Apply one node or a chain and review the actual game patches for drift.
- Use the same compact IMGUI controls in Plan, Inspect and Fly. The built-in MgaTheme draws the interface without an external UI pack.

## Screenshots

**Plan** — Compare routes by transfer cost, arrival cost and duration.

![Plan tab with a selected route](docs/images/plan-tab.png)

**Inspect** — Review arrival options and the maneuver sequence.

![Inspect tab with the arrival comparison](docs/images/inspect-tab.png)

**Fly** — Check the next burn and the progress of the chain.

![Fly tab with upcoming maneuvers](docs/images/fly-tab.png)

## Compatibility and downloads

Choose **one** archive from [GitHub Releases](https://github.com/morthur007/MGA_PC/releases) for [v0.9.0.1-beta](https://github.com/morthur007/MGA_PC/releases/tag/v0.9.0.1-beta). Both builds use the same plugin folder.

| Game | Archive | Distribution |
|---|---|---|
| KSP 1.12.5 Classic | `MGA_PC-0.9.0.1-beta-KSP1.12.5.zip` | Primary SpaceDock and CKAN target |
| KSP1 Retooled 1.13.0 | `MGA_PC-0.9.0.1-beta-Retooled1.13.0.zip` | Separate manual download |

**Never mix the DLLs.** Stock and OPM have flight recordings from Retooled. Other Kopernicus packs depend on the orbital and terrain data they provide. Use KSP’s patched conics. Principia trajectories are unsupported.

## Installation

1. Back up your save and close the game.
2. On upgrade, move the previous `GameData/MGA_PC` folder outside the game first. Keep any exports and dumps you want.
3. Merge the archive’s `GameData` into the game root. Check that `GameData/MGA_PC/Plugins/` contains exactly one matching pair of `MGA_PC.Core.dll` and `MGA_PC.KSP.dll`.
4. Load your vessel and open MGA_PC from the toolbar. Plans and flight preferences are stored in the save. After restoring a quicksave (F5/F9), open **Fly**, click **Validate saved nodes** and check the map before making corrections.

## Quick start

1. **Plan** from a stable orbit with the throttle closed. Pick a destination orbiting the same parent. Leave the window on Automatic. The default is three legs (two flybys). Set **Max flybys** to **0** for a direct transfer first.
2. Choose an **Arrival objective**. Enable **Lunar braking** to check the top candidates.
3. Set **Altitude (km)** on **Plan** for circular objectives. **Low circular** sets periapsis altitude (0 uses the safe floor). **High circular** sets the parking altitude at apoapsis (0 uses the geometric mean of the safe periapsis and SOI radii, minus the body radius). **Adjusted** flags values clamped between the safe floor and 85% of the altitude at the SOI boundary. Changing the objective or altitude resets the search to **Plan**. Search, then **Inspect** the arrival cost, periapsis and moon warnings.
4. **Apply** the chain and confirm any replacement. Eligible vessels briefly enter 5× on-rails warp while MGA_PC refits the selected route. Verify the map before burning.
5. **Fly** the maneuvers yourself. Review the next burn and request a trajectory correction maneuver (TCM) if the projected encounter drifts.

## Language

English is the default. Select Brazilian Portuguese (PT-BR) under **Advanced / Diagnostics → Language**. Each save remembers UI preferences for up to 32 vessels. The matching key (`systemKey`) includes KSP and Unity versions and each body’s name, gravitational parameter and radius. A different key after a game or planet pack update can reset the UI to English. The plugin version alone does not change the key. Enter decimals with a dot or comma and omit thousands separators.

## Beta limitations

- The solver models instantaneous burns. Long burns, timing errors and changes in the vessel’s orbit can move later encounters. Automated burn execution and carrying errors into later nodes are planned Fly features.
- High circular includes an estimate for circularization after capture. The applied chain stops at the ellipse. Lunar braking can also end in an ellipse without a final capture burn.
- Four flybys and a braking moon can use the six-encounter budget. The game may expose fewer patches. A bounded search can miss better routes.
- Safety checks use `pqsController.radiusMax` when available. They do not sample terrain along the ground track. Choose extra altitude near small airless worlds, especially if a pack reports an uncertain terrain bound.

## CLI diagnostics

Save a dump from Advanced / Diagnostics under `GameData/MGA_PC/PluginData/dumps/`. The CLI currently prints `diff-dump` results in Portuguese. English output is planned after beta. From the source root, pass the directory containing all four JSON files to the .NET 8 CLI.

```sh
dotnet run --project MGA_PC.Cli -c Release -- diff-dump "$DUMP_DIR"
```

See [Troubleshooting](docs/TROUBLESHOOTING.md) for verdicts, recovery steps and what to include in a GitHub issue.

## Building and packaging

```sh
dotnet test -c Release
dotnet build MGA_PC.KSP -c Release -t:Rebuild -p:KSP_DIR="$GAME_ROOT"
```

The solution runs without game DLLs. The plugin build needs your matching installation. See [Building](https://github.com/morthur007/MGA_PC/blob/v0.9.0.1-beta/docs/BUILDING.md), [Architecture](https://github.com/morthur007/MGA_PC/blob/v0.9.0.1-beta/docs/ARCHITECTURE.md) and [Performance](https://github.com/morthur007/MGA_PC/blob/v0.9.0.1-beta/docs/PERFORMANCE.md).

## License and source

MGA_PC is released under the [Mozilla Public License 2.0](LICENSE). Matching source is distributed as `MGA_PC-0.9.0.1-beta-source.zip`. See [third-party notices](THIRD_PARTY_NOTICES.md), the [changelog](CHANGELOG.md) and [contribution guide](https://github.com/morthur007/MGA_PC/blob/v0.9.0.1-beta/CONTRIBUTING.md). Use [GitHub Issues](https://github.com/morthur007/MGA_PC/issues) to report problems.
