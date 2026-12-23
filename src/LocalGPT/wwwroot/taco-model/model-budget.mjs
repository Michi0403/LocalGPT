import {hardware,limits,roles} from './peanut-plan.mjs?council=3';

const GB=1e9;
export const gigabytes=bytes=>Number((bytes/GB).toFixed(3))+' GB';
// Keep hand-entered names separate from benchmark data and imported plans.
export function manualPull(tag) {
    if(typeof tag!=='string' || tag.length>120 || tag.includes('..') || /\s/.test(tag) ||
        !/^(?:[a-z0-9][a-z0-9_-]*\/)?[a-z0-9][a-z0-9_.-]*:[a-z0-9][a-z0-9_.-]*$/i.test(tag))
        throw TypeError('Enter one Ollama name:tag');
    return 'ollama pull '+tag;
}

/** Request only this tab's local model names, after an explicit button press. */
export async function localInventory(signal) {
    const response=await fetch('http://127.0.0.1:11434/api/tags',{
        method:'GET',credentials:'omit',cache:'no-store',redirect:'error',referrerPolicy:'no-referrer',
        signal:AbortSignal.any([signal,AbortSignal.timeout(6000)])
    });
    if(!response.ok) throw Error('Inventory unavailable');
    const data=await response.json();
    if(!Array.isArray(data?.models)) throw TypeError();
    return new Set(data.models.map(m=>m?.name).filter(name=>typeof name==='string'));
}

/** The size list is shipped with this build. Missing metadata never becomes a zero-byte pull. */
export async function readSizes(signal) {
    try {
        const r=await fetch(new URL('../ollama-downloads.json',import.meta.url),{credentials:'omit',signal});
        if(r.ok) {
            const sizes=await r.json();
            if(sizes.schema===1 && sizes.source==='registry.ollama.ai/v2/library') return sizes;
        }
    } catch { signal.throwIfAborted(); }
    return null;
}

function measured(scores,role,i) {
    const score=scores?.[i],total=role.planned;
    if(!Array.isArray(score) || score.length!==4 || !score.every(Number.isSafeInteger) ||
        !Number.isSafeInteger(total) || total<=0) return null;
    const [done,passed,first,unknown]=score;
    if(done!==total || unknown!==0 || first<0 || first>passed || passed>total) return null;
    return {pass:passed/total,first:first/total};
}

/** Rank distinct tags, then take each one that fits the remaining decimal GB.
 * Smaller candidates can still fit after an expensive candidate is skipped. */
export function takeModels(data,{platform,limit,goals=[],gb,mode='quality',variety=false,compareOther=false,installed=new Set()}) {
    if(!Object.hasOwn(hardware,platform) || !limits.includes(limit) || !['quality','speed','balanced'].includes(mode) ||
        !Number.isFinite(gb) || gb<0 || !Number.isSafeInteger(Math.floor(gb*GB))) throw RangeError();
    const {reference}=hardware[platform], wanted=goals.map(goal=>roles[goal][1]);
    const indices=data.roles.flatMap((role,i)=>!wanted.length || wanted.includes(role.key)?[i]:[]);
    const rows=new Map(), sizes=data.downloads?.bytes;
    // Prefer a complete profile over a fallback. Never mix scores from two machines.
    const order=[...new Set([reference,'Mac','RTX','RX'])];
    const entries=[...data.models].sort((a,b)=>order.indexOf(a?.platform)-order.indexOf(b?.platform));
    for(const entry of entries) {
        const tag=entry?.model;
        if(typeof tag!=='string' || !tag || tag.length>120) continue;
        if(!rows.has(tag)) {
            const bytes=sizes?.[tag], size=tag.match(/:(\d+(?:\.\d+)?)([bm])(?:-|$)/i);
            const params=size?Number(size[1])/(size[2].toLowerCase()==='m'?1000:1):null;
            let available=false;
            if(Number.isSafeInteger(bytes) && bytes>0 && !tag.includes('/') && !tag.startsWith('codex-nuts-')) {
                try { manualPull(tag); available=true; } catch { /* Display only. */ }
            }
            rows.set(tag,{tag,bytes:available?bytes:null,params,installed:installed.has(tag),roles:0,
                qualified:0,passes:0,first:0,total:indices.length,all:0,platforms:[]});
        }
        const item=rows.get(tag);
        if(item.platforms.includes(entry.platform)) continue;
        item.platforms.push(entry.platform);
        if(!order.includes(entry.platform) || item.source || (entry.platform!==reference && !compareOther)) continue;
        item.source=entry.platform;
        item.comparison=entry.platform!==reference;
        data.roles.forEach((role,i)=>{
            const score=measured(entry.scores,role,i);
            if(!score) return;
            item.all+=score.pass;
            if(!indices.includes(i)) return;
            item.roles++;
            if(score.pass>=.5) item.qualified++;
            item.passes+=score.pass;
            item.first+=score.first;
        });
    }
    const ranked=[...rows.values()];
    const efficiency=item=>item.bytes || Infinity;
    const compare=(a,b)=>Number(!!a.comparison)-Number(!!b.comparison) || b.qualified-a.qualified ||
        (mode==='speed'?efficiency(a)-efficiency(b):0) ||
        (mode==='balanced'?(Math.floor(b.passes*4)-Math.floor(a.passes*4) || efficiency(a)-efficiency(b)):0) ||
        b.passes-a.passes || b.first-a.first || b.all-a.all || efficiency(a)-efficiency(b) || a.tag.localeCompare(b.tag,'en');
    ranked.sort(compare);
    for(const row of ranked) {
        row.reason=row.installed?'Already installed':!row.bytes?'No public size':!row.params?'Check size manually':
            row.params>limit?'Above ceiling':!row.roles?'No complete reference':!row.qualified?'Below threshold':'';
    }
    if(variety) {
        const seen=new Map();
        for(const row of ranked) {
            if(row.reason) continue;
            const family=row.tag.split(/[.0-9:-]/)[0] || row.tag;
            row.repetition=seen.get(family)??0;
            seen.set(family,row.repetition+1);
        }
        const tier=row=>Math.floor(10*row.qualified/Math.max(1,row.total));
        ranked.sort((a,b)=>Number(!!a.reason)-Number(!!b.reason) || Number(!!a.comparison)-Number(!!b.comparison) ||
            Math.min(9,tier(b))-Math.min(9,tier(a)) ||
            (a.repetition??0)-(b.repetition??0) || compare(a,b));
    }
    const budget=Math.floor(gb*GB), selected=[];
    let used=0;
    for(const row of ranked) {
        if(row.reason) continue;
        if(row.bytes>budget-used) { row.reason='Over remaining budget'; continue; }
        used+=row.bytes;
        row.running=used;
        selected.push(row);
    }
    return {ranked,selected,used,budget,remaining:budget-used};
}

