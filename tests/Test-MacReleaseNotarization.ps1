Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
foreach ($file in @('Build-Release.ps1', 'build/NativeReleasePackaging.ps1', 'build/NativeReleaseText.Common.ps1')) {
    $tokens = $null
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $root $file), [ref]$tokens, [ref]$errors)
    if ($errors) { throw ($errors | Out-String) }
    # Load the production functions without starting a build or contacting Apple.
    $functions = $ast.FindAll({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] }, $false)
    . ([scriptblock]::Create(($functions.Extent.Text -join "`n")))
}

function Assert-Equal($Expected, $Actual) {
    if ($Expected -cne $Actual) { throw "Expected [$Expected], got [$Actual]." }
}

$FinalizeMacArtifact = 'dmg'
$calls = [Collections.Generic.List[string]]::new()
$statuses = [Collections.Generic.Queue[string]]::new()
@('timeout', '', 'In Progress', 'Accepted', 'Invalid') | ForEach-Object { $statuses.Enqueue($_) }
function Get-ExternalCommandPath($Name) { return 'xcrun' }
function Get-MacNotaryArguments { return @('--keychain-profile', 'fixture') }
function Get-EnvironmentText($Name) { return $null }
function Start-Sleep {
    param($Seconds)
    if ($calls.Count -gt 8) { throw 'Notarization did not reach a decision within the fixture calls.' }
}
function Invoke-MacNotaryToolOnce($Operation, $Arguments) {
    $command = $Arguments[0]
    $calls.Add($command)
    switch ($command) {
        history {
            $entries = @()
            # Apple publishes the submission only on the second reconciliation query.
            if ($calls.Count -ge 4) {
                $entries = @(@{ id = 'test-id'; name = 'sample.dmg'; createdDate = [DateTime]::UtcNow.ToString('O'); status = 'In Progress' })
            }
            return [pscustomobject]@{ ExitCode = 0; Output = @((@{history = $entries} | ConvertTo-Json -Compress)); Details = '' }
        }
        submit { return [pscustomobject]@{ ExitCode = 1; Output = @(); Details = 'Ambiguous upload response' } }
        info {
            $value = $statuses.Dequeue()
            if ($value -eq 'timeout') { return [pscustomobject]@{ ExitCode = 124; Output = @(); Details = 'Simulated query timeout' } }
            return [pscustomobject]@{ ExitCode = 0; Output = @((@{status = $value} | ConvertTo-Json -Compress)); Details = '' }
        }
        log {
            Set-Content -LiteralPath $Arguments[-1] -Value '{"status":"Invalid"}'
            return [pscustomobject]@{ ExitCode = 0; Output = @(); Details = '' }
        }
        default { throw "Unexpected notarytool call $command." }
    }
}

$fixtureDirectory = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-notary-fixture-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureDirectory | Out-Null
try {
    $artifact = Join-Path $fixtureDirectory 'sample.dmg'
    Set-Content -LiteralPath $artifact -Value 'Package bytes'
    Assert-Equal 'test-id' (Ensure-MacNotarySubmissionAccepted $artifact)
    Assert-Equal 'accepted' (Get-MacNotaryState $artifact).phase
    Assert-Equal 'history submit history history info info info info' ($calls -join ' ')

    $rejection = ''
    try { Ensure-MacNotarySubmissionAccepted $artifact }
    catch { $rejection = $_.Exception.Message }
    Assert-Equal $true ($rejection.Contains("terminal status 'Invalid'"))
    Assert-Equal $true (Test-Path -LiteralPath "$artifact.notary-log.json")
    Assert-Equal 1 @($calls | Where-Object { $_ -eq 'submit' }).Count
}
finally { Remove-Item -LiteralPath $fixtureDirectory -Recurse -Force }

$events = [Collections.Generic.List[string]]::new()
$summary = ''
try {
    Invoke-MacCoordinatedReleaseWork -Runtimes @('osx-x64', 'win-x64', 'osx-arm64') -Publish {
        param($rid)
        $events.Add("package-$rid")
        if ($rid -eq 'win-x64') { throw 'Simulated Windows packaging failure' }
    } -Finalize {
        param($rid, $kind)
        $events.Add("finalize-$rid-$kind")
        if ($rid -eq 'osx-x64' -and $kind -eq 'dmg') { throw 'Simulated Apple rejection' }
    }
}
catch { $summary = $_.Exception.Message }
Assert-Equal 'package-osx-x64 package-win-x64 package-osx-arm64 finalize-osx-x64-dmg finalize-osx-x64-pkg finalize-osx-arm64-dmg finalize-osx-arm64-pkg' ($events -join ' ')
Assert-Equal $true ($summary.Contains('Simulated Windows packaging failure') -and $summary.Contains('Simulated Apple rejection'))

