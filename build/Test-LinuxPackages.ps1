# Verify one versioned Linux package set using cached official images. Never launch either app.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$VersionDirectory,
    [Parameter(Mandatory)][ValidateSet('linux-x64','linux-arm64')][string]$Runtime,
    [ValidateSet('Auto','Require')][string]$Mode = 'Require'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$product = 'LocalGPT'
$app = 'LocalGPT'
$name = $product.ToLowerInvariant()
$folder = Get-Item -LiteralPath $VersionDirectory -Force
$version = $folder.Name
if (!$folder.PSIsContainer -or $folder.LinkType -or $folder.FullName.Contains(':') -or
    $version -cnotmatch '^[0-9]+[.][0-9][.][0-9]$') { throw 'Expected a regular release version directory.' }
$arch = if ($Runtime -eq 'linux-x64') { 'x86_64' } else { 'aarch64' }
$debArch = if ($Runtime -eq 'linux-x64') { 'amd64' } else { 'arm64' }
$base = "$product-$version-$Runtime-full"
$cases = @(
    @{ Image='docker.io/library/debian:trixie-slim'; File="$base.deb"; Kind='deb' }
    @{ Image='docker.io/library/ubuntu:24.04'; File="$base.deb"; Kind='deb' }
    @{ Image='registry.fedoraproject.org/fedora:44'; File="$base.rpm"; Kind='rpm' }
    @{ Image='docker.io/library/archlinux:latest'; File="$name-$version-1-$arch.pkg.tar.zst"; Kind='pkg.tar.zst' }
)
function Write-Unavailable([string]$Reason) {
    if ($Mode -eq 'Require') { throw $Reason }
    Write-Warning "Package test skipped. $Reason"
}
$prefix = @()
if ((Test-Path -LiteralPath '/run/host/usr/bin/podman') -and (Get-Command distrobox-host-exec -CommandType Application -ErrorAction SilentlyContinue)) {
    $tool = 'distrobox-host-exec'
    $prefix = @('podman')
} elseif (Get-Command podman -CommandType Application -ErrorAction SilentlyContinue) {
    $tool = 'podman'
} else {
    Write-Unavailable 'Install rootless Podman locally or on the Distrobox host.'
    return
}
$hostInfo = @(& $tool @prefix info --format '{{.Host.Security.Rootless}} {{.Host.Arch}}')
if ($LASTEXITCODE -ne 0 -or $hostInfo.Count -ne 1 -or $hostInfo[0] -cnotmatch '^true (amd64|arm64)$') {
    Write-Unavailable 'Expected a rootless Linux Podman engine on x64 or ARM64.'
    return
}
$hostCpu = $hostInfo[0].Split(' ')[1]
$native = $hostCpu -ceq $debArch
$manifest = [IO.File]::ReadAllLines((Join-Path $folder.FullName 'SHA256SUMS.txt'))
function Get-ReleaseHash([string]$FileName) {
    $entries = @($manifest | Where-Object { $_.EndsWith("  $FileName",[StringComparison]::Ordinal) })
    $path = Join-Path $folder.FullName $FileName
    if ($entries.Count -ne 1 -or $entries[0] -cnotmatch ('^([a-fA-F0-9]{64})  ' + [regex]::Escape($FileName) + '$') -or
        (Get-Item -LiteralPath $path -Force).LinkType) { throw "Missing or ambiguous regular entry for $FileName." }
    return $entries[0].Substring(0,64)
}
$zipName = if ($name -eq 'localgpt') { 'linux' + $Runtime.Substring(6) } else { 'lin' + $Runtime.Substring(6) }
$archivePath = Join-Path $folder.FullName "$zipName.zip"
$archiveHash = Get-ReleaseHash "$zipName.zip"
if ((Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash -ne $archiveHash) { throw 'Application ZIP checksum mismatch.' }
$archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
try {
    $entries = @($archive.Entries | Where-Object { $_.FullName -ceq "$zipName/$app" })
    if ($entries.Count -ne 1) { throw "Expected one apphost, found $($entries.Count)." }
    $stream = $entries[0].Open()
    try {
        $header = New-Object byte[] 20
        $machine = if ($arch -eq 'x86_64') { 62 } else { 183 }
        $stream.ReadExactly($header,0,20)
        if (($header[0..5] -join ',') -cne '127,69,76,70,2,1' -or $header[18] -ne $machine -or $header[19] -ne 0) {
            throw "Unexpected executable architecture in $zipName.zip."
        }
    } finally { $stream.Dispose() }
    $stream = $entries[0].Open()
    try { $appHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash.ToLowerInvariant() }
    finally { $stream.Dispose() }
} finally { $archive.Dispose() }
$scriptText = @'
set -eu
kind=$1 name=$2 ver=$3 arch=$4 debarch=$5 app=$6 native=$7 digest=$8 apphash=$9
pkg="/package.$kind"
export LC_ALL=C DEBIAN_FRONTEND=noninteractive
printf '%s  %s\n' "$digest" "$pkg" | sha256sum -c -
grep '^PRETTY_NAME=' /etc/os-release
quiet() {
    "$@" >/tmp/pkg-check.log 2>&1 || { tail -n 25 /tmp/pkg-check.log >&2; exit 1; }
}
case "$kind" in
    deb)
        test "$(dpkg-deb -f "$pkg" Package)" = "$name"
        test "$(dpkg-deb -f "$pkg" Version)" = "$ver"
        test "$(dpkg-deb -f "$pkg" Architecture)" = "$debarch"
        dpkg-deb --contents "$pkg" >/dev/null
        if [ "$native" = True ]; then
            quiet apt-get update -o APT::Update::Error-Mode=any
            quiet apt-get install -y --no-install-recommends "$pkg"
            test "$(dpkg-query -W -f='${Status} ${Version}' "$name")" = "install ok installed $ver"
            test -z "$(dpkg -V "$name")"
        fi ;;
    rpm)
        rpm -K "$pkg"
        test "$(rpm -qp --qf '%{NAME} %{VERSION} %{ARCH}' "$pkg")" = "$name $ver $arch"
        if [ "$native" = True ]; then
            quiet dnf -y --setopt=install_weak_deps=False install "$pkg"
            rpm -V "$name"
        fi ;;
    pkg.tar.zst)
        test "$(pacman -Qp "$pkg")" = "$name $ver-1"
        bsdtar -xOf "$pkg" .PKGINFO | grep -Fx "arch = $arch"
        if [ "$native" = True ]; then
            quiet pacman -Syu --noconfirm --noprogressbar
            quiet pacman -U --noconfirm --noprogressbar "$pkg"
            pacman -Qkk "$name"
        fi ;;
    *) exit 2 ;;
