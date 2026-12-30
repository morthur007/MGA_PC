# Building MGA_PC

Use the .NET 8 SDK, Python 3 and the .NET Framework 4.7.2 reference assemblies. The test suite runs without KSP. Use local licensed game installations for flight builds.

```powershell
dotnet test -c Release
python3 release/check_ui.py
$env:KSP_CLASSIC = 'PATH_TO_CLASSIC'
$env:KSP_RETOOLED = 'PATH_TO_RETOOLED'
$env:MGA_RELEASE_OUT = 'dist/rc'
python3 release/package.py --candidate
```

The candidate command packages the working tree for review and skips the clean-checkout source archive. Use --no-restore only after dependencies are restored. The standard release command requires a clean checkout. Review sources, tests, public documentation and hashes before distribution.

Directory.Build.props selects `1.0.0-rc.1`. The CLR version is `1.0.0.0`. The prerelease identifier is retained in informational versions and package names. Each loader uses the same three numeric components. The three release metadata files must agree. Do not publish the numeric update metadata to the stable channel before approval.
