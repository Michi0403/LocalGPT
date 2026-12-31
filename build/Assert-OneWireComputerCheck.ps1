[CmdletBinding()]
param([string]$AssemblyDirectory = (Join-Path $PSScriptRoot '../src/LocalGPT/bin/Debug/net10.0'))

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Local contracts and a disposable QA file. No application startup, network access, identity store or database.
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
$identityType = [LocalGPT.Services.OneWire.OneWireRuntimeSecurityService]
$identity = [Activator]::CreateInstance($identityType, [object[]]@($null, $null, (New-CheckLogger $identityType)))
$checks = [Activator]::CreateInstance($type, [object[]]@($identity, $codec, $null, $network, $platform, $inbox, $options, (New-CheckLogger $type)))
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
    $null = $reply.Invoke($checks, @($frame, [Threading.CancellationToken]::None, $false, $null)).GetAwaiter().GetResult()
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
$plain = [Text.Json.JsonSerializer]::Serialize($brief,$brief.GetType(),[Text.Json.JsonSerializerOptions]::Default)
if ($plain -match '"Work"') { throw 'An ordinary build would break receivers predating meeting support.' }
$enrolledJob = [LocalGPT.BusinessObjects.ComputerBuildBrief]::new('Example','feature/local',$revision,$false)
$enrolledJob.Work = [LocalGPT.BusinessObjects.MaintenanceWork]::new([guid]::NewGuid(),'browser-wasm','test',$revision,$false)
$enrolledJob.Work.RefreshScan = $true
$enrolledJob.Work.HandbookSha256 = 'a' * 64
$encodedJob = [Text.Json.JsonSerializer]::Serialize($enrolledJob,$brief.GetType(),[Text.Json.JsonSerializerOptions]::Default)
$decodedJob = [Text.Json.JsonSerializer]::Deserialize([string]$encodedJob,$brief.GetType(),[Text.Json.JsonSerializerOptions]::Default)
$briefCheck = Get-CheckMethod $brief.GetType() 'get_Valid'
if (!$briefCheck.Invoke($decodedJob,$null) -or !$enrolledJob.Equals($decodedJob)) { throw 'Work changed on the wire.' }
$decodedJob.Work.FastForward = $true
if ($briefCheck.Invoke($decodedJob,$null)) { throw 'An inconsistent update instruction passed validation.' }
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
$function = [Activator]::CreateInstance($functionType, [object[]]@($checks, $json, $null, $null, (New-CheckLogger $functionType)))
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

# Exercise the compiled allocator with bounded inventory data. No profiles, network exchanges or processes.
$plannerType = [LocalGPT.Services.OneWire.MaintenancePlanner]
$allocator = [Activator]::CreateInstance($plannerType,[object[]]@((New-CheckLogger $plannerType)))
$allocate = Get-CheckMethod $plannerType 'Allocate'
$memberType = $assembly.GetType('LocalGPT.BusinessObjects.MaintenanceMember',$true)
$members = [Array]::CreateInstance($memberType,3)
$commitId = 'c' * 40
foreach ($i in 0,1,2) {
    $inventory = [LocalGPT.BusinessObjects.MaintenanceEvidence]::new($commitId,$true,
        [string[]]@('linux-x64','linux-arm64','browser-wasm','osx-arm64'),@(8,8,24)[$i],$true,$true)
    $inventory.CanReadHandbook = $true
    $members[$i] = [Activator]::CreateInstance($memberType,[object[]]@("node$i","peer$i",$null,[guid]::NewGuid(),
        @('linux-x64','linux-x64','osx-arm64')[$i],$inventory,$null))
}
$matrix = [string[]]@('linux-arm64','linux-x64','win-x86','osx-arm64')
$jobs = $allocate.Invoke($allocator,@($members,$matrix,$commitId,$true,$false,$true))
if ($jobs.Count -ne 5 -or $jobs[0].Target -cne 'documentation' -or $jobs[0].Member.Name -cne 'node2' -or
    ($jobs | Where-Object Target -CEQ 'osx-arm64').Member.Name -cne 'node2' -or
    ($jobs | Where-Object Target -CEQ 'linux-x64').Member.Name -cne 'node0' -or
    ($jobs | Where-Object Target -CEQ 'linux-arm64').Member.Name -cne 'node1' -or
    ($jobs | Where-Object Target -CEQ 'win-x86').State -cne 'Unassigned') { throw 'Incorrect Council allocation.' }
