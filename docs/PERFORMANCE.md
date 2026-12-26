# Measuring search performance

## Reproduce the workload

Run from the source root with the .NET 8 SDK. The second command also requires external Mono with .NET Framework 4.7.2 support.

```sh
dotnet run -c Release --project benchmarks/Flight -- 8 Moho Jool
dotnet build -c Release benchmarks/Flight -p:Legacy=true
mono benchmarks/Flight/bin/Release/net472/Flight.exe 8 Moho Jool
```

The first argument is a worker limit. Use `1,8` to compare limits. Targets come from the recorded system. Set `MGA_SNAPSHOT` to another compatible state export or use `OuterA` and `OuterB` for synthetic giants. The harness also accepts `MGA_FLY`, `MGA_KM` and `MGA_MS` for flyby count, parking altitude in km and search deadline in ms.

The default comparison uses the stock flight snapshot, three flybys, automatic timing, a 120 s earliest departure offset, 10 km clearance, high parking at the automatic radius, seeds 42–45 and no deep-space maneuvers. The 120,000 ms deadline allows the bounded search to finish. The reported net cost includes estimated parking and the best positive lunar saving considered. The pilot chooses whether to apply a lunar route.

## Reference observations

Single Release runs of the beta harness, eight workers, .NET SDK 8.0.134 and external Mono 6.12.0.199. The first target includes warm-up. Times vary with scheduling, hardware and runtime. These are separate processes, outside Unity.

| Runtime | Target | Wall ms | Evaluations | byDepth | Net m/s | Hot-loop bytes |
|---|---|---:|---:|---|---:|---:|
| .NET 8 CoreCLR | Moho | 1,002.62 | 542,913 | 1/5/16/16 | 3,243.25 | 0 |
| .NET 8 CoreCLR | Jool | 1,410.08 | 527,155 | 1/5/16/16 | 1,763.84 | 0 |
| External Mono | Moho | 1,137.26 | 542,800 | 1/5/16/16 | 3,243.25 | 0 |
| External Mono | Jool | 1,788.09 | 527,150 | 1/5/16/16 | 1,763.84 | 0 |

For each result the harness prepares a problem, warms it with 256 calls and measures 2,048 evaluations with varying departure times using the current thread’s allocation counter. It throws on a nonzero delta. This measurement excludes search setup, population management, refinement, UI and game allocations.

**In-game Retooled 1.13.0.** A reported eight-worker OPM search to Plock with four flybys took about 4.34–4.53 s and reached `byDepth=1/8/12/12/11`. This is a separate flight observation with a different system and workload. The timings are not a prediction for another installation.

## Reading the performance log

The plugin writes one `[MGA_PC][PERF]` line per completed search. Numeric fields use invariant decimal points.

| Fields | Meaning |
|---|---|
| target, maxFlybys, workers | Escaped destination name, requested depth and worker limit |
| seq | Family preparation, sequence generation and screening in ms |
| m1, m2 | Accumulated worker intervals in ms for optimization and remaining sequence work, including refinement |
| m3, moon | Result construction and polishing in ms, with the lunar subset also shown separately |
| total, dispatchMs | Job wall time in ms and elapsed time outside that job up to UI dispatch |
| seqs, pruned | Finished non-pruned sequences over generated attempts, and rejected attempts |
| evals, routes, moonCandidates | Objective calls, returned routes and eligible moons counted across polished results |
| depth, byDepth | Deepest completed first candidate pool and sequence counts from zero flybys upward |
| cancelled, error | Completion flags. Check these before comparing runs. |

Worker intervals overlap. Do not sum them with total or add moon to m3. A nonzero byDepth entry shows work at that depth, not necessarily a feasible route. The harness adds refit, residual, allocBytes, direct, net, moonName and route. Refitting the selected result is timed separately.

## Automatic Kerbin to Jool profile at d5f9c10

**Decision** - Close the investigation. The measurements do not support a 15% reduction in total time with identical results. No change to search, scheduling or flight plans was tested or shipped.

A temporary instrumented Release build used Retooled's Mono outside Unity and the physical inputs from `examples/snapshot-1.13.0-cd63866d342646da9f7558c489f81f9d.json`. PlanningJob used eight workers, three flybys, automatic launch window, flight budget and margins, 120 s lead, capture at 15,000 km altitude, six patches, seeds 42-45, no DSM and a 10 s deadline. Each run completed 38 sequences, 528,685 evaluations and 29 routes in the same pre-polish order. All 87 eligible pairs ran. This does not establish the cause of a historical 4 s to 9 s change in game.

