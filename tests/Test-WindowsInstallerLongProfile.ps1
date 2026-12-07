# Exercises the real offline Windows x64 installer with an installed executable path beyond MAX_PATH.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$AppArchive,
    [Parameter(Mandatory)][string]$SetupArchive,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or
    [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'This installer regression requires a Windows x64 host.'
}
$installerPath = (Resolve-Path -LiteralPath $Installer).Path
$appZip = (Resolve-Path -LiteralPath $AppArchive).Path
$setupZip = (Resolve-Path -LiteralPath $SetupArchive).Path
$caseRoot = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) ("long-profile-" + [guid]::NewGuid().ToString('N'))
$profile = $caseRoot
while ($profile.Length -lt 240) { $profile = Join-Path $profile 'windows-version-resource' }
$local = Join-Path $profile 'AppData/Local'
$roaming = Join-Path $profile 'AppData/Roaming'
$temp = Join-Path $profile 'Temp'
foreach ($directory in $local, $roaming, $temp) { [void][IO.Directory]::CreateDirectory($directory) }
$overrides = @{ USERPROFILE = $profile; LOCALAPPDATA = $local; APPDATA = $roaming; TEMP = $temp; TMP = $temp }
$previous = @{}
try {
    foreach ($key in $overrides.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $overrides[$key])
    }
    $resolvedLocal = & pwsh -NoLogo -NoProfile -Command '[Environment]::GetFolderPath("LocalApplicationData")'
    if ($LASTEXITCODE -ne 0 -or -not $resolvedLocal) { throw 'Unable to resolve the child Windows profile.' }
    $resolvedLocal = [IO.Path]::GetFullPath(($resolvedLocal | Select-Object -Last 1))
    $localRoot = [IO.Path]::GetFullPath($local).TrimEnd('\')
    if (-not $resolvedLocal.Equals($localRoot, [StringComparison]::OrdinalIgnoreCase) -and
        -not $resolvedLocal.StartsWith($localRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "The child installation would escape its dedicated test profile: $resolvedLocal"
    }
    $target = Join-Path $resolvedLocal 'LocalGPT/setupwinx64/LocalGPTInstallerConsole.exe'
    if ($target.Length -lt 260 -or [IO.File]::Exists($target)) { throw "Invalid fresh long-path fixture: $target" }
    $transcript = Join-Path $caseRoot 'installer.log'
    & $installerPath --install-localgpt --localgpt-zip $appZip --localgpt-setup-zip $setupZip --no-browser *> $transcript
    if ($LASTEXITCODE -ne 0 -or -not [IO.File]::Exists($target)) {
        throw "Long-path installation failed (exit $LASTEXITCODE). See $transcript"
    }
    $version = [IO.File]::ReadAllText((Join-Path ([IO.Path]::GetDirectoryName($target)) 'SETUP-VERSION.txt')).Trim()
    if (-not (Select-String -LiteralPath $transcript -SimpleMatch "setup $version under" -Quiet)) {
        throw "Missing installed binary version verification in $transcript"
    }
    Write-Output "PASS: Windows x64 setup $version verified the installed executable at a $($target.Length)-character path. $transcript"
}
finally {
    foreach ($key in $previous.Keys) { [Environment]::SetEnvironmentVariable($key, $previous[$key]) }
}
