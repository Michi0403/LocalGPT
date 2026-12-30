# Package an already published self-contained runtime. This CLI manifest does not run flatpak-builder.
[CmdletBinding(DefaultParameterSetName='Inspect')]
param(
    [Parameter(Mandatory)][ValidateSet('linux-x64','linux-arm64')][string]$Rid,
    [Parameter(ParameterSetName='Inspect')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Inspect')][switch]$CheckHost,
    [Parameter(Mandatory,ParameterSetName='Bundle')][string]$WorkingPayload,
    [Parameter(Mandatory,ParameterSetName='Bundle')][string]$Destination
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$spec = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
$id = $spec.'app-id'
$command = $spec.command
$platform = $spec.runtime
$branch = $spec.'runtime-version'
$architecture = if ($Rid -eq 'linux-x64') { 'x86_64' } else { 'aarch64' }
$permissions = @($spec.'finish-args')
$desktop = Join-Path $PSScriptRoot "$id.desktop"
$metadata = Join-Path $PSScriptRoot "$id.metainfo.xml"
$launcher = Join-Path $PSScriptRoot 'launch.sh'
$icon = Join-Path $root $spec.icon
$notice = Join-Path $root $spec.notices
$license = Join-Path $root 'LICENSE.MD'
if ($id -cne 'io.github.Michi0403.LocalGPT' -or $command -cne 'localgpt' -or
    $spec.product -cne 'LocalGPT' -or $spec.executable -cne 'LocalGPT' -or
    $spec.notices -cne 'THIRD-PARTY-NOTICES.txt' -or $spec.icon -cne 'docs/templates/localgpt/public/logo.svg' -or
    $platform -cne 'org.freedesktop.Platform' -or $branch -cnotmatch '^\d{2}\.\d{2}$' -or
    ($permissions -join '|') -cne '--share=network|--device=dri|--device=kvm|--filesystem=~/.local/share/LocalGPT:create') {
    throw 'Unexpected Flatpak identity, runtime, file or permission.'
}
foreach ($file in $desktop,$metadata,$launcher,$icon,$notice,$license) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -eq 0) { throw "Missing $file" }
}
$entry = Get-Content -LiteralPath $desktop
foreach ($key in "Exec=$command","Icon=$id",'Terminal=true') {
    $field = $key.Split('=')[0] + '='
    $values = @($entry | Where-Object { $_.StartsWith($field,[StringComparison]::Ordinal) })
    if ($values.Count -ne 1 -or $values[0] -cne $key) { throw "Invalid desktop $field count $($values.Count) or value." }
}
[xml]$xml = Get-Content -LiteralPath $metadata -Raw
$ratings = @($xml.component.SelectNodes('content_rating'))
if ($ratings.Count -ne 1) { throw "Expected one content rating, found $($ratings.Count)." }
if ($ratings[0].GetAttribute('type') -cne 'oars-1.1' -or !$ratings[0].SelectSingleNode('content_attribute')) {
    throw 'Review the OARS 1.1 content attributes before packaging.'
}
if ($xml.component.id -cne $id -or $xml.component.launchable.InnerText -cne "$id.desktop" -or
    $xml.component.provides.binary -cne $command) { throw 'Incorrect AppStream identity.' }
$launch = [IO.File]::ReadAllText($launcher)
foreach ($clause in @($id,'mountpoint -q "$profile"','export XDG_DATA_HOME="$data"',"cd /app/lib/$command",'exec ./LocalGPT "$@"')) {
    $count = [regex]::Matches($launch,[regex]::Escape($clause)).Count
    if ($count -ne 1) { throw "Expected one Flatpak launcher clause '$clause', found $count." }
}
if ($CheckOnly) { Write-Host "Verified $id metadata for $Rid."; return }
if (!$CheckHost -and $PSCmdlet.ParameterSetName -ne 'Bundle') { throw 'Select -CheckOnly, -CheckHost or a bundle destination.' }
if (![Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Linux)) {
    throw 'Flatpak packaging needs a native Linux builder.'
}
$tool = (Get-Command flatpak -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$hostArch = @(& $tool --default-arch)
if ($LASTEXITCODE -ne 0 -or $hostArch.Count -ne 1 -or
    ($hostArch[0] -cne $architecture -and !($hostArch[0] -ceq 'x86_64' -and $architecture -ceq 'aarch64'))) {
    throw "Unsupported Linux builder for $Rid."
}
function Invoke-Flatpak([string[]]$Arguments) {
    & $tool @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "flatpak $($Arguments[0]) failed with code $LASTEXITCODE." }
}
# Cross-packaging uses a prepublished payload. No target code executes on the build host.
$expectedRuntime = "$platform/$architecture/$branch"
$runtimeRef = @(& $tool info "--arch=$architecture" --show-ref "$platform//$branch")
if ($LASTEXITCODE -ne 0 -or $runtimeRef.Count -ne 1 -or $runtimeRef[0] -cne "runtime/$expectedRuntime") {
    throw "Install the $platform//$branch runtime for $architecture first."
}
if ($CheckHost) { Write-Host "$id targets $expectedRuntime on $($hostArch[0])."; return }

