import {train,route} from './expert-mixture.mjs';

// The question classifier names a topic. It never supplies a model tag or a shell argument.
const curriculum = [
    ["Files", "source", ["Download from Hugging Face or LocalGPT", "Select a GGUF mirror", "Which download host", "Upstream model download failed", "Mirror unavailable", "How do I pull a browser model", "Switch download source", "Huggingface Modell laden"]],
    ["Files", "verify", ["SHA256 mismatch", "Corrupt model checksum", "Hash verification failed", "How to verify a download", "Integrity check", "Check file digest", "Checksums do not agree", "Checksum is not valid", "Downloaded file does not match hash", "Prüfsumme falsch"]],
    ["Files", "storage", ["Browser storage quota exceeded", "Cannot save a model in this browser", "Remove saved weights", "Delete a saved model", "Clear unused downloads", "Not enough storage space", "Where are my saved downloads", "Speicherplatz freigeben"]],
    ["Connect", "offline", ["Ollama not running", "Provider offline", "Cannot reach the Ollama server", "Connection refused", "LocalGPT cannot find Ollama", "Provider connection failed", "Server nicht erreichbar"]],
    ["Connect", "pair", ["Pair PublisherStudio with LocalGPT", "1-Wire pairing approval", "How to connect PublisherStudio", "MFA request", "Pairing code expired", "Publisher koppeln"]],
    ['Install','ollama',['Install Ollama on my computer','Where to get Ollama','Do I need Ollama for local models','Ollama installieren','How do I start the Ollama server']],
    ['Install','version',['Which LocalGPT installer should I download','Find latest release for Windows Mac Linux','LocalGPT version update','Install LocalGPT package','Which installer for Apple silicon or Intel','Download Windows setup for desktop PC','Mac installer download']],
    ['Install','browser',['How do I chat in this browser','What is a GGUF file','Load the optional Peanut model','Use WebAssembly chat','browser helper without downloads','WebAssembly support','Questions about GGUF files']],
    ['Roles','general',['General conversation model','Pick a chat model for everyday questions','Build a general team','General chat','normaler Chat']],
    ['Roles','code',['Help with coding','Write C# code','Develop a dotnet application','Programming in CSharp','Code schreiben','Software development']],
    ['Roles','web',['Design a website','Create a PublisherStudio website','Web layout','Build a web page','Webseite erstellen']],
    ['Roles','sheet',['Work on spreadsheets','Excel formulas','Check my workbook','Edit spreadsheet cells','Tabellen und Excel','Spreadsheets model choice','Models for Excel']],
    ['Plan','size',['How much memory is needed','RAM and disk space','Size in GB','How big is the model download','Will this fit my hardware']],
    ['Plan','bundle',['Save my bundle','Download commands to pull the models','Open a plan file','Copy the commands','Export my plan','Pull multiple models in one go','Model set JSON download','Batch pull several Ollama tags']],
    ['Plan','after',['What next after downloading','I installed the models now what','Refresh and configure my teams','How do I connect LocalGPT to models','Find teams for my models','Already installed Ollama and models','After Ollama is installed what next']]
];
export const roles = {
    general:['Chat','council/general/Council participant'],
    code:['C# and .NET','council/csharp-modern-host-development/C# implementation developer'],
    web:['Web design','council/publisher-panel/Layout architect'],
    sheet:['Spreadsheets','council/spreadsheet-team/Formula and data specialist'],
    powershell:['PowerShell','council/powershell-build-development/PowerShell module developer'],
    image:['Image review','council/publisher-image/Result reviewer'],
    video:['Video review','council/publisher-video/Result reviewer'],
    audio:['Audio review','council/publisher-audio/Result reviewer']
};
export const help = {
    source:"In Setup council, choose a model, then LocalGPT or Hugging Face and Download & load. If one host is unavailable, choose the other. You can also save the file manually and use Open GGUF.",
    verify:"For an installer, compare its SHA-256 with the release checksums before opening it. For a browser model, the worker verifies both length and SHA-256. If they differ, discard the failed copy and download the same pinned revision again.",
    storage:"Storage belongs to this site and browser profile. Open the same address and choose a saved model marked ✓. Remove only an unused copy. If storage is unavailable, use Open GGUF to load a supported file for this tab.",
    offline:"Start Ollama on the provider machine. In LocalGPT open Install, check the selected provider address and refresh the models. For a remote server, ask its owner about access. Keep authentication enabled.",
    pair:"Open PublisherStudio and LocalGPT. Start the LocalGPT connection in PublisherStudio, verify the pairing request in LocalGPT and complete MFA yourself. Review each requested action before approving it. Never paste an MFA code into chat.",
    ollama:'For this bundle, install Ollama from its official download page, start it, then use the reviewed pull commands. LocalGPT also supports other providers.',
    version:'Use the latest LocalGPT release in Downloads. Choose Apple silicon or Intel for Mac, or match the Windows or Linux package to your processor. Check the SHA-256 before installing.',
    browser:'The guide works without a GGUF. Pick Smallest model, then Download & load. Each checked model answers in this browser and reviews the previous reply. Closing the guide unloads the worker.',
    size:'B means billions of parameters. Quantization, context and runtime overhead affect memory. Use the smallest class first and check device fit in LocalGPT. Download sizes vary by tag.',
    bundle:'Choose your tasks, check the reference scores, then save the plan. Open its JSON here to check it again. Copy the reviewed commands into your own terminal only when ready.',
    after:'Open Install in LocalGPT, detect the running Ollama provider and refresh available models. Choose Find teams for my models and review the assignments before saving.',
    general:'Choose Chat for everyday questions. The reference measures participation in a Council.',
    code:'Choose C# and .NET for the implementation role. Verify generated code with your own build and tests.',
    web:'Choose Web design for PublisherStudio layout work. Pair PublisherStudio separately in LocalGPT.',
    sheet:'Choose Spreadsheets for formula help. Review changes in the workbook before saving.',
    uncertain:'I can help with setup, choosing a model, or saving a plan. Try “Which installer?” or choose tasks in the planner.'
};
export const topics = {
    source:"Choose a model download source",
    verify:"Verify a file",
    storage:"Manage saved models",
    offline:"Fix an offline provider",
    pair:"Pair PublisherStudio",
    ollama:'Do I need Ollama?', version:'Which installer should I download?', browser:'Use a browser model',
    general:'Choose a general chat model', code:'Coding with C#', web:'Build a website', sheet:'Excel workbooks',
    size:'How much memory?', bundle:'Save a plan and copy commands', after:'What next after installation?'
};
export function topicPrompt(last) {
    const recent=Object.hasOwn(topics,last) ? '\nPrevious topic: '+last : '';
    return 'Choose the label on the left.\n'+Object.entries(topics).map(([id,title])=>id+' = '+title).join('\n')+recent;
}
export function readVote(text,classify,expected) {
    const id=typeof text==='string' ? text.trim().toLowerCase().replace(/[.!?]$/,'') : '';
    if(Object.hasOwn(topics,id)) return id;
    // Some small models answer instead of classifying. A sentence may confirm the current
    // topic only when both the primary router and the combined vote agree. Never show it.
    if(classify && Object.hasOwn(topics,expected) && id.length<=160 &&
        /^[\p{L}\p{M}\p{N} ,.'’?!-]+$/u.test(id) &&
        classify(id,true)===expected && classify(id)===expected) return expected;
    return null;
}

// Fixed local WebAssembly kernel for gate and expert logits. Each pair is a
// weight and its sparse input. No imports, strings, model code or host calls.
export function wasmDot() {
    const body = [
        1,1,0x7c,                       // one f64 local (sum), initially zero
        0x02,0x40,0x03,0x40,           // block, loop
        0x20,0,0x45,0x0d,1,            // if byte count is zero, break
        0x20,0,0x41,16,0x6b,0x21,0,    // remaining -= 16
        0x20,1,0x20,0,0x2b,3,0,        // sum, weight
        0x20,0,0x2b,3,8,0xa2,0xa0,     // input, multiply, add
        0x21,1,0x0c,0,0x0b,0x0b,       // save sum and loop
        0x20,1,0x0b                     // return sum
    ];
    const module = new WebAssembly.Module(Uint8Array.from([
        0,97,115,109,1,0,0,0,
        1,6,1,0x60,1,0x7f,1,0x7c,       // i32 -> f64
        3,2,1,0,5,4,1,1,1,1,            // one function, one fixed 64 KiB page
        7,9,2,1,109,2,0,1,100,0,0,       // m = memory, d = dot
        10,body.length+2,1,body.length,...body
    ]));
    const {m,d}=new WebAssembly.Instance(module).exports;
    const pairs=new Float64Array(m.buffer);
    return (weights,features)=>{
        let offset=features.length*2;
        if(offset>pairs.length) throw RangeError();
        for(const [index,value] of features) {
            pairs[--offset]=value;
            pairs[--offset]=weights[index];
        }
        return d(features.length*16);
    };
}
// A second independent voter learns short follow-ups. Disagreement returns to the user.
const hints={
    source:["mirror", "Hugging Face", "Huggingface", "upstream", "download source", "GGUF download failed", "model host", "pull a browser model"],
    verify:["hash", "checksum", "checksum mismatch", "invalid checksum", "wrong hash", "digest", "verify", "verification", "SHA256", "SHA-256", "corrupt", "Prüfsumme"],
    storage:["storage", "quota", "saved downloads", "remove a model", "saved model", "disk full", "delete weights", "free space"],
    offline:["connection refused", "offline", "not reachable", "cannot reach Ollama", "provider down", "server unavailable", "Ollama not detected"],
    pair:["pairing", "pair PublisherStudio", "MFA", "1-wire", "pair", "koppeln"],
    ollama:['Ollama','Ollama download','Set up the Ollama runtime'],
    version:['installer','installers','latest release','releases','version','update LocalGPT','Mac package','Windows setup','Windows download','Linux download'],
    browser:['browser','GGUF','private browser chat','WASM','WebAssembly'],
    general:['general chat','chat model','everyday conversation','chat team','conversational assistant'],
    code:['coding model','coding','CSharp','dotnet','programming','software development','software engineering'],
    web:['website','web site','site design','PublisherStudio layout'],
    sheet:['spreadsheet','spreadsheets','Excel','workbook','formulas'],
    size:['RAM','memory','disk size','will it fit','how big','size of download','big download'],
    bundle:['save plan','export bundle','model pulls','copy commands','pull models','save JSON','pull several tags'],
    after:['next step','what comes next','after install','connect models','set up teams','Ollama already installed','installed now']
};
export function adviser({shortPrimary=true,shortReviewer=true,examples=[]}={}) {
    if(!Array.isArray(examples) || examples.length>32 || examples.some(row=>!Object.hasOwn(topics,row?.tool) ||
        typeof row.example!=='string' || row.example.length>240 || !row.example.trim())) throw TypeError('Invalid lesson');
    // Separate troubleshooting from role selection. Adding a provider lesson should
    // not retrain the model that chooses between code, layout and spreadsheet help.
    const support=([area])=>area==='Connect' || area==='Files';
    const dot=wasmDot();
    function council(lessons) {
        const primary=train(lessons,examples,{wholeWordsOnly:shortPrimary});
        const reviewer=train(lessons.map(([area,goal])=>[area,goal,hints[goal]]),examples,{wholeWordsOnly:shortReviewer});
        const vote=(question,solo)=>{
            const a=route(primary,question,dot)?.tool;
            const b=solo ? null : route(reviewer,question,dot)?.tool;
            return a && b && a!==b ? 'uncertain' : a ?? b;
        };
        vote.parameters=[primary,reviewer].map(m=>m.vocabulary.length*(m.gate.labels.length+lessons.length));
        return vote;
    }
    const core=curriculum.filter(row=>!support(row)), issues=curriculum.filter(support);
    const setup=council(core), troubleshoot=council(issues);
    // Use distinguishing words from the reviewed lessons as the gate. Shared
    // vocabulary such as ‘model’ or ‘Ollama’ alone cannot signal a failure.
    const words=text=>text.normalize('NFKC').toLowerCase().match(/[\p{L}\p{N}]{3,}/gu) ?? [];
    const vocabulary=rows=>new Set(rows.flatMap(([,goal,phrases])=>[...phrases,...hints[goal]].flatMap(words)));
    const triggers=new Set(issues.flatMap(([,goal])=>hints[goal].flatMap(words)));
    for(const word of vocabulary(core)) triggers.delete(word);
    for(const row of examples) if(issues.some(([,goal])=>goal===row.tool))
        for(const word of words(row.example)) triggers.add(word);
    function classify(question,solo=false) {
        const vote=words(question.slice(0,560)).some(word=>triggers.has(word)) ? troubleshoot : setup;
        return vote(question,solo) ?? 'uncertain';
    }
    classify.parameters=setup.parameters.map((count,i)=>count+troubleshoot.parameters[i]);
    return classify;
}

// The curated set is independent of benchmark inputs and imported files.
// Preserve the original pool for rechecking saved v1 plans. Benchmark rows alone
// must never introduce a new command, even when the score looks perfect.
const originalTags=['qwen2.5:0.5b','qwen2.5:1.5b','qwen2.5:3b','qwen2.5:7b','qwen2.5:14b',
    'qwen2.5-coder:0.5b','qwen2.5-coder:1.5b','qwen2.5-coder:3b','qwen2.5-coder:7b','qwen2.5-coder:14b',
    'qwen3:0.6b','qwen3:1.7b','qwen3:4b','qwen3:8b','qwen3:14b','qwen3:32b',
    'qwen3.5:0.8b','qwen3.5:2b','qwen3.5:4b','qwen3.5:9b','qwen3.5:27b','qwen3.5:35b',
    'qwen3.6:27b','qwen3.6:35b','gemma4:12b','gemma4:26b','gemma4:31b',
    'gemma3:1b','gemma3:4b','gemma3:12b','gemma3:27b','llama3.2:1b','llama3.2:3b'];
const tags=[...originalTags,'qwen3-coder:30b','qwen3:30b','qwen2.5-coder:32b','qwen2.5:32b',
    'codegemma:2b','codegemma:7b','codeqwen:7b','deepseek-r1:1.5b','deepseek-r1:8b','deepseek-r1:14b',
    'gpt-oss:20b','granite4.2:8b','llama3.1:8b','mistral:7b','phi3:3.8b','phi4-mini:3.8b',
    'qwen3-vl:2b','qwen3-vl:4b','qwen3-vl:8b','qwen3-vl:30b','qwen3-vl:32b','qwq:32b',
    'qwen2.5vl:3b','qwen2.5vl:7b','qwen2.5vl:32b','gemma2:2b','gemma2:9b','gemma2:27b'];
export const modelSize=tag=>Number(tag.split(':')[1].slice(0,-1));
// Planning defaults, never memory guarantees. A borrowed comparison is
// explicitly labelled and is never added to the measured benchmark matrix.
export const hardware={
    Mac:{label:'M1 Max',reference:'Mac',limit:35,match:/\b(mac|macbook|m1)\b/i},
    M3:{label:'M3 Max',reference:'Mac',limit:35,match:/\bm3\s*max\b/i},
    Neo:{label:'MacBook Neo',reference:'Mac',limit:4,match:/\bneo\b/i},
    Deck:{label:'Steam Deck',reference:'RX',limit:8,match:/\bsteam\s*deck\b/i},
    RTX:{label:'RTX 3060 · 12 GB',reference:'RTX',limit:14,match:/\b(rtx|3060)\b/i},
    RX:{label:'RX 7900 XTX',reference:'RX',limit:32,match:/\b(rx|7900)\b/i}
};
export const limits=[2,4,8,12,14,20,27,30,32,35];
export function referenceNote(platform,limit) {
    const target=hardware[platform], source=hardware[target.reference];
    const advice=platform==='Deck' ? 'Start at 8B. Try 12B only if memory allows.' : 'Suggested ceiling '+target.limit+'B.';
    return target.label+' · '+(target===source ? 'Measured on this profile. ' : 'Comparison only, scores from '+source.label+'. ')+advice+
        (limit>(platform==='Deck'?12:target.limit)?' Your selection exceeds this estimate.':'');
}
/** Return every graded choice per role. Validate explicit picks against this device and task. */
export function recommendPlan(data,{platform,limit,goals,picks},legacy=false) {
    if(data?.schema!==1 || !Array.isArray(data.roles) || !Array.isArray(data.models) ||
        typeof platform!=='string' || !Object.hasOwn(hardware,platform) || !limits.includes(limit) ||
        !Array.isArray(goals) || goals.length>Object.keys(roles).length || goals.some(g=>typeof g!=='string'||!Object.hasOwn(roles,g)) ||
        (picks!==undefined && (!Array.isArray(picks) || picks.length!==goals.length)) ||
        goals.length!==new Set(goals).size) throw TypeError('Invalid plan');
    const rankings=goals.map(goal=>{
        const i=data.roles.findIndex(r=>r.key===roles[goal][1]);
        const total=data.roles[i]?.planned;
        if(!Number.isSafeInteger(total) || total<1) return [];
        const ranked=[];
        for(const item of data.models) {
            if(item?.platform!==hardware[platform].reference || !tags.includes(item.model) || modelSize(item.model)>limit) continue;
            const score=item.scores?.[i];
            if(!Array.isArray(score) || score.length!==4 || !score.every(Number.isSafeInteger)) continue;
            const [done,passed,first,unknown]=score;
            if(done!==total || unknown!==0 || first<0 || first>passed || passed>total || passed*2<total) continue;
            ranked.push({goal,tag:item.model,first,passed,total});
        }
        return ranked.sort((a,b)=>b.passed-a.passed || b.first-a.first || modelSize(a.tag)-modelSize(b.tag) || a.tag.localeCompare(b.tag,'en'));
    });
    const choices=rankings.map((rows,i)=>{
        if(!picks) return (legacy ? rows.find(r=>originalTags.includes(r.tag)) : rows[0]) ?? null;
        return rows.find(r=>r.tag===picks[i]) ?? null;
    });
    const models=[...new Set(choices.filter(Boolean).map(choice=>choice.tag))];
    const bundle={schema:'localgpt.peanut/1',platform,limit,goals,models};
    if(picks || choices.some(choice=>choice && !originalTags.includes(choice.tag))) {
        bundle.schema='localgpt.peanut/2';
        bundle.picks=choices.map(choice=>choice?.tag);
    }
    return {bundle,choices,rankings};
}
export function commands(bundle) {
    if(!Array.isArray(bundle.models)||!bundle.models.length||bundle.models.length>Object.keys(roles).length||
        bundle.models.some(tag=>!tags.includes(tag))) throw TypeError('Unreviewed tag');
    return [...new Set(bundle.models)].map(tag=>'ollama pull '+tag).join('\n');
}
export function openPlan(text,data) {
    if(typeof text!=='string' || text.length>4096) throw RangeError();
    const raw=JSON.parse(text);
    const legacy=raw?.schema==='localgpt.peanut/1';
    const fields=legacy?'goals,limit,models,platform,schema':'goals,limit,models,picks,platform,schema';
    if(!raw || (!legacy && raw.schema!=='localgpt.peanut/2') || Object.keys(raw).sort().join(',')!==fields) throw TypeError();
    const result=recommendPlan(data,raw,legacy);
    if(!result.bundle.goals.length || result.choices.includes(null) || JSON.stringify(raw.models)!==JSON.stringify(result.bundle.models))
        throw TypeError('Unsupported or stale plan');
    return result;
}
