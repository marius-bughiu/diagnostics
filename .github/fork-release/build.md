# Building the diagnostics fork

Run `build.sh` on Linux x64 with Bash, Python 3, tar, and an installed .NET 8 runtime for the executable smoke tests. The repository’s `dotnet.sh` bootstraps the compiler SDK in `global.json` using the public build feeds. Set `RELEASE_STAGE` to an empty, absolute directory.

The build stages NuGet packages for `Microsoft.Diagnostics.NETCore.Client`, `dotnet-counters`, `dotnet-gcdump`, `dotnet-stack`, and `dotnet-trace` in `packages/`. Each tool also has a framework-dependent Linux x64 executable archive in `files/`. These tools target .NET 6 in the pinned diagnostics source. To use the executable on a host with only .NET 8 installed, set `DOTNET_ROLL_FORWARD=Major` when launching it. Each archive passes a help-command smoke test before staging.

This job builds the managed tools and Linux x64 archives. The upstream `dotnet-dump` and `dotnet-sos` packages need native SOS payloads from multiple OS and architecture builds. Windows executable archives, native SOS/debugger extensions, and the patched Windows diagnostics bundle would need their own builds and tests. A successful build here establishes packaging and startup for these selected tools.

The adjacent `version.json` records the Arcade build ID corresponding to the pinned source manifest. With empty package version settings, Arcade computes the native versions from that ID and each project's version properties. To ship a servicing update, set `toolPackageVersion` and/or `clientPackageVersion` in that file. The per-run overrides are `FORK_DIAGNOSTICS_TOOL_VERSION` and `FORK_DIAGNOSTICS_CLIENT_VERSION`. These settings change the package and informational versions while preserving the original CLR assembly version calculation. Use new package versions for changed binaries.

For Forever CLR 8.0.1160, the native CLI packages use `7.0.421101-forever.1160` and the client package uses `0.2.0-ci.23211.1.forever.1160`. The train preview prepares the stable Forever-prefixed package IDs at `8.0.1160`.
