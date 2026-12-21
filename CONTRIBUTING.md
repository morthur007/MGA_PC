# Contributing to MGA_PC

Open an issue with a small reproducible case before changing search or flight behavior. Keep pull requests focused. Describe the expected result, what changed and how you verified it.

- Keep Core compatible with .NET Standard 2.0 (multi-targeted `netstandard2.0;net472` so KSP builds ship native `net472`) and C# 7.3, independent of the game and external packages. Use SI units, double precision and the existing coordinate conventions.
- Keep numerical I/O, diagnostics and serialization on `CultureInfo.InvariantCulture`. In `MgaLoc`, use the Portuguese source string as the key and its English translation as the value. Match placeholders in both languages.
- Keep the warmed Stage 1 evaluator allocation-free. For performance changes, report the runtime, worker count, seed settings, route quality and [measurement method](docs/PERFORMANCE.md).
- Run `dotnet test -c Release` and the [relevant build checks](docs/BUILDING.md). Add a regression for each fix. For UI changes, check both languages and include a screenshot.
- Keep game binaries, private saves and unreviewed logs out of commits. Include only the minimal sanitized inputs needed for reproduction.

Changes to covered files remain subject to [MPL-2.0](LICENSE).
