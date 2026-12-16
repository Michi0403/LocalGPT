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
    # BuildWebApp is never started by this fixture. Exercise the gateway with in-memory HTTPS requests.
    LOCALGPT_MCP_ENABLED = 'true'
    LOCALGPT_MCP_API_KEY = [Guid]::NewGuid().ToString('N')
    LocalGPT__McpGateway__Enabled = 'true'
    LocalGPT__McpGateway__ExposeOnPrimaryEndpoint = 'true'
    LocalGPT__McpGateway__DedicatedListenerEnabled = 'false'
    LocalGPT__McpGateway__RequireApiKey = 'true'
    LocalGPT__McpGateway__SpecialistOnly = 'true'
    LocalGPT__McpGateway__AllowAutomaticFunctionInvocation = 'true'
    LocalGPT__McpGateway__SpecialistTopic = 'Arithmetic'
    LocalGPT__McpGateway__SpecialistModel = 'trained:1'
    LocalGPT__McpGateway__SpecialistDigest = ('a' * 64)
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
