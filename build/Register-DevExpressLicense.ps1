[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory = $true)][string]$LicenseFile,
    [ValidateSet('User','Machine')][string]$Scope = 'User',
    [string]$BuildGroup,
    [switch]$Replace
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DevExpressLicense.Common.ps1')

$source = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($LicenseFile)
if (-not (Test-LocalGptDevExpressFile $source)) {
    throw 'Select a readable, non-empty license file. Supply its path, never paste the key.'
}
$windows = [IO.Path]::DirectorySeparatorChar -eq '\'
$machine = $Scope -eq 'Machine'
if ($machine -and $windows) { throw 'On Windows, use the DevExpress Unified Installer.' }
if ($machine -and ($BuildGroup -notmatch '^[A-Za-z_][A-Za-z0-9._-]*$' -or
    $BuildGroup -in @('everyone','users','staff','wheel','admin','sudo','nogroup'))) {
    throw 'Supply an existing dedicated build group, never a general user group.'
}
$directory = Get-LocalGptDevExpressDirectory -Scope $Scope
if (-not $directory) { throw 'Cannot determine the registration folder.' }
$directory = [IO.Path]::GetFullPath($directory)
$destination = Join-Path $directory 'DevExpress_License.txt'
$repo = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)) + [IO.Path]::DirectorySeparatorChar
if ($destination.StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The license must be stored outside the repository. Check your home directory.'
}
if (-not $windows) {
    if ($PSVersionTable.PSVersion -lt [version]'7.3') { throw 'Use PowerShell 7.3 or newer for private file permissions.' }
    $parent = [IO.DirectoryInfo]::new($directory)
    while ($null -ne $parent) {
        if ($null -ne $parent.LinkTarget) { throw 'Choose a physical license directory without symbolic links.' }
        $parent = $parent.Parent
    }
    if ($null -ne [IO.FileInfo]::new($destination).LinkTarget) { throw 'The license destination cannot be a symbolic link.' }
}
if ([IO.File]::Exists($destination) -and -not $Replace) {
    throw 'A license file already exists. Review it and use -Replace only to replace it deliberately.'
}
if (-not $PSCmdlet.ShouldProcess($destination, "Install $Scope DevExpress license file")) { return }

if ($machine) {
    if ((& id -u) -ne '0') { throw 'Machine setup requires administrator access. Run this helper as an administrator or use -Scope User.' }
    & install -d -o root -g $BuildGroup -m 0750 $directory
    if ($LASTEXITCODE -ne 0) { throw 'Could not prepare the protected build directory. Check the group name.' }
}
else { [void][IO.Directory]::CreateDirectory($directory) }

$staging = Join-Path $directory ('.dx-' + [Guid]::NewGuid().ToString('N'))
$created = $false
try {
    if ($windows) {
        [IO.File]::Copy($source, $staging, $false)
        $created = $true
        if ($Replace -and [IO.File]::Exists($destination)) { [IO.File]::Replace($staging,$destination,$null) }
        else { [IO.File]::Move($staging,$destination) }
    }
    else {
        $options = [IO.FileStreamOptions]::new()
        $options.Mode = [IO.FileMode]::CreateNew
        $options.Access = [IO.FileAccess]::Write
        $options.UnixCreateMode = [IO.UnixFileMode]'UserRead, UserWrite'
        $output = [IO.File]::Open($staging,$options)
        $created = $true
        try {
            $inputFile = [IO.File]::OpenRead($source)
            try { $inputFile.CopyTo($output) } finally { $inputFile.Dispose() }
        }
        finally { $output.Dispose() }
        if ($machine) {
            & chgrp $BuildGroup $staging
            if ($LASTEXITCODE -ne 0) { throw 'Could not assign the dedicated build group.' }
            [IO.File]::SetUnixFileMode($staging,[IO.UnixFileMode]'UserRead, UserWrite, GroupRead')
        }
        [IO.File]::Move($staging, $destination, [bool]$Replace)
    }
}
finally { if ($created -and [IO.File]::Exists($staging)) { [IO.File]::Delete($staging) } }

Write-Host "Copied the $Scope license to $destination. DevExpress checks its validity when you build." -ForegroundColor Green
if ($machine) { Write-Host 'LocalGPT PowerShell builds discover this host directory. For other tools set DevExpress_LicensePath to that directory in the authorized build process.' }
if ($env:DevExpress_License -or $env:DevExpress_LicensePath) { Write-Warning 'An existing license environment setting takes priority. Check it before building.' }
else { [Environment]::SetEnvironmentVariable('DevExpress_LicensePath', $directory, 'Process') }
