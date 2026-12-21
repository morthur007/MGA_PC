# Changelog

## [Unreleased]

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