$members[2].Evidence.Commit = 'a' * 40
$jobs = $allocate.Invoke($allocator,@($members,$matrix,$commitId,$true,$false,$false))
if (($jobs | Where-Object Target -CEQ 'osx-arm64').State -cne 'Unassigned') { throw 'A release used a cross-signing or stale host.' }
$jobs = $allocate.Invoke($allocator,@($members,([string[]]@('browser-wasm','osx-arm64')),$commitId,$false,$true,$false))
if ($jobs.Count -ne 2 -or $jobs[0].Member.Name -cne 'node2' -or $jobs[1].State -cne 'Ready') { throw 'Cross-project allocation failed.' }
foreach ($bad in 'linux-x64 --help','../folder','documentation','-bad','test;run') {
    $rejected = $false
    try { $null = $allocate.Invoke($allocator,@($members,([string[]]@($bad)),$commitId,$false,$true,$false)) }
    catch { $rejected = $true }
    if (!$rejected) { throw 'An invalid target reached the work plan.' }
}
$assessmentType = [LocalGPT.Services.NutsBenchmarkAssessment]
$assessment = [Activator]::CreateInstance($assessmentType,[object[]]@($null,$null,(New-CheckLogger $assessmentType)))
$practicePath = Join-Path (Split-Path -Parent $PSScriptRoot) 'NUTS-MAINTENANCE-SCENARIO.json'
$practice = (Get-CheckMethod $assessmentType 'Parse').Invoke($assessment,@([IO.File]::ReadAllText($practicePath)))
(Get-CheckMethod $assessmentType 'ValidateDefinition').Invoke($assessment,@($practice))
if ($practice.HeldOut -or $practice.Cases.Count -lt 16) { throw 'Missing maintenance practice cases.' }

# Check the actual seeded operator and handlers. Never contact a host or approve a compiler.
$seedType = [LocalGPT.Services.OrganicCouncilBlueprintSeedDataService]
$seed = [Activator]::CreateInstance($seedType, [object[]]@((New-CheckLogger $seedType)))
$team = (Get-CheckMethod $seedType 'CreateProjectReleaseOrchestrationTeam').Invoke($seed,$null)
foreach ($case in $practice.Cases) {
    if ($case.TeamKey -cne $team.Key -or $team.Roles.Role -cnotcontains $case.Role) { throw 'Unknown maintenance practice role.' }
}
$operators = @($team.WorkflowSteps | Where-Object Key -CEQ 'release-builds')
if ($operators.Count -ne 1) { throw "Expected one build operator. Found $($operators.Count)." }
foreach ($name in 'onewire.maintenance.meeting','project.revision.build.verify','onewire.computer.build','onewire.computer.build.review') {
    if (!$operators[0].CanUseOrganicFunctions -or $operators[0].AllowedAutomaticFunctions -cnotcontains $name -or
        $team.PreferredCapabilities -cnotcontains $name) { throw "Missing native maintenance action $name." }
}
$reviewType = [LocalGPT.Services.OneWire.OneWireComputerBuildReviewFunction]
$review = [Activator]::CreateInstance($reviewType, [object[]]@($null,$null,$null,$json,(New-CheckLogger $reviewType)))
$policy = $review.Descriptor
if (!$policy.RequiresHumanConfirmation -or !$policy.SupportsDeferredApprovalRequest -or $policy.SupportsAutomaticInvocation) {
    throw 'The receiving Council must require independent approval.'
}
$null = $policy.ParameterSchemaJson | ConvertFrom-Json
$meetingType = [LocalGPT.Services.OneWire.OneWireMaintenanceMeetingFunction]
$meetingHandler = [Activator]::CreateInstance($meetingType,[object[]]@($null,$null,$null,$json,(New-CheckLogger $meetingType)))
$gitType = [LocalGPT.Services.ProjectGitFunction]
$gitHandler = [Activator]::CreateInstance($gitType,[object[]]@($null,$null,$null,$null,$json,(New-CheckLogger $gitType)))
foreach ($handler in $review,$function,$meetingHandler,$gitHandler) {
    $null = $handler.Descriptor.ParameterSchemaJson | ConvertFrom-Json
    if (!$handler.Descriptor.RequiresHumanConfirmation -or $handler.Descriptor.SupportsAutomaticInvocation -or
        !$handler.Descriptor.SupportsDeferredApprovalRequest) { throw 'Council approval policy changed.' }
    foreach ($mode in 'unapproved','preview','automatic') {
        $call = [LocalGPT.BusinessObjects.DxAiFunctionInvocationRequest]::new()
        $call.PreviewOnly = $mode -eq 'preview'
        $call.AutomaticInvocation = $mode -eq 'automatic'
        $blocked = $handler.InvokeAsync($call,[Threading.CancellationToken]::None).GetAwaiter().GetResult()
        if ($blocked.Succeeded -or $blocked.Error -notmatch 'Approve') { throw "Unexpected $mode build dispatch." }
    }
}
$reviewInput = [LocalGPT.BusinessObjects.ComputerBuildReviewParameters]
$reviewPayload = '{"action":"verify","projectId":"' + [guid]::NewGuid() + '","revisionId":"' + [guid]::NewGuid() +
    '","requestId":"' + $job + '","peerId":"' + $sender.PeerId + '","build":{"project":"LocalGPT Core","branch":"main","commit":"' + $revision + '","includeTests":false}}'
