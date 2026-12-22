import {train,route} from './expert-mixture.mjs';

// The question classifier names a topic. It never supplies a model tag or a shell argument.
const curriculum = [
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
    sheet:['Spreadsheets','council/spreadsheet-team/Formula and data specialist']
};
export const help = {
    ollama:'For this bundle, install Ollama from its official download page, start it, then use the reviewed pull commands. LocalGPT also supports other providers.',
    version:'Use the latest LocalGPT release in Downloads. Choose Apple silicon or Intel for Mac, or match the Windows or Linux package to your processor. Check the SHA-256 before installing.',
    browser:'The guide works without a GGUF. For an optional chat model, save a supported file from the model library and select it here. Close the guide to unload it.',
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
    const model=train(curriculum,examples,{wholeWordsOnly:shortPrimary});
    const reviewer=train(curriculum.map(([area,goal])=>[area,goal,hints[goal]]),examples,{wholeWordsOnly:shortReviewer});
    const dot=wasmDot();
    const classify=(question,solo=false)=>{
        const topic=route(model,question,dot)?.tool;
        if(solo) return topic ?? 'uncertain';
        const vote=route(reviewer,question,dot)?.tool;
        if(topic && vote && topic!==vote) return 'uncertain';
        return topic ?? vote ?? 'uncertain';
    };
    classify.parameters=[model,reviewer].map(m=>m.vocabulary.length*(m.gate.labels.length+curriculum.length));
    return classify;
}

// The curated set is independent of benchmark inputs and imported files.
const tags=['qwen2.5:0.5b','qwen2.5:1.5b','qwen2.5:3b','qwen2.5:7b','qwen2.5:14b',
    'qwen2.5-coder:0.5b','qwen2.5-coder:1.5b','qwen2.5-coder:3b','qwen2.5-coder:7b','qwen2.5-coder:14b',
    'qwen3:0.6b','qwen3:1.7b','qwen3:4b','qwen3:8b','qwen3:14b','qwen3:32b',
    'gemma3:1b','gemma3:4b','gemma3:12b','gemma3:27b','llama3.2:1b','llama3.2:3b'];
const size=tag=>Number(tag.split(':')[1].slice(0,-1));
export function recommendPlan(data,{platform,limit,goals}) {
    if(data?.schema!==1 || !['Mac','RX','RTX'].includes(platform) || ![2,4,8,14,32].includes(limit) ||
        !Array.isArray(goals) || goals.length>4 || goals.some(g=>typeof g!=='string'||!Object.hasOwn(roles,g)) ||
        goals.length!==new Set(goals).size) throw TypeError('Invalid plan');
    const choices=goals.map(goal=>{
        const i=data.roles.findIndex(r=>r.key===roles[goal][1]);
        const total=data.roles[i]?.planned;
        if(!Number.isSafeInteger(total) || total<1) return null;
        const ranked=[];
        for(const item of data.models) {
            if(item.platform!==platform || !tags.includes(item.model) || size(item.model)>limit) continue;
            const score=item.scores?.[i];
            if(!Array.isArray(score) || score.length!==4 || !score.every(Number.isSafeInteger)) continue;
            const [done,passed,first,unknown]=score;
            if(done!==total || unknown!==0 || first<0 || first>passed || passed>total || passed*2<total) continue;
            ranked.push({goal,tag:item.model,first,passed,total});
        }
        ranked.sort((a,b)=>b.passed-a.passed || b.first-a.first || size(a.tag)-size(b.tag) || a.tag.localeCompare(b.tag,'en'));
        return ranked[0] ?? null;
    });
    const models=[...new Set(choices.filter(Boolean).map(choice=>choice.tag))];
    return {bundle:{schema:'localgpt.peanut/1',platform,limit,goals,models},choices};
}
export function commands(bundle) {
    if(!Array.isArray(bundle.models)||!bundle.models.length||bundle.models.length>4||
        bundle.models.some(tag=>!tags.includes(tag))) throw TypeError('Unreviewed tag');
    return [...new Set(bundle.models)].map(tag=>'ollama pull '+tag).join('\n');
}
export function openPlan(text,data) {
    if(typeof text!=='string' || text.length>4096) throw RangeError();
    const raw=JSON.parse(text);
    if(!raw || Object.keys(raw).sort().join(',')!=='goals,limit,models,platform,schema'||raw.schema!=='localgpt.peanut/1') throw TypeError();
    const result=recommendPlan(data,raw);
    if(!result.bundle.goals.length || result.choices.includes(null) || JSON.stringify(raw.models)!==JSON.stringify(result.bundle.models))
        throw TypeError('Unsupported or stale plan');
    return result;
}
