[MGA_PC](../README.md) · [Português brasileiro](pt-BR/Troubleshooting.md)

# Troubleshooting

| Symptom | What to check |
|---|---|
| No vessel or Apply unavailable | Enter flight, select the correct craft, check patched conics and wait for its orbit to load. Tracking Station is for planning. |
| No solution yet | Check the time window, maximum flight, selected bodies, atmosphere margin and capture altitude. Try automatic values and a direct route. |
| The list changes while inspecting | A pinned version stays selected. Review the improvement before switching. |
| A return or lunar approach cannot be fitted | Save a dump. Before departure try resynchronizing. If it still fails, search from the current orbit or explicitly compare direct capture. |
| Encounter missing or incomplete chain | Stop warp. Check the encounter limit and projected patches. More patches cannot fix a real miss. Never fly an unverified capture. |
| Unsafe periapsis after a burn | Review the next TCM and downstream encounters. Reload a safe save if recovery is too costly. |
| Nodes were edited or removed | Check manual nodes first. Confirm replacement only after reviewing the affected chain. |
| Wrong date or slow UI | Check the installed calendar, reduce search threads and test with fewer flybys. |

For a reproducible report include a save before applying, game and mod versions, time, target, orbit, arrival settings, sequence and selected version. Export a dump from diagnostics. Look in GameData/MGA_PC/PluginData/dumps and the game root for KSP.log. Retain original files and share redacted copies.