$selection = [System.Text.Json.JsonSerializer]::Deserialize([string]$reviewPayload,[type]$reviewInput,$json.Options)
if ($selection.Build.Project -cne 'LocalGPT Core' -or $selection.RequestId -ne $job -or $selection.Build.IncludeTests) {
    throw 'Council review changed the project, request ID or test selection.'
}
foreach ($invalid in $reviewPayload.Replace('"action":','"arguments":"extra","action":'), $reviewPayload.Replace('"branch":','"testArguments":"extra","branch":')) {
    $rejected = $false
    try { $null = [System.Text.Json.JsonSerializer]::Deserialize([string]$invalid,[type]$reviewInput,$json.Options) }
    catch { if ($_.Exception.GetBaseException() -isnot [System.Text.Json.JsonException]) { throw }; $rejected=$true }
    if (!$rejected) { throw 'Council review accepted command arguments.' }
}
$matchReceipt = Get-CheckMethod $functionType 'MatchesReceipt'
$lookup = [LocalGPT.BusinessObjects.ComputerBuildParameters]::new()
$lookup.ExpectedRequestId = $job
if (!$matchReceipt.Invoke($function,@($lookup,$replyStatus))) { throw 'Matching receipt was rejected.' }
$lookup.ExpectedRequestId = [guid]::NewGuid()
if ($matchReceipt.Invoke($function,@($lookup,$replyStatus)) -or $matchReceipt.Invoke($function,@($lookup,$status))) {
    throw 'An unrelated or missing receipt was accepted.'
}
Write-Host 'Native maintenance operator, approval boundaries and exact receipt checks passed.'

