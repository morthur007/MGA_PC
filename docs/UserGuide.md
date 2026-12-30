[MGA_PC](../README.md) · [Português brasileiro](pt-BR/UserGuide.md)

# From the route list to capture

## Read the list

A sequence names bodies in encounter order. A gravity assist turns the vessel relative to the planet and can change its speed around the Sun. A repeated planet means a planned return. More encounters require more patches and more accurate flying.

Sort by total Δv to compare the full plan. Outbound cost excludes arrival. Duration and waiting time answer different questions. A lower total can mean decades in transit. Account separately for steering, finite burns and corrections. Review flagged encounters even when the total looks attractive.

## Keep control of the selection

Coverage counts sequences tried. Deepening and retries revisit candidates. The estimate concerns coverage and can change. Further refinement can continue after coverage finishes. Select a row to inspect a specific version. If another version wins, compare it before switching. Applying during the search stops further updates and uses your selection.

**Stop and keep results** freezes the search. **Cancel** discards the current search. Closing the window ends the active search. Changing the target or arrival objective can invalidate the list. Check altitude again after switching targets.

## Choose an arrival

Flyby leaves the vessel unbound. Elliptical capture leaves a later circularization to you. Low circular targets a parking orbit. High circular may need two burns, including final circularization. Check both times. Altitude is above the surface. A value of zero selects the automatic target.

When eligible, lunar braking changes the arrival geometry. Savings above 1 m/s can select a moon automatically. Compare the moon periapsis, aiming burn and final orbit with direct capture. Switching back updates the total. Check inclination and any incompatibility warning before applying.

## Fly and recover

Save before replacing nodes. The planner briefly uses orbital warp when needed to stabilize node creation. Wait until verification ends. A temporary zero-cost probe marked **do not execute** helps KSP reveal a patch. Leave its management to the plugin. A real flyby node may also have a tiny correction.

Before departure, resynchronize if the vessel orbit has drifted. Review the updated total. After a burn, check the next encounter in map view, compare actual and target periapsis, and review a trajectory correction maneuver (TCM). Check its epoch, direction and cost before insertion. If the next periapsis is unsafe, stop warping and recover the trajectory before continuing.

After F5/F9, a scene change or manual node edits, reopen Fly and verify the active vessel, plan and remaining nodes. Saved plans and preferences can be restored. Active workers do not resume. A stale plan may require a fresh search.
