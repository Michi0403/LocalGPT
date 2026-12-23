[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][ValidateSet('win-x64','win-x86','win-arm64','linux-x64','linux-arm64','osx-x64','osx-arm64')]
    [string[]]$Runtime,
    [Parameter(Mandatory,ParameterSetName='Release')][ValidatePattern('^\d+\.\d\.\d$')][string]$Version,
    [Parameter(Mandatory,ParameterSetName='Release')][string]$ReleaseStage
)

# Called by the final bundle owner only. The standalone default checks SDK output without writing an archive.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
$site = Join-Path $src 'LocalGPT.Public'
$pack = Join-Path $src 'LocalGPT.SiteDeployment'
$tool = Join-Path $pack 'bin/Release/net10.0/LocalGPT.SiteDeployment.dll'
if ($PSCmdlet.ParameterSetName -eq 'Release' -and !(Test-Path -LiteralPath $ReleaseStage -PathType Container)) {
    throw 'Missing release stage.'
}
& dotnet build (Join-Path $pack 'LocalGPT.SiteDeployment.csproj') -c Release -m:1 -p:UseSharedCompilation=false
if ($LASTEXITCODE) { throw 'Site package validator failed to build.' }
$native = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
$targets = @($Runtime | Select-Object -Unique)
$reuse = 'false'
if ($native -notin $targets) {
    # Cross-only builds need a portable server to exercise startup on the build host.
    & dotnet publish (Join-Path $site 'LocalGPT.Public.csproj') -c Release -m:1 -p:UseAppHost=false -p:DebugType=None -p:UseSharedCompilation=false
    if ($LASTEXITCODE) { throw 'Portable website verification build failed.' }
    & dotnet (Join-Path $site 'bin/Release/net10.0/publish/LocalGPT.Public.dll') --verify
    if ($LASTEXITCODE) { throw 'Portable public site verification failed.' }
    $reuse = 'true'
}
foreach ($rid in $targets) {
    & dotnet publish (Join-Path $site 'LocalGPT.Public.csproj') -c Release -m:1 -r $rid --self-contained false -p:UseAppHost=false -p:DebugType=None -p:UseSharedCompilation=false "-p:ReusePublishedCompanion=$reuse"
    if ($LASTEXITCODE) { throw "Website publish failed for $rid." }
    $folder = Join-Path $site "bin/Release/net10.0/$rid/publish"
    $assets = Join-Path $site "obj/Release/net10.0/$rid/community.assets"
    $deps = Get-Content -LiteralPath (Join-Path $folder 'LocalGPT.Public.deps.json') -Raw | ConvertFrom-Json
    if (!$deps.runtimeTarget.name.EndsWith("/$rid", [StringComparison]::Ordinal)) { throw "Wrong webserver target for $rid." }
    if ($rid -eq $native) {
        & dotnet (Join-Path $folder 'LocalGPT.Public.dll') --verify
        if ($LASTEXITCODE) { throw 'Public site verification failed.' }
    }
    if ($PSCmdlet.ParameterSetName -eq 'Release') {
        $target = Join-Path $ReleaseStage "LocalGPT-WebServer-$Version-$rid.zip"
        & dotnet $tool pack-community $folder $assets $target
    } else {
        & dotnet $tool check-community $folder $assets
    }
    if ($LASTEXITCODE) { throw "Public webserver file check failed for $rid." }
    $reuse = 'true'
}
