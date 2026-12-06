# The guest can load these manifests by absolute path even when module discovery fails.
Import-Module "$PSHOME/Modules/Microsoft.PowerShell.Utility/Microsoft.PowerShell.Utility.psd1" -ErrorAction Stop
Import-Module "$PSHOME/Modules/Microsoft.PowerShell.Management/Microsoft.PowerShell.Management.psd1" -ErrorAction Stop

# Keep the submitted script as a file so PowerShell handles its own header and parameters.
$submittedScript = '/tmp/localgpt-submitted.ps1'
[IO.File]::WriteAllBytes($submittedScript, [Convert]::FromBase64String('__LOCALGPT_SCRIPT__'))
& $submittedScript @args
if (-not $?) {
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    exit 1
}
