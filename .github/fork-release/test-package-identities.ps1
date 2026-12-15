param([string] $PreparedDirectory)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$versions = Get-Content -Raw (Join-Path $PSScriptRoot 'version.json') | ConvertFrom-Json
$prefix = ''
$clientVersion = $versions.clientPackageVersion
$toolVersion = $versions.toolPackageVersion
$packages = Join-Path $env:RELEASE_STAGE 'packages'
if ($PreparedDirectory) {
    $product = (Get-Content -Raw (Join-Path $PreparedDirectory 'inventory.json') | ConvertFrom-Json).product_version
    $prefix = 'Forever.'
    $clientVersion = $toolVersion = $product
    $packages = Join-Path $PreparedDirectory 'nuget-org'
}
$client = 'Microsoft.Diagnostics.NETCore.Client'
$tools = 'dotnet-counters', 'dotnet-gcdump', 'dotnet-stack', 'dotnet-trace'
$probe = Join-Path $env:RUNNER_TEMP "diagnostics-${prefix}package-check"
New-Item $probe -ItemType Directory | Out-Null
if (@(Get-ChildItem $packages -Filter '*.nupkg').Count -ne 5) { throw 'Expected five release packages' }
function Read-PackageAssembly([string] $Package, [string] $Entry, [string] $Name, [string] $Identity) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Package)
    try {
        $path = Join-Path $probe "$Name.dll"
        $member = $zip.GetEntry($Entry)
        if ($null -eq $member) { throw "Missing $Entry in $Package" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($member, $path, $true)
        $assembly = [Reflection.AssemblyName]::GetAssemblyName($path)
        if ($assembly.Name -cne $Name -or $assembly.Version.ToString() -ne $Identity -or
            [Convert]::ToHexString($assembly.GetPublicKeyToken()) -ne '31BF3856AD364E35') {
            throw "Unexpected assembly identity for $Entry in $Package : $($assembly.FullName)"
        }
        Write-Host "$Name $($assembly.FullName)"
        return (Get-FileHash $path -Algorithm SHA256).Hash
    } finally { $zip.Dispose() }
}
$clientPackage = Join-Path $packages "$prefix$client.$clientVersion.nupkg"
$clientHash = Read-PackageAssembly $clientPackage "lib/net6.0/$client.dll" $client '0.2.8.21101'
$null = Read-PackageAssembly $clientPackage "lib/netstandard2.0/$client.dll" $client '0.2.8.21101'
$config = Join-Path $probe 'NuGet.Config'
"<configuration><packageSources><clear/><add key='local' value='$packages'/></packageSources></configuration>" | Set-Content $config
$toolInstallDir = Join-Path $probe 'installed'
foreach ($name in $tools) {
    $package = Join-Path $packages "$prefix$name.$toolVersion.nupkg"
    $null = Read-PackageAssembly $package "tools/net6.0/any/$name.dll" $name '7.0.8.21101'
    if ((Read-PackageAssembly $package "tools/net6.0/any/$client.dll" $client '0.2.8.21101') -ne $clientHash) {
        throw "$name contains a different diagnostics client from the same build"
    }
    & dotnet tool install --tool-path $toolInstallDir --configfile $config --version $toolVersion "$prefix$name"
    if ($LASTEXITCODE) { throw "Failed to install $name from the local stage" }
    $reported = (& (Join-Path $toolInstallDir $name) --version | Out-String).Trim()
    if ($LASTEXITCODE -or $reported -ne "$($versions.toolPackageVersion)+$env:SOURCE_COMMIT") {
        throw "$name reported unexpected source/version: $reported"
    }
    Write-Host "$name $reported"
}
if ($PreparedDirectory) {
    $project = Join-Path $probe 'Consumer.csproj'
    "<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup><PackageReference Include='$prefix$client' Version='$clientVersion'/></ItemGroup></Project>" | Set-Content $project
    @'
using System;
using System.Reflection;
using Microsoft.Diagnostics.NETCore.Client;
var assembly = new DiagnosticsClient(Environment.ProcessId).GetType().Assembly;
var actual = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
Console.WriteLine($"{assembly.GetName().FullName} {actual}");
if (actual != args[0]) throw new InvalidOperationException($"Unexpected client version {actual}");
'@ | Set-Content (Join-Path $probe 'Program.cs')
    "<configuration><packageSources><clear/><add key='local' value='$packages'/><add key='deps' value='https://api.nuget.org/v3/index.json'/></packageSources><packageSourceMapping><packageSource key='local'><package pattern='Forever.*'/></packageSource><packageSource key='deps'><package pattern='*'/></packageSource></packageSourceMapping></configuration>" | Set-Content $config
    & dotnet restore $project --configfile $config
    if ($LASTEXITCODE) { throw 'Failed to restore the public client consumer' }
    & dotnet run --project $project --no-restore -- "$($versions.clientPackageVersion)+$env:SOURCE_COMMIT"
    if ($LASTEXITCODE) { throw 'Failed to run the public client consumer' }
}
