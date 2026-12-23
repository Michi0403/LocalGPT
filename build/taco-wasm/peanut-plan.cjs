const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const zlib=require('node:zlib');
const source=path.resolve(__dirname,'../../src/LocalGPT/wwwroot/taco-model');
const snapshot=JSON.parse(fs.readFileSync(path.resolve(__dirname,'../../public-results/council-results.json'),'utf8'));

async function verify() {
    const {adviser,recommendPlan,openPlan,commands,roles,wasmDot,readVote}=await import('../../src/LocalGPT/wwwroot/taco-model/peanut-plan.mjs');
    assert.equal(readVote(' Version. '),'version');
    for (const text of ['__proto__','code\nollama pull test','<script>','bash','yes',null])
        assert.equal(readVote(text),null);
    const dot=wasmDot();
    assert.equal(dot([],[]),0);
    assert.equal(dot([3,-2,7],[[0,.5],[1,1],[2,2]]),13.5);
    assert.equal(dot([1],Array.from({length:4096},()=>[0,1])),4096);
    const classify=adviser();
    const {measure}=await import('../../src/LocalGPT/wwwroot/taco-model/peanut-practice.mjs');
    const compact=measure(classify);
    const full=adviser({shortPrimary:false,shortReviewer:false});
    const sum=judge=>judge.parameters.reduce((a,b)=>a+b,0);
    assert.ok(sum(classify)<sum(full));
    assert.equal(compact.rows.length,30);
    assert.deepEqual(compact.rows.filter(row=>row.actual!==row.goal),[]);
    assert.ok(compact.correct>=measure(classify,true).correct);
    for (const [phrase,id] of [['Which installer?','version'],['How much RAM?','size'],['What next?','after'],
        ['Provider offline?','offline'],['Verify a file','verify']]) assert.equal(classify(phrase),id);
    const example='meine Rechenzellen';
    const personal=adviser({examples:[{tool:'sheet',example}]});
    assert.equal(classify(example),'uncertain');
    assert.equal(personal(example),'sheet');
    assert.equal(adviser()(example),'uncertain');
    assert.throws(()=>adviser({examples:[{tool:'run.shell',example}]}));
    console.log('Fixed setup questions. Single / compact / full. Weights compact / full.',
        measure(classify,true).correct,compact.correct,measure(full).correct,sum(classify),sum(full));
    assert.equal(readVote('You need Ollama for this',classify,'ollama'),'ollama');
    assert.equal(readVote('Save this plan using the following methods',classify,'bundle'),'bundle');
    assert.equal(readVote('Download the latest version of an unrelated app',classify,'after'),null);
    assert.equal(readVote('ollama; command',classify,'ollama'),null);
    const heldOut={
        version:['Where are Windows installers?','Can I upgrade my LocalGPT version?'],
        ollama:['Tell me about installing Ollama','Do I have to run Ollama?'],
        browser:['What can I do with GGUF files?','How do I enable the browser helper?'],
        general:['Which team for general questions?','Choose a model to chat with me'],
        code:['I do CSharp programming','Help me write dotnet code'],
        web:['How can I build a website?','Choose a web layout model'],
        sheet:['I need help with workbook formulas','Open my Excel spreadsheet'],
        size:['Does this require lots of memory?','How much disk space is required?'],
        bundle:['How can I copy my pull commands?','Can I export this bundle?'],
        after:['What should happen after I installed everything?','How do I refresh the teams?']
    };
    for(const solo of [true,false]){
        let ok=0,missed=[],wrong=[];
        for(const [expected,qs] of Object.entries(heldOut)) for(const question of qs) {
            const result=classify(question,solo);
            if(result===expected) ok++;
            else (result==='uncertain'?missed:wrong).push({question,result});
        }
        console.log(solo?'Single router':'Two voters',{ok,missed,wrong});
        if(!solo) {assert.equal(wrong.length,0); assert.ok(ok>=17);}
    }
    for(const other of ['throw a party','buy gasoline','weather tomorrow','reset every password','erase everything'])
        assert.equal(classify(other),'uncertain');
    const all=Object.keys(roles);
    let valid=0,held=0;
    for(const platform of ['Mac','RTX','RX']) for(const limit of [2,4,8,14,32]) for(let mask=1;mask<16;mask++){
        const goals=all.filter((_,i)=>mask&(1<<i));
        const result=recommendPlan(snapshot,{platform,limit,goals});
        const text=JSON.stringify(result.bundle);
        if(result.choices.includes(null)) {
            held++;
            assert.throws(()=>openPlan(text,snapshot));
            continue;
        }
        valid++;
        assert.deepEqual(openPlan(text,snapshot),result);
        const lines=commands(result.bundle).split('\n');
        assert.equal(new Set(lines).size,lines.length);
        for(const line of lines) assert.match(line,/^ollama pull [a-z0-9.-]+:[0-9.]+b$/);
        for(const choice of result.choices) {
            assert.ok(Number(choice.tag.split(':')[1].slice(0,-1))<=limit);
            const score=snapshot.models.find(m=>m.platform===platform && m.model===choice.tag)
                .scores[snapshot.roles.findIndex(r=>r.key===roles[choice.goal][1])];
            assert.deepEqual(score,[choice.total,choice.passed,choice.first,0]);
        }
    }
    const {bundle}=recommendPlan(snapshot,{platform:'Mac',limit:8,goals:all});
    for(const patch of [{models:['fake:8b']},{models:['qwen3:8b\nid']},{run:true},{limit:1024},{goals:['__proto__']},{goals:['code','code']},{platform:'other'}])
        assert.throws(()=>openPlan(JSON.stringify({...bundle,...patch}),snapshot));
    assert.throws(()=>commands({models:['qwen3:8b; echo test']}));
    assert.throws(()=>openPlan(' '.repeat(4097),snapshot));
    const polluted=structuredClone(snapshot);
    polluted.models.forEach(m=>m.model='custom:1b');
    assert.equal(recommendPlan(polluted,bundle).choices.every(x=>x===null),true);
    const bytes=['peanut-panel.mjs','peanut-panel.css','library.mjs','peanut-plan.mjs','expert-mixture.mjs']
        .reduce((n,file)=>n+zlib.gzipSync(fs.readFileSync(path.join(source,file))).length,0);
    console.log({valid,held,compressedPanelAndRouterBytes:bytes});
}
verify().catch(e=>{console.error(e);process.exitCode=1;});
