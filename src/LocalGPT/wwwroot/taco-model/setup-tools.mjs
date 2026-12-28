import {commands,help,recommendPlan,roles,hardware,limits,referenceNote,modelSize} from './peanut-plan.mjs?council=3';
import {storageRequest,takeModels,budgetSummary,manualPull,gigabytes,budgetRequest} from './model-budget.mjs';

// The user selects the scope. A model can request one matching read-only helper.
// No generated text ever becomes a URL, a command, a filename or a plan field.
const tasks={
    code:/\b(coding|code|coder|dotnet|programming|programmieren|entwicklung)\b|c#|\.net\b/i,
    web:/\b(web|website|webseite|layout|html|publisherstudio)\b/i,
    sheet:/\b(excel|spreadsheet\w*|workbook|tabelle\w*)\b/i,
    powershell:/\b(powershell|pwsh)\b/i,
    image:/\b(images?|pictures?|bilder?)\b/i,
    audio:/\b(audio|sound)\b/i,
    video:/\b(videos?|film)\b/i,
    general:/\b(general|chat|conversation|allgemein\w*)\b/i
};
// Only these existing navigation destinations can be requested by the guide.
// Neither the web page nor a model contacts the local machine to discover a port.
export const steps={
    providers:['AI providers','Start Ollama or the LM Studio server. Refresh the host in AI providers, select an installed model and save. Try a short message in Chat.'],
    teams:['Council teams','Choose Find teams for my models. Review each suggested role, fill gaps with installed models and check the curator and tool permissions. Save your team, select it in Chat and try one small task.'],
    guide:['Setup guide','Check first-run status. Choose a quick start and review the prompt before sending it. A full benchmark takes longer than a first chat.'],
    toolchains:['Toolchains','Choose the compiler or runtime for your project. Run detection, install only missing prerequisites from the official source, then detect again. For C# check dotnet --list-sdks for the target SDK.'],
    'model-catalog':['Model catalogs','Compare model size and hardware before choosing a provider. Browser GGUFs and Ollama downloads have separate storage.'],
    'local-ai':['Local AI runtimes','Check the runtime and model path for the selected media task. Match Python packages to the backend and probe it before loading large weights.'],
    training:['Training studio','Benchmark one installed candidate on the target hardware first. Check completed cases and failed tools before changing the team.'],
    'tiny-council':['Council fusion','Load a verified browser model, choose a narrow role and try a short review. Add another member only when memory allows.'],
    'mcp-clients':['MCP clients','Pair a server you trust, inspect its tools and select only the ones the team needs. Review write requests individually.'],
    mcp:['MCP gateway','Choose which local capabilities clients may request. Check permission scopes and test a read-only operation first.'],
    remote:['Remote endpoint','Keep local access for this computer. For another device review the network interface, certificate and access controls before enabling a listener.'],
    tls:['TLS certificate','Select a trusted certificate matching the host name and check its expiry. Keep the private key on the server.'],
    languages:['Languages','Choose a language and check the runtime catalog. Verify the labels after applying the change.'],
    layout:['Layout Studio','Review visibility and order for the selected page before saving. Keep the setup and approval actions accessible.'],
    log:['Setup log','Find the first failed step. Check its runtime and path, fix that prerequisite and repeat detection. Remove sensitive details before sharing logs.']
};
const gpuLinks=[['Ollama hardware support','https://docs.ollama.com/gpu'],['Check GPU use','https://docs.ollama.com/faq']];
const devices={
    nvidia:['NVIDIA · CUDA','Check the exact GPU and driver with nvidia-smi. Check Ollama support first. Install the CUDA Toolkit only if your build or runtime requires it. Match its version to that workload.',[['CUDA Toolkit','https://developer.nvidia.com/cuda-downloads']]],
    amd:['AMD · ROCm','Check the exact Radeon model, OS and driver in the support list. For a ROCm workload match its runtime version. On a Steam Deck verify actual acceleration before increasing model size.',[['AMD compatibility','https://rocm.docs.amd.com/en/latest/compatibility/compatibility-matrix.html']]],
    apple:['Apple · Metal','Ollama on Apple silicon uses Metal. Allow unified memory for macOS, the context and other models. Start with one model and measure before loading a second.'],
    other:['Intel, Vulkan or CPU','Check the installed backend and driver for GPU support. Try a small quantized model on CPU if acceleration is unavailable.']
};
export function accelerator(platform,question='') {
    const key=/\b(nvidia|cuda|rtx|geforce)\b/i.test(question)?'nvidia':
        /\b(amd|rocm|radeon|rx|steam\s*deck)\b/i.test(question)?'amd':
        /\b(apple|metal|mac|macbook|m[1-5])\b/i.test(question)?'apple':
        /\b(intel|cpu|vulkan)\b/i.test(question)?'other':
        ({Mac:'apple',M3:'apple',Neo:'apple',Deck:'amd',RX:'amd',RTX:'nvidia'})[platform] ?? 'other';
    const [title,advice,links=[]]=devices[key];
    return {text:title+' · '+advice+' While a model is running, check the PROCESSOR column in ollama ps.',links:[...links,...gpuLinks]};
}
/** Build a user-opened loopback link. The fragment can only carry a reviewed plan. */
export function localDestination(address,step,plan,budget) {
    const base=address.trim().match(/^(https?:\/\/(?:127\.0\.0\.1|localhost|\[::1\]):([1-9]\d{0,4}))(?:\/[^\s\\]*)?$/i);
    if(!base || Number(base[2])>65535 || !Object.hasOwn(steps,step)) throw TypeError('Check the local address');
    if(step==='teams') return base[1]+'/council-teams?findModels=true';
    if(step==='providers' && budget)
        return base[1]+'/install#peanut-setup?budget='+encodeURIComponent(JSON.stringify(budgetRequest(budget)));
    if(step==='providers' && plan) {
        commands(plan);
        return base[1]+'/install#peanut-setup?plan='+encodeURIComponent(JSON.stringify(plan));
    }
    return base[1]+'/install#'+step;
}
const stepQuestions=[
    ['teams',/\b(team(s|work)?|roles?|rollen|teamkonfiguration)\b/i],
    ['toolchains',/\b(toolchains?|compilers?|sdk|tooling)\b/i],
    ['mcp-clients',/\bmcp clients?\b/i],['mcp',/\bmcp gateway\b/i],
    ['tls',/\b(tls|certificates?)\b/i],['remote',/\b(remote endpoint|lan access)\b/i],
    ['training',/\b(benchmark|training studio)\b/i],['local-ai',/\b(python|local ai runtimes?)\b/i],
    ['tiny-council',/\b(council fusion|tiny council)\b/i],['log',/\bsetup logs?\b/i],
    ['languages',/\b(language settings|language catalog)\b/i],['layout',/\blayout studio\b/i],
    ['model-catalog',/\bmodel catalogs?\b/i],['guide',/\bsetup guide\b/i],['providers',/\bai providers?\b/i]
];
const publisher='Download PublisherStudio for the computer running the editor. Match the operating system and processor, compare the SHA-256, then install and launch it. Pair with LocalGPT only if you want AI features. Some media jobs also need FFmpeg.';
const media='Install FFmpeg on the PublisherStudio host. Windows · winget install --id Gyan.FFmpeg --exact --source winget\nmacOS with Homebrew · brew install ffmpeg\nDebian or Ubuntu · sudo apt install ffmpeg\nCheck ffmpeg -version and ffmpeg -encoders. In Streaming setup, open Advanced and set FFmpeg path. For conversions set PublisherStudio:FFmpegPath or PUBLISHERSTUDIO_FFMPEG to the executable and restart PublisherStudio.';
export function setupIntent(question,topic,forPublisher=false) {
    if (/\b(power(shell)?|pwsh|cmdlet)\b/i.test(question) && /\b(executable|command|befehl|programm)\b/i.test(question)
        && /\b(find|finds|locate|which|where|finden|finde|welcher)\b/i.test(question)) return 'get-command';
    if (/\bffmpeg\b/i.test(question)) return 'ffmpeg';
    if(storageRequest(question) && /\b(models?|modelle|ollama|bundle|storage|speicher|setup)\b/i.test(question)) return 'bundle';
    if(/\bqwen3(?:[ -]coder|\.6[: -]+27b)\b/i.test(question) && /\b(install\w*|pull|bundle|models?|choose|coding)\b/i.test(question)) return 'bundle';
    if (/\b(bundle|model set|model pack|paket|modellpaket|pull commands?|pull models?|pull-befehle)\b/i.test(question) ||
        /\b(?:build|make|create|assemble|erstelle|baue)\b.*\b(?:plan|package)\b/i.test(question) ||
        (topic==='bundle' && /\b(?:plan|pull|commands?|modelle)\b/i.test(question)) ||
        (/\b(models?|modelle|ollama|qwen\S*)\b/i.test(question) &&
         /\b(recommend\w*|suggest\w*|choose|options|alternatives|empfehl\w*|pull|m1 max|coding)\b/i.test(question))) return 'bundle';
    if (topic==='pair' || /\b(pair|pairing|koppeln)\b/i.test(question)) return 'pair';
    if(/\b(gpus?|cuda|rocm|metal|vulkan|nvidia|radeon)\b/i.test(question)) return 'gpu';
    const step=stepQuestions.find(([,pattern])=>pattern.test(question));
    if(step) return step[0];
    if ((/\b(publisherstudio|publisher)\b/i.test(question) && /\b(install\w*|download\w*|setup|requirements?|version)\b/i.test(question)) ||
        (forPublisher && topic==='version' && !/localgpt/i.test(question))) return 'publisher';
    return Object.hasOwn(help,topic) && topic!=='uncertain' ? topic : null;
}