One warm-up excluded. Times in ms. FIFO columns replay each run's measured pair costs on eight initially free workers, assigning the next task to the earliest available worker. The route model groups three consecutive moons. The pair model uses the same route and moon order. Both omit shared setup, reduction, queue overhead and contention changes. The actual runtime uses Parallel.For.

| Run | seq | m1 | m2 | m3 | moon | total | FIFO routes | FIFO pairs | Pair work / 8 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 0.46 | 18664.76 | 14379.40 | 1151.48 | 1150.08 | 5615.00 | 991.67 | 1002.85 | 914.21 |
| 2 | 0.53 | 18074.16 | 14059.63 | 1141.41 | 1140.56 | 5481.62 | 1027.14 | 903.46 | 889.98 |
| 3 | 0.51 | 17643.08 | 14142.71 | 1063.51 | 1062.86 | 5362.80 | 1051.15 | 934.13 | 887.51 |
| 4 | 0.74 | 19434.08 | 14904.54 | 1485.03 | 1484.23 | 6134.66 | 1442.28 | 1227.88 | 1176.01 |
| 5 | 0.95 | 20265.34 | 15295.13 | 1045.06 | 1043.82 | 5828.05 | 1119.04 | 933.21 | 889.05 |
| 6 | 0.50 | 18517.72 | 14340.39 | 1107.90 | 1106.54 | 5537.40 | 1100.04 | 940.25 | 865.10 |
| 7 | 0.63 | 17948.27 | 13920.42 | 1082.50 | 1081.82 | 5384.63 | 1077.25 | 923.58 | 891.57 |

### MoonBrake.Solve

Median worker ms per pair. Route sums are medians of per-run sums. Each timer covers the eligible moon loop body, including failed attempts. Shared route setup is excluded.

| Route | Laythe | Vall | Tylo | Route sum |
|---|---:|---:|---:|---:|
| Kerbin -> Duna -> Kerbin -> Jool | 71.47 | 36.64 | 111.34 | 216.88 |
| Kerbin -> Duna -> Eve -> Jool | 48.52 | 84.72 | 48.45 | 190.91 |
| Kerbin -> Jool | 50.04 | 154.61 | 177.39 | 405.99 |
| Kerbin -> Eve -> Jool | 29.96 | 107.37 | 111.17 | 247.88 |
| Kerbin -> Duna -> Eve -> Kerbin -> Jool | 98.53 | 56.61 | 37.82 | 194.90 |
| Kerbin -> Duna -> Jool | 62.02 | 459.99 | 36.17 | 565.87 |
| Kerbin -> Eve -> Duna -> Kerbin -> Jool | 47.32 | 77.23 | 89.17 | 204.19 |
| Kerbin -> Eve -> Duna -> Eve -> Jool | 46.33 | 76.94 | 116.99 | 244.90 |
| Kerbin -> Eve -> Kerbin -> Jool | 69.23 | 46.24 | 73.79 | 202.00 |
| Kerbin -> Duna -> Eve -> Duna -> Jool | 67.63 | 41.05 | 41.82 | 144.62 |
| Kerbin -> Eve -> Kerbin -> Duna -> Jool | 63.00 | 111.04 | 132.48 | 305.90 |
| Kerbin -> Eve -> Kerbin -> Eve -> Jool | 150.39 | 47.54 | 42.51 | 242.46 |
| Kerbin -> Eve -> Eeloo -> Jool | 65.39 | 41.23 | 148.17 | 263.47 |
| Kerbin -> Dres -> Kerbin -> Jool | 89.77 | 120.29 | 115.18 | 334.36 |
| Kerbin -> Duna -> Kerbin -> Duna -> Jool | 122.89 | 37.12 | 80.76 | 228.73 |
| Kerbin -> Duna -> Eeloo -> Jool | 32.79 | 70.61 | 46.33 | 151.24 |
| Kerbin -> Eeloo -> Dres -> Jool | 50.05 | 40.96 | 86.82 | 183.41 |
| Kerbin -> Duna -> Kerbin -> Eve -> Jool | 94.40 | 100.39 | 140.49 | 331.85 |
| Kerbin -> Dres -> Eeloo -> Jool | 44.52 | 133.53 | 97.46 | 281.23 |
| Kerbin -> Dres -> Duna -> Dres -> Jool | 46.11 | 110.27 | 95.83 | 239.31 |
| Kerbin -> Dres -> Eve -> Jool | 72.15 | 83.16 | 111.33 | 293.37 |
| Kerbin -> Eve -> Duna -> Jool | 115.57 | 292.87 | 149.55 | 549.19 |
| Kerbin -> Dres -> Jool | 84.03 | 101.42 | 54.03 | 237.41 |
| Kerbin -> Moho -> Eve -> Jool | 72.17 | 200.21 | 30.14 | 294.38 |
| Kerbin -> Dres -> Duna -> Jool | 92.56 | 98.95 | 49.62 | 230.01 |
| Kerbin -> Duna -> Eeloo -> Dres -> Jool | 61.71 | 60.30 | 62.72 | 197.57 |
| Kerbin -> Moho -> Kerbin -> Jool | 28.21 | 29.09 | 29.43 | 86.74 |
| Kerbin -> Eve -> Dres -> Jool | 38.97 | 39.93 | 63.39 | 153.69 |
| Kerbin -> Moho -> Jool | 59.12 | 66.39 | 38.73 | 170.61 |

