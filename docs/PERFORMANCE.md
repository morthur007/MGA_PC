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
