param(
    [Parameter(Mandatory)][uri]$Endpoint,
    [Parameter(Mandatory)][string]$BaseTag,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$BaseDigest,
    [Parameter(Mandatory)][string]$CandidateTag,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$CandidateDigest
)

$ErrorActionPreference = 'Stop'
if ($Endpoint.Scheme -notin @('http','https') -or $Endpoint.UserInfo -or $Endpoint.Query -or $Endpoint.Fragment) {
    throw 'Supply the configured Ollama origin without credentials or URL parameters.'
}
if ($BaseDigest -eq $CandidateDigest) { throw 'The two immutable revisions must be distinct.' }
$origin = $Endpoint.AbsoluteUri.TrimEnd('/')
$catalog = Invoke-RestMethod -Uri "$origin/api/tags" -TimeoutSec 30
$version = (Invoke-RestMethod -Uri "$origin/api/version" -TimeoutSec 30).version
$routes = @(
    [pscustomobject]@{ arm='base'; tag=$BaseTag; expected=$BaseDigest },
    [pscustomobject]@{ arm='candidate'; tag=$CandidateTag; expected=$CandidateDigest }
)
$rows = foreach ($route in $routes) {
    $match = @($catalog.models | Where-Object { $_.name -ceq $route.tag })
    $receipt = [ordered]@{
        arm=$route.arm; tag=$route.tag; expected=$route.expected; observed=$null
        startedUtc=[DateTimeOffset]::UtcNow.ToString('O'); requestId=[guid]::NewGuid().ToString()
        status='missing_or_ambiguous'; httpStatus=$null; responseCharacters=0; diagnostic=$null
    }
    if ($match.Count -eq 1) {
        $receipt.observed = $match[0].digest
        if ($receipt.observed -ne $route.expected) {
            $receipt.status = 'revision_changed'
        } else {
            $body = @{model=$route.tag; prompt='Reply with the single word ready.'; stream=$false; options=@{num_predict=12}} | ConvertTo-Json
            try {
                $reply = Invoke-RestMethod -Uri "$origin/api/generate" -Method Post -ContentType 'application/json' -Body $body -Headers @{'X-Request-ID'=$receipt.requestId} -TimeoutSec 90
                $receipt.httpStatus = 200
                $receipt.responseCharacters = ([string]$reply.response).Trim().Length
                $receipt.status = if ($reply.done -eq $true -and $reply.model -ceq $route.tag -and $receipt.responseCharacters -gt 0) { 'served' } else { 'no_matching_completion' }
            } catch {
                $http = $_.Exception.Response
                if ($null -ne $http) { $receipt.httpStatus = [int]$http.StatusCode }
                $receipt.status = 'provider_failure'
                $receipt.diagnostic = if ($_.ErrorDetails.Message -match 'unordered_map::at: key not found') { 'runner_key_not_found' } else { $_.Exception.GetType().Name }
            }
        }
    }
    [pscustomobject]$receipt
}
[ordered]@{schemaVersion=1; kind='direct_ollama_serving_probe'; endpoint=$origin; providerVersion=$version; routes=@($rows)} | ConvertTo-Json -Depth 5
if (@($rows | Where-Object { $_.status -ne 'served' }).Count -gt 0) { exit 1 }
