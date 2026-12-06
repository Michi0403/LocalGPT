param([string]$Manifest = (Join-Path $PSScriptRoot '../maintenance/validation/VALIDATION-20261206-NUTS-PROSPECTIVE-FAMILIES.json'))

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$trial = Get-Content -LiteralPath $Manifest -Raw -Encoding UTF8 | ConvertFrom-Json
if ($trial.sandboxProviderId -cne 'hyperlight-unikraft' -or
    $trial.languageKey -cne 'hyperlight-python' -or $trial.runtime -cne 'python') {
    throw 'The evaluator must match the provisioned Hyperlight Python provider, language key and runtime.'
}
$digest = [Security.Cryptography.SHA256]::Create()
try {
    function Get-TrialHash([string]$Value) {
        $bytes = [Text.Encoding]::UTF8.GetBytes($Value)
        return [BitConverter]::ToString($digest.ComputeHash($bytes)).Replace('-', '')
    }

    $identifiers = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $prompts = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $controls = 0
    foreach ($family in $trial.families) {
        $normalized = ($family.prompt.Normalize([Text.NormalizationForm]::FormKC).Trim() -split '\s+' -join ' ').ToUpperInvariant()
        if ([string]::IsNullOrWhiteSpace($normalized) -or !$identifiers.Add($family.id) -or !$prompts.Add($normalized)) {
            throw "Empty prompt or duplicate held-out task in $($family.id)."
        }
        if ((Get-TrialHash $normalized) -cne $family.promptSha256 -or
            (Get-TrialHash $family.expectedStdout) -cne $family.expectedOutputSha256) {
            throw "The predeclared prompt or stdout digest differs for $($family.id)."
        }
        if ($family.negativeControl) { $controls++ }
    }
    if ($identifiers.Count -ne 51 -or $controls -ne 1 -or $trial.repetitions -ne 3 -or
        $trial.minimumGain -ne 0.1 -or $trial.plannedRuns -ne (2 * $trial.repetitions * $identifiers.Count)) {
        throw 'Trial family, control count, threshold or denominator differs from the declared comparison.'
    }
    Write-Output "Validated 51 distinct task prompts and stdout digests for $($trial.plannedRuns) planned Council executions."
}
finally {
    $digest.Dispose()
}
