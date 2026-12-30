# Changelog

## [1.0.0-rc.1] - Unreleased

- Progressive search with a fixed initial group and interleaved coverage, refinement, retries and deep space maneuvers. Keep results on stop or cancel the search.
- Configurable worker budget, deterministic work identities, pinned route versions and a timed search option.
- Ordered flybys, resonant returns and one optional maneuver before, inside or after a return in progressive search.
- Arrival inclination, lunar braking with arrival checks, high circular transfers and revised resynchronization.
- Encounter checks for zero-cost flybys, temporary zero-velocity probes and clearer warnings for incomplete chains.
- System calendar, scaled windows, flight-time entry in days and warnings for long departure burns.
- Classic, Retooled and Multi builds. This candidate requires final in-game checks. See the bilingual manuals for limits.


## [0.9.3-beta] - Unreleased

This candidate still requires in-game validation. The plugin supports KSP patched conics only.

### Changes

- Evaluate lunar braking on all eligible routes. Automatically select the best saving above 1 m/s, update totals and ranking when switching to direct capture, and report insufficient conic patch limits.
- Use the active KSP calendar for dates, durations and the maximum flight time in days. Keep saved limits in seconds. Scale search presets to the selected bodies and default new searches to 10 seconds before lunar evaluation.
- Limit expensive flight UI refreshes to three per real second during steady warp. Warn when the estimated ejection burn exceeds 5% of the parking orbit period.
- Add offline epoch regressions, shared assembly versioning and CI checks for tests and UI translations.

### Flight behavior to check

Short, Standard and Long search windows use 0.1875, 0.75 and 2.25 times the automatic window. Existing numeric widths and search budgets remain unchanged. High circular schedules the transfer and final circularization when required. Automatic warp uses the lowest available on-rails rate above 1× for eligible vessels.

### Pending in-game validation before release

- **Classic 1.12.5, Stock or JNSQ.** Load an older save. Check saved search limits, calendar dates, a direct route, two flybys, node edits, a TCM and quickload. Compare frame time and allocations with the window open and closed at high warp.
- **Retooled 1.13.0, OPM.** Compare lunar braking with direct capture at Jool, including a route outside the first three. Check the patch warning at limits 3 and 6, the ranked total, applied burns and final high circular orbit. Confirm that the selected plugin variant loads.
- **Retooled 1.13.0, RSS with Kronometer.** Compare displayed dates with the game clock, check day-based limits and window presets, verify the lowest available on-rails rate during application, and test the long-burn warning with and without an active engine.
- Check both UI languages and verify the packaged plugin loads in each edition using patched conics. Record results before tagging.

## [0.9.2.2-beta](https://github.com/morthur007/MGA_PC/releases/tag/v0.9.2.2-beta) - 2026-12-25

- Switched to a single multiversioned plugin archive (`MGA_PC-0.9.2.2-beta.zip`) for both KSP 1.12.5 Classic and KSP1 Retooled 1.13.0 using `KSPAssembly` / `KSPAssemblyVariant` and `KSPAssemblyDependency`.
- Shipped three `net472` assemblies in `GameData/MGA_PC/Plugins/`: `MGA_PC.Core.dll`, `MGA_PC.KSP.dll` and `MGA_PC.KSP.zRetooled.dll` (Classic 1.12.5 skips `.zRetooled.dll`; Retooled 1.13.0 selects it automatically).
- Updated `release/package.py` to build both variants with `-p:MgaTarget=Retooled`, verify the binaries differ, and package a unified `release/MGA_PC.version` (`1.12.5`–`1.13.0`). Kept `release/1.12.5.version` and `release/1.13.0.version` updated for existing installs.
- Refreshed `README.md` with the current screenshots (`*-v0921.png`), CKAN listing (`MGAPC`), updated build/install instructions, and current beta limitations.
- Updated `docs/BUILDING.md` and `docs/TROUBLESHOOTING.md` to match the single-package release flow and `v0.9.2.2-beta` links.

## [0.9.2.1-beta](https://github.com/morthur007/MGA_PC/releases/tag/v0.9.2.1-beta) - 2026-12-23

### Changed
- **KSP1-inspired UI redesign:** rebuilt the planning/flight window with dark slate buttons, recessed active tabs/controls, glowing status toggles, lime-green headers/readouts, collapsible `Advanced / Diagnostics` controls, and cleaner route comparison cards (keeping EN/PT-BR localization).

