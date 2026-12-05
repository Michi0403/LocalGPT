Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'build/NativeReleaseText.Common.ps1')

# Load the generator used by native packaging without starting a release build.
$tokens = $null
$errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $root 'build/NativeReleasePackaging.ps1'), [ref]$tokens, [ref]$errors)
if ($errors) { throw ($errors | Out-String) }
foreach ($name in @('Set-UnixExecutable', 'New-MacLauncher')) {
    $definition = $ast.Find({ param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name
    }, $false)
    if (-not $definition) { throw "Missing native packaging function $name." }
    . ([scriptblock]::Create($definition.Extent.Text))
}

function Start-LauncherFixture([string]$Launcher, [string]$Fixture, [string]$HostPath) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = '/bin/sh'
    $info.Arguments = '"' + $Launcher + '"'
    $info.UseShellExecute = $false
    $info.EnvironmentVariables.Remove('DOTNET_USE_POLLING_FILE_WATCHER')
    $info.EnvironmentVariables['LOCALGPT_LAUNCHER_TEST_ROOT'] = $Fixture
    $info.EnvironmentVariables['LOCALGPT_LAUNCHER_TEST_HOST'] = $HostPath
    $info.EnvironmentVariables.Remove('LOCALGPT_SHOW_CONSOLE')
    return [Diagnostics.Process]::Start($info)
}

