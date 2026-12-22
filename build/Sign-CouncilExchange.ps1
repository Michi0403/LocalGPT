# Run locally as the certificate owner. The OS or smart-card provider owns the PIN dialog.
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$Packet,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{40}$')][string]$Thumbprint
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$file = Get-Item -LiteralPath $Packet
if ($file.PSIsContainer -or $file.Length -gt 65536 -or !$file.Length) { throw 'Expected a Council packet up to 64 KiB.' }
$bytes = [IO.File]::ReadAllBytes($file.FullName)
$record = [Text.UTF8Encoding]::new($false,$true).GetString($bytes) | ConvertFrom-Json -AsHashtable -Depth 10
if ($record.header.version -ne 1 -or $record.rows[-1].review.route -ne 'close') { throw 'Verify the completed packet in Council fusion first.' }
$destination = $file.FullName + '.proof.json'
if (Test-Path -LiteralPath $destination) { throw 'A proof already exists. No overwrite.' }
if (!$PSCmdlet.ShouldProcess($file.FullName, 'Countersign the reviewed report with your personal certificate')) { return }
$store = [Security.Cryptography.X509Certificates.X509Store]::new('My','CurrentUser')
$key = $null
try {
    $store.Open([Security.Cryptography.X509Certificates.OpenFlags]::ReadOnly -bor [Security.Cryptography.X509Certificates.OpenFlags]::OpenExistingOnly)
    $found = $store.Certificates.Find([Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint,$Thumbprint,$false)
    if ($found.Count -ne 1 -or !$found[0].HasPrivateKey) { throw 'Select exactly one accessible signing certificate.' }
    $cert = $found[0]
    if ($cert.NotAfter -lt (Get-Date) -or $cert.NotBefore -gt (Get-Date) -or $cert.Subject -match 'Developer ID (Installer|Application)') {
        throw 'Use a current personal certificate. Release identities are excluded.'
    }
    foreach ($extension in $cert.Extensions) {
        if ($extension -is [Security.Cryptography.X509Certificates.X509KeyUsageExtension] -and
            !($extension.KeyUsages -band [Security.Cryptography.X509Certificates.X509KeyUsageFlags]::DigitalSignature)) { throw 'No signing usage.' }
    }
    $hash = [Security.Cryptography.HashAlgorithmName]::SHA256
    $public = $cert.PublicKey.ExportSubjectPublicKeyInfo()
    switch ($cert.PublicKey.Oid.Value) {
        '1.2.840.10045.2.1' {
            $algorithm = 'ES256'
            $key = [Security.Cryptography.X509Certificates.ECDsaCertificateExtensions]::GetECDsaPrivateKey($cert)
            if ($key.ExportParameters($false).Curve.Oid.Value -ne '1.2.840.10045.3.1.7') { throw 'Expected P-256.' }
            $sig = $key.SignData($bytes,$hash)
        }
        '1.2.840.113549.1.1.1' {
            $algorithm = 'RS256'
            $key = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
            if ($key.KeySize -lt 2048) { throw 'Expected at least RSA-2048.' }
            $sig = $key.SignData($bytes,$hash,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
        }
        default { throw 'Choose an RSA or ECDSA signing key exposed by your OS certificate provider.' }
    }
    $proof = [ordered]@{
        keyId = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($public)).ToLowerInvariant()
        algorithm = $algorithm
        publicKey = [Convert]::ToBase64String($public)
        signature = [Convert]::ToBase64String($sig)
    } | ConvertTo-Json -Compress
    $outFile = [IO.File]::Open($destination,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try { $outFile.Write([Text.Encoding]::UTF8.GetBytes($proof)) } finally { $outFile.Dispose() }
    Write-Output $destination
} finally {
    if ($null -ne $key) { $key.Dispose() }
    $store.Dispose()
}
