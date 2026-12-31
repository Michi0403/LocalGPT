[CmdletBinding()]
param([string]$AssemblyDirectory = (Join-Path $PSScriptRoot '../src/LocalGPT/bin/Debug/net10.0'))

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Pure status and origin checks. No application startup, network access, identity store or database.
$root = (Get-Item -LiteralPath $AssemblyDirectory).FullName
$sdk = $env:DOTNET_ROOT
if (!$sdk) {
    $sdk = (Get-Item -LiteralPath (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source).DirectoryName
    if (!(Test-Path -LiteralPath (Join-Path $sdk 'shared/Microsoft.AspNetCore.App'))) {
        $base = @(& dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft.AspNetCore.App 10[.]0[.]\d+ ' } | ForEach-Object { ($_ -split '\[', 2)[1].TrimEnd(']') } | Sort-Object -Unique)
        if ($base.Count -ne 1) { throw "Expected one ASP.NET Core 10 runtime folder. Found $($base.Count). Set DOTNET_ROOT." }
        $sdk = (Get-Item -LiteralPath $base[0]).Parent.Parent.FullName
    }
}
$framework = @(Get-ChildItem -LiteralPath (Join-Path $sdk 'shared/Microsoft.AspNetCore.App') -Directory | Where-Object Name -like '10.0.*' | Sort-Object { [version]$_.Name } -Descending)
if ($framework.Count -eq 0) { throw 'Set DOTNET_ROOT to the SDK with ASP.NET Core 10.' }
$null = [Reflection.Assembly]::LoadFrom((Join-Path $framework[0].FullName 'Microsoft.Extensions.Logging.Abstractions.dll'))
foreach ($library in 'Microsoft.Extensions.Options', 'Microsoft.Extensions.Hosting.Abstractions') {
    $null = [Reflection.Assembly]::LoadFrom((Join-Path $framework[0].FullName "$library.dll"))
}
$null = [Reflection.Assembly]::LoadFrom((Join-Path $root 'LocalGPT.WireProtocolVersion.dll'))
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root 'LocalGPT.dll'))
function New-CheckLogger([type]$Owner) {
    return [Microsoft.Extensions.Logging.Abstractions.NullLogger`1].MakeGenericType($Owner).GetField('Instance').GetValue($null)
}
function Get-CheckMethod([type]$Owner, [string]$MethodName) {
    $matchesFound = [Collections.Generic.List[Reflection.MethodInfo]]::new()
    foreach ($candidate in $Owner.GetMethods([Reflection.BindingFlags]'Instance,NonPublic,Public')) {
        if ($candidate.Name -ceq $MethodName) { $matchesFound.Add($candidate) }
    }
    if ($matchesFound.Count -ne 1) { throw "Expected one $MethodName method. Found $($matchesFound.Count)." }
    return $matchesFound[0]
}
$platformType = if ([System.Environment]::OSVersion.Platform -eq 'Win32NT') { [LocalGPT.Services.WindowsPlatformRuntimeService] } else { [LocalGPT.Services.UnixPlatformRuntimeService] }
$platform = [Activator]::CreateInstance($platformType, [object[]]@((New-CheckLogger $platformType)))
$network = [LocalGPT.Services.NetworkCertificateService]::new((New-CheckLogger ([LocalGPT.Services.NetworkCertificateService])), $null)
$codec = [LocalGPT.Services.OneWire.OneWireEnvelopeCodec]::new((New-CheckLogger ([LocalGPT.Services.OneWire.OneWireEnvelopeCodec])))
$type = $assembly.GetType('LocalGPT.Services.OneWire.OneWireComputerCheckService', $true)
$configured = [LocalGPT.BusinessObjects.OneWireOptions]::new()
$options = [Microsoft.Extensions.Options.OptionsWrapper[LocalGPT.BusinessObjects.OneWireOptions]]::new($configured)
$inboxType = [LocalGPT.Services.OneWire.ComputerReviewService]
$inbox = [Activator]::CreateInstance($inboxType, [object[]]@($null, $null, $platform, $options, (New-CheckLogger $inboxType)))
$checks = [Activator]::CreateInstance($type, [object[]]@($null, $codec, $null, $network, $platform, $inbox, $options, (New-CheckLogger $type)))
$endpoint = Get-CheckMethod $type 'ResolveEndpoint'
foreach ($address in 'https://192.168.10.11:5443', 'https://deck.local:5443/', 'https://[fd00::7]:5443', 'https://100.64.5.1') {
    $target = $endpoint.Invoke($checks, @($address))
    if ($target.Scheme -cne 'https' -or $target.AbsolutePath -cne '/api/onewire/team/computer-status' -or $target.Port -ne ([uri]$address).Port) { throw "Unexpected target for $address." }
}
foreach ($address in 'http://deck.local:5443', 'https://127.0.0.1', 'https://[::1]', 'https://8.8.8.8', 'https://169.254.1.1', 'https://user@deck.local', 'https://deck.local:0', 'https://deck.local/path', 'https://deck.local/../', 'https://deck.local?x', 'https://deck.local/#x') {
    $rejected = $false
    try { $null = $endpoint.Invoke($checks, @($address)) }
    catch { if ($_.Exception.GetBaseException() -isnot [ArgumentException]) { throw }; $rejected = $true }
    if (!$rejected) { throw "Unexpectedly accepted a non-origin or non-private address." }
}
$local = Get-CheckMethod $type 'get_Local'
$status = $local.Invoke($checks,$null)
$valid = Get-CheckMethod $type 'ValidStatus'
if (!$valid.Invoke($checks,@($status)) -or $status.Version -cne $assembly.GetName().Version.ToString(3) -or
    $status.Instance -ne $local.Invoke($checks,$null).Instance) { throw 'The running assembly identity is inconsistent.' }
$handler = [LocalGPT.Services.OneWire.OneWireComputerStatusFunction]::new($checks, (New-CheckLogger ([LocalGPT.Services.OneWire.OneWireComputerStatusFunction])))
if (!$handler.Descriptor.IsReadOnly -or !$handler.Descriptor.SupportsAutomaticInvocation -or $handler.Descriptor.Name -cne 'onewire.computer.status') { throw 'Unexpected status function policy.' }
$result = $handler.InvokeAsync([LocalGPT.BusinessObjects.DxAiFunctionInvocationRequest]::new(), [Threading.CancellationToken]::None).GetAwaiter().GetResult()
if (!$result.Succeeded -or $result.Value.Instance -ne $status.Instance) { throw 'DX function returned a different application instance.' }
foreach ($version in '9.2', 'release', '9.2.2.1') {
    $bad = [LocalGPT.BusinessObjects.OneWireComputerStatus]::new($version,'Linux','X64','X64',[guid]::NewGuid())
    if ($valid.Invoke($checks,@($bad))) { throw "Noncanonical version was accepted." }
}
$reply = Get-CheckMethod $type 'AnswerAsync'
$request = [LocalGPT.WireProtocol.OneWireEnvelope]::new()
$request.SourcePeerId = 'localgpt'
$request.TargetPeerId = 'localgpt'
$request.MessageType = [LocalGPT.WireProtocol.OneWireMessageType]::CapabilityRequest
$request.CapabilityKey = 'onewire.computer.status'
$request.ExpiresUtc = [DateTimeOffset]::UtcNow.AddSeconds(30)
$denied = $false
try {
    $frame = $codec.Serialize($request,$true)
    $null = $reply.Invoke($checks, @($frame, [Threading.CancellationToken]::None, $false)).GetAwaiter().GetResult()
}
catch { if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]) { throw }; $denied = $true }
if (!$denied) { throw 'An unprotected request was accepted.' }
$sender = [LocalGPT.WireProtocol.OneWireTrustedPeerDescriptor]::new()
$sender.Fingerprint = 'B' * 64
$sender.PeerId = 'localgpt-host-' + $sender.Fingerprint
$sender.TrustLevel = [LocalGPT.WireProtocol.OneWireTrustLevel]::MfaVerified
$sender.TrustedUtc = [DateTimeOffset]::UtcNow.AddMinutes(-1)
$sender.ValidUntilUtc = [DateTimeOffset]::UtcNow.AddMinutes(25)
$sender.MfaVerifiedUntilUtc = [DateTimeOffset]::UtcNow.AddMinutes(2)
$peers = [LocalGPT.WireProtocol.OneWireTrustedPeerDescriptor[]]@($sender)
$offer = Get-CheckMethod $inboxType 'Offer'
$list = Get-CheckMethod $inboxType 'List'
$dismiss = Get-CheckMethod $inboxType 'Dismiss'
$kind = $assembly.GetType('LocalGPT.BusinessObjects.ComputerReviewKind', $true)
$restart = [Enum]::Parse($kind, 'Restart')
$update = [Enum]::Parse($kind, 'Update')
$offer.Invoke($inbox, @($sender, [guid]::NewGuid(), $restart, $null))
$items = $list.Invoke($inbox, (, $peers))
if ($items.Count -ne 1 -or $items[0].Expires -ne $sender.MfaVerifiedUntilUtc) { throw 'Review exceeded MFA age.' }
$first = $items[0]
function Assert-ReviewRejected {
    try { $offer.Invoke($inbox, @($sender, [guid]::NewGuid(), $update, $null)) }
    catch { if ($_.Exception.GetBaseException() -is [IO.InvalidDataException]) { return }; throw }
    throw 'Unexpectedly queued a duplicate or unauthorized request.'
}
Assert-ReviewRejected
$sender.TrustedUtc = [DateTimeOffset]::UtcNow
if ($list.Invoke($inbox, (, $peers)).Count) { throw 'Renewed peer could use an earlier approval.' }
$offer.Invoke($inbox, @($sender, [guid]::NewGuid(), $update, $null))
$second = $list.Invoke($inbox, (, $peers))[0]
if ($dismiss.Invoke($inbox, @($first)) -or !$dismiss.Invoke($inbox, @($second)) -or $dismiss.Invoke($inbox, @($second))) {
    throw 'Review was consumed by a stale click or more than once.'
}
$configured.Enabled = $false
Assert-ReviewRejected
$configured.Enabled = $true
$sender.MfaVerifiedUntilUtc = [DateTimeOffset]::UtcNow.AddSeconds(-1)
Assert-ReviewRejected
if ((Get-CheckMethod $inboxType 'get_RestartApproved').Invoke($inbox,$null)) { throw 'An offer triggered a restart.' }
Write-Host 'Review expiry, duplicate, stale grant, dismissal, disabled runtime and unapproved restart checks passed.'
Write-Host "Computer status checks passed for $($status.Version) on $($status.Platform) $($status.Architecture), origin policy, DX identity and unprotected request rejection."
$revision = 'b' * 40
$brief = [LocalGPT.BusinessObjects.ComputerBuildBrief]::new('LocalGPT','main',$revision,$true)
$buildKind = [Enum]::Parse($kind, 'Build')
$sender.MfaVerifiedUntilUtc = [DateTimeOffset]::UtcNow.AddMinutes(15)
$resultFor = Get-CheckMethod $inboxType 'ResultFor'
foreach ($invalid in @(
    [LocalGPT.BusinessObjects.ComputerBuildBrief]::new('LocalGPT','../main',$revision,$true),
    [LocalGPT.BusinessObjects.ComputerBuildBrief]::new('LocalGPT','main','HEAD',$true),
    [LocalGPT.BusinessObjects.ComputerBuildBrief]::new('LocalGPT','main','1234567',$true),
    [LocalGPT.BusinessObjects.ComputerBuildBrief]::new('LocalGPT','-next',$revision,$true)
)) {
    $rejected = $false
    try { $offer.Invoke($inbox, @($sender, [guid]::NewGuid(), $buildKind, $invalid)) }
    catch { if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]) { throw }; $rejected = $true }
    if (!$rejected) { throw 'Accepted an invalid branch or commit.' }
}
$job = [guid]::NewGuid()
$offer.Invoke($inbox, @($sender, $job, $buildKind, $brief))
$receipt = $resultFor.Invoke($inbox, @($sender))
if ($receipt.State -cne 'Pending' -or $receipt.RequestId -ne $job) { throw 'Pending build did not correlate.' }
$card = $list.Invoke($inbox, (, $peers))[0]
if (!$dismiss.Invoke($inbox,@($card)) -or $resultFor.Invoke($inbox,@($sender)).State -cne 'Dismissed') { throw 'Dismissal was lost.' }
$sender.TrustedUtc = $sender.TrustedUtc.AddSeconds(1)
if ($null -ne $resultFor.Invoke($inbox, @($sender))) { throw 'A receipt was readable after the grant changed.' }
$jsonType = $assembly.GetType('LocalGPT.Services.Helpers.DxAiFunctionJsonService', $true)
$json = [Activator]::CreateInstance($jsonType, [object[]]@((New-CheckLogger $jsonType)))
$functionType = [LocalGPT.Services.OneWire.OneWireComputerBuildFunction]
$function = [Activator]::CreateInstance($functionType, [object[]]@($checks, $json, (New-CheckLogger $functionType)))
$policy = $function.Descriptor
if (!$policy.RequiresHumanConfirmation -or !$policy.SupportsDeferredApprovalRequest -or $policy.SupportsAutomaticInvocation) { throw 'Unexpected peer approval policy.' }
$null = $policy.ParameterSchemaJson | ConvertFrom-Json
$blocked = $function.InvokeAsync([LocalGPT.BusinessObjects.DxAiFunctionInvocationRequest]::new(), [Threading.CancellationToken]::None).GetAwaiter().GetResult()
if ($blocked.Succeeded) { throw 'Unapproved network request accepted.' }
if ($status.SourceCommit -and $status.SourceCommit -cnotmatch '^([0-9a-f]{40}|[0-9a-f]{64})$') { throw 'Malformed application source revision.' }
Write-Host 'Peer build, receipt isolation and Council approval checks passed.'
$inputType = [LocalGPT.BusinessObjects.ComputerBuildParameters]
$payload = '{"peerId":"localgpt-host-' + ('B' * 64) + '","origin":"https://deck.local","build":{"project":"LocalGPT","branch":"main","commit":"' + $revision + '","includeTests":true}}'
$parsed = [System.Text.Json.JsonSerializer]::Deserialize([string]$payload, [type]$inputType, $json.Options)
if ($parsed.Build.Branch -cne 'main' -or !$parsed.Build.IncludeTests) { throw 'Council JSON did not retain the requested checks.' }
foreach ($invalid in $payload.Replace(',"includeTests":true',''), $payload.Replace('"branch":','"arguments":"extra","branch":')) {
    $rejected = $false
    try { $null = [System.Text.Json.JsonSerializer]::Deserialize([string]$invalid,[type]$inputType,$json.Options) }
    catch { if ($_.Exception.GetBaseException() -isnot [System.Text.Json.JsonException]) { throw }; $rejected = $true }
    if (!$rejected) { throw 'Missing test selection or extra command field was accepted.' }
}
$replyStatus = [LocalGPT.BusinessObjects.OneWireComputerStatus]::new('9.2.2','Linux','X64','X64',[guid]::NewGuid())
$replyStatus.SourceCommit = $revision
$replyStatus.Build = $receipt
$encodedStatus = [System.Text.Json.JsonSerializer]::Serialize($replyStatus, $replyStatus.GetType(), $json.Options)
$decodedStatus = [System.Text.Json.JsonSerializer]::Deserialize([string]$encodedStatus, $status.GetType(), $json.Options)
if (!$valid.Invoke($checks,@($decodedStatus)) -or $decodedStatus.Build.RequestId -ne $job) { throw 'Build report failed the serialization check.' }
$decodedStatus.Build = [LocalGPT.BusinessObjects.ComputerBuildReceipt]::new($job, 'NotAResult')
if ($valid.Invoke($checks,@($decodedStatus))) { throw 'An unknown peer result passed status validation.' }
Write-Host 'Typed Council input and receipt serialization verified.'
