# Changelog

## [Unreleased]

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
