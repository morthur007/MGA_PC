# Architecture

## Progressive search in 1.0

See [Technical](Technical.md) for the progressive path. PlanningJob.Stream owns cancellation, snapshots and the initial work group. DynamicMix schedules bounded logical batches across a shared concurrency budget. DynamicBoard prepares views in the background. StreamingPanel checks the owner and pinned selection before swapping the prepared view. Timed and ordered searches retain the earlier entry point. Historical timings in PERFORMANCE.md predate this scheduler.


## Boundaries

| Project | Responsibility |
|---|---|
| MGA_PC.Core | Orbital mechanics, constrained search, refinement, transfers and flight plan data |
| MGA_PC.KSP | Unity snapshots, background planning, IMGUI, save integration and live maneuver nodes |
| MGA_PC.Cli | Offline searches, orbit checks, replay and dump comparisons |
| MGA_PC.Tests | Numerical tests, recorded regressions and game adapter simulations without Unity |

MGA_PC models KSP patched conics only. Principia is unsupported. Core uses double precision, SI units and right-handed vectors. A search time is an offset from a reference epoch. Absolute universal time (UT) is the reference epoch plus that offset. The game adapter handles the world-coordinate Y/Z exchange. A node’s radial, normal and prograde components belong to its incoming orbit patch. Do not treat them as inertial XYZ values.

The plugin reads game state on the main thread. Background jobs receive snapshots and a cancellation token. A result must still belong to the current search and vessel before the UI can adopt it.

## From a body hierarchy to a flight plan

**Family selection.** Hierarchy walks parent links to the lowest common ancestor. Its stages separate local escapes, the common family and local arrivals. The flight UI offers siblings under a common primary. Physical eligibility restricts intermediate assists while small bodies remain valid destinations.

**Time controls.** The flight UI uses the active KSP date formatter, including the calendar supplied by a planet pack or Kronometer. Dates retain the provider’s epoch. Durations use its day and year lengths. The maximum flight time is edited in days and stored in seconds. Legacy numeric window widths stay in seconds. New Short, Standard and Long presets multiply `Arrival.Window` by 0.1875, 0.75 and 2.25. Automatic uses the full value derived from the origin and destination periods and their synodic period.

**Stage 1 — global search.** DepthBudget ranks a bounded set of prefixes using circular transfer speeds and available gravitational turning. It interleaves depths, permits nonconsecutive visits and screens flight-time bounds. A high score can exclude a route, so this is a heuristic. The flight budget allows 32 sequences for up to two flybys, 38 for three and 44 for four. Timeouts and family size can reduce coverage. The default search budget is 10,000 ms. Saved budgets, including 5,000 ms, take precedence.

Each sequence has its own MgaProblem. Differential evolution and bounded Nelder–Mead evaluate Lambert legs with optional deep-space maneuvers. PrepareSearch allocates 128 slots per body for states and, for direct time vectors, 128 per leg for successful Lambert arcs. Entries must match exact time keys. Hash collisions cause recomputation. The warmed evaluator avoids heap allocation. Candidate pools, reports and later stages allocate separately.

**Stage 2 — finite spheres of influence.** TrajectoryRefiner runs Gate C on promising candidates. It iterates between local hyperbolas and transfer arcs at sphere-of-influence (SOI) boundaries. DepartureSync matches the parking orbit and departure epoch. The residual measures velocity mismatch in m/s. It cannot predict the final periapsis error by itself. The moon scanner screens orbital shells before checking crossings. A secondary encounter can trigger a local timing retry or a warning.

**Stage 3 — arrival.** With lunar braking enabled, PlanningJob evaluates every eligible capture plan in parallel before UI sorting. This cancellable step runs outside the search budget, so a search can take longer than 10 seconds. Options are sorted by savings for the selected arrival objective. A saving above 1 m/s selects the best moon via `FlightPlan.Choose`. Switching back to direct capture rebuilds the nodes and updates the card and ranking. Only moons of the destination can be intentional brakes. The mass, SOI clearance and escape-speed tests in LunarPolicy.Massive screen candidates. MoonBrake targets the near side of the lunar SOI, propagates through it and rejects unsafe or energy-increasing exits. A brake needs one encounter beyond the planned encounters. If this exceeds the smaller of six and the game’s conic patch limit, the UI reports the required and available counts. Multi-pass pump-down is disabled.

## Comparing arrival costs