esac
if [ "$native" != True ]; then echo "Cross-target $arch metadata only. No installation."; exit 0; fi
dir="/opt/$name"
test -x "/usr/bin/$name"
sh -n "/usr/bin/$name"
grep -F "/opt/$name/$app" "/usr/bin/$name" >/dev/null
test -x "$dir/$app"
printf '%s  %s\n' "$apphash" "$dir/$app" | sha256sum -c -
test -x "$dir/install-dependencies.sh"
test -f "$dir/$app.runtimeconfig.json"
if [ "$name" = localgpt ]; then
    test -x "$dir/hyperlight/bin/hluk"
    test -s "$dir/THIRD-PARTY-NOTICES.txt"
    test -z "$(find "$dir" -name '*.cpio' -print -quit)"
else
    test -s "$dir/THIRD-PARTY-NOTICES.md"
fi
for bin in "$dir/$app" "$dir/libcoreclr.so" "$dir/libhostfxr.so" "$dir/libhostpolicy.so"; do
    ldd "$bin" > /tmp/linked
    if grep 'not found' /tmp/linked; then exit 1; fi
done
case "$kind" in
    deb) quiet apt-get purge -y "$name" ;;
    rpm) rpm -e "$name" ;;
    pkg.tar.zst) quiet pacman -R --noconfirm "$name" ;;
esac
test ! -e "/usr/bin/$name"
test ! -e "$dir/$app"
echo "Verified $name $ver ($arch) install, runtime links and removal."
'@
$images = @(& $tool @prefix images --format '{{.Repository}}:{{.Tag}}')
if ($LASTEXITCODE -ne 0) { throw 'Could not list cached Podman images.' }
foreach ($case in $cases) {
    $image = $case.Image
    $file = $case.File
    if ($image -cnotin $images) { Write-Unavailable "Cache $image for $hostCpu with podman pull first."; continue }
    $imagePlatform = @(& $tool @prefix image inspect --format '{{.Architecture}} {{.Os}}' $image)
    if ($LASTEXITCODE -ne 0 -or $imagePlatform.Count -ne 1 -or $imagePlatform[0] -cne "$hostCpu linux") {
        Write-Unavailable "Expected native Linux image $image for $hostCpu."
        continue
    }
    $path = Join-Path $folder.FullName $file
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { Write-Unavailable "Missing $file."; continue }
    $hash = Get-ReleaseHash $file
    Write-Host "Checking $file with $image."
    $options = @('run','--rm','--pull=never','--security-opt=no-new-privileges','--volume',"${path}:/package.$($case.Kind):ro")
    if (!$native) { $options += '--network=none' }
    & $tool @prefix @options $image sh -ec $scriptText.Replace("`r`n","`n") -- $case.Kind $name $version $arch $debArch $app $native.ToString() $hash $appHash
    if ($LASTEXITCODE -ne 0) { throw "$image rejected $file (exit $LASTEXITCODE)." }
}