### Fixed
- **Flyby refit solver & downstream convergence:** replaced the single-shot Lambert refit (which only matched nominal SOI exit position while leaving exit velocity free) with an iterative solver targeting the next encounter directly, preventing large downstream periapsis blowups after ~30 km incoming residuals.
- **Invalid entry patch / duplicate node updates:** fixed parallel-array node handling so downstream `Flyby` nodes update cleanly in place (including while `packed=True`) without triggering `Patch de entrada inválido` or duplicating maneuvers.
- **Stale patched-conic reads:** stops reading predicted conic patches after the first `FINAL` patch to avoid consuming outdated KSP patches.
- **Timing-shift periapsis fallback:** when a refit burn at nominal time exceeds the Δv budget due to arrival delay, retries at the actual periapsis (reducing large timing-correction burns significantly in regression tests).
- **Lunar-brake (`MoonAim`) recovery:** re-solves `MoonAim` back to the planned periapsis when upstream residuals push it off nominal; recalculates capture with a warning if the return remains safe off-nominal, and warns to switch to direct capture if no safe lunar pass remains (without switching automatically).

### Improved
- **Reconcile diagnostics:** added `flyby_refit` (`converged`, `iters`, `nextDtS`, `nextDrM`, `nextDPeM`), `flyby_after`, and `frame_check` (`angleDeg`, `drM`) log entries to diagnose solver convergence and KSP reference-frame rotation across scene reloads.

### Known Limits (targeted for v1.0)
- **Final approach sensitivity:** the last stage just before Plock's SOI remains very sensitive to upstream timing/warp drift; avoid high time-warp across SOI crossings.
- **Exact arrival altitude:** arrival orbits are currently enforced at an exact target altitude (e.g., exact `150 km` at Plock), which is difficult to match literally in-game; relaxed tolerances are planned for v1.0.
- **UI layout polish:** the horizontal toggle pair above the sort tabs (`Lowest total Δv` / `Lowest trip Δv` / `Fastest`) overlaps visually; when the outer vertical scrollbar is active it slightly clips the right edge of controls, and a horizontal scrollbar appears at the bottom of the route results box.

## [0.9.2-beta](https://github.com/morthur007/MGA_PC/releases/tag/v0.9.2-beta) - 2026-12-21

### Fixed
- **Generic on-rails warp selection (`FlightSession.cs`, `WarpSession.cs`, `Workbench.cs`, `MgaLoc.cs`):** replaced the hardcoded `5×` check with dynamic selection of the lowest finite non-physics warp rate above `1×` (supporting Stock/OPM `5×`, RSS `10×`, and custom warp packs). Preserves safety checks, waits for two consecutive stable `packed=True` observations, guards imminent maneuvers (`max(120 s, 10 s × warpRate)`), restores `1×` afterward unless keep-warp is enabled, and updates UI labels/logs dynamically.
- **Cross-frame drift guard (`NodeChain.cs`, `FlightView.cs`, `LiveAdjustment.cs`):** preserved synchronous node insertion while verifying upstream trajectory stability between frames/nodes (1 mm departure position, `1e-6 m/s` departure velocity, 10 cm upstream periapsis/position, `1e-5 m/s` upstream velocity, 1 ms boundary timing, patch count, and node ownership). Stops cleanly and retains verified nodes instead of applying downstream maneuvers onto a drifted orbit.
- **Relative-time SOI crossing iteration (`CourseCorrection.cs`):** iterated Newton steps on elapsed arc time (`dt = crossingUT - epoch`) rather than absolute `UT`, fixing stalls caused by `double` timestamp precision at long mission epochs (e.g., RSS Earth return around `81.9M s`, where `10/40 → 40/40` nearby states converged within `0.1 mm`). Separated parent SOI-escape errors from secondary-body crossing errors, and stopped `NodeChain.Tick()` from reporting missing future encounters after an earlier aborted insertion.
- **Two-burn circular arrival (`MoonBrake`, `FlightPlan`, `LunarFlight`):** circular arrival objectives with `Pe_arrival < r_park` (hyperbolic, bound `Ap > r_park`, or bound `Ap < r_park`) or `Pe_arrival > r_park` now compute and schedule both the capture/apsis-setting burn and the final circularization burn (`UT2 = UT1 + π√(a_t³/μ)`), recalculate the final impulse from KSP's actual transfer patch, screen secondary moon encounters during the transfer, report interrupted transfers clearly, and verify final eccentricity `<= 1e-8` and radius within `max(0.1 m, 1e-9 × r_park)`.