Median total time was 5,537.40 ms, including 1,106.54 ms of lunar work. LunarPolicy.Find occupied 67.75% of summed pair intervals. There were 49,451 calls and 885,694 relative samples. The existing center cache reused 48,653 initial arcs, leaving 344,557 Lambert calls. An independent pass counted 2,401 repeated (time, q, angle) trials out of 65,535 within pairs. An improved incumbent or changed cache state can change the cost of a repeated trial.

### Mono worker costs

- **m1** - Three additional timed runs after warm-up put Nelder-Mead at about 59% of optimization. Across optimization and refinement, uncached state and transfer calls took time equivalent to about 30% and 24% of m1 respectively. These measurements overlap with Nelder-Mead. The inner timers add overhead.
- **m2** - Initial refinements took 59.6%, shifted refinements after moon encounters 32.7% and lunar checks 7.2%. DepartureSync took 21.7% within m2, already included in refinement. The initial 128-cell grid accounted for about 8% of m2. Precision retries have distinct convergence rules.
- **Memory** - Mono returned zero for per-thread allocated bytes even with instrumented allocations. Generation-zero collection counts rose by 17-27 before lunar work and 0-1 during lunar work per measured run. Counts cannot determine pause duration, allocation sites or a gain from pooling.

### Estimated savings as a fraction of total wall time

These are screening estimates. For worker costs the model assumes equal cost per call, proportional wall-time savings and free lookups. Exact duplicate counts came from separate instrumented passes. Record keys were scoped to a sequence for state, transfer and departure, and to a pair for moon samples. No numerical tolerance was used to merge inputs.

| Candidate | Estimate | Basis |
|---|---:|---|
| Schedule by pair | 2.85% | Median FIFO difference divided by each run's total, range -0.20% to 3.49%. Even ideal packing versus measured moon time gives a median 4.20% at fixed costs. |
| Reuse lunar samples | ~1.5% | 135,541 repeated moon epochs and 62,698 repeated ship offsets within individual Find calls. Assume equal propagation costs and apply the mean repeat fraction to Find time. |
| Reuse trial geometry | ~0.7% | 3.66% duplicate trials times the lunar share. Overlaps sample reuse. |
| Larger exact caches in m1 | ~0.6% | After existing caches, 52,361 repeated state misses of 1,962,231 and 31,189 repeated leg misses of 1,599,247. |
| Reuse departure solves | ~1.7% | 16,304 repeated inputs in 73,482 calls, including phase mode in the key. |
| Precompute departure grid trigonometry | below ~2.8% in this model | Removing the whole grid would save about 8% of m2. Arithmetic and cancellation checks would remain. Overlaps departure reuse. |

The estimates overlap and exclude cache and coordination costs. None supports proceeding at the required threshold of about 831 ms. Any future experiment must compare the complete route order, all brake options and selections, node times and vectors, and winning seeds before accepting a speedup.