export function prepareSetup(question,tool,data,preferences={}) {
    if (!tool) return null;
    if (tool!=='bundle') {
        if(tool==='get-command') return {tool,text:'Use Get-Command to find installed commands. To see the matching applications in PATH order, try Get-Command pwsh -CommandType Application -All.',
            links:[['Microsoft Learn · Get-Command','https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.core/get-command']]};
        if(tool==='gpu') return {tool,...accelerator(preferences.platform,question)};
        if(Object.hasOwn(steps,tool)) return {tool,text:steps[tool].join(' · ')};
        const text=tool==='ffmpeg' ? media : tool==='publisher' ? publisher : Object.hasOwn(help,tool) ? help[tool] : null;
        return text ? {tool,text} : null;
    }
    const requested=Object.keys(tasks).filter(key=>tasks[key].test(question));
    const goals=requested.length ? requested : preferences.goals?.length ? preferences.goals : ['general'];
    const requestedProfile=['Neo','Deck','RTX','RX','M3','Mac'].find(key=>hardware[key].match.test(question));
    const platform=requestedProfile ?? preferences.platform ?? 'Mac';
    const match=question.replace(/qwen[\d. -]*(?:coder)?[: -]*\d+b\b/ig,'').match(/\b(\d+)\s*b\b/i);
    const limit=match ? Number(match[1]) :
        (platform===preferences.platform ? preferences.limit : undefined) ?? hardware[platform].limit;
    if (!limits.includes(limit)) return {tool,text:'Choose a model ceiling in B from '+limits.join(', ')+'.'};
    if (!data) return {tool,text:'Reference results unavailable. Reopen the install plan to try again.'};
    const storage=storageRequest(question);
    if(storage) {
        const request={platform,limit,goals:requested,...storage,compareOther:!!preferences.compareOther};
        const take=takeModels(data,{...request,installed:preferences.installed});
        return {tool,request,take,text:referenceNote(platform,limit)+'\n'+budgetSummary(take)+'\n'+
            (requested.length?requested.map(key=>roles[key][0]).join(', '):'All benchmark roles')+' · '+storage.mode+
            (storage.variety?' · varied families':'')+' · estimated downloads, one model at a time.'};
    }
    let result=recommendPlan(data,{platform,goals,limit});
    const label=referenceNote(platform,limit)+'\nUp to '+limit+' B · '+goals.map(g=>roles[g][0]).join(', ');
    if (result.choices.includes(null)) return {tool,text:label+'\nNo complete set passed. Choose fewer tasks or a higher limit.'};
    const requestedTag=/\bqwen3[ -]coder\b/i.test(question)?'qwen3-coder:30b':
        /\bqwen3\.6[: -]+27b\b/i.test(question)?'qwen3.6:27b':null;
    if(requestedTag) {
        if(!result.rankings.every(rows=>rows.some(row=>row.tag===requestedTag)))
            return {tool,text:label+'\n'+requestedTag+' is outside this limit or lacks a qualifying score for a selected role. Check the planner.'};
        result=recommendPlan(data,{platform,goals,limit,picks:goals.map(()=>requestedTag)});
    }
    const alternatives=result.rankings.map((rows,i)=>{
        const rest=rows.filter(row=>row.tag!==result.choices[i].tag);
        const other=[rest.find(row=>modelSize(row.tag)>4 && modelSize(row.tag)<=14),
            rest.find(row=>modelSize(row.tag)>14 && (goals[i]!=='code' || row.tag.includes('coder'))),
            rest.find(row=>modelSize(row.tag)>14 && !row.tag.includes('coder')),
            rest.find(row=>row.tag==='qwen3.6:27b')].filter(Boolean);
        return roles[goals[i]][0]+' · '+rows.length+' graded choices'+(other.length?' · Also consider '+[...new Set(other)].map(r=>r.tag+' ('+r.passed+'/'+r.total+')').join(', '):'');
    });
    return {tool,bundle:result.bundle,text:label+'\n'+commands(result.bundle)+'\n'+alternatives.join('\n')+'\nReview the tags, licenses and disk space before running.'};
}
// Bind arguments to the user's request, not the model's continuation.
// A valid call returns the same card a user can get through the manual planner.
export function setupRequest(question,topic,data,preferences={},publisher=false) {
    const tool=setupIntent(question,topic,publisher);
    if(!tool) return null;
    const run=()=>prepareSetup(question,tool,data,preferences);
    return {tool,review:run,invoke(response) {
        const word=response?.trim().toLowerCase().replace(/[.!?]$/,'');
        return word==='yes' || word===tool || word==='[[tool:'+tool+']]' ? run() : null;
    }};
}
// Ask for a decision in its own short turn. Never insert tool syntax into a
// normal answer, or treat conversational text as a command.
export function selectionRequest(setup,question) {
    if(!setup) return null;
    const topic=setup.tool;
    const meaning=topic==='bundle' ? 'build a model set or pull plan' :
        topic==='ffmpeg' ? 'install FFmpeg' : topic==='publisher' ? 'install PublisherStudio' : 'get help with '+topic;
    return {task:'helper-choice',question,context:meaning,tokens:1,contextSize:1024};
}
export function toolInstruction(card) {
    return card ? 'Explain this result in one short sentence. No code.\n'+card.text : '';
}
export function downloadPlan(bundle) {
    const link=document.createElement('a');
    link.download='peanut-plan.json';
    link.href=URL.createObjectURL(new Blob([JSON.stringify(bundle,null,2)],{type:'application/json'}));
    try { link.click(); } finally { setTimeout(()=>URL.revokeObjectURL(link.href),1000); }
}