function Assert-FlatpakRuntime([string[]]$Lines,[string]$Expected) {
    $values = @($Lines | Where-Object { $_ -cmatch '^runtime=' })
    if ($values.Count -ne 1 -or $values[0] -cne "runtime=$Expected") {
        throw "Expected one Flatpak runtime $Expected, found $($values.Count) runtime entries."
    }
}

# Consume only the temporary working payload created by NativeReleasePackaging after all other formats.
$output = Split-Path -Parent $Destination
if ((Split-Path -Parent $WorkingPayload) -cne $output -or
    (Split-Path -Leaf $WorkingPayload) -cnotmatch '^\.payload-[a-f0-9]{32}$' -or
    (Split-Path -Leaf $Destination) -cnotmatch "^LocalGPT-[0-9]+\.[0-9]+\.[0-9]+-$Rid-full\.flatpak$" -or
    (Test-Path -LiteralPath $Destination) -or (Get-Item -LiteralPath $WorkingPayload -Force).LinkType) {
    throw 'Expected a fresh native packaging destination and its disposable working payload.'
}
$binary = Join-Path $WorkingPayload $spec.executable
if (@(Get-ChildItem -LiteralPath $WorkingPayload -Force -Recurse -Attributes ReparsePoint).Count) { throw 'Linked Flatpak payload entries are unsupported.' }
$header = Get-Content -LiteralPath $binary -AsByteStream -TotalCount 20
$machine = if ($architecture -eq 'x86_64') { 62 } else { 183 }
if ($header.Count -ne 20 -or ($header[0..5] -join ',') -cne '127,69,76,70,2,1' -or
    $header[18] -ne $machine -or $header[19] -ne 0 -or
    !([IO.File]::GetUnixFileMode($binary) -band [IO.UnixFileMode]::UserExecute)) { throw "Invalid $Rid executable." }
# Validate the actual Full payload after native packaging has set its Unix modes.
& (Join-Path $root 'build/Provision-HyperlightGuestRuntimes.ps1') -LauncherOnly -OutputDirectory $WorkingPayload -TargetRuntimeIdentifier $Rid -Mode Release -VerifyOnly
$driver = Join-Path $WorkingPayload 'hyperlight/bin/hluk'
if (!([IO.File]::GetUnixFileMode($driver) -band [IO.UnixFileMode]::UserExecute)) {
    throw "The $Rid Hyperlight launcher is not executable."
}
$work = Join-Path $output ('flatpak-build-' + [guid]::NewGuid().ToString('N'))
$tree = Join-Path $work 'build'
$repository = Join-Path $work 'repository'
$bundle = Join-Path $work "$id.flatpak"
New-Item -ItemType Directory -Path $work | Out-Null
try {
    # No compiler runs in the sandbox. The installed Platform can serve as both build base and runtime.
    Invoke-Flatpak @('build-init',"--arch=$architecture",$tree,$id,$platform,$platform,$branch)
    Assert-FlatpakRuntime -Lines (Get-Content -LiteralPath (Join-Path $tree 'metadata')) -Expected $expectedRuntime
    $files = Join-Path $tree 'files'
    $licenses = Join-Path $files "share/licenses/$id"
    foreach ($path in 'bin','lib','share/applications','share/metainfo','share/icons/hicolor/scalable/apps',"share/licenses/$id") {
        New-Item -ItemType Directory -Force -Path (Join-Path $files $path) | Out-Null
    }
    [IO.Directory]::Move($WorkingPayload,(Join-Path $files "lib/$command"))
    $target = Join-Path $files "bin/$command"
    [IO.File]::WriteAllText($target,$launch.Replace("`r`n","`n"),[Text.UTF8Encoding]::new($false))
    & chmod 755 -- $target
    if ($LASTEXITCODE -ne 0) { throw 'Cannot set Flatpak launcher permissions.' }
    Copy-Item -LiteralPath $desktop -Destination (Join-Path $files 'share/applications')
    Copy-Item -LiteralPath $metadata -Destination (Join-Path $files 'share/metainfo')
    Copy-Item -LiteralPath $icon -Destination (Join-Path $files "share/icons/hicolor/scalable/apps/$id.svg")
    Copy-Item -LiteralPath $notice,$license -Destination $licenses
    Invoke-Flatpak (@('build-finish',"--command=$command") + $permissions + @($tree))
    Invoke-Flatpak @('build-export',"--arch=$architecture",$repository,$tree,'stable')
    Invoke-Flatpak @('build-bundle',"--arch=$architecture",$repository,$bundle,$id,'stable')
    if ((Get-Item -LiteralPath $bundle).Length -lt 1048576) { throw 'Flatpak bundle is unexpectedly small.' }
    [IO.File]::Move($bundle,$Destination)
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
