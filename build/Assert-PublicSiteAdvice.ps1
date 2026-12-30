Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$site = Join-Path $PSScriptRoot '../src/LocalGPT.Public/wwwroot'
$data = Get-Content -Raw -LiteralPath (Join-Path $site '../../../public-results/council-results.json') | ConvertFrom-Json

# Exercise the actual browser module without a DOM, a network connection or npm packages.
$driver = @'
import {readFileSync} from "node:fs";
import assert from "node:assert/strict";
// Exercise the shared DocFX painter on the product-site path without starting DocFX navigation.
globalThis.document = {documentElement:{hasAttribute: name => name === "data-product-site"}};
const sky = readFileSync("../../../docs/templates/localgpt/public/main.js").toString("base64");
const {kawaiiTearGeometry, kawaiiTearMarks, kawaiiTearDefinitions} = await import("data:text/javascript;base64," + sky);
const defs = kawaiiTearDefinitions();
const css = readFileSync("sky.css", "utf8");
for (const paint of ["space-dark", "space-light", "flap-shade"]) {
    assert.ok(defs.includes('id="localgpt-tear-' + paint + '"') && css.includes("url(#localgpt-tear-" + paint + ")"));
}
const drag = [{x:40,y:20},{x:160,y:44},{x:230,y:75}];
const marks = kawaiiTearMarks([0,1,2].map(i => kawaiiTearGeometry(drag, i)));
for (const layer of ["bloom", "void", "rim"]) {
    assert.equal(marks.split('class="localgpt-tear-' + layer + '"').length - 1, 3);
}
assert.doesNotMatch(marks, /NaN|undefined/);
assert.match(readFileSync("site.js", "utf8"), /kawaiiTearMarks\(claws\)/);
const grid = readFileSync("results.js").toString("base64");
const {configuration, grade, recoveryRole, mediaResult, hardwareTotals} = await import("data:text/javascript;base64," + grid);
const {media} = JSON.parse(readFileSync("../../../public-results/council-results.json", "utf8"));
// A device with no graded sample must stay distinct from a measured zero.
const field = {index:0,planned:2,cases:[{}]};
const sample = (platform,score,recovery) => ({platform,scores:[score],recovery});
assert.deepEqual([...hardwareTotals([],field)],[]);
assert.deepEqual([...hardwareTotals([sample('A',[2,2,1,0])],field)],[['A',{passed:1,graded:1}]]);
assert.deepEqual([...hardwareTotals([
    sample('A',[2,2,1,0]), sample('A',[2,1,1,0]), sample('A',[1,1,1,0]),
    sample('B',[2,0,0,0]), sample('C',null), sample('C',[2,1,1,1]),
    sample('C',[2,2,2,0],{})
],field)],[['A',{passed:1,graded:2}],['B',{passed:0,graded:1}]]);
const outcomes = media.filter(row => row.kind !== "exchange" && !row.change);
assert.deepEqual(["requests", "files", "verified"].map(key =>
    outcomes.reduce((sum, item) => sum + item[key], 0)), [22, 16, 6]);