$isWindowsHost = [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('localgpt launcher fixture ' + [Guid]::NewGuid().ToString('N'))
$macos = Join-Path $fixture 'LocalGPT.app/Contents/MacOS'
$resources = Join-Path $fixture 'LocalGPT.app/Contents/Resources/app'
$launcher = Join-Path $macos 'LocalGPT'
$hostPath = Join-Path $resources 'LocalGPT'
$productName = 'LocalGPT'
$version = '8.0.0'
$owner = $null
$relaunch = $null

try {
    New-Item -ItemType Directory -Path $macos,$resources,(Join-Path $fixture 'legacy') | Out-Null
    New-MacLauncher $launcher 'LocalGPT'
    $script = [IO.File]::ReadAllText($launcher)
    # All build hosts check the foreground wait in the browser handoff branch.
    if ($script -notmatch '(?s)while \[ \$i -lt 600 \]; do.*?open_browser "\$url"[^\n]*\n(?:[ \t]*#[^\n]*\n)*[ \t]*wait "\$pid"') {
        throw 'The packaged macOS launcher must keep owning the web host after opening the browser.'
    }
    if ($isWindowsHost) { return }
    $physicalResources = & /bin/sh -c 'cd -P -- "$1" && pwd -P' fixture $resources
    if ($LASTEXITCODE -ne 0) { throw 'Could not resolve the fixture resource directory.' }
    $hostPath = Join-Path $physicalResources 'LocalGPT'

    # Replace OS callbacks only in the scratch copy. The shipped launcher flow runs end to end.
    $script = $script.Replace('$HOME/Library/Logs/$PRODUCT', '$LOCALGPT_LAUNCHER_TEST_ROOT/logs')
    $script = $script.Replace('$HOME/Library/Application Support/$PRODUCT', '$LOCALGPT_LAUNCHER_TEST_ROOT/data')
    $script = $script.Replace('$HOME/Library/Caches/$PRODUCT', '$LOCALGPT_LAUNCHER_TEST_ROOT/cache')
    $script = $script.Replace('$HOME/.local/share/$PRODUCT/runtime/server.json', '$LOCALGPT_LAUNCHER_TEST_ROOT/legacy/server.json')
    foreach ($command in @('/usr/bin/open','/usr/bin/curl','/bin/ps','/usr/bin/pgrep','/usr/bin/file','/usr/bin/osascript','/usr/sbin/sysctl')) {
        $script = $script.Replace($command, ('"$LOCALGPT_LAUNCHER_TEST_ROOT/' + [IO.Path]::GetFileName($command) + '"'))
    }
    Write-Utf8NoBom $launcher $script
    Write-Utf8NoBom (Join-Path $resources 'RELEASE-VERSION.txt') $version
    Write-Utf8NoBom (Join-Path $resources 'SOURCE-SHA256.txt') ('a' * 64)
    Write-Utf8NoBom $hostPath @'
#!/bin/sh
set -eu
[ "${DOTNET_USE_POLLING_FILE_WATCHER:-}" = "1" ] || exit 78
root="$LOCALGPT_LAUNCHER_TEST_ROOT"
trap 'printf "%s\n" stopped >"$root/host-terminated"; exit 0' TERM
printf '%s\n' "$$" >>"$root/host-pids"
while [ ! -f "$root/allow-health" ] && [ ! -f "$root/stop" ]; do sleep 0.1; done
printf '{"ProcessId":%s,"BaseUrl":"http://127.0.0.1:48001","Version":"8.0.0","ExecutablePath":"%s"}\n' "$$" "$0" >server.tmp
mv server.tmp server.json
while [ ! -f "$root/stop" ]; do sleep 0.1; done
exit 9
'@
    $stubs = @{
        open = 'printf ''%s\n'' "$*" >>"$LOCALGPT_LAUNCHER_TEST_ROOT/opens"'
        curl = 'for candidate do :; done; case "$candidate" in http://127.0.0.1:48002/health) exit 0 ;; esac; [ -f "$LOCALGPT_LAUNCHER_TEST_ROOT/allow-health" ] && [ "$candidate" = http://127.0.0.1:48001/health ]'
        ps = '[ "$3" = "$(cat "$LOCALGPT_LAUNCHER_TEST_ROOT/host-pids" 2>/dev/null)" ] && printf ''%s\n'' "$LOCALGPT_LAUNCHER_TEST_HOST"'
        pgrep = 'exit 1'
        file = 'printf ''%s\n'' "arm64 x86_64"'
        osascript = 'exit 1'
        sysctl = 'exit 1'
    }
    foreach ($entry in $stubs.GetEnumerator()) {
        $stub = Join-Path $fixture $entry.Key
        Write-Utf8NoBom $stub ("#!/bin/sh`n" + $entry.Value)
        Set-UnixExecutable $stub
    }
    Set-UnixExecutable $hostPath
    Write-Utf8NoBom (Join-Path $fixture 'legacy/server.json') (
        @{ ProcessId = $PID; BaseUrl = 'http://127.0.0.1:48002'; Version = $version; ExecutablePath = '/tmp/other/LocalGPT' } |
            ConvertTo-Json
    )

    $opens = Join-Path $fixture 'opens'
    $owner = Start-LauncherFixture $launcher $fixture $hostPath
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    while (-not (Test-Path -LiteralPath (Join-Path $fixture 'host-pids'))) {
        if ($owner.HasExited -or [DateTime]::UtcNow -gt $deadline) { throw 'Launcher did not start its own web host.' }
        Start-Sleep -Milliseconds 100
    }
    $console = @(Get-Content -LiteralPath $opens)
    if ($console.Count -ne 1 -or $console[0] -notlike '-a Terminal *startup-watch.command') {
        throw 'A normal launch must open its visible console before opening any browser page.'
    }
    Write-Utf8NoBom (Join-Path $fixture 'allow-health') 'ready'
    while (@(Get-Content -LiteralPath $opens).Count -lt 2) {
        if ($owner.HasExited -or [DateTime]::UtcNow -gt $deadline) { throw 'Launcher did not open the healthy web host.' }
        Start-Sleep -Milliseconds 100
    }
    if ((Get-Content -LiteralPath $opens)[1] -cne 'http://127.0.0.1:48001' -or $owner.WaitForExit(300)) {
        throw 'Launcher must open its own live loopback origin and stay alive while the web host runs.'
    }
    $relaunch = Start-LauncherFixture $launcher $fixture $hostPath
    if (-not $relaunch.WaitForExit(5000) -or $relaunch.ExitCode -ne 0 -or
        @(Get-Content -LiteralPath (Join-Path $fixture 'host-pids')).Count -ne 1 -or
        (Get-Content -LiteralPath $opens)[-1] -cne 'http://127.0.0.1:48001') {
        throw 'Relaunch must reopen the running host without starting a duplicate.'
    }
    Write-Utf8NoBom (Join-Path $fixture 'stop') 'stop'
    if (-not $owner.WaitForExit(5000) -or $owner.ExitCode -ne 9) {
        throw 'Launcher must finish with its web host and preserve the exit code.'
    }
    $owner.Dispose()
    $owner = $null
    foreach ($fixtureFile in @('stop','host-pids','opens','data/runtime/server.json')) {
        Remove-Item -LiteralPath (Join-Path $fixture $fixtureFile) -ErrorAction SilentlyContinue
    }
    $owner = Start-LauncherFixture $launcher $fixture $hostPath
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    do {
        if ($owner.HasExited -or [DateTime]::UtcNow -gt $deadline) { throw 'Launcher did not reach readiness for the quit check.' }
        Start-Sleep -Milliseconds 100
    } until ((Test-Path -LiteralPath $opens) -and @(Get-Content -LiteralPath $opens).Count -ge 2)
    & /bin/kill -TERM $owner.Id
    if ($LASTEXITCODE -ne 0 -or -not $owner.WaitForExit(6000) -or $owner.ExitCode -ne 0 -or
        -not (Test-Path -LiteralPath (Join-Path $fixture 'host-terminated')) -or
        (Test-Path -LiteralPath (Join-Path $fixture 'data/runtime/server.json'))) {
        throw 'Terminating the launcher must gracefully stop its web host and clear the endpoint.'
    }
    Write-Host 'macOS launcher passed visible console, browser handoff, lifetime, reuse and graceful quit checks.'
}
finally {
    if (Test-Path -LiteralPath $fixture) {
        Write-Utf8NoBom (Join-Path $fixture 'stop') 'stop'
        foreach ($process in @($relaunch, $owner)) {
            if ($process) {
                if (-not $process.WaitForExit(2000)) { $process.Kill(); $process.WaitForExit() }
                $process.Dispose()
            }
        }
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
