#!/usr/bin/env bash
# Linux x64. The repository's dotnet.sh bootstraps the SDK pinned in global.json.
set -euo pipefail
cd "$(dirname "$0")/../.."
stage=${RELEASE_STAGE:?RELEASE_STAGE must name an empty absolute directory}
[[ "$stage" == /* && -d "$stage" && -z "$(find "$stage" -mindepth 1 -maxdepth 1 -print -quit)" ]] || {
    echo "Expected an empty, existing absolute RELEASE_STAGE directory." >&2
    exit 1
}
[[ "$(uname -s)/$(uname -m)" == Linux/x86_64 ]] || {
    echo "The executable archives require a Linux x64 runner." >&2
    exit 1
}
mkdir "$stage/packages" "$stage/files"
scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT

# The 8.0.134 VMR records 7.0.0-preview.23211.1 for this source.
# Keep the baseline Arcade identity separate from subsequent package releases.
read_setting() {
    python3 -c 'import json, sys; print(json.load(open(sys.argv[1]))[sys.argv[2]])' \
        .github/fork-release/version.json "$1"
}
assembly_build_id=$(read_setting assemblyBuildId)
[[ "$assembly_build_id" =~ ^[0-9]{8}\.[0-9]+$ ]]
build_props=("-p:OfficialBuildId=$assembly_build_id" -p:OfficialBuild=false -p:IncludeSymbols=false)
tool_version=${FORK_DIAGNOSTICS_TOOL_VERSION:-$(read_setting toolPackageVersion)}
client_version=${FORK_DIAGNOSTICS_CLIENT_VERSION:-$(read_setting clientPackageVersion)}
version_pattern='^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$'
for version in "$tool_version" "$client_version"; do
    [[ -z "$version" || "$version" =~ $version_pattern ]] || {
        echo "Invalid package version: $version" >&2
        exit 1
    }
done
# Apply version stamps to their owning projects so tool packages use the same
# client assembly as its standalone NuGet package.
version_targets="$PWD/.github/fork-release/package-versions.targets"
build_props+=("-p:CustomAfterMicrosoftCommonTargets=$version_targets"
             "-p:CustomAfterMicrosoftCommonCrossTargetingTargets=$version_targets"
             "-p:ForkDiagnosticsToolVersion=$tool_version" "-p:ForkDiagnosticsClientVersion=$client_version")
library=src/Microsoft.Diagnostics.NETCore.Client/Microsoft.Diagnostics.NETCore.Client.csproj
./dotnet.sh pack "$library" -c Release -o "$stage/packages" "${build_props[@]}"

# These projects pack their managed tool payload. SOS and dump have a separate
# multi-OS native aggregation step; a single Linux build cannot pack them intact.
tools=(dotnet-counters dotnet-gcdump dotnet-stack dotnet-trace)
for tool in "${tools[@]}"; do
    project="src/Tools/$tool/$tool.csproj"
    ./dotnet.sh pack "$project" -c Release -o "$stage/packages" "${build_props[@]}"
    publish="$scratch/$tool"
    ./dotnet.sh publish "$project" -c Release -r linux-x64 --self-contained false \
        -p:BundleTools=true -o "$publish" "${build_props[@]}"
    # This pinned tooling targets net6.0 and can run on a .NET 8 host with major roll-forward.
    DOTNET_ROLL_FORWARD=Major "$publish/$tool" --help >/dev/null
    cp LICENSE.TXT THIRD-PARTY-NOTICES.TXT "$publish/"
    tar -C "$scratch" -czf "$stage/files/$tool-linux-x64.tar.gz" "$tool"
done

for id in Microsoft.Diagnostics.NETCore.Client "${tools[@]}"; do
    matches=("$stage/packages/$id".[0-9]*.nupkg)
    if [[ ${#matches[@]} -ne 1 || ! -s "${matches[0]}" ]]; then
        echo "Expected one compiled package for $id." >&2
        exit 1
    fi
done