for (const item of media) {
    const [symbol, style, text] = mediaResult(item);
    if (item.change) {
        assert.equal(symbol, item.change.before + "\u2192" + item.change.after);
        assert.match(text, /CPU diagnostic/);
        assert.equal(style, "miss");
        continue;
    }
    assert.equal(symbol, item.requests ? item.files + "/" + item.requests : "·");
    assert.ok(!["direct", "trained", "retry"].includes(style));
    if (item.kind === "exchange") assert.match(text, /CPU.*RGB/);
    else if (!item.requests) assert.match(text, /No matching execution receipt/);
    else assert.ok(text.includes((item.requests - item.files) + " failed."));
}
const interrupted = {
    original:{taskOutcomes:["0?---","0----","-----"]},
    continuation:{taskOutcomes:["--030","-0000","00000"]}
};
const splitRole = index => recoveryRole(interrupted, {cases:[{index}], planned:5});
assert.equal(splitRole(0).symbol, "?");
assert.match(splitRole(0).text, /Original · 1 first try.*1 uncertain.*Recovery · 2 first try.*1 wrong/);
assert.equal(splitRole(1).symbol, "◧");
assert.equal(splitRole(2).symbol, "✓");
assert.equal(splitRole(2).graded, true);
const base = configuration("codex-nuts-gguf-base:all57", "RTX");
const merged = configuration("codex-nuts-gguf-lora:all57", "RTX");
const working = configuration("codex-nuts-rtx-20261210:lora", "RTX");
assert.equal(base.pair, merged.pair);
assert.notEqual(base.pair, working.pair);
assert.match(base.label, /Llama 19K.*no adapter/);
assert.match(merged.label, /merged LoRA.*rank 4/);
assert.match(working.label, /Qwen2.5 0.5B Instruct/);
assert.equal(configuration("codex-nuts-gguf-base:all57", "Mac").pair, undefined);
assert.equal(configuration("another-model:all57", "RTX").pair, undefined);
assert.equal(grade([10,0,0,10],10)[2], "No cases could be graded");
assert.equal(grade([10,0,0,1],10)[2], "Includes ungraded cases");
assert.equal(grade([10,0,0,0],10)[0], "\u00d7");
const source = readFileSync("peanut.js").toString("base64");
const {advice, suggestedField, wordCues} = await import("data:text/javascript;base64," + source);
const cues = wordCues("Try qwen2.5:7b, then 10/10. Ready?");
assert.deepEqual(cues.map(c => c.word), ["Try", "qwen2.5:7b,", "then", "10/10.", "Ready?"]);
assert.equal(cues[0].start, 0);
assert.deepEqual(wordCues("  "), []);
assert.ok(cues.every((c, i) => c.pitch > 0 && c.duration > .1 && (!i || c.start >= cues[i-1].start + cues[i-1].duration)));
assert.ok(cues[4].start - cues[3].start > cues[2].start - cues[1].start);
const {models, roles} = JSON.parse(readFileSync("../../../public-results/council-results.json", "utf8"));
const fields = roles.map((role, index) => ({...role, index}));
const row = {model:"example", platform:"Mac", scores:[null,[10,10,9,0],[10,0,0,2],[10,4,4,0]]};
const columns = row.scores.map((_, index) => ({index, planned:10}));
// Run the actual tab adapter with ephemeral browser keys and synthetic responses. Never contact a host.
{
    const client = "../../LocalGPT.Public.Client/wwwroot/";
    const moduleUrl = source => "data:text/javascript;base64," + Buffer.from(source).toString("base64");
    const wire = moduleUrl(readFileSync(client+"onewire.js"));
    const mic = moduleUrl(readFileSync("../../LocalGPT/wwwroot/js/localgpt-microphone.js"));
    const devices = await import(moduleUrl(readFileSync(client+"devices.js","utf8")
        .replace("./onewire.js",wire).replace("./microphone.js",mic)));
    const home = "https://host.invalid", id="a".repeat(32), identity="B".repeat(64);
    const calls = [], tickets = [], matches = [], voice = [];
    globalThis.document = new EventTarget();
    globalThis.window = {};
    globalThis.location = {origin:"https://site.invalid"};
    let phase = "later";
    devices.init({async invokeMethodAsync(name,address,match) {
        if (name==="VoiceReady") voice.push([address,match]);
        if (name==="CompareBrowser") matches.push(match);
        if (name==="ReviewWaiting" && ["later","withdraw"].includes(phase))
            devices.interrupt(address,phase==="later");
    }});
    globalThis.fetch = async (url,options)=>{
        const action=url.split("/").pop();
        calls.push(action);
        tickets.push(JSON.parse(options.body));
        if(action==="request")return Response.json({id,identity,expires:new Date(Date.now()+172800000)}, {status:202});
        if(action==="withdraw")return new Response(null,{status:204});
        if(phase==="offline")throw Error("offline");
        return Response.json({error:"declined"},{status:403});
    };
    const pair = ()=>devices.exchange(home,"request");
    assert.equal((await pair()).pending,true);
    phase="offline";
    assert.equal((await pair()).pending,true);
    phase="withdraw";
    assert.match((await pair()).error,/cancelled/);
    assert.deepEqual(calls,["request","review","withdraw"]);
    assert.equal(new Set(matches).size,1);
    assert.equal(matches[0],tickets[0].Fingerprint.slice(0,12));
    assert.equal(new Set(tickets.map(t=>t.Nonce)).size,3);
    const key=await crypto.subtle.importKey("spki",Buffer.from(tickets[0].SigningPublicKey,"base64"),
        {name:"ECDSA",namedCurve:"P-256"},false,["verify"]);
    for(const [index,{Signature,...ticket}] of tickets.entries()){
        assert.equal(ticket.DisplayName,index?calls[index]+":"+id:"WebAssembly review");
        assert.equal(ticket.Fingerprint,tickets[0].Fingerprint);
        assert.equal(ticket.KeyId,tickets[0].KeyId);
        assert.equal(Date.parse(ticket.ExpiresUtc)-Date.parse(ticket.CreatedUtc),300000);
        assert.ok(await crypto.subtle.verify({name:"ECDSA",hash:"SHA-256"},key,Buffer.from(Signature,"base64"),
            Buffer.from(JSON.stringify(ticket).replace(/\+(?!00:00")/g,"\\u002B"))));
    }
    phase="decline";
    assert.match((await pair()).error,/declined/);
    assert.notEqual(matches.at(-1),matches[0]);
    assert.equal((await devices.exchange(home,"catalog")).expired,true);
    assert.deepEqual(calls.slice(3),["request","review"]);
    // Feed the real microphone adapter an empty stream and one silent block. No audio device or host.
    globalThis.window = new EventTarget();
    globalThis.MutationObserver = class { observe(){} disconnect(){} };
    const track = {stop(){}};
    Object.defineProperty(globalThis,"navigator",{configurable:true,value:{mediaDevices:{
        async getUserMedia(){return {getTracks:()=>[track],getAudioTracks:()=>[track]};}
    }}});
    const node={connect(){},disconnect(){}};
    globalThis.AudioContext = class {
        sampleRate=16000;
        async resume(){} async close(){}
        createMediaStreamSource(){return node;}
        createScriptProcessor(){return node;}
    };
    const level={},progress={},time={};
    const surface={isConnected:true,querySelector:key=>key.includes("level")?level:key.includes("time")?time:progress};
    await devices.record(home,surface,1048576);
    await devices.stop(home);
    assert.deepEqual(voice,[[home,false]]);
    await devices.record(home,surface,1048576);
    node.onaudioprocess({inputBuffer:{getChannelData:()=>new Float32Array(16000)}});
    assert.equal(level.value,0);
    assert.equal(progress.value,0.2);
    assert.equal(time.textContent,"0:01 / 0:05");
    await devices.stop(home);
    assert.deepEqual(voice,[[home,false],[home,true]]);
    document.createElement=tag=>({tag});
    let preview;
    devices.preview(home,{replaceChildren(){},append(part){preview=part;}});
    assert.equal(preview.tag,"audio");
    assert.equal(preview.controls,true);
    assert.ok(preview.src.startsWith("blob:"));
    devices.clearMedia(home);
    await devices.record(home,surface,1048576);
    track.onended();
    await new Promise(resolve=>setImmediate(resolve));
    assert.deepEqual(voice.at(-1),[home,false]);
    for(const action of ["file","tools","tool","draft","chat"])
        assert.equal((await devices.exchange(home,action,{})).expired,true);
    assert.deepEqual(calls.slice(3),["request","review"]);
    await devices.closeAll();

    // Isolate the client-side receipt check from the signed frame tests above. No host or disk I/O.
    const transport = moduleUrl(`
        export const begin=()=>({ticket:{}});
        export const finish=()=>({id:"test"});
        export const command=()=>({});
        export const openReply=(_,__,reply)=>reply;
    `);
    const download = await import(moduleUrl(readFileSync(client+"devices.js","utf8")
        .replace("./onewire.js",transport).replace("./microphone.js",mic)));
    const sample = Buffer.from("sample");
    const digest = Buffer.from(await crypto.subtle.digest("SHA-256",sample)).toString("hex").toUpperCase();
    let result={};
    globalThis.fetch=async()=>Response.json(result);
    await download.exchange(home,"pair",null,id);
    result={name:"sample.txt",bytes:sample.toString("base64"),digest};
    assert.ok((await download.exchange(home,"file",{digest:"0".repeat(64)})).error);
    const saved=await download.exchange(home,"file",{digest});
    assert.ok(saved.download.startsWith("blob:"));
    assert.equal(saved.name,"sample.txt");
    result.bytes="QQ==";
    assert.ok((await download.exchange(home,"file",{digest})).error);
    download.forget(home);
    assert.ok((await download.exchange(home,"file",{digest})).expired);
    await download.closeAll();
}
console.log(JSON.stringify({
    tips: fields.map(field => models.map(model => advice(models, model, field))),
    samples: columns.map(column => advice([row], row, column)),
    weakest: suggestedField(row, columns).index,
    filtered: suggestedField(row, columns.slice(0,3)).index
}));
'@
Push-Location -LiteralPath $site
try {
    $result = $driver | & node --input-type=module -
    if ($LASTEXITCODE -ne 0) { throw 'Could not evaluate the public Council advice module.' }
    $report = $result | ConvertFrom-Json
}
finally { Pop-Location }

if ($report.weakest -ne 3 -or $report.filtered -ne 1 -or
    $report.samples[0] -notmatch 'remaining tests' -or $report.samples[1] -notmatch 'retry' -or
    $report.samples[2] -notmatch 'ungraded' -or $report.samples[3] -notmatch '4 of 10 passed' -or
    @($report.samples | Where-Object { $_ -notmatch 'No other model' }).Count) {
    throw 'Advice must respect filtered roles, distinguish missing data and handle an empty comparison set.'
}
for ($column = 0; $column -lt $data.roles.Count; $column++) {
    $planned = $data.roles[$column].planned
    $green = @($data.models | Where-Object { $_.scores[$column] -and $_.scores[$column][2] -eq $planned })
    for ($i = 0; $i -lt $data.models.Count; $i++) {
        $row = $data.models[$i]
        $tip = $report.tips[$column][$i]
        $options = @($green | Where-Object { $_.model -ne $row.model })
        if ($green -contains $row -or !$options.Count) {
            if ($tip -match 'It passed') { throw "Unfounded alternative at row $i, column $column." }
            continue
        }
        $local = @($options | Where-Object { $_.platform -eq $row.platform })
        if ($local.Count) { $options = $local }
        $matched = $false
        foreach ($other in $options) {
            if ($tip.Contains("Try $($other.model) on $($other.platform). It passed $planned/$planned first try.")) {
                $matched = $true
                break
            }
        }
        if (!$matched) { throw "Unverified Council model or platform at row $i, column $column." }
    }
}
Write-Host "Verified Council recommendations for $($data.models.Count) configurations and $($data.roles.Count) roles."
