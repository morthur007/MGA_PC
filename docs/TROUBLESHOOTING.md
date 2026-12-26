# Troubleshooting

## The plugin does not load

Confirm the game build and check KSP.log for assembly errors. Move any old MGA_PC installation out of GameData. Reinstall the pair of DLLs from **one** archive. The Classic and Retooled packages have identical filenames but reference different game assemblies. Check for accidental nesting under GameData/GameData.

## No route or unexpected cost

Start with a direct route between bodies orbiting the same parent. Check the departure orbit, safety margin and arrival objective. Try Automatic timing or a wider window. A high circular estimate includes the transfer after capture. An elliptical estimate stops at capture. See [Architecture](https://github.com/morthur007/MGA_PC/blob/v0.9.2.2-beta/docs/ARCHITECTURE.md) for the comparison.

In KSP.log, find the matching `[MGA_PC][PERF]` line. Check cancellation and error flags before reading `byDepth`. For example, `1/5/16/16` means one direct sequence and five, sixteen and sixteen sequences at depths one through three completed their first candidate pool. See the [field reference](https://github.com/morthur007/MGA_PC/blob/v0.9.2.2-beta/docs/PERFORMANCE.md).

## Applying a route stops

- **InvalidInput seed.** The selected route must still fit the current orbit and time window. Look for `selectedRefit`, the route, `seed.` field, received value and expected condition. Try another route or replan from the current orbit.
- **Moon conflict or low periapsis.** Check the body and encounter time. Use direct capture if the braking corridor is obstructed. For intermediate conflicts choose another route. Increase the margin if terrain data are uncertain.
- **Missing encounter.** Check the game patch limit and any unplanned moon crossing before the missing maneuver. Inspect the remaining map nodes before retrying.
- **After reload.** Confirm restored nodes belong to the active vessel. Review any external or edited nodes instead of assuming they are safe to replace.
- **Past ejection.** If you missed the burn and are still in the parking orbit, replan. If you executed it, check the next encounter in Fly and request a TCM. Review the proposed time, cost and budget before confirming. A spent node alone does not prove that a burn succeeded.

The local `[MGA_PC][UX]` events show the action sequence. Match `ui_search_start`, `ui_route_selected` and `ui_apply_clicked` to `ui_apply_ok` or `ui_apply_failed`. Include the route and reason fields when present. Opening the replacement dialog and confirming replacement are separate actions.

## Compare a recorded flight

The CLI currently reports `diff-dump` results in Portuguese. English output is planned after beta.

Choose **Save dump** in Advanced / Diagnostics. A complete folder in `GameData/MGA_PC/PluginData/dumps/` contains the following files.

| File | Contents |
|---|---|
| 01-state.json | Vessel, system and epoch |
| 02-plan.json | Planned burns and boundary states |
| 03-ksp-nodes.json | Game maneuver nodes and burn vectors |
| 04-ksp-patches.json | Predicted orbit segments and transitions |

Run the CLI on a single folder. This example uses a recorded test case.

```sh
dotnet run --project MGA_PC.Cli -c Release -- diff-dump examples/flight/20261220-054133-9986960Z
```

Read `dtS` in seconds, `drM` in metres and `dvMps` in metres per second. Compare positions at the same time. A timing difference can otherwise look like a large position error. Check both actual altitude and the safety floor, even for a small periapsis error.

The CLI retains its original diagnostic tokens for compatibility. Exit 0 means the destination passed the recorded checks. Exit 1 indicates divergence, a safety failure or an input error. Exit 2 means the chain is incomplete. An intermediate deviation corrected by a later node can coexist with a successful final verdict.

## Reporting a problem

Open a GitHub issue with the exact game and plugin versions, planet pack, departure orbit, arrival settings, actions and first unexpected result. Attach the relevant log lines and comparison summary. Include all four files from the same timestamp if necessary. Remove personal paths, vessel identifiers and private save data before sharing. Do not upload game assemblies.
