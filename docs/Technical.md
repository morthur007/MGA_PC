[MGA_PC](../README.md) · [Português brasileiro](pt-BR/Technical.md)

# How a solution reaches the map

The Core works on a snapshot of the body hierarchy and orbital states. It evaluates transfers, flyby geometry and departure from the parking orbit. Point-model candidates are refined using finite spheres of influence (SOI). A trajectory may fail after initial optimization if a passage is unsafe, a return cannot close or a moon interferes.

Progressive search starts with conventional routes and an initial group of resonant sequences. Subsequent work interleaves coverage, deeper optimization, recovery and DSM attempts. A single worker budget serves all queues. When queues have work, their target task ratio is 4:2:1:1. Per-task costs vary. A sequence has a stable identity separate from the version of its trajectory. Eligible improvements pass arrival evaluation and replay checks before publication.

A 1:1 or 2:1 return has two distinct encounters with the same body. An internal DSM splits the return into a propagated first arc and a targeted second arc. The branch and timing travel with the plan. The maneuver cost enters the total. Search effort and the number of sequences covered do not certify global optimality.

When applying, the plugin reads KSP patches after each node. Flyby corrections can be very small. Missing encounters may trigger temporary probes. The actual encounter must be confirmed before capture. Instantaneous impulses, orbital precision and finite thrust limit agreement in flight. See the [examples](Examples.md).
