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
dotnet build MGA_PC.KSP -c Release -t:Rebuild -p:KSP_DIR="$KSP_CLASSIC" -p:OutputPath="$PWD/dist/classic/"
dotnet build MGA_PC.KSP -c Release -t:Rebuild -p:KSP_DIR="$KSP_RETOOLED" -p:OutputPath="$PWD/dist/retooled/"
```

An explicit `KSP_ROOT` takes precedence over `KSP_DIR`. Clear conflicting environment values. By default the build looks under `KSP_x64_Data/Managed`. Use `-p:Managed="$MANAGED_DIR"` for a different layout. The directory must include Assembly-CSharp and the matching Unity modules listed in the project file. The build uses Microsoft.NETFramework.ReferenceAssemblies unless FrameworkPathOverride supplies the targeting assemblies.

## Package a release

Tag the reviewed release commit `v0.9.0.1-beta`. Both feeds in `release/` point to `morthur007/MGA_PC`. Keep KSP-AVC `VERSION` numeric with integer `MAJOR`, `MINOR`, `PATCH` and `BUILD` (0.9.0.1). Keep `ALLOW_PRE_RELEASE` true. The beta suffix belongs in the tag, informational version and archive names.

Check URLs, commit reviewed changes and run the packager with a clean tree. Set both game paths in the environment. Remove any inherited Managed override so each build resolves its own game assemblies.

```sh
export KSP_CLASSIC KSP_RETOOLED
python3 release/package.py
```

The script needs Python 3 and Git. It builds with warnings as errors, checks the extracted release contents and validates the source checkout. By default it writes ZIPs beside the checkout. Set `MGA_RELEASE_OUT` to use a separate output directory. The source archive includes Git history. Review commit identities, deleted files and sample recordings before distribution.

Publish both plugin archives and the source together. Submit only `MGA_PC-0.9.0.1-beta-KSP1.12.5.zip` to SpaceDock and NetKAN. If both builds share one GitHub release, require an exact Classic asset filter so CKAN cannot select the Retooled or source archive. Verify both feed URLs against the public repository.