export function budgetSummary(result) {
    return result.selected.length+' pulls · '+gigabytes(result.used)+' of '+gigabytes(result.budget)+
        ' · '+gigabytes(result.remaining)+' left. '+(result.selected.length?'No further qualifying model fits.':'Check the filters and available sizes.');
}
/** Only re-rank from a bounded set of public preferences. Never transfer local tags or commands. */
export function budgetRequest(value) {
    if(!value || Object.keys(value).sort().join(',')!=='compareOther,gb,goals,limit,mode,platform,variety' ||
        typeof value.platform!=='string' || !Object.hasOwn(hardware,value.platform) || !limits.includes(value.limit) ||
        !Array.isArray(value.goals) || value.goals.length!==new Set(value.goals).size ||
        value.goals.some(g=>typeof g!=='string' || !Object.hasOwn(roles,g)) ||
        typeof value.variety!=='boolean' || typeof value.compareOther!=='boolean' ||
        !['quality','speed','balanced'].includes(value.mode) || !Number.isFinite(value.gb) ||
        value.gb<=0 || !Number.isSafeInteger(Math.floor(value.gb*GB))) throw TypeError('Invalid budget');
    return value;
}

/** Parse explicit storage units only. A model's 27B and a machine's RAM are not disk budgets. */
export function storageRequest(text) {
    const match=text.match(/(?:^|\s)(\d+(?:[.,]\d+)?)\s*(gb|tb)\b(?!\s*(?:ram|vram|unified|memory))/i);
    if(!match) return null;
    const gb=Number(match[1].replace(',','.'))*(match[2].toLowerCase()==='tb'?1000:1);
    if(!Number.isSafeInteger(Math.floor(gb*GB))) return null;
    return {gb,mode:/\b(fast|speed|quick|schnell)\b/i.test(text)?'speed':/\b(balanced|ausgewogen)\b/i.test(text)?'balanced':'quality',
        variety:/\b(colou?rful|diverse|variety|different families|bunt\w*|vielfalt)\b/i.test(text)};
}