Radii in Core are measured from the centre. Display altitude is radius minus body radius. For an ellipse with apsides x and y, speed at x is `sqrt(2 μ y / (x (x + y)))`. The capture burn changes the incoming periapsis speed to the required orbital speed.

- **Flyby** ends without capture. **Low circular** uses the selected safe radius for direct circular insertion.
- **Elliptical** prices insertion into a bound orbit. The direct and lunar comparison uses a common apoapsis. The lunar cost includes targeting plus any planetary capture burn. A ballistic capture can still require a targeting burn. The ellipse objective ends at capture. The separate matched-apsides comparison includes an apoapsis trim if the periapses differ.
- **High circular** schedules the transfer to the requested parking radius and the circularization at the opposite apsis. Low circular after lunar braking uses the same scheduling logic. A zero-cost final burn is omitted. The card includes the scheduled burns and the flight adapter verifies the arrival.

## Clearance model

PeriapsisSafety uses metres. R is mean radius, A is atmosphere depth, T is the reported maximum terrain radius (at least R) and M is the requested clearance above the atmosphere.

```text
ordinary buffer = max(5000, 0.001 R)
braking buffer  = max(10000, 0.01 R, 0.05 A)
minSafePeR      = max(R + A + max(buffer, M), T + buffer)
```

KspBodySnapshot reads pqsController.radiusMax when available. A missing terrain bound falls back to R. The ordinary planned altitude adds a 25 m reserve to the physical floor unless the requested clearance already covers it. The circular altitude selector caps altitude at 85% of the distance from the surface to the SOI. A body without a safe corridor cannot host that maneuver.

A recorded Plock approach in `examples/flight/20261220-144438-3792764Z` illustrates why the clearance check matters. Its nominal periapsis was only 189 m above mean radius. The actual patch matched within millimetres. The 15,000 km parking setting described the apoapsis of the capture ellipse. Agreement between two trajectories cannot establish safe terrain clearance.

## Applying and restoring a plan

When eligible, automatic warp requests the lowest available on-rails rate above 1×, waits for two packed observations, then refits the selected sequence against the frozen vessel orbit. Each node is inserted and verified synchronously. Prefix checks compare the same UT on overlapping patches with the same vessel orbit. Verification after later frames can expose drift. It does not establish retroactive mutation.

The next correction uses the game’s latest patch. The plugin checks secondary encounters and periapsis floors, targets the next leg and places capture at the actual periapsis. The burn start estimate does not shift the impulsive node. Warp returns to 1× unless the pilot chooses to keep the selected rate.

The flight UI warns when the estimated ejection burn exceeds 5% of the parking orbit period. It needs an operational, ignited engine. Expensive view updates run at 3 Hz in real time with invalidation on orbit, maneuver, selection and language changes. The flight controller runs independently.

MgaTheme copies styles from the active KSP skin and borrows its textures. MgaLoc supplies paired display strings. Diagnostics and persisted numeric data remain culture-invariant. FlightScenario stores vessel-linked plans, preferences and node signatures. Reload matches future nodes by time and signature rather than retaining Unity references. A change of system or vessel can invalidate the saved selection.

## Numerical tolerance audit

The following limits describe current behavior. No production threshold changed in this audit.

| Location | Current threshold | Recommendation |
|---|---|---|
| `CourseCorrection.Escape` and `LiveTarget.AimEncounter` | Absolute radial error below 0.0001 m at an SOI crossing | Evaluate a shared absolute floor plus a radius-dependent term for these two solvers. Validate small moons and RSS before adopting it. |
| `BallisticReplay` | Radial error below `max(0.001 m, 1e-12 × radius)` | Compare the scaling rule against the two live solvers. Its absolute floor is ten times looser and needs separate replay validation. |
| `SelectedRoute` | 64 machine epsilons times the larger absolute epoch for leg time bounds | Keep this in seconds. It accounts for rounding when subtracting large UT values. |
| `FrameAlignment` | 1e-6 times the live vector norm | Keep this relative check for frame alignment. |
| `NodeChain`, `UpdateDeparture`, `LiveAdjustment` | 0.0001 m/s for specific burn readbacks or projections | Keep velocity checks separate from distance thresholds. Other live readbacks have their own jitter allowances. |

`EpochTests` repeats a refinement, lunar brake and course correction with unchanged physical states at UT 0 and 1,000,000,000 s. One double step near the later epoch is about 0.12 microseconds. The tests allow 1 microsecond for relative timestamps and 1 millisecond for propagated lunar events after entry. The Δv bound of 0.0001 m/s matches the node readback scale.
