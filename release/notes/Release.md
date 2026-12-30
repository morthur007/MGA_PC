# MGA_PC 1.0.0-rc.1 • GitHub Releases draft

**Pre-release for flight validation** · Classic 1.12.5 and Retooled 1.13.0

Start a search from your current orbit, inspect a route as soon as it appears, and keep flying with the version you chose. If the same sequence improves, you can review the new arrival cost and decide whether to switch.

## Changes since the 0.9.2.x public builds

- Progressive search shares CPU time between new routes, deeper searches, retries and optional deep space maneuvers. You can stop and keep results or use a timed search.
- Try an ordered set of flybys or let the planner explore repeated planetary encounters. Progressive search supports a maneuver before, inside or after a resonant return.
- Compare direct and lunar capture, choose an arrival inclination, and check the next periapsis after a correction.
- The planner checks the game's predicted encounters while creating nodes. You can resynchronize a departure before the first burn.
- Flight-time entry uses calendar days. Search settings include CPU presets and a custom thread count.

## Install and test

Back up your saves. Install one ZIP. Multi includes both loaders. For a single game version choose the matching Classic or Retooled package. Compare the archive with SHA256SUMS.txt. See README.md or README.pt-BR.md in GameData/MGA_PC for the first flight and support instructions.

This candidate is for patched conics. Principia is unsupported. Long searches can take several minutes. Inspect all nodes before burning, especially after a reload or an imprecise departure. The example in the guide is one OPM flight under specific conditions.
