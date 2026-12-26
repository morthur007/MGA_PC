# Building MGA_PC

Run commands from the repository root. Use the .NET 8 SDK and restore access to NuGet or an existing package cache. The solution contains Core, CLI and Tests. Neither Unity nor the game is required for those projects.

## Build and test

```sh
dotnet build MGA_PC.Core -c Release
dotnet build -c Release
dotnet test -c Release
python3 release/check_ui.py
sh benchmarks/check-theme.sh
```

The UI checks cover string references and theme ownership. Verify clipping, input and save restoration in the actual game. See [Performance](PERFORMANCE.md) for the allocation probe.

If VSTest cannot open a local socket, set `NUNIT_DLL` to the full path of NUnit 3.14.0’s `lib/netstandard2.0/nunit.framework.dll` and run the included in-process runner. The SDK and required platform packages must already be available.

```sh
dotnet test -c Release -p:NUnitLocal="$NUNIT_DLL"
```

Check the final NUnit count and the process exit code. Run from a clean checkout when changing fixtures so stale copies cannot satisfy a test.

## Build a game plugin

MGA_PC.KSP targets .NET Framework 4.7.2 and C# 7.3. Set `KSP_CLASSIC` and `KSP_RETOOLED` to separate game roots. The project only reads their managed assemblies. Use a new output directory for each target.

```sh
dotnet build MGA_PC.KSP -c Release -t:Rebuild -warnaserror -p:KSP_DIR="$KSP_CLASSIC" -p:OutputPath="$PWD/dist/classic/"
dotnet build MGA_PC.KSP -c Release -t:Rebuild -warnaserror -p:MgaTarget=Retooled -p:KSP_DIR="$KSP_RETOOLED" -p:OutputPath="$PWD/dist/retooled/"
```

An explicit `KSP_ROOT` takes precedence over `KSP_DIR`. Clear conflicting environment values. By default the build looks under `KSP_x64_Data/Managed`. Use `-p:Managed="$MANAGED_DIR"` for a different layout. The directory must include Assembly-CSharp and the matching Unity modules listed in the project file. The build uses Microsoft.NETFramework.ReferenceAssemblies unless FrameworkPathOverride supplies the targeting assemblies.

## Package a release

The current candidate is `0.9.3-beta` (unreleased). In-game checks remain open in [the changelog](../CHANGELOG.md). The offline CI job runs the solution tests and the UTF-8 UI check without game DLLs.

Edit `Version` in the root `Directory.Build.props` to set the release version. MSBuild derives the Core and KSP assembly and file versions (`0.9.3.0`) and the three numeric components used by the Classic and Retooled loader attributes. The informational version and archive names retain the beta suffix.

Keep the numeric `VERSION` object in all three feeds synchronized, including integer `BUILD` (zero for this beta). Preserve each feed’s game compatibility range. The packager validates these fields and the current release references in the documentation before building. The README badge and both archive names must match the candidate. Historical CKAN references keep their original version.

Check URLs, commit reviewed changes and run the packager with a clean tree. Set both game paths in the environment. Remove any inherited Managed override so each build resolves its own game assemblies.

```sh
export KSP_CLASSIC KSP_RETOOLED
python3 release/package.py
```

The script needs Python 3 and Git. It builds with warnings as errors, checks the extracted release contents and validates the source checkout. By default it writes ZIPs beside the checkout. Set `MGA_RELEASE_OUT` to use a separate output directory. The source archive includes Git history. Review commit identities, deleted files and sample recordings before distribution.

The local outputs are `MGA_PC-0.9.3-beta.zip` (one plugin archive for both editions) and `MGA_PC-0.9.3-beta-source.zip` (source checkout). The game archive uses `release/MGA_PC.version`. The two older URLs in `release/1.12.5.version` and `release/1.13.0.version` remain available to existing installs. Packaging does not tag, push or publish anything.
