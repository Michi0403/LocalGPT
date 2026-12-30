param([switch]$RunGuestSmoke, [string]$RuntimeOutputDirectory = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Assert-SourceContains([string]$RelativePath, [string]$Pattern, [string]$Description) {
    $file = Join-Path $root $RelativePath
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing sandbox source: $RelativePath" }
    $source = [System.IO.File]::ReadAllText($file)
    if (-not [regex]::IsMatch($source, $Pattern)) { throw "Session sandbox isolation contract missing: $Description ($RelativePath)" }
}

$backend = 'src/LocalGPT/Services/SessionSandboxExecutionService.cs'
$provider = 'src/LocalGPT/Services/HyperlightUnikraftSessionSandboxProvider.cs'
$ui = 'src/LocalGPT/Components/Shared/IsolatedCompilerWorkbench.razor'
$guestControls = 'src/LocalGPT/Components/Shared/IsolatedCompilerWorkbench.razor.cs'
Assert-SourceContains $backend 'ISessionSandboxExecutionService\s*,\s*IHostedService' 'backend-owned hosted execution'
Assert-SourceContains $backend 'CreateLinkedTokenSource' 'independent bounded cancellation'
Assert-SourceContains $backend 'Kill\(entireProcessTree:\s*true\)' 'process tree shutdown'
Assert-SourceContains $backend 'MaximumCapturedCharactersPerStream' 'bounded execution evidence'
Assert-SourceContains $backend 'if \(!request\.UserConfirmed\)' 'fresh execution approval required'
Assert-SourceContains $backend 'LocalGptApplicationDataPaths\.ResolveUserPath' 'cross-platform user-scoped persistence'
Assert-SourceContains $provider 'UseShellExecute\s*=\s*false' 'shell-disabled process invocation'
Assert-SourceContains $provider 'start\.ArgumentList\.Add\("--initrd"\)' 'explicit bundled guest image isolation'
Assert-SourceContains $provider 'start\.ArgumentList\.Add\("--scratch-mb"\)' 'bounded runtime-specific guest scratch budget'
Assert-SourceContains $provider 'hyperlight-powershell' 'PowerShell as isolated guest, not host fallback'
Assert-SourceContains $provider 'bundle\.ResolveGuest' 'guest and bundled executable integrity checked before execution'
$runtimeBundle = 'src/Shared/Hyperlight/HyperlightRuntimeBundle.cs'
$pull = 'src/Shared/Hyperlight/HyperlightGuestDownload.cs'
Assert-SourceContains $pull 'https://ghcr.io/v2/.+?/blobs/' 'direct public registry download'
Assert-SourceContains $pull 'CopyVerifiedAsync\(input, archive.+digest' 'layer verified before decompression'
Assert-SourceContains $pull 'CopyVerifiedAsync\(image, output.+expected' 'uncompressed image digest verified'
Assert-SourceContains $pull 'Name: "initrd.cpio".+TarEntryType.RegularFile' 'only regular guest data can be extracted'
Assert-SourceContains 'src/LocalGPTInstallerConsole/Program.cs' 'if \(options.RepairHyperlight\)\s+await ConfigureHyperlightAsync\(installedAppRoot' 'normal setup never pulls guests'
Assert-SourceContains 'build/Provision-HyperlightGuestRuntimes.ps1' 'Guest images cannot ship' 'no stale guests in publishing outputs'
$releaseSource = [IO.File]::ReadAllText((Join-Path $root 'Build-Release.ps1'))
if ($releaseSource.Contains('Resolve-HyperlightReleasePackageFiles.ps1')) { throw 'Build-Release.ps1 must not redistribute guest archives.' }
Assert-SourceContains $runtimeBundle 'VerifyFile\(bundle, image' 'guest image integrity checked before launch'
Assert-SourceContains $runtimeBundle 'VerifyLauncher\(bundle, manifest\.RootElement\)' 'bundled or repaired launcher integrity checked before launch'
Assert-SourceContains $runtimeBundle 'bundle\.ManifestSha256[\s\S]+?Matches\(SHA256\.HashData\(bytes\), expected\)' 'repaired manifest authenticated at use'
Assert-SourceContains $provider 'host\.GetBlocker\(\)' 'hypervisor checked before launch'
Assert-SourceContains $provider 'platformRuntime\.GetNativeExecutableName\("hluk"\)' 'platform-native CLI in provider launch'
Assert-SourceContains $backend 'provider\.GetRuntimeReadiness\(\)' 'runtime readiness refreshes after repair'
# Check each platform implementation separately. A matching method in the wrong
# class must never satisfy the Windows or Unix sandbox contract.
$platformSource = [IO.File]::ReadAllText((Join-Path $root 'src/LocalGPT/Services/PlatformRuntimeServices.cs'))
$windowsStart = $platformSource.IndexOf('public sealed class WindowsPlatformRuntimeService', [StringComparison]::Ordinal)
$unixStart = $platformSource.IndexOf('public sealed class UnixPlatformRuntimeService', [StringComparison]::Ordinal)
if ($windowsStart -lt 0 -or $unixStart -le $windowsStart) {
    throw 'Session sandbox platform contract: Windows and Unix platform implementations are missing or out of order.'
}
$windowsSource = $platformSource.Substring($windowsStart, $unixStart - $windowsStart)
$unixSource = $platformSource.Substring($unixStart)
if (-not [regex]::IsMatch($windowsSource, 'GetNativeExecutableName\(string baseName\)\s*\{\s*try\s*\{\s*return baseName \+ "\.exe"')) {
    throw 'Session sandbox platform contract: WindowsPlatformRuntimeService must resolve hluk.exe.'
}
if (-not [regex]::IsMatch($unixSource, 'GetNativeExecutableName\(string baseName\)\s*\{\s*try\s*\{\s*return baseName;')) {
    throw 'Session sandbox platform contract: UnixPlatformRuntimeService must resolve hluk without a Windows extension.'
}
Assert-SourceContains 'src/LocalGPT/LocalGPT.csproj' 'ProvisionLocalGptHyperlightGuestsForBuild[^<]+<Exec [^\r\n]*-LauncherOnly' 'developer build stages the launcher without guests'
Assert-SourceContains 'src/LocalGPT/LocalGPT.csproj' 'ProvisionLocalGptHyperlightGuestsForPublish[^<]+<Exec [^\r\n]*-LauncherOnly' 'publish stages the launcher without guests'
Assert-SourceContains 'build/New-HyperlightRuntimeBundles.ps1' 'Get-PinnedBuildDownload[^\r\n]+\$driver\.sha256' 'pinned upstream executable SHA256 verification'
Assert-SourceContains 'build/Provision-HyperlightGuestRuntimes.ps1' "runtimeIds = @\('python', 'dotnet-jit', 'powershell', 'node', 'quickjs', 'php', 'java', 'bash'\)" 'all eight optional guest images'
Assert-SourceContains 'Build-Release.ps1' 'Provision-HyperlightGuestRuntimes.ps1[^\r\n]+-LauncherOnly[^\r\n]+\$publishFolder[^\r\n]+-VerifyOnly' 'Unix release rejects an incomplete Hyperlight payload'
Assert-SourceContains 'Build-Release.ps1' 'Provision-HyperlightGuestRuntimes.ps1[^\r\n]+-LauncherOnly[^\r\n]+\$appFolder[^\r\n]+-VerifyOnly' 'Windows release rejects an incomplete Hyperlight payload'
Assert-SourceContains 'Build-Release.ps1' '\$unixAppExecutables \+= ''hyperlight/bin/hluk''[\s\S]+?-UnixExecutableRelativePaths \$unixAppExecutables' 'portable Unix ZIP preserves the bundled guest launcher executable bit'
Assert-SourceContains 'build/NativeReleasePackaging.ps1' "--executable','Contents/Resources/app/hyperlight/bin/hluk'" 'macOS TAR preserves the guest launcher executable bit'
Assert-SourceContains 'build/NativeReleasePackaging.ps1' "--executable','hyperlight/bin/hluk'" 'Linux TAR and DEB preserve the guest launcher executable bit'
Assert-SourceContains $provider 'start\.Environment\.Clear\(\)' 'no inherited model/API credentials'
Assert-SourceContains $ui 'data-testid="session-sandbox-workspace"' 'session tools UI'
Assert-SourceContains $ui 'data-testid="session-sandbox-codedom"' 'explicit CodeDOM source staging in session tools'
Assert-SourceContains 'src/LocalGPT/Services/CodeDomSourceService.cs' 'GenerateCodeFromCompileUnit' 'typed shared CodeDOM source generation'
Assert-SourceContains 'src/LocalGPT/Services/CodeDomSourceService.cs' 'includeSandboxEntryPoint' 'standalone CodeDOM test harness'
Assert-SourceContains 'src/LocalGPT/Services/CodeGenerationWorkflowService.WorkspacePersistence.cs' 'codeDomSource\.GenerateCSharpSource' 'existing review workflow shares CodeDOM generator'
Assert-SourceContains $guestControls 'CodeDomSources\.GenerateCSharpSandboxProgram' 'preview requires a separate run click'
Assert-SourceContains 'src/LocalGPT/Services/SessionSandboxExecutionService.cs' 'SHA256\.HashData' 'submitted-source digest in backend receipts'
Assert-SourceContains 'src/LocalGPT/BusinessObjects/SessionSandboxModels.cs' 'SourceSha256' 'persisted source identity without executable bytes'

# Regression coverage for the 6.6.6 build failures. These assertions complement the
# repository-wide static-policy guard and the Razor/C# compiler; neither is bypassed.
Assert-SourceContains $guestControls 'namespace\s+LocalGPT\.Components\.Shared\s*;' 'shared DevExpress selection-option namespace in the compiled compiler workbench'
Assert-SourceContains $ui '@if\s*\(sandbox\.ExitCode\s+is\s+int\s+sandboxExitCode\)' 'exit-code pattern variable does not collide with Razor @code directive'
Assert-SourceContains $ui 'Exit code:\s*@sandboxExitCode' 'exit-code output uses a Razor-safe expression'
foreach ($service in @('src/LocalGPT/Services/CodeDomSourceService.cs', 'src/LocalGPT/Services/SessionSandboxExecutionService.cs', 'src/LocalGPT/Services/HyperlightUnikraftSessionSandboxProvider.cs')) {
    $text = [IO.File]::ReadAllText((Join-Path $root $service), [Text.Encoding]::UTF8)
    if ($text -match '(?m)^\s*(?:public|private|protected|internal)\s+(?:(?:sealed|partial|new|unsafe|readonly|abstract)\s+)*static\s+') {
        throw "Session sandbox regression: $service contains an application-level static declaration."
    }
}

Assert-SourceContains $guestControls 'SandboxRuns\.Changed\s*-=' 'UI observer detachment'
Assert-SourceContains $guestControls 'SandboxRuns\.Changed\s*\+=' 'UI observer attachment'

$providerSource = [System.IO.File]::ReadAllText((Join-Path $root $provider))
foreach ($unsafe in @('start.ArgumentList.Add("--net")', 'start.ArgumentList.Add("--mount")', 'start.ArgumentList.Add("--port")', 'UseShellExecute = true')) {
    if ($providerSource.Contains($unsafe)) { throw "Sandbox isolation regression: $unsafe" }
}
# Client-side compilation is a distinct execution location, never an alias for Hyperlight.
$browser = 'src/LocalGPT/wwwroot/browser-compiler/'
Assert-SourceContains 'src/LocalGPT/Program.Middleware.cs' 'StartsWithSegments\("/browser-compiler"\)' 'cross-origin isolation for browser workbench assets'
Assert-SourceContains 'src/LocalGPT/Program.Middleware.cs' 'Cross-Origin-Opener-Policy' 'browser worker COOP'
Assert-SourceContains 'src/LocalGPT/Program.Middleware.cs' 'Cross-Origin-Embedder-Policy' 'browser worker COEP'
Assert-SourceContains 'src/LocalGPT/Program.Middleware.cs' 'connect-src \{assetScope\} blob:' 'browser compiler network policy limited to workbench assets'
Assert-SourceContains $ui 'browser-compiler/index.html' 'distinct browser workbench link'
foreach ($compilerPage in @('Chat', 'Install', 'ProjectMaintenance')) {
    Assert-SourceContains "src/LocalGPT/Components/Pages/$compilerPage.razor" '<IsolatedCompilerWorkbench\b' "$compilerPage offers both isolated compiler surfaces"
}
Assert-SourceContains $ui 'aria-label="Hyperlight micro-VM"[\s\S]*?aria-label="Browser WASIX compiler"' 'Hyperlight and browser compiler have their own simultaneously available panels'
Assert-SourceContains $guestControls 'SandboxLanguageOptions => SandboxRuns\.Languages\s*\.Select\([\s\S]*?\.ToArray\(\);' 'only backend guest runtimes enter the server selector'
Assert-SourceContains $ui '<iframe[^>]+data-testid="session-sandbox-browser-frame"[^>]+src="browser-compiler/index\.html\?embedded=1"' 'shared workbench embeds the complete C and C++ editor'
Assert-SourceContains $ui 'allow="cross-origin-isolated"' 'delegate isolation to same-origin compiler frame'
Assert-SourceContains $ui 'sandbox="allow-scripts allow-same-origin allow-downloads"' 'compiler frame has explicit bounded browser permissions'
Assert-SourceContains $ui 'data-testid="session-sandbox-workspace" open>' 'both runtimes are visible when the compiler section opens'
Assert-SourceContains $ui 'loading="lazy"' 'the embedded compiler loads when the panel is in view'
Assert-SourceContains 'src/LocalGPT/Program.Middleware.cs' '"/chat"[\s\S]*?"/install"[\s\S]*?"/project-maintenance",[ ]*StringComparison.OrdinalIgnoreCase\)\)\s*\{\s*context.Response.Headers\["Cross-Origin-Opener-Policy"\]' 'all compiler pages receive isolation on their initial document request'
Assert-SourceContains 'src/LocalGPT/Components/App.razor' '<body data-enhance-nav="false">' 'compiler navigation receives the document isolation headers'
if (([IO.File]::ReadAllText((Join-Path $root $ui))) -match 'BrowserSandboxRequested|BrowserSandboxUrl') {
    throw 'The integrated browser compiler must open with the Hyperlight panel.'
}
Assert-SourceContains 'Build-Release.ps1' 'Install-ReleaseBrowserCompiler -PayloadDirectory \$publishFolder[\s\S]*?Install-ReleaseBrowserCompiler -PayloadDirectory \$appFolder' 'both Unix and Windows release payloads stage the browser toolchain'
Assert-SourceContains 'src/LocalGPT/Program.Middleware.cs' "frame-ancestors 'self'" 'compiler CSP permits only same-origin embedding'
Assert-SourceContains ($browser + 'workbench.mjs') 'worker\.postMessage\(request\)' 'compile and execute requests are actually handed to the worker'
Assert-SourceContains ($browser + 'workbench.mjs') 'fixedLanguage \?\?' 'embedded source imports preserve the selected language'
Assert-SourceContains ($browser + 'workbench.mjs') 'policy = descriptor;[\s\S]*?replaceChildren[\s\S]*?toolchain/manifest\.json' 'language selection precedes installed toolchain check'
Assert-SourceContains ($browser + 'workbench.mjs') 'if \(!ready \|\| activeWorker\) return;' 'client execution remains disabled until verified readiness'

Assert-SourceContains ($browser + 'compiler-worker.mjs') 'crossOriginIsolated' 'fail closed without browser isolation'
Assert-SourceContains ($browser + 'compiler-worker.mjs') 'clang\.callMain\(invocation\.compilerArgs\)' 'browser-owned Clang frontend'
Assert-SourceContains ($browser + 'compiler-worker.mjs') 'linker\.callMain\(invocation\.linkerArgs\)' 'browser-owned WASI linker'
Assert-SourceContains ($browser + 'compiler-worker.mjs') 'WebAssembly\.validate' 'validate compiled and imported modules'
Assert-SourceContains ($browser + 'compiler-worker.mjs') 'verifiedByServer: false' 'client receipt is not trusted server verification'
Assert-SourceContains ($browser + 'compiler-worker.mjs') 'await sha256\(bytes\) !== policy\.compilerFiles\[name\]' 'validate compiler binaries and sysroot before use'
Assert-SourceContains ($browser + 'workbench.mjs') 'activeWorker\.terminate\(\)' 'browser worker cancellation'
Assert-SourceContains ($browser + 'guest-export.mjs') 'wasi_snapshot_preview1' 'WASI Preview 1 guest transfer only'
Assert-SourceContains ($browser + 'guest-export.mjs') 'preopens: \{\}' 'guest wrapper does not mount directories'
Assert-SourceContains ($browser + 'guest-export.mjs') 'maximumSourceCharacters' 'guest source size checked before export'
Assert-SourceContains 'build/Provision-BrowserCompilerToolchain.ps1' 'descriptor\.compilerFiles' 'pinned offline compiler assets'
$browserDescriptor = Get-Content -LiteralPath (Join-Path $root ($browser + 'runtime.json')) -Raw | ConvertFrom-Json
$backendSource = [IO.File]::ReadAllText((Join-Path $root $backend))
$sourceLimit = [regex]::Match($backendSource, 'MaximumSourceCharacters\s*=\s*([0-9_]+)\s*;')
if (-not $sourceLimit.Success -or [int]($sourceLimit.Groups[1].Value.Replace('_', '')) -ne [int]$browserDescriptor.maximumHyperlightSnippetCharacters) {
    throw 'Browser WASI guest export limit must match the existing backend submission limit.'
}
$workerSource = [IO.File]::ReadAllText((Join-Path $root ($browser + 'compiler-worker.mjs')))
if ($workerSource -match 'Wasmer\.fromRegistry\s*\(|https?://|wispUrl\s*:') {
    throw 'Browser compiler must not resolve runtime registry/CDN packages or supply a guest network bridge.'
}
Write-Host 'Session sandbox PowerShell source contract passed: backend isolation and separately identified browser-owned compilation.'

if (-not $RunGuestSmoke) { return }

# Opt-in integration tests exercise the exact build/publish bundled CPIO images and CLI.
# No host Python, .NET, or PowerShell is used to interpret the submitted guest code.
if (-not $RuntimeOutputDirectory) { $RuntimeOutputDirectory = Join-Path $root 'src/LocalGPT/bin/Debug/net10.0' }
$bundle = Join-Path $RuntimeOutputDirectory 'hyperlight'
$hluk = Join-Path $bundle ('bin/' + $(if ($env:OS -eq 'Windows_NT') { 'hluk.exe' } else { 'hluk' }))
$images = Join-Path $bundle 'runtimes'
& (Join-Path $PSScriptRoot 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $RuntimeOutputDirectory -Mode Release -VerifyOnly
if (-not (Test-Path -LiteralPath $hluk -PathType Leaf)) { throw 'Guest smoke tests require a supported native Hyperlight bundle.' }

$workspace = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-hluk-smoke-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($workspace) | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
try {
    $pythonFile = Join-Path $workspace 'main.py'
    [IO.File]::WriteAllText($pythonFile, @'
import sys
print("SANDBOX_PYTHON_OK")
print("SANDBOX_DIAGNOSTIC <strong>literal text</strong>", file=sys.stderr)
'@, $utf8)
    $pythonErrorPath = Join-Path $workspace 'python.stderr'
    $pythonOutput = (& $hluk run --initrd (Join-Path $images 'python.cpio') --scratch-mb 256 $pythonFile 2>$pythonErrorPath | Out-String)
    $pythonExit = $LASTEXITCODE
    $pythonError = Get-Content -LiteralPath $pythonErrorPath -Raw
    if ($pythonExit -ne 0 -or $pythonOutput -notmatch '(?m)^SANDBOX_PYTHON_OK\r?$' -or
        $pythonOutput -match 'SANDBOX_DIAGNOSTIC' -or
        $pythonError -notmatch 'SANDBOX_DIAGNOSTIC <strong>literal text</strong>') {
        throw "Python did not execute successfully in a guest micro-VM: $pythonOutput"
    }
    Write-Host 'Hyperlight Python guest smoke and separate stderr passed.'

    $csharpFile = Join-Path $workspace 'Hello.cs'
    [IO.File]::WriteAllText($csharpFile, 'using System; class Program { static void Main() { Console.WriteLine("SANDBOX_CSHARP_OK"); } }', $utf8)
    $csharpOutput = (& $hluk run --initrd (Join-Path $images 'dotnet-jit.cpio') --scratch-mb 768 $csharpFile 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or $csharpOutput -notmatch '(?m)^SANDBOX_CSHARP_OK\r?$') {
        throw "C# did not execute successfully in a guest micro-VM: $csharpOutput"
    }
    Write-Host 'Hyperlight C#/.NET JIT guest smoke passed.'

    $powershellFile = Join-Path $workspace 'Hello.ps1'
    $powershellBootstrap = [IO.File]::ReadAllText((Join-Path $root 'src/LocalGPT/Services/HyperlightPowerShellBootstrap.ps1'))
    $powershellSource = @'
#requires -Version 7.0
param([string]$Marker = 'SANDBOX_POWERSHELL_OK')
$ErrorActionPreference = 'Stop'
if ((Join-Path $PSScriptRoot 'child') -ne '/tmp/child') { throw 'Unexpected script-relative path.' }
@{ marker = $Marker } | ConvertTo-Json -Compress
Write-Output $Marker
'@
    $powershellPayload = [Convert]::ToBase64String($utf8.GetBytes($powershellSource))
    [IO.File]::WriteAllText($powershellFile, $powershellBootstrap.Replace('__LOCALGPT_SCRIPT__', $powershellPayload), $utf8)
    $powershellErrorPath = Join-Path $workspace 'powershell.stderr'
    $powershellOutput = (& $hluk run --initrd (Join-Path $images 'powershell.cpio') --scratch-mb 1024 $powershellFile 2>$powershellErrorPath | Out-String)
    $powershellExit = $LASTEXITCODE
    $powershellError = [IO.File]::ReadAllText($powershellErrorPath)
    if ($powershellExit -ne 0 -or $powershellError -or $powershellOutput -notmatch '(?m)^SANDBOX_POWERSHELL_OK\r?$' -or
        $powershellOutput -notmatch '(?m)^\{"marker":"SANDBOX_POWERSHELL_OK"\}\r?$') {
        throw "PowerShell standard cmdlets failed in the guest micro-VM: $powershellOutput $powershellError"
    }
    $powershellPayload = [Convert]::ToBase64String($utf8.GetBytes('exit 7'))
    [IO.File]::WriteAllText($powershellFile, $powershellBootstrap.Replace('__LOCALGPT_SCRIPT__', $powershellPayload), $utf8)
    & $hluk run --initrd (Join-Path $images 'powershell.cpio') --scratch-mb 1024 $powershellFile
    if ($LASTEXITCODE -ne 7) { throw 'The PowerShell guest lost the submitted script exit code.' }
    Write-Host 'Hyperlight PowerShell standard cmdlets, script parameters and exit code passed.'

    $runtimeSmoke = @(
        @{ Id = 'node'; File = 'smoke.js'; Scratch = 512; Marker = 'SANDBOX_NODE_OK'; Source = 'console.log("SANDBOX_NODE_OK")' },
        @{ Id = 'quickjs'; File = 'smoke.mjs'; Scratch = 128; Marker = 'SANDBOX_QUICKJS_OK'; Source = 'console.log("SANDBOX_QUICKJS_OK")' },
        @{ Id = 'php'; File = 'smoke.php'; Scratch = 256; Marker = 'SANDBOX_PHP_OK'; Source = '<?php echo "SANDBOX_PHP_OK\n";' },
        @{ Id = 'java'; File = 'Smoke.java'; Scratch = 768; Marker = 'SANDBOX_JAVA_OK'; Source = 'System.out.println("SANDBOX_JAVA_OK");' },
        @{ Id = 'bash'; File = 'smoke.sh'; Scratch = 128; Marker = 'SANDBOX_BASH_OK'; Source = 'printf "SANDBOX_BASH_OK\n"' }
    )
    foreach ($fixture in $runtimeSmoke) {
        $file = Join-Path $workspace $fixture.File
        [IO.File]::WriteAllText($file, $fixture.Source, $utf8)
        $cpio = Join-Path $images ($fixture.Id + '.cpio')
        $output = (& $hluk run --initrd $cpio --scratch-mb $fixture.Scratch $file 2>&1 | Out-String)
        if ($LASTEXITCODE -ne 0 -or $output -notmatch ('(?m)^' + $fixture.Marker + '\r?$')) {
            throw "$($fixture.Id) did not execute successfully in a guest micro-VM: $output"
        }
        Write-Host "Hyperlight $($fixture.Id) guest smoke passed."
    }

    # Exercise the shipped starter and validation code inside the Node guest. No plugin registration or host execution.
    $pluginSource = [IO.File]::ReadAllText((Join-Path $root 'src/LocalGPT/Runtime/Plugins/HyperlightWebAssemblyPluginHost.cs'))
    function Read-WasiGuestLiteral([string]$Name) {
        $pattern = '(?s)const string ' + [regex]::Escape($Name) + ' = """\r?\n(.*?)\r?\n\s*""";'
        $found = [regex]::Matches($pluginSource, $pattern)
        if ($found.Count -ne 1) { throw "Expected one WASI literal $Name. Found $($found.Count)." }
        return $found[0].Groups[1].Value
    }
    $starter = [Convert]::ToBase64String($utf8.GetBytes((Read-WasiGuestLiteral 'StarterSource')))
    $setup = Read-WasiGuestLiteral 'WasiSetup'
    $compiler = [IO.File]::ReadAllText((Join-Path $bundle 'wabt/wabt.js'))
    $wasiFile = Join-Path $workspace 'plugin.js'
    $wasiTest = @'
const guestArgs = ['plugin.wasm','{}'];
__SETUP__
(async () => {
    const wabt = await WabtModule();
    const wat = wabt.parseWat('plugin.wat', Buffer.from('__STARTER__','base64').toString('utf8'));
    try {
        wat.resolveNames();
        wat.validate();
        const bytes = Buffer.from(wat.toBinary({}).buffer);
        const instance = new WebAssembly.Instance(validate(bytes), {wasi_snapshot_preview1: wasi.wasiImport});
        process.exitCode = wasi.start(instance);
    } finally { wat.destroy(); }
})().catch(() => { process.exitCode = 1; });
'@
    [IO.File]::WriteAllText($wasiFile, $compiler + [Environment]::NewLine + $wasiTest.Replace('__SETUP__',$setup).Replace('__STARTER__',$starter), $utf8)
    $wasiOutput = (& $hluk run --initrd (Join-Path $images 'node.cpio') --scratch-mb 512 $wasiFile 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or $wasiOutput -notmatch '(?m)^Hello from Hyperlight\r?$') {
        throw "Hyperlight WASI starter did not return the expected output. Exit $LASTEXITCODE."
    }
    Write-Host 'Hyperlight Node guest compiled and executed the WASI starter.'

    $networkFile = Join-Path $workspace 'no-network.py'
    [IO.File]::WriteAllText($networkFile, @'
import socket
try:
    socket.create_connection(("1.1.1.1", 80), timeout=2)
except OSError:
    print("SANDBOX_NETWORK_DENIED")
else:
    raise RuntimeError("Guest unexpectedly reached the network")
'@, $utf8)
    $networkOutput = (& $hluk run --initrd (Join-Path $images 'python.cpio') --scratch-mb 256 $networkFile 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or $networkOutput -notmatch '(?m)^SANDBOX_NETWORK_DENIED\r?$') {
        throw "Guest outbound network isolation did not pass: $networkOutput"
    }
    Write-Host 'Hyperlight guest network-denial smoke passed.'
}
finally {
    if (Test-Path -LiteralPath $workspace) { [IO.Directory]::Delete($workspace, $true) }
}
