[CmdletBinding(DefaultParameterSetName = 'Start')]
param(
    [Parameter(ParameterSetName = 'Start')]
    [ValidateNotNullOrEmpty()][string]$Ref = 'main',
    [Parameter(ParameterSetName = 'Download', Mandatory)]
    [ValidatePattern('^[1-9][0-9]*$')][string]$RunId,
    [ValidatePattern('^[A-Za-z0-9-]+/[A-Za-z0-9_.-]+$')][string]$Repository = 'Michi0403/LocalGPT',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '../artifacts/localgpt-release-toolchains')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$workflow = 'build-hyperlight-runtime-packages.yml'
$artifact = 'localgpt-release-toolchains'
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Toolchain artifact output already exists: $output" }

$command = Get-Command gh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
$gh = if ($command) { $command.Source }
    elseif ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) {
        @('/opt/homebrew/bin/gh', '/usr/local/bin/gh') |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
            Select-Object -First 1
    }
if (!$gh) { throw 'This optional maintainer command uses GitHub CLI (gh). Install and authenticate gh to run it.' }

$parent = Split-Path -Parent $output
$null = [IO.Directory]::CreateDirectory($parent)
$stage = Join-Path $parent ('.toolchain-download-' + [guid]::NewGuid().ToString('N'))

try {
    if (!$RunId) {
        # Use the dispatch response so another maintainer's concurrent run cannot be selected.
        $response = & $gh api --hostname github.com --method POST `
            -H 'X-GitHub-Api-Version: 2026-03-10' -f "ref=$Ref" -F 'inputs[publish_packages]=false' `
            "repos/$Repository/actions/workflows/$workflow/dispatches"
        if ($LASTEXITCODE -ne 0) { throw "Could not dispatch $workflow on $Repository at $Ref." }
        if (!$response) { throw 'GitHub accepted the dispatch without returning a run ID. Use -RunId to download that run.' }
        $RunId = [string](($response | ConvertFrom-Json).workflow_run_id)
        if ($RunId -notmatch '^[1-9][0-9]*$') { throw 'GitHub returned an invalid workflow run ID.' }
    } else {
        $run = & $gh api --hostname github.com "repos/$Repository/actions/runs/$RunId" --jq .path
        if ($LASTEXITCODE -ne 0 -or $run -ne ".github/workflows/$workflow") {
            throw "Run $RunId does not belong to $workflow in $Repository."
        }
    }

    $selector = "github.com/$Repository"
    Write-Host "Waiting for https://github.com/$Repository/actions/runs/$RunId"
    & $gh run watch $RunId --repo $selector --interval 15 --exit-status
    if ($LASTEXITCODE -ne 0) { throw "The toolchain workflow failed or could not be watched. Run ID: $RunId." }

    & $gh run download $RunId --repo $selector --name $artifact --dir $stage
    if ($LASTEXITCODE -ne 0) { throw "Could not download $artifact. Retry with -RunId $RunId." }
    foreach ($path in @('PACKAGE-VERSION.txt', 'SHA256SUMS.txt', 'browser-compiler')) {
        if (!(Test-Path -LiteralPath (Join-Path $stage $path))) { throw "The $artifact artifact is missing $path." }
    }
    [IO.Directory]::Move($stage, $output)
    Write-Host "Downloaded release toolchains to $output."
    Write-Host "Pass this directory to Build-Release.ps1 with -ToolchainArtifactsDirectory."
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
