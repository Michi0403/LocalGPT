# Registration and preflight must agree on both the per-user and build-host locations.
function Get-LocalGptDevExpressDirectory {
    param([ValidateSet('User','Machine')][string]$Scope = 'User')
    if ([IO.Path]::DirectorySeparatorChar -eq '\') {
        if ($Scope -eq 'Machine' -or [string]::IsNullOrWhiteSpace($env:APPDATA)) { return $null }
        return Join-Path $env:APPDATA 'DevExpress'
    }
    $mac = [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)
    if ($Scope -eq 'Machine') {
        if ($mac) { return '/Library/Application Support/LocalGPT/DevExpress' }
        return '/etc/opt/localgpt/devexpress'
    }
    $profileRoot = $env:HOME
    if ([string]::IsNullOrWhiteSpace($profileRoot)) { $profileRoot = [Environment]::GetFolderPath('UserProfile') }
    if ([string]::IsNullOrWhiteSpace($profileRoot)) { return $null }
    if ($mac) { return Join-Path $profileRoot 'Library/Application Support/DevExpress' }
    return Join-Path $profileRoot '.config/DevExpress'
}

function Test-LocalGptDevExpressFile {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path) -or -not [IO.File]::Exists($Path)) { return $false }
    try {
        $info = [IO.FileInfo]::new($Path)
        if ($info.Length -le 0) { return $false }
        $reader = [IO.File]::OpenText($Path)
        try {
            while (($character = $reader.Read()) -ge 0) {
                if (-not [char]::IsWhiteSpace([char]$character)) { return $true }
            }
        }
        finally { $reader.Dispose() }
    }
    catch { return $false }
    return $false
}