// Reuse the same review card in the website, Install and the Taco Gent transcript.
export function showSetup(container,setup,source) {
    const card=document.createElement(container.tagName==='OL'?'li':'div');
    card.className='nut-tool';
    const title=document.createElement('strong');
    title.textContent=(setup.bundle ? 'Checked model plan · ' : 'Reviewed help · ')+source+' · '+setup.tool;
    const body=document.createElement('p');
    body.textContent=setup.text;
    card.append(title,body);
    function link(label,url) {
        const anchor=document.createElement('a');
        anchor.textContent=label;
        anchor.href=url;
        anchor.target='_blank';
        anchor.rel='noopener noreferrer';
        card.append(anchor,' ');
    }
    for(const [label,url] of setup.links??[]) link(label+' ↗',url);
    if(setup.take?.selected.length) {
        const details=document.createElement('details'), title=document.createElement('summary'), list=document.createElement('ol');
        title.textContent='Review ranked downloads';
        details.append(title,list);
        for(const row of setup.take.selected) {
            const li=document.createElement('li');
            li.textContent=manualPull(row.tag)+' · '+gigabytes(row.bytes)+' · '+row.qualified+'/'+row.total+' roles · '+hardware[row.source].label;
            list.append(li);
        }
        card.append(details);
    }
    if(setup.bundle) {
        const save=document.createElement('button'), copy=document.createElement('button');
        save.type=copy.type='button';
        save.className=copy.className='btn btn-outline-primary btn-sm';
        save.textContent='Save plan';
        copy.textContent='Copy commands';
        save.onclick=()=>downloadPlan(setup.bundle);
        copy.onclick=async()=>{
            try { await navigator.clipboard.writeText(commands(setup.bundle)); copy.textContent='Copied'; }
            catch { copy.textContent='Select and copy the commands above'; }
        };
        card.append(save,' ',copy);
    } else if(setup.tool==='ffmpeg') {
        link('FFmpeg downloads ↗','https://ffmpeg.org/download.html');
        link('Homebrew ↗','https://formulae.brew.sh/formula/ffmpeg');
    } else if(['publisher','version'].includes(setup.tool)) {
        const path=setup.tool==='publisher' ? '/publisherstudio' : '/';
        link('Review installers ↗','https://localgptbymichi0403.legendarymichi.eu'+path+'#downloads');
    } else if(setup.tool==='ollama') link('Get Ollama ↗','https://ollama.com/download');
    container.append(card);
    container.scrollTop=container.scrollHeight;
    return body;
}
