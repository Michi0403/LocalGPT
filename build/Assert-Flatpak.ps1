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
foreach ($name in 'Resolve-ReleaseProfile','Get-RequiredRuntimeArtifactNames','Get-RuntimeResumeKey') {
    $functions = @($release.FindAll({param($item)
        $item -is [Management.Automation.Language.FunctionDefinitionAst] -and $item.Name -ceq $name
    },$false))
    if ($functions.Count -ne 1) { throw "Expected one $name. Found $($functions.Count)." }
    . ([scriptblock]::Create($functions[0].Extent.Text))
}
$script:releaseSourceFingerprint = 'metadata-check'
$Configuration = 'Release'
$WireProtocolVersion = $ReleasePackagingVersion = 'metadata-check'
$IncludeWindowsWrapper = $UseBundledWireProtocolPackage = $UseContainerPackaging = $ProvisionNativePackagingTools = $false
$IncludeFlatpak = $RequireOptionalNativePackages = $false
$defaultKey = Get-RuntimeResumeKey
foreach ($rid in 'linux-x64','linux-arm64','win-x64','osx-arm64') {
    $IncludeFlatpak = $RequireOptionalNativePackages = $false
    $normal = @(Get-RequiredRuntimeArtifactNames $rid '1.2.3')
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
Write-Host 'Verified release declarations, optional package names, DEB helper and resume keys.'
