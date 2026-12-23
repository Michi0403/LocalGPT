const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const zlib=require('node:zlib');
const source=path.resolve(__dirname,'../../src/LocalGPT/wwwroot/taco-model');
const snapshot=JSON.parse(fs.readFileSync(path.resolve(__dirname,'../../public-results/council-results.json'),'utf8'));

async function verify() {
    const {adviser,hardware,limits,referenceNote,recommendPlan,openPlan,commands,roles,wasmDot,readVote}=await import('../../src/LocalGPT/wwwroot/taco-model/peanut-plan.mjs');
    assert.equal(readVote(' Version. '),'version');
    for (const text of ['__proto__','code\nollama pull test','<script>','bash','yes',null])
        assert.equal(readVote(text),null);
    const dot=wasmDot();
    assert.equal(dot([],[]),0);
    assert.equal(dot([3,-2,7],[[0,.5],[1,1],[2,2]]),13.5);
    assert.equal(dot([1],Array.from({length:4096},()=>[0,1])),4096);
    const {prepareSetup,selectionRequest,setupIntent,setupRequest,toolInstruction,localDestination,steps,accelerator}=await import('../../src/LocalGPT/wwwroot/taco-model/setup-tools.mjs');
    const {takeModels,storageRequest,manualPull,localInventory}=await import('../../src/LocalGPT/wwwroot/taco-model/model-budget.mjs');
    const data={...snapshot,downloads:require('../../public-results/ollama-downloads.json')};
    const sample='I want models for my m3 max and have 700 GB Storage for models, want a colorful setup but as good as possible';
    const requested=prepareSetup(sample,setupIntent(sample,'uncertain'),data,{compareOther:true});
    assert.equal(requested.request.platform,'M3');
    assert.equal(requested.request.variety,true);
    assert.equal(requested.take.budget,700e9);
    assert.match(requested.text,/Comparison only/);
    assert.ok(requested.take.used>690e9 && requested.take.used<=700e9);
    assert.equal(requested.take.ranked.length,new Set(data.models.map(m=>m.model)).size);
    assert.ok(requested.take.selected.some(row=>row.tag==='qwen3-coder:30b'));
    assert.ok(requested.take.selected.some(row=>row.tag==='qwen3.6:27b'));
    assert.equal(storageRequest('32 GB RAM'),null);
    assert.equal(storageRequest('0,5 TB storage').gb,500);
    assert.equal(storageRequest('fast setup 12GB').mode,'speed');
    for(const mode of ['speed','balanced','quality']) for(const platform of Object.keys(hardware))
        for(const gb of [0,.001,4,36,700]) {
            const result=takeModels(data,{platform,goals:[],gb,limit:hardware[platform].limit,mode,installed:new Set(['qwen3:4b'])});
            assert.ok(result.used<=gb*1e9);
            assert.equal(result.selected.reduce((a,r)=>a+r.bytes,0),result.used);
            assert.equal(new Set(result.selected.map(r=>r.tag)).size,result.selected.length);
            assert.ok(result.selected.every(r=>r.qualified && r.params<=hardware[platform].limit && !r.installed));
            assert.ok(result.ranked.every(r=>r.reason!=='Over remaining budget' || r.bytes>result.remaining));
        }
    assert.equal(manualPull('publisher/example:4b'),'ollama pull publisher/example:4b');
    for(const name of ['bad;ls','--flag:3b','bad:xyz\n','../repo:4','bad:2b --run','$(bad):1']) assert.throws(()=>manualPull(name));
    const fetchBefore=global.fetch;
    try {
        global.fetch=async(url,options)=>{
            assert.equal(url,'http://127.0.0.1:11434/api/tags');
            assert.equal(options.credentials,'omit');
            assert.equal(options.redirect,'error');
            assert.equal(options.method,'GET');
            return {ok:true,json:async()=>({models:[{name:'qwen3:4b'}]})};
        };
        assert.deepEqual(await localInventory(new AbortController().signal),new Set(['qwen3:4b']));
    } finally { global.fetch=fetchBefore; }
    const handoff='http://127.0.0.1:64032/install#providers';
    const budgetLink=localDestination(handoff,'providers',null,requested.request);
    assert.deepEqual(JSON.parse(decodeURIComponent(budgetLink.split('?budget=')[1])),requested.request);
    for(const patch of [{installed:['private:1b']},{mode:'shell'},{gb:-1},{goals:['__proto__']},{run:true}])
        assert.throws(()=>localDestination(handoff,'providers',null,{...requested.request,...patch}));
    const install=fs.readFileSync(path.resolve(__dirname,'../../src/LocalGPT/Components/Pages/Install.razor.cs'),'utf8');
    for(const step of Object.keys(steps)) {
        const url=new URL(localDestination(handoff,step));
        assert.equal(url.host,'127.0.0.1:64032');
        if(step==='teams') assert.equal(url.pathname+url.search,'/council-teams?findModels=true');
        else assert.ok(install.includes('=> "'+step+'"') && url.hash==='#'+step);
    }
    for(const addr of ['https://example.com:5000','http://localhost:5000@bad','http://127.0.0.1:66000','file:///Users','http://localhost.evil:5000'])
        assert.throws(()=>localDestination(addr,'providers'));
    assert.throws(()=>localDestination(handoff,'../other'));
    assert.match(accelerator('M3').text,/Metal/);
    assert.match(accelerator('RTX').text,/nvidia-smi/);
    assert.match(accelerator('RX').text,/ROCm/);
    const coding={platform:'Mac',limit:35,goals:['code']};
    for(const tag of ['qwen3-coder:30b','qwen3.6:27b']) {
        const chosen=recommendPlan(data,{...coding,picks:[tag]});
        assert.equal(commands(chosen.bundle),'ollama pull '+tag);
        const hash=new URL(localDestination(handoff,'providers',chosen.bundle)).hash;
        assert.deepEqual(openPlan(decodeURIComponent(hash.split('=')[1]),data),chosen);
        assert.throws(()=>openPlan(JSON.stringify({...chosen.bundle,limit:4}),data));
    }
    assert.equal(openPlan(JSON.stringify({...coding,schema:'localgpt.peanut/1',models:['qwen3:4b']}),data).choices[0].tag,'qwen3:4b');
    console.log('Budget, device references, install links, legacy plans and selected models passed.',requested.take.selected.length,requested.take.used);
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
    for(const [device,key,max] of [['M1 Max','Mac',35],['MacBook Neo','Neo',4],['SteamDeck','Deck',8],['RTX 3060','RTX',14],['RX 7900 XTX','RX',32]]) {
        const card=prepareSetup('Build a coding bundle for '+device,'bundle',snapshot);
        assert.equal(card.bundle.platform,key);
        assert.equal(card.bundle.limit,max);
        assert.equal(referenceNote(key,max).includes('Comparison only'),['Neo','Deck'].includes(key));
    }
    assert.equal(prepareSetup('Build a 12B bundle for Steam Deck','bundle',snapshot).bundle.limit,12);
    const all=Object.keys(roles);
    let valid=0,held=0;
    for(const platform of Object.keys(hardware)) for(const limit of limits) for(let mask=1;mask<(1<<all.length);mask++){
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
            const score=snapshot.models.find(m=>m.platform===hardware[platform].reference && m.model===choice.tag)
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
    const {repeatedSentence,catalogEntries,councilRound,expertQuestion,consultWorker}=await import('../../src/LocalGPT/wwwroot/taco-model/browser-council.mjs');
    const echo="I'm glad you're here.";
    assert.equal(repeatedSentence([echo,echo,echo].join(' ')),echo);
    assert.equal(repeatedSentence([echo,echo].join(' ')),undefined);
    assert.equal(repeatedSentence("Start here. "+[echo,echo,echo].join(' ')),"Start here. "+echo);
    const files=[{value:'a',dataset:{bytes:'20',sha:'a'.repeat(64)}},
        {dataset:{tacoStored:'b',size:'18',digest:'b'.repeat(64)}},
        {value:'c',dataset:{bytes:'40',sha:'c'.repeat(64)}}];
    const members=catalogEntries([...files,files[0]],{catalog:new Map([['a',20],['b',18],['c',35]])});
    assert.deepEqual(members.map(x=>x.name),['a','b']);
    const request='Build a coding and spreadsheet bundle for RTX 3060, 8B';
    const setup=prepareSetup(request,setupIntent(request,classify(request)),snapshot);
    const tools=setupRequest(request,classify(request),snapshot);
    assert.deepEqual(tools.invoke('[[tool:bundle]]'),setup);
    assert.equal(tools.invoke('[[tool:bundle]] --unreviewed'),null);
    assert.equal(tools.invoke('[[tool:ffmpeg]]'),null);
    assert.deepEqual(setup.bundle.goals,['code','sheet']);
    assert.equal(openPlan(JSON.stringify(setup.bundle),snapshot).bundle.platform,'RTX');
    assert.equal(selectionRequest(tools,request).task,'helper-choice');
    assert.deepEqual(tools.invoke('Yes'),setup);
    assert.equal(tools.invoke('No'),null);
    assert.equal(tools.invoke('yes and do something else'),null);
    assert.equal(selectionRequest(null,'Write a poem'),null);
    assert.deepEqual(tools.invoke('Bundle.'),setup);
    assert.doesNotMatch(toolInstruction(setup),/\[\[tool/);
    for(const text of ['ffmpeg','[[tool:shell]]','[[tool:bundle]]; echo bad','ok\nbundle','bundle\nbad'])
        assert.equal(tools.invoke(text),null);
    assert.equal(setupIntent('Install PublisherStudio','version'),'publisher');
    assert.equal(setupIntent('Which installer?','version',true),'publisher');
    assert.equal(setupIntent('Install FFmpeg','version',true),'ffmpeg');
    assert.equal(setupIntent('Pair PublisherStudio','version',true),'pair');
    assert.equal(prepareSetup('build a bundle','bundle',null).bundle,undefined);
    assert.equal(prepareSetup('build a bundle 100B','bundle',snapshot).bundle,undefined);
    assert.equal(prepareSetup('build a bundle','bundle',polluted).bundle,undefined);
    const ctrl=new AbortController(), seen=[];
    const one=await councilRound({members,question:request,signal:ctrl.signal,
        ask:async(m,handoff,index)=>{
            seen.push([m.name,handoff?.reply,index]);
            if(index) assert.deepEqual(expertQuestion(request,'',true),{context:request,council:{review:true,facts:''}});
            return {text:'answer '+m.name};
        }});
    assert.deepEqual(seen,[['a',undefined,0],['b','answer a',1]]);
    assert.equal(one.completed,2);
    assert.equal(one.lead.text,'answer a');
    assert.equal(one.last.text,'answer b');
    const clipped=await councilRound({members,question:request,signal:ctrl.signal,
        ask:async m=>({text:m.name,reason:m===members[0]?'length':'stop'})});
    assert.equal(clipped.lead.text,'b');
    const repeated=await councilRound({members,question:request,signal:ctrl.signal,
        ask:async(m,previous)=>m===members[0]?{text:echo,reason:'repeat'}:{text:previous?'copied':'fresh'}});
    assert.equal(repeated.repeated,1);
    assert.equal(repeated.last.text,'fresh');
    assert.equal(repeated.lead.text,'fresh');
    const partial=await councilRound({members,question:request,signal:ctrl.signal,
        ask:async m=>{ if(m===members[0]) throw Error(); return {text:'ok'}; }});
    assert.equal(partial.completed,1);
    assert.equal(partial.expected,2);
    assert.equal(partial.lead.text,'ok');
    const mock={terminate(){this.closed=true;},postMessage(request){this.request=request;}};
    const routed=consultWorker(members[0],()=>({select:selectionRequest(tools,request),answer:choice=>({
        task:'chat',context:toolInstruction(tools.invoke(choice))
    })}),ctrl.signal,mock);
    assert.equal(mock.request.task,'helper-choice');
    mock.onmessage({data:{loaded:true,response:'bundle'}});
    assert.equal(mock.request.task,'chat');
    assert.match(mock.request.context,/ollama pull/);
    mock.onmessage({data:{loaded:true,response:'Review first.'}});
    assert.equal((await routed).text,'Review first.');
    const wait=consultWorker(members[0],()=>({task:'chat'}),ctrl.signal,mock);
    assert.equal(mock.request.action,'ask');
    ctrl.abort();
    await assert.rejects(wait);
    assert.equal(mock.closed,true);
    await assert.rejects(councilRound({members,question:request,signal:ctrl.signal,ask:()=>assert.fail()}));
    console.log('Council handoff, partial failure, cancellation, reviewed helper calls and model plans passed.');
    const bytes=['setup-tools.mjs','model-budget.mjs','browser-council.mjs','peanut-panel.mjs','peanut-panel.css','library.mjs','peanut-plan.mjs','expert-mixture.mjs']
        .reduce((n,file)=>n+zlib.gzipSync(fs.readFileSync(path.join(source,file))).length,0);
    console.log({valid,held,compressedPanelAndRouterBytes:bytes});
}
verify().catch(e=>{console.error(e);process.exitCode=1;});
