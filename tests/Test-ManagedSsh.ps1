[CmdletBinding()]
param([string]$LoopbackFixture = '')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$suite = Join-Path $PSScriptRoot 'OneWireInteraction/bin/Release/net10.0'
$app = Join-Path $root 'src/LocalGPT/bin/Release/net10.0/LocalGPT.dll'
if ((Get-FileHash -LiteralPath (Join-Path $suite 'LocalGPT.dll')).Hash -ne (Get-FileHash -LiteralPath $app).Hash) {
    throw 'Rebuild the Release fixture against the current candidate.'
}

# The default suite uses an in-memory remote. An optional temporary peer must provide an isolated
# loopback port, pinned host fingerprint and disposable private key, never operator credentials.
$directory = Join-Path $root ('artifacts/validation/ssh-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($directory)
$mode = '--ssh'
if ($LoopbackFixture) {
    foreach ($name in @('fixture.key', 'pin', 'port')) {
        $source = Get-Item -LiteralPath (Join-Path $LoopbackFixture $name)
        if ($source.PSIsContainer -or ($source.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'The test peer needs regular, disposable fixture files.'
        }
    }
    $mode = '--ssh-loopback'
}
$settings = @{
    CFFIXED_USER_HOME = $directory
    HOME = $directory
    LOCALAPPDATA = $directory
    APPDATA = $directory
    USERPROFILE = $directory
    XDG_DATA_HOME = $directory
    LocalGptDatabase__Path = (Join-Path $directory 'qa.db')
    DOTNET_USE_POLLING_FILE_WATCHER = '1'
    DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE = 'false'
}
if ($LoopbackFixture) { $settings.LocalGptSshFixture = (Get-Item -LiteralPath $LoopbackFixture).FullName }
$previous = @{}
try {
    foreach ($name in $settings.Keys) {
        $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $settings[$name], 'Process')
    }
    & dotnet (Join-Path $suite 'OneWireInteraction.dll') $mode $directory
    if ($LASTEXITCODE -ne 0) { throw 'Managed SSH fixture failed.' }
}
finally {
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
    }
}
