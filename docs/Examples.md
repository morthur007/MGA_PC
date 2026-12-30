[MGA_PC](../README.md) · [Português brasileiro](pt-BR/Examples.md)

# Flights to try

## Stock, Kerbin to Duna

Save in a stable parking orbit. Compare the direct search in [First mission](QuickStart.md) with one allowing two flybys. Keep the same departure window and arrival objective. Compare wait, duration, outbound cost and capture separately. A direct route can still be preferable.

## OPM, Kerbin → Eve → Kerbin → Kerbin → Jool → Neidon

This flight was exported from a development build. At dump UT 14153.60 s the Kerbin orbit had a semi-major axis of 749944.56 m, eccentricity 0.0287477 and inclination 15°. The search allowed four flybys, extra seeds and DSM. The flight used a 2:1 Kerbin return, then a 0.45408 m/s DSM on the way to Jool. Thatmo assisted capture. The requested circular altitude at Neidon was 15000 km.

| Event | UT (s) | Planned Δv (m/s) |
|---|---:|---:|
| Departure | 13059193.26 | 1087.27525 |
| DSM | 57702239.69 | 0.45408 |
| Lunar targeting | 426448613.42 | 14.62796 |
| Capture | 431790908.64 | 212.59614 |
| Circularization | 431850160.72 | <0.001 |

The saved plan totals 1314.953475 m/s. The offline resynchronization regression reproduced 1314.953475 m/s to six decimals. To replay the exported geometry from source run `dotnet test -c Release --filter NeidonThatmoAfterReturn`. A fresh search from another orbit, calendar date or planet pack revision can produce a different result. This is an example, not a fuel budget.