### Improved
- **Generalized lunar-braking eligibility (`LunarPolicy.cs`):** supplemented the fixed mass-ratio filter (`μ_m / μ_p > 1e-4`) with a physics-based gravitational-leverage check (`Δv_turn >= max(100 m/s, 0.05 × v_orb)` at safe lunar periapsis with `SOI > 2 × pe`). Unlocks Ganymede and Callisto in RSS while keeping Stock Jool (`Laythe, Vall, Tylo`), OPM Jool (`Laythe, Vall, Tylo`), and OPM Plock (`Karen`) unchanged.
- **Read-only dump consistency (`FlightDump.cs`):** added `packed`, warp mode/index/multiplier, frame/physics time, `flightPlan.generationId`, `lastRebuild.orbit`, and live-vs-rebuild `ΔSMA`/`Δe`/phase drift fields to `02-plan.json` without triggering extra `UpdateFlightPlan()` calls.

### Verification
- `205/205` unit tests passing (`+14` regression tests covering RSS warp/escape/lunar eligibility and 2-burn circularization), `314` localization pairs / `298` UI references, `0 B` Stage 1 allocation, `-warnaserror` clean on both Classic 1.12.5 and Retooled 1.13.0, zero `netstandard` references.
- In-game validated on RSS (auto `10×`, multi-flyby chains, lunar braking, circularization, and Earth-return trajectories), OPM, and Stock.

## [0.9.1-beta](https://github.com/morthur007/MGA_PC/releases/tag/v0.9.1-beta) - 2026-12-21

### Fixed
- **Automatic flyby sequence prioritization (`DepthBudget.cs`):** alternated the original energy-based ordering with a dimensionless transfer-time-aware ordering (scaled by the origin body's circular orbital speed) without changing sequence budgets or orbital physics. Previously, massive outer-planet detours crowded out shorter inner-system chains in automatic mode (e.g., OPM Jool automatic replay improved from `4,507.7` to `4,125.2 m/s`, `-382.5 m/s`, recovering `Duna → Kerbin`, `Eve → Kerbin`, and `Duna → Eve` while keeping OPM Plock's `2,141.0 m/s` top route intact).
- **Arrival state isolation across retries and deleted previews:** cleared previous results/state on every `PlanningJob.Run()`, released unflown tracked previews after manual node deletion on KSP's map view (preserving post-ejection TCM recovery), matched saved plans with arrival apoapsis/parking/periapsis and capture-node presence, guarded stale grid/moon-failure notifications, and reset pending `Workbench` state. Added compact `[MGA_PC][ARRIVAL]` diagnostics and 6 new regression tests (191/191 passing).

## [0.9.0.1-beta](https://github.com/morthur007/MGA_PC/releases/tag/v0.9.0.1-beta) - 2026-12-21

### Fixed
- KSP 1.12.5 Classic startup failure (`missing dependencies : netstandard`). `MGA_PC.Core` now multi-targets `netstandard2.0;net472`, so both KSP 1.12.5 Classic and Retooled 1.13.0 packages ship native `net472` DLLs with no `netstandard` reference (`mscorlib`, `System`, and `System.Core` only).

## [0.9.0-beta](https://github.com/morthur007/MGA_PC/releases/tag/v0.9.0-beta) - 2026-12-20

### Added

- Parallel route search with automatic time windows, up to four gravity assists and optional deep-space maneuvers.
- Finite sphere-of-influence refinement, departure synchronization and closed-loop maneuver node placement.
- Separate trip and arrival costs, four arrival objectives and optional braking at a destination moon.
- Checks for secondary encounters, atmospheric clearance and reported terrain bounds.
- Plan, Inspect and Fly views with English and Brazilian Portuguese, saved vessel preferences and course correction previews.
- Flight plan exports, offline patch comparisons and per-depth search diagnostics.
- Separate builds for KSP 1.12.5 and KSP1 Retooled 1.13.0.