/** Own the planner in the current helper. No settings or inventory are persisted. */
export function bindBudget(get,on,signal,read,notify) {
    const panel=get('.nut-budget'),space=get('[data-gb]'),mode=get('[data-mode]'),all=get('[data-all]');
    const variety=get('[data-variety]'),other=get('[data-other]'),inventory=get('[data-inventory]');
    const total=get('[data-total]'),list=get('[data-ranked]'),copy=get('[data-copy-set]'),note=get('[data-budget-note]');
    const browse=get('[data-browse]'),info=get('[data-browse-info]'),tag=get('[data-tag]'),manual=get('[data-manual]');
    let installed=new Set(),current,request;
    function inspect() {
        const row=current?.ranked.find(r=>r.tag===browse.value);
        info.textContent='';
        if(!row) return;
        const local=row.tag.startsWith('codex-nuts-');
        info.textContent=(local?'Local training variant. No public pull. ':row.bytes?gigabytes(row.bytes)+' · ':'')+
            (row.source?hardware[row.source].label+' · '+row.qualified+'/'+row.total+' roles passed · '+row.roles+' graded':
                'Recorded on '+row.platforms.map(p=>hardware[p]?.label??p).join(', '))+' · '+(row.reason||'In the list');
    }
    function preview() {
        manual.textContent='';
        if(!tag.value) return;
        try {
            if(tag.value.toLowerCase().startsWith('codex-nuts-')) throw TypeError();
            manual.textContent=manualPull(tag.value);
        } catch { manual.textContent='Use one public name:tag, without options or URLs.'; }
    }
    function refresh() {
        const {data,platform,limit,goals}=read();
        request=null;
        copy.disabled=true;
        list.replaceChildren();
        note.textContent='';
        current=null;
        if(!data) { total.textContent='Waiting for the benchmark catalog.'; return; }
        const gb=space.valueAsNumber, valid=gb>0 && Number.isSafeInteger(Math.floor(gb*GB));
        const options={platform,limit,goals:all.checked?[]:goals,gb:valid?gb:0,
            mode:mode.value,variety:variety.checked,compareOther:other.checked};
        current=takeModels(data,{...options,installed});
        const previous=browse.value;
        browse.replaceChildren(new Option('Browse '+current.ranked.length+' tested entries',''),
            ...current.ranked.map(r=>new Option(r.tag+(r.installed?' ✓':''),r.tag)));
        if(previous) browse.value=previous;
        inspect();
        if(!valid || (!all.checked && !goals.length)) {
            total.textContent=valid?'Choose a task above or compare all roles.':'Enter a positive storage budget to rank the full list.';
            return;
        }
        if(!data.downloads) { total.textContent='Download sizes unavailable. Browse individual tags below.'; return; }
        request=options;
        total.textContent=budgetSummary(current)+' Sizes from '+data.downloads.date+'.';
        for(const row of current.selected) {
            const li=document.createElement('li'), title=document.createElement('strong'),score=document.createElement('small');
            title.textContent=row.tag+' · '+gigabytes(row.bytes);
            score.textContent=hardware[row.source].label+' · '+row.qualified+'/'+row.total+' roles · '+gigabytes(row.running)+' total';
            li.append(title,document.createElement('br'),score);
            list.append(li);
        }
        copy.disabled=!current.selected.length;
    }
    on(browse,'change',()=>{
        inspect();
        tag.value=browse.value.startsWith('codex-nuts-')?'':browse.value;
        preview();
    });
    on(tag,'input',preview);
    const changed=()=>{refresh();notify();};
    on(space,'input',changed);
    on(panel,'toggle',notify);
    for(const input of [mode,all,variety,other]) on(input,'change',changed);
    on(copy,'click',async()=>{
        if(copy.disabled || !current?.selected.length) return;
        try {
            await navigator.clipboard.writeText(current.selected.map(row=>manualPull(row.tag)).join('\n'));
            note.textContent='Copied. Review the commands before running them.';
        } catch { note.textContent='Clipboard unavailable. Select a model below to copy one command.'; }
    });
    on(inventory,'click',async()=>{
        const status=get('[data-inventory-status]');
        inventory.disabled=true;
        try {
            installed=await localInventory(signal);
            status.textContent='Checked this device. Already installed tags are excluded from the storage list.';
        } catch {
            if(signal.aborted) return;
            installed.clear();
            status.textContent='Ollama is unavailable or the browser blocked access. Check ollama list locally. All tags remain included.';
        } finally { inventory.disabled=false; }
        refresh();
    });
    signal.addEventListener('abort',()=>{
        installed.clear();
        list.replaceChildren();
        browse.replaceChildren();
        copy.disabled=true;
        get('[data-inventory-status]').textContent='Optional read of 127.0.0.1:11434 in this tab. The list stays here.';
    },{once:true});
    return {refresh,handoff:()=>panel.open?request:null,preferences:()=>({installed,compareOther:other.checked}),apply(request) {
        space.value=String(request.gb);
        mode.value=request.mode;
        all.checked=!request.goals.length;
        variety.checked=request.variety;
        other.checked=request.compareOther;
        panel.open=true;
    }};
}
