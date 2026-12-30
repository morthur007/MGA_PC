[MGA_PC](../README.md) · [Português brasileiro](pt-BR/Compatibility.md)

# Compatibility

| Environment | Evidence for this candidate |
|---|---|
| Classic 1.12.5 and Retooled 1.13.0 | Separate net472 builds checked against local game assemblies. Final loader checks in both games remain pending. |
| Stock and Outer Planets Mod (OPM) | Earlier progressive builds flown by the developer. Automated trajectory regressions include Laythe, Karen and Thatmo. Final RC flight checks pending. |
| JNSQ and RSS | Older builds flown. Repeat on this candidate before relying on it. |
| KSRSS and other packs | Generic catalog support only. Check atmosphere, terrain, calendar and sphere of influence data. |
| Principia | Unsupported. The mod relies on KSP patched conics. |

Multi contains the shared core and two flight assemblies. Classic uses the 1.12 dependency. Retooled selects the 1.13 variant. Do not combine archives. Check KSP.log and the toolbar for a single active plugin. If loading fails, keep the log and try the matching single-version ZIP on a clean copy.

Planning assumes compatible origin and destination orbits around a shared parent. No automatic piloting or rendezvous with moving vessels is included.
