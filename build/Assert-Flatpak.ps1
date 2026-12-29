# Load only declaration functions. Do not initialize a build or touch release artifacts.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
function Get-ScriptTree([string]$Relative) {
    $tokens = $errors = $null
    $path = Join-Path $root $Relative
    $tree = [Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
    if ($errors.Count) { throw "$Relative has $($errors.Count) syntax errors. $($errors[0].Message)" }
    return $tree
}
$release = Get-ScriptTree 'Build-Release.ps1'
$native = Get-ScriptTree 'build/NativeReleasePackaging.ps1'
# On Unix a dot-prefixed staging folder is hidden, including when addressed by its literal path.
$bundle = Get-ScriptTree 'build/flatpak/Build-Flatpak.ps1'
$runtimeChecks = @($bundle.FindAll({param($item)
    $item -is [Management.Automation.Language.FunctionDefinitionAst] -and $item.Name -ceq 'Assert-FlatpakRuntime'
}, $false))
if ($runtimeChecks.Count -ne 1) { throw "Expected one runtime guard, found $($runtimeChecks.Count)." }
. ([scriptblock]::Create($runtimeChecks[0].Extent.Text))
$arm = 'org.freedesktop.Platform/aarch64/25.08'
Assert-FlatpakRuntime -Lines @('[Application]',"runtime=$arm") -Expected $arm
foreach ($invalid in @('name=app'),@("runtime=$arm","runtime=$arm"),@('runtime=org.freedesktop.Platform/x86_64/25.08')) {
    $rejected = $false
    try { Assert-FlatpakRuntime -Lines $invalid -Expected $arm }
    catch { if ($_.Exception.Message -notlike 'Expected one Flatpak runtime*') { throw }; $rejected = $true }
    if (!$rejected) { throw 'Accepted missing, duplicate or wrong-architecture Flatpak runtime.' }
}
$payloadLookups = @($bundle.FindAll({param($item)
    $item -is [Management.Automation.Language.CommandAst] -and $item.GetCommandName() -eq 'Get-Item' -and
    $item.CommandElements.Extent.Text -ccontains '$WorkingPayload'
}, $true))
if ($payloadLookups.Count -ne 1) { throw "Expected one Flatpak payload lookup, found $($payloadLookups.Count)." }
if ($payloadLookups[0].CommandElements.Extent.Text -notcontains '-Force') { throw 'Inspect hidden Flatpak payloads with -Force.' }
foreach ($tree in $release,$native) {
    $matchesFound = @($tree.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'IncludeFlatpak' })
    if ($matchesFound.Count -ne 1 -or $matchesFound[0].DefaultValue) { throw "Expected one opt-in switch, found $($matchesFound.Count)." }
}
foreach ($name in 'Get-HostDefaultRuntimes','Resolve-ReleaseProfile','Get-RequiredRuntimeArtifactNames','Get-RuntimeResumeKey') {
    $functions = @($release.FindAll({param($item)
        $item -is [Management.Automation.Language.FunctionDefinitionAst] -and $item.Name -ceq $name
    },$false))
    if ($functions.Count -ne 1) { throw "Expected one $name. Found $($functions.Count)." }
    . ([scriptblock]::Create($functions[0].Extent.Text))
}
$skipSwitch = @($release.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'SkipLinux' })
if ($skipSwitch.Count -ne 1 -or $skipSwitch[0].DefaultValue) { throw "Expected one opt-in SkipLinux switch, found $($skipSwitch.Count)." }
$windows = @('win-x64','win-x86','win-arm64')
$mac = @('osx-x64','osx-arm64')
$linux = @('linux-x64','linux-arm64')
foreach ($family in 'macOS','Windows','Linux') {
    $normalTargets = @(Get-HostDefaultRuntimes -HostFamily $family)
    $expectedTargets = switch ($family) {
        'macOS' { $mac + $linux + $windows }
        'Windows' { $windows }
        'Linux' { $linux }
    }
    if (($normalTargets -join '|') -cne ($expectedTargets -join '|')) { throw "Wrong default targets on $family." }
    if ($family -eq 'Linux') {
        $rejected = $false
        try { Get-HostDefaultRuntimes -HostFamily $family -WithoutLinux }
        catch { if ($_.Exception.Message -notlike 'A Linux host requires*') { throw }; $rejected = $true }
        if (!$rejected) { throw 'Linux must not build an empty target list.' }
    } else {
        $splitTargets = @(Get-HostDefaultRuntimes -HostFamily $family -WithoutLinux)
        $expectedSplit = @($normalTargets | Where-Object { $_ -notin $linux })
        if (($splitTargets -join '|') -cne ($expectedSplit -join '|')) { throw "Wrong delegated targets on $family." }
    }
}
$script:releaseSourceFingerprint = 'metadata-check'
$wireIdentity = @{ Sha256 = 'a' * 64 }
$Configuration = 'Release'
$WireProtocolVersion = $ReleasePackagingVersion = 'metadata-check'
$IncludeWindowsWrapper = $UseBundledWireProtocolPackage = $UseContainerPackaging = $ProvisionNativePackagingTools = $false
$IncludeArchPackage = $IncludeFlatpak = $RequireOptionalNativePackages = $false
$defaultKey = Get-RuntimeResumeKey
$wireIdentity.Sha256 = 'b' * 64
if ((Get-RuntimeResumeKey) -ceq $defaultKey) { throw 'A different 1-Wire build must invalidate the runtime cache.' }
$wireIdentity.Sha256 = 'a' * 64
foreach ($rid in 'linux-x64','linux-arm64','win-x64','osx-arm64') {
    $IncludeArchPackage = $IncludeFlatpak = $RequireOptionalNativePackages = $false
    $normal = @(Get-RequiredRuntimeArtifactNames $rid '1.2.3')
    $IncludeArchPackage = $true
    if ((Get-RuntimeResumeKey) -ceq $defaultKey) { throw 'Arch packages must invalidate cached builds.' }
    $withArch = @(Get-RequiredRuntimeArtifactNames $rid '1.2.3')
    $archNames = @($withArch | Where-Object { $_ -clike '*.pkg.tar.zst' })
    if ($rid.StartsWith('linux-')) {
        $arch = if ($rid -eq 'linux-x64') { 'x86_64' } else { 'aarch64' }
        if ($archNames.Count -ne 1 -or $archNames[0] -cne "localgpt-1.2.3-1-$arch.pkg.tar.zst") { throw "Invalid Arch package list for $rid." }
    } elseif ($archNames.Count) { throw "Unexpected Arch package for $rid." }
    $IncludeArchPackage = $false
    $IncludeFlatpak = $true
    if ((Get-RuntimeResumeKey) -ceq $defaultKey) { throw 'Flatpak must invalidate cached runtime builds.' }
    $extra = @(Get-RequiredRuntimeArtifactNames $rid '1.2.3')
    $expected = $normal
    if ($rid.StartsWith('linux-')) {
        $base = "LocalGPT-1.2.3-$rid-full"
        if ("$base.deb" -cnotin $normal -or "$base.tar.gz" -cnotin $normal -or "$base.flatpak" -cin $normal) {
            throw "Incorrect default Linux artifact list for $rid."
        }
        $expected += "$base.flatpak"
        & (Join-Path $PSScriptRoot 'flatpak/Build-Flatpak.ps1') -Rid $rid -CheckOnly
    }
    if (($extra -join '|') -cne ($expected -join '|')) { throw "Changed unrelated package names for $rid." }
    $RequireOptionalNativePackages = $true
    if ($rid.StartsWith('linux-')) { $expected += "$base.rpm","$base.AppImage" }
    if (((Get-RequiredRuntimeArtifactNames $rid '1.2.3') -join '|') -cne ($expected -join '|')) { throw "Wrong strict package list for $rid." }
}
# The packager writes archive permissions from --executable, independently of the source file mode.
$debAssignments = @($native.FindAll({param($item)
    $item -is [Management.Automation.Language.AssignmentStatementAst] -and
    $item.Left.Extent.Text -ceq '$debArgs' -and $item.Operator -eq [Management.Automation.Language.TokenKind]::Equals
}, $true))
if ($debAssignments.Count -ne 1) { throw "Expected one Debian argument list, found $($debAssignments.Count)." }
$helperFlags = [regex]::Matches($debAssignments[0].Right.Extent.Text, "'--executable',\s*'install-dependencies\.sh'").Count
if ($helperFlags -ne 1) { throw "Expected one executable DEB dependency helper, found $helperFlags." }
$debRepack = @($native.FindAll({param($item)
    $item -is [Management.Automation.Language.CommandAst] -and $item.GetCommandName() -ceq 'New-NativeDeb'
}, $true))
if ($debRepack.Count -ne 1) { throw "Expected one native Debian repack, found $($debRepack.Count)." }
$testCalls = @($release.FindAll({param($item)
    $item -is [Management.Automation.Language.CommandAst] -and $item.GetCommandName() -ceq 'Test-LinuxReleasePackages'
}, $true))
if ($testCalls.Count -ne 2) { throw "Expected new and resumed Linux package checks, found $($testCalls.Count)." }
Write-Host 'Verified release declarations, optional package names, native DEB repack, install checks and resume keys.'