# No identities are persisted. Exercise the real signed-ticket parser and one-use pairing gate.
$exchange = Get-CheckMethod $type 'ExchangePublicTicket'
$receive = Get-CheckMethod $type 'ReceiveComputerAsync'
$ticketBytes = Get-CheckMethod $identityType 'BuildTicketBytes'
function Assert-ClosedComputerExchange([string]$Content) {
    try { $null = $exchange.Invoke($checks, @($Content)) }
    catch {
        $baseError = $_.Exception.GetBaseException()
        if ($baseError -is [IO.InvalidDataException] -or $baseError -is [Security.Cryptography.CryptographicException]) { return }
        throw
    }
    throw 'Unexpected public ticket exchange.'
}
$localTicket = [LocalGPT.WireProtocol.OneWirePairingTicket]::new()
$localTicket.Fingerprint = 'A' * 64
$localTicket.PeerId = 'localgpt-host-' + $localTicket.Fingerprint
$other = [LocalGPT.WireProtocol.OneWirePairingTicket]::new()
$other.Application = 'LocalGPT'
$curve = [Security.Cryptography.ECCurve+NamedCurves]::nistP256
$signing = [Security.Cryptography.ECDsa]::Create($curve)
$agreement = [Security.Cryptography.ECDiffieHellman]::Create($curve)
$cancelPair = [Threading.CancellationTokenSource]::new()
try {
    $signingPublic = $signing.ExportSubjectPublicKeyInfo()
    $agreementPublic = $agreement.ExportSubjectPublicKeyInfo()
    $other.SigningPublicKey = [Convert]::ToBase64String($signingPublic)
    $other.KeyAgreementPublicKey = [Convert]::ToBase64String($agreementPublic)
    $other.Fingerprint = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([byte[]]($agreementPublic + $signingPublic)))
    $other.DisplayName = 'LocalGPT ' + [char]183 + ' ' + $other.Fingerprint.Substring(0,12)
    $other.PeerId = 'localgpt-host-' + $other.Fingerprint
    $encoded = $ticketBytes.Invoke($identity,@($other))
    $other.Signature = [Convert]::ToBase64String($signing.SignData([byte[]]$encoded,[Security.Cryptography.HashAlgorithmName]::SHA256))
    $wire = [Text.Json.JsonSerializer]::Serialize($other, $other.GetType(), [Text.Json.JsonSerializerOptions]::Default)
    Assert-ClosedComputerExchange $wire
    $waiting = $receive.Invoke($checks,@($localTicket,$cancelPair.Token))
    Assert-ClosedComputerExchange ($wire.Replace('"KeyId":""','"KeyId":"tampered"'))
    Assert-ClosedComputerExchange ($wire.Replace($other.Fingerprint,$localTicket.Fingerprint))
    $public = $exchange.Invoke($checks,@($wire)) | ConvertFrom-Json
    if ($public.PeerId -cne $localTicket.PeerId -or $waiting.GetAwaiter().GetResult().PeerId -cne $other.PeerId) { throw 'Pairing returned the wrong computer.' }
    Assert-ClosedComputerExchange $wire
    $waiting = $receive.Invoke($checks,@($localTicket,$cancelPair.Token))
    $cancelPair.Cancel()
    try { $null = $waiting.GetAwaiter().GetResult(); throw 'Pairing cancellation was ignored.' }
    catch { if ($_.Exception.GetBaseException() -isnot [OperationCanceledException]) { throw } }
    Assert-ClosedComputerExchange $wire
}
finally {
    $cancelPair.Cancel()
    $cancelPair.Dispose()
    $agreement.Dispose()
    $signing.Dispose()
}
$named = [Text.Json.JsonSerializer]::Deserialize('{"destination":"Steam Deck","requestRestartReview":true,"expectedRequestId":"' + $job + '"}',[type]$inputType,$json.Options)
if ($named.Destination -cne 'Steam Deck' -or !$named.RequestRestartReview -or $named.ExpectedRequestId -ne $job) { throw 'Named restart selection lost its receipt.' }
$restartOffer = Get-CheckMethod $inboxType 'OfferAfterBuild'
try { $restartOffer.Invoke($inbox,@($sender,[guid]::NewGuid(),$job)); throw 'Restart offered with an invalid receipt.' }
catch { if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]) { throw } }
if ($list.Invoke($inbox,(,$peers)).Count) { throw 'A rejected restart left an actionable request.' }
Write-Host 'Direct pairing, cancellation, signed ticket integrity and restart receipt requirements passed.'

# Exercise the real replace operation with non-sensitive text under the single ignored QA directory.
$writerType = [LocalGPT.Services.ConfigurationWriter]
$writer = [Activator]::CreateInstance($writerType,[object[]]@((New-CheckLogger $writerType),$null,$platform))
$replace = Get-CheckMethod $writerType 'ReplaceSettingsAsync'
$qa = Join-Path $PSScriptRoot '../artifacts/qa'
$null = [IO.Directory]::CreateDirectory($qa)
$probe = [IO.Path]::Combine($qa, 'settings-permissions-' + [guid]::NewGuid().ToString('N') + '.txt')
if (Test-Path -LiteralPath $probe) { throw 'QA file already exists.' }
try {
    foreach ($message in 'created','replaced') {
        $null = $replace.Invoke($writer,@($probe,$message,[Threading.CancellationToken]::None)).GetAwaiter().GetResult()
        if ([IO.File]::ReadAllText($probe) -cne $message) { throw 'Settings replacement content mismatch.' }
        if ([Environment]::OSVersion.Platform -ne 'Win32NT') {
            if ([int][IO.File]::GetUnixFileMode($probe) -ne 384) { throw 'Expected mode 0600.' }
            if ($message -eq 'created') { [IO.File]::SetUnixFileMode($probe,420) }
        }
    }
    $cancelled = $false
    try { $null = $replace.Invoke($writer,@($probe,'cancelled',[Threading.CancellationToken]::new($true))).GetAwaiter().GetResult() }
    catch { if ($_.Exception.GetBaseException() -isnot [OperationCanceledException]) { throw }; $cancelled=$true }
    if (!$cancelled -or [IO.File]::ReadAllText($probe) -cne 'replaced' -or
        @(Get-ChildItem -LiteralPath $qa -Filter ((Split-Path $probe -Leaf) + '.*.tmp')).Count) {
        throw 'Cancelled save changed the destination or left a temporary file.'
    }
} finally {
    if (Test-Path -LiteralPath $probe -PathType Leaf) { Remove-Item -LiteralPath $probe -Force }
}
Write-Host 'Settings creation, replacement permissions and cancellation passed.'
