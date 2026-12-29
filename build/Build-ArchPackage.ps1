# Build an ALPM archive from the same prepublished payload as the other Linux packages.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('LocalGPT','PublisherStudio')][string]$Product,
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+[.][0-9][.][0-9]$')][string]$Version,
    [Parameter(Mandatory)][ValidateSet('x86_64','aarch64')][string]$Architecture,
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$name = $Product.ToLowerInvariant()
$app = if ($name -eq 'localgpt') { 'LocalGPT' } else { 'PublisherStudio.Web' }
$source = Get-Item -LiteralPath $Payload -Force
$header = Get-Content -LiteralPath (Join-Path $source.FullName $app) -AsByteStream -TotalCount 20
$machine = if ($Architecture -ceq 'x86_64') { 62 } else { 183 }
if ($header.Count -ne 20 -or ($header[0..5] -join ',') -cne '127,69,76,70,2,1' -or
    $header[18] -ne $machine -or $header[19] -ne 0) { throw "Invalid $Architecture payload." }
if ($source.LinkType -or @(Get-ChildItem -LiteralPath $Payload -Recurse -Force -Attributes ReparsePoint).Count) {
    throw 'Arch packaging requires regular files.'
}
$leaf = "$name-$Version-1-$Architecture.pkg.tar.zst"
$destination = Join-Path $OutputDirectory $leaf
if (Test-Path -LiteralPath $destination) { throw "Arch package already exists: $leaf" }
# Do not link, strip, generate debug packages or run target binaries on the build host.
$recipe = @'
pkgname=@NAME@
pkgver=@VERSION@
pkgrel=1
pkgdesc="@PRODUCT@ self-contained Linux application"
arch=('@ARCH@')
license=('Apache-2.0')
depends=('glibc' 'gcc-libs' 'ca-certificates' 'openssl' 'icu' 'krb5' 'tzdata' 'zlib'@MEDIA@)
options=('!strip' '!debug' '!lto' '!purge' '!zipman' 'staticlibs' 'libtool' 'emptydirs')
package() {
    install -dm755 "$pkgdir/opt/$pkgname" "$pkgdir/usr/bin"
    cp -a --no-preserve=ownership "$LINUX_PAYLOAD/." "$pkgdir/opt/$pkgname/"
    printf '#!/bin/sh\nexec /opt/@NAME@/@APP@ "$@"\n' > "$pkgdir/usr/bin/$pkgname"
    chmod 755 "$pkgdir/usr/bin/$pkgname" "$pkgdir/opt/$pkgname/@APP@" "$pkgdir/opt/$pkgname/install-dependencies.sh"
    install -Dm644 "$APP_LICENSE" "$pkgdir/usr/share/licenses/$pkgname/LICENSE.MD"
}
'@
$media = if ($name -eq 'publisherstudio') { " 'ffmpeg' 'fontconfig'" } else { '' }
$recipe = $recipe.Replace('@NAME@',$name).Replace('@VERSION@',$Version).Replace('@ARCH@',$Architecture).Replace('@MEDIA@',$media).Replace('@APP@',$app).Replace('@PRODUCT@',$Product)
$licensePath = Join-Path (Split-Path -Parent $PSScriptRoot) 'LICENSE.MD'
$work = Join-Path $OutputDirectory ('makepkg-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    [IO.File]::WriteAllText((Join-Path $work 'PKGBUILD'),$recipe.Replace("`r`n","`n") + "`n",[Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $work 'makepkg.conf'),". /etc/makepkg.conf`n",[Text.UTF8Encoding]::new($false))
    Push-Location -LiteralPath $work
    try {
        # The target runtime dependencies are resolved on the installation machine by pacman.
        & env "CARCH=$Architecture" "LINUX_PAYLOAD=$($source.FullName)" "APP_LICENSE=$licensePath" "PKGDEST=$work" "BUILDDIR=$work" 'PKGEXT=.pkg.tar.zst' 'PACKAGER=Unknown Packager' makepkg --config "$work/makepkg.conf" --nodeps --nosign --noconfirm --nocolor | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "makepkg failed for $leaf." }
        $info = @(& bsdtar -xOf $leaf .PKGINFO)
        if ($LASTEXITCODE -ne 0 -or "pkgname = $name" -cnotin $info -or "pkgver = $Version-1" -cnotin $info -or "arch = $Architecture" -cnotin $info) {
            throw "Incorrect package identity for $leaf."
        }
    } finally { Pop-Location }
    [IO.File]::Move((Join-Path $work $leaf),$destination)
    $destination
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