$verifyCalls = [Collections.Generic.List[string]]::new()
$delays = [Collections.Generic.List[int]]::new()
function Get-ExternalCommandPath($Name) {
    Assert-Equal 'hdiutil' $Name
    return 'Invoke-DiskImageFixture'
}
function Invoke-DiskImageFixture($Operation, $Path) {
    $verifyCalls.Add("$Operation $Path")
    $global:LASTEXITCODE = if ($verifyCalls.Count -eq $successOnAttempt) { 0 } else { 1 }
}
function Start-Sleep {
    param($Seconds)
    $delays.Add($Seconds)
}

$successOnAttempt = 2
Assert-Equal $true (Test-MacDiskImage 'sample.dmg' -Quiet)
Assert-Equal 'verify sample.dmg;verify sample.dmg' ($verifyCalls -join ';')
Assert-Equal '1' ($delays -join ',')

$verifyCalls.Clear()
$delays.Clear()
$successOnAttempt = 0
Assert-Equal $false (Test-MacDiskImage 'sample.dmg' -Quiet)
Assert-Equal 3 $verifyCalls.Count
Assert-Equal '1,2' ($delays -join ',')

Write-Host 'Sequential macOS notarization and disk image verification regression checks passed.'

$appFixture = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-hluk-signing-' + [Guid]::NewGuid().ToString('N'))
$binary = Join-Path $appFixture 'Contents/Resources/app/hyperlight/bin/hluk'
$manifest = Join-Path $appFixture 'Contents/Resources/app/hyperlight/runtimes/manifest.json'
$isMacHost = $true
$script:MacApplicationSigningIdentity = ''
$signingCalls = [Collections.Generic.List[string]]::new()
function Resolve-MacDistributionSigning { }
function Get-ExternalCommandPath($Name) {
    Assert-Equal 'codesign' $Name
    return 'Invoke-CodeSignFixture'
}
function Invoke-CodeSignFixture {
    if ($args[-1] -eq $binary) {
        Assert-Equal $true ($args -contains '--preserve-metadata=entitlements')
        $signingCalls.Add('binary')
        [IO.File]::AppendAllText($binary, 'signature')
    }
    elseif ($args -contains '--deep') {
        $signingCalls.Add('deep-app')
        [IO.File]::AppendAllText($binary, 'deep-signature')
    }
    else {
        $signingCalls.Add('seal-app')
        Get-MacHyperlightSigningReceipt $appFixture | Out-Null
    }
    $global:LASTEXITCODE = 0
}
try {
    New-Item -ItemType Directory -Force -Path (Split-Path $binary), (Split-Path $manifest) | Out-Null
    [IO.File]::WriteAllText($binary, 'verified upstream binary')
    $fixtureReceipt = @{ Version = '0.19.1'; BinarySha256 = 'wrong'; Images = @{ python = 'guest-digest' } }
    Write-Utf8NoBom $manifest ($fixtureReceipt | ConvertTo-Json -Depth 5)
    $rejection = ''
    try { Sign-MacBundle $appFixture } catch { $rejection = $_.Exception.Message }
    Assert-Equal $true ($rejection.Contains('does not match its provisioning receipt'))
    Assert-Equal 0 $signingCalls.Count

    $fixtureReceipt.BinarySha256 = (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash
    Write-Utf8NoBom $manifest ($fixtureReceipt | ConvertTo-Json -Depth 5)
    Sign-MacBundle $appFixture
    Assert-Equal 'binary deep-app seal-app' ($signingCalls -join ' ')
    $sealed = (Get-MacHyperlightSigningReceipt $appFixture).Manifest
    Assert-Equal '0.19.1' $sealed.Version
    Assert-Equal 'guest-digest' $sealed.Images.python
}
finally { Remove-Item -LiteralPath $appFixture -Recurse -Force }
Write-Host 'macOS Hyperlight receipt verified before signing and sealed after signing.'
