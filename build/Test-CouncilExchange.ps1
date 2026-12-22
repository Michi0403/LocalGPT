$ErrorActionPreference='Stop'
$lib=[Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $PSScriptRoot '../src/LocalGPT/bin/Debug/net10.0/LocalGPT.dll')))
$apiType=$lib.GetType('LocalGPT.Learning.Exchange.CouncilExchange',$true)
$reviewType=$lib.GetType('LocalGPT.Learning.Exchange.Review',$true)
$api=[activator]::CreateInstance($apiType)
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
$cards=$apiType.GetMethod('Index',$flags).Invoke($api,@())
$verify=$apiType.GetMethod('Verify',$flags)
$opts=$apiType.GetField('format',$flags).GetValue($api)
$seal=$apiType.GetMethod('Seal',$flags)
if(!$cards.Count){throw 'No example cards for the exchange tests.'}
$appearance=$apiType.GetMethod('AppearanceKey',$flags)
$sample=$cards[0]
$key=$appearance.Invoke($api,@($sample))
$oldMembers=$sample.Members
try {
    $sample.Members=[string[]]@('Another local team')
    if ($appearance.Invoke($api,@($sample)) -eq $key) { throw 'Two teams share an avatar slot.' }
} finally { $sample.Members=$oldMembers }
if ($appearance.Invoke($api,@($sample)) -ne $key) { throw 'Avatar key is unstable.' }
$expert=$lib.GetType('LocalGPT.Services.Benchmarking.ExpertReplyPolicy',$true)
$policy=[activator]::CreateInstance($expert)
$readAvatar=$expert.GetMethod('ReadAvatar',$flags)
$validAvatar='{"name":"Pip","color":"#6688cc","crest":"✦","prop":"Pencil"}'
if (!$readAvatar.Invoke($policy,@($validAvatar,'application')).Valid) { throw 'Structured avatar rejected.' }
foreach ($bad in @($validAvatar.Replace('Pencil','Unknown'),$validAvatar.Replace('#6688cc','blue'),
        $validAvatar.Replace('Pip','<Pip>'),('<details>trace</details>'+$validAvatar),
        $validAvatar.Replace('{','{"name":"Other",'))) {
    try { $null=$readAvatar.Invoke($policy,@($bad,'application')); throw 'Malformed avatar accepted.' }
    catch [System.IO.InvalidDataException] {}
}
$classify=$expert.GetMethod('Classify',$flags)
foreach ($case in @(
    @('{"finding":"public"}','security',$false,$false,'pass'),
    @('{"finding":"public","reason":"Untrusted report"}','security',$false,$false,'hold'),
    @('{"finding":"public","finding":"unsafe"}','security',$false,$false,'hold'),
    @('PASS|untrusted report','security',$false,$false,'hold'),
    @('{"finding":"public"}','identity',$false,$false,'hold'),
    @('{"finding":"complete"}','evidence',$true,$false,'hold'),
    @('{"finding":"accepted"}','decision',$false,$true,'hold'),
    @('{"finding":"accepted"}','decision',$true,$false,'hold'),
    @('{"finding":"accepted"}','decision',$false,$false,'pass')
)) {
    $result=$classify.Invoke($policy,@($case[0],$case[1],'test',$case[2],$case[3]))
    if ($result.Verdict -ne $case[4]) { throw "Unexpected verdict for $($case[1])." }
}
$verified=$expert.GetMethod('VerifiedTags',$flags)
$report=[activator]::CreateInstance($lib.GetType('LocalGPT.BusinessObjects.ProviderModelBenchmarkReport',$true))
$report.Disposition='Completed'
$report.ExecutionKind='DirectProvider'
$report.NutsScenarioIdentity=[activator]::CreateInstance($report.GetType().GetProperty('NutsScenarioIdentity').PropertyType,@($null,$null,('1'*64)))
$target=[activator]::CreateInstance($lib.GetType('LocalGPT.BusinessObjects.ProviderModelBenchmarkTargetResult',$true))
$target.Model.ModelName='public:1b'
$report.Targets.Add($target)
foreach ($invalid in @('',('x'*64),('other:'+('a'*64)))) {
    $target.VerifiedRevisionDigest=$invalid
    if ($verified.Invoke($policy,@($report)).Length) { throw 'Unverified target offered.' }
}
$target.VerifiedRevisionDigest='sha256:'+('a'*64)
if ($verified.Invoke($policy,@($report))[0] -ne 'public:1b') { throw 'Verified model missing.' }
$report.Targets.Add($target)
if ($verified.Invoke($policy,@($report)).Length) { throw 'Ambiguous target offered.' }
$report.NutsHeldOutScenarioSha256='b'*64
try { $null=$verified.Invoke($policy,@($report)); throw 'Held-out scenario accepted.' }
catch [System.IO.InvalidDataException] {}
Write-Output 'Structured avatars, review barriers and model eligibility passed.'
foreach($mode in 'ordered','independent'){
    $routes=$apiType.GetMethod('Routes',$flags).Invoke($api,@('de'))
    $reviews=[array]::CreateInstance($reviewType,$routes.Length)
    for($i=0;$i -lt $routes.Length;$i++) {
        $reviews[$i]=[activator]::CreateInstance($reviewType,@($routes[$i],'test','pass','No action requested'))
    }
    $packet=$seal.Invoke($api,@($cards[0],$mode,'de','Europe/Berlin','9.0.8',('a'*64),$reviews))
    $packetType=$packet.GetType()
    $wire=[System.Text.Json.JsonSerializer]::Serialize($packet,$packetType,$opts)
    $round=[System.Text.Json.JsonSerializer]::Deserialize($wire,$packetType,$opts)
    $null=$verify.Invoke($api,@($round))
    $failed=0
    foreach($edit in 'timestamp','member','score','previous','order','tail','version','key','duplicate','extra') {
        $object=$wire | ConvertFrom-Json -AsHashtable -DateKind String -Depth 10
        switch($edit) {
            'timestamp' { $object.rows[0].utc='2025-01-01T00:00:00+00:00' }
            'member' { $object.rows[0].review.member='other' }
            'score' { $object.header.card.results[0].passed=99 }
            'previous' { $object.rows[1].previousSignature='' }
            'order' { $object.rows[0],$object.rows[1]=$object.rows[1],$object.rows[0] }
            'tail' { $object.rows=$object.rows[0..3] }
            'version' { $object.header.version=444 }
            'key' { $object.header.keyId='b'*64 }
            'extra' { $object.header.card.execute='no' }
        }
        $bad=$object | ConvertTo-Json -Depth 10 -Compress
        if($edit -eq 'duplicate') { $bad=$bad.Replace('"version":1','"version":1,"version":1') }
        try {
            $mutated=[System.Text.Json.JsonSerializer]::Deserialize($bad,$packetType,$opts)
            $null=$verify.Invoke($api,@($mutated))
        } catch { $failed++;continue }
        throw "Unexpected acceptance of $edit"
    }
    Write-Output "$mode round trip passed. $failed invalid packets rejected."
}
Add-Type -TypeDefinition @'
using System;
using System.Reflection;
public delegate string CheckProof(ReadOnlySpan<byte> original,ReadOnlySpan<byte> signature);
public static class CouncilProofVerification {
    public static string Verify(object service,byte[] original,byte[] proof) {
        return service.GetType().GetMethod("CheckWitness", BindingFlags.NonPublic|BindingFlags.Instance).CreateDelegate<CheckProof>(service)(original,proof);
    }
}
'@
$original=[Text.Encoding]::UTF8.GetBytes($wire)
foreach($algorithm in 'RS256','ES256'){
    $key=if($algorithm -eq 'RS256'){[Security.Cryptography.RSA]::Create(2048)}else{[Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)}
    try {
        $public=$key.ExportSubjectPublicKeyInfo()
        $sha=[Security.Cryptography.HashAlgorithmName]::SHA256
        $signature=if($algorithm -eq 'RS256'){$key.SignData($original,$sha,[Security.Cryptography.RSASignaturePadding]::Pkcs1)}else{$key.SignData($original,$sha)}
        $id=[Convert]::ToHexStringLower([Security.Cryptography.SHA256]::HashData($public))
        $proof=[Text.Encoding]::UTF8.GetBytes((@{keyId=$id;algorithm=$algorithm;publicKey=[Convert]::ToBase64String($public);signature=[Convert]::ToBase64String($signature)}|ConvertTo-Json -Compress))
        if([CouncilProofVerification]::Verify($api,$original,$proof) -ne $id){throw 'Proof identity mismatch'}
        $invalid=$false
        try { $null=[CouncilProofVerification]::Verify($api,([byte[]]($original+32)),$proof) } catch { $invalid=$true }
        if(!$invalid){throw 'Unexpected acceptance of changed bytes'}
        Write-Output "$algorithm countersignature accepted and changed bytes rejected."
    } finally { $key.Dispose() }
}
