import {commands,help,recommendPlan,roles,hardware,limits,referenceNote} from './peanut-plan.mjs?council=2';

// The user selects the scope. A model can request one matching read-only helper.
// No generated text ever becomes a URL, a command, a filename or a plan field.
const tasks={
    code:/\b(coding|code|coder|dotnet|programming|programmieren|entwicklung)\b|c#|\.net\b/i,
    web:/\b(web|website|webseite|layout|html|publisherstudio)\b/i,
    sheet:/\b(excel|spreadsheet\w*|workbook|tabelle\w*)\b/i,
    general:/\b(general|chat|conversation|allgemein\w*)\b/i
};
const publisher='Download PublisherStudio for the computer running the editor. Match the operating system and processor, compare the SHA-256, then install and launch it. Pair with LocalGPT only if you want AI features. Some media jobs also need FFmpeg.';
const media='Install FFmpeg on the PublisherStudio host. Windows · winget install --id Gyan.FFmpeg --exact --source winget\nmacOS with Homebrew · brew install ffmpeg\nDebian or Ubuntu · sudo apt install ffmpeg\nCheck ffmpeg -version and ffmpeg -encoders. In Streaming setup, open Advanced and set FFmpeg path. For conversions set PublisherStudio:FFmpegPath or PUBLISHERSTUDIO_FFMPEG to the executable and restart PublisherStudio.';
export function setupIntent(question,topic,forPublisher=false) {
    if (/\bffmpeg\b/i.test(question)) return 'ffmpeg';
    if (/\b(bundle|model set|model pack|paket|modellpaket|pull commands?|pull models?|pull-befehle)\b/i.test(question) ||
        /\b(?:build|make|create|assemble|erstelle|baue)\b.*\b(?:plan|package)\b/i.test(question) ||
        (topic==='bundle' && /\b(?:plan|pull|commands?|modelle)\b/i.test(question))) return 'bundle';
    if (topic==='pair' || /\b(pair|pairing|koppeln)\b/i.test(question)) return 'pair';
    if ((/\b(publisherstudio|publisher)\b/i.test(question) && /\b(install\w*|download\w*|setup|requirements?|version)\b/i.test(question)) ||
        (forPublisher && topic==='version' && !/localgpt/i.test(question))) return 'publisher';
    return Object.hasOwn(help,topic) && topic!=='uncertain' ? topic : null;
}

export function prepareSetup(question,tool,data,preferences={}) {
    if (!tool) return null;
    if (tool!=='bundle') {
        const text=tool==='ffmpeg' ? media : tool==='publisher' ? publisher : Object.hasOwn(help,tool) ? help[tool] : null;
        return text ? {tool,text} : null;
    }
    const requested=Object.keys(tasks).filter(key=>tasks[key].test(question));
    const goals=requested.length ? requested : preferences.goals?.length ? preferences.goals : ['general'];
    const requestedProfile=['Neo','Deck','RTX','RX','Mac'].find(key=>hardware[key].match.test(question));
    const platform=requestedProfile ?? preferences.platform ?? 'Mac';
    const match=question.match(/\b(\d+)\s*b\b/i);
    const limit=match ? Number(match[1]) :
        (platform===preferences.platform ? preferences.limit : undefined) ?? hardware[platform].limit;
    if (!limits.includes(limit)) return {tool,text:'Choose a model ceiling in B from '+limits.join(', ')+'.'};
    if (!data) return {tool,text:'Reference results unavailable. Reopen the install plan to try again.'};
    const result=recommendPlan(data,{platform,goals,limit});
    const label=referenceNote(platform,limit)+'\nUp to '+limit+' B · '+goals.map(g=>roles[g][0]).join(', ');
    if (result.choices.includes(null)) return {tool,text:label+'\nNo complete set passed. Choose fewer tasks or a higher limit.'};
    return {tool,bundle:result.bundle,text:label+'\n'+commands(result.bundle)+'\nReview the tags, licenses and disk space before running.'};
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
