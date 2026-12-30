# Third-party notices

MGA_PC is an independent C# implementation distributed under [MPL-2.0](LICENSE). See [Mozilla’s canonical license text](https://www.mozilla.org/en-US/MPL/2.0/).

## Mathematical references and provenance

The Lambert solver follows D. Izzo, [Revisiting Lambert’s problem](https://doi.org/10.1007/s10569-014-9587-y). The propagators use Kepler’s equation, Lagrange coefficients, universal variables and Stumpff functions. Gravity assists use two-body hyperbolic geometry.

ESA PyKEP/kep3 v3.1.0, revision `631c6ed33866e3df19f42b4609635349deafb6e0`, is a reference for comparison. The original implementation did not check out or verify that revision, run PyKEP or port its source. The single deep-space maneuver model combines propagation and Lambert targeting independently. Numerical reference cases are recorded in the tests.

## Build and test dependencies

Core uses standard .NET platform references. The CLI and tests use System.Text.Json. NUnit, NUnit3TestAdapter and Microsoft.NET.Test.Sdk are test dependencies. Microsoft.NETFramework.ReferenceAssemblies supplies build-time references when needed.

The plugin references the local game and Unity assemblies. Release archives contain no game DLLs, game artwork or third-party solver binaries. The icon and controls are generated in code. The examples contain synthetic data and selected numerical flight exports from KSP1 Retooled.

## Release candidate scope

The numerical regression fixtures and comparison runners stay in the source tree. The installable packages use the game's own managed assemblies at runtime. No PyKEP or kep3 library, planet pack, third-party texture or test runner is shipped. Names of games, systems and mods identify the software used in development and remain the property of their respective owners.
