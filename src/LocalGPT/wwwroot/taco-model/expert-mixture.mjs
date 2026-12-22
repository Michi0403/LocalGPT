// Two-stage sparse MoE. Train the gate on specialities and one independent
// linear softmax head per speciality. A prediction carries no tool arguments.
const key = 'localgpt.expert.weights.v1';
const features = (text,wholeWordsOnly=false) => {
    const tokens = text.normalize('NFKC').toLowerCase().match(/[\p{L}\p{N}]+/gu) ?? [];
    const result = new Map();
    for (const word of tokens) {
        if (word.length < 3) continue;
        result.set(word, 1);
        if (wholeWordsOnly) continue;
        for (let i=0; i+3<word.length; ++i) result.set('~'+word.slice(i,i+4), .34);
    }
    return result;
};
function softmax(scores) {
    const peak = Math.max(...scores);
    const exp = scores.map(s=>Math.exp(s-peak));
    const sum = exp.reduce((a,b)=>a+b,0);
    return exp.map(v=>v/sum);
}
function input(words, vocab) {
    const pairs = [];
    for (const [word,count] of words) {
        const pos = vocab.get(word);
        if (pos) pairs.push([pos[0],pos[1]*count]);
    }
    const norm = Math.hypot(...pairs.map(p=>p[1])) || 1;
    return pairs.map(([i,x])=>[i,x/norm]);
}
const dot = (w,x) => x.reduce((s,[i,v])=>s+w[i]*v,0);
const predict = (layer,x,score=dot) => softmax(layer.weights.map(w=>score(w,x)));
function fit(rows,labels,size) {
    const layer={labels,weights:labels.map(()=>Array(size).fill(0))};
    const targets = rows.map(r=>labels.indexOf(r.label));
    for (let epoch=0;epoch<36;epoch++) {
        const gradient = labels.map(()=>new Float64Array(size));
        for (let i=0;i<rows.length;i++) {
            const x=rows[i].x, probabilities=predict(layer,x);
            for (let j=0;j<labels.length;j++) {
                const error=Number(targets[i]===j)-probabilities[j];
                for (const [k,v] of x) gradient[j][k]+=error*v;
            }
        }
        // Batch updates keep the fit independent of UI scheduling.
        for (let j=0;j<labels.length;j++) {
            const w=layer.weights[j];
            for (let i=0;i<size;i++) w[i]=w[i]*.995+gradient[j][i]*Math.min(.8,8/rows.length);
        }
    }
    for (const w of layer.weights) for (let i=0;i<w.length;i++) w[i]=Math.round(w[i]*10000)/10000;
    return layer;
}
export function train(lessons,corrections=[],{wholeWordsOnly=false}={}) {
    if (lessons.length<2 || lessons.length>64 || corrections.length>64) throw new RangeError();
    const groups = [...new Set(lessons.map(l=>l[0]))];
    if (groups.length<2) throw new RangeError('Choose two specialities');
    const data=[], df=new Map();
    for (const [area,tool,examples] of lessons) {
        const texts=[...examples,...corrections.filter(c=>c.tool===tool).map(c=>c.example)];
        for (const text of new Set(texts)) {
            const words=features(text,wholeWordsOnly);
            data.push({area,tool,words});
            for (const word of words.keys()) df.set(word,1+(df.get(word) ?? 0));
        }
    }
    const vocabulary = [...df].filter(([,n])=>n<data.length*.5).slice(0,4096)
        .map(([word,n])=>[word,Math.round((1+Math.log(data.length/n))*100)/100]);
    const map=indices(vocabulary);
    const rows=data.map(d=>({...d,x:input(d.words,map)}));
    const gate=fit(rows.map(r=>({label:r.area,x:r.x})),groups,vocabulary.length);
    const experts=groups.map(g=>fit(rows.filter(r=>r.area===g).map(r=>({label:r.tool,x:r.x})),
        lessons.filter(l=>l[0]===g).map(l=>l[1]),vocabulary.length));
    return {schema:1,vocabulary,gate,experts};
}
const indices=vocab=>new Map(vocab.map(([w,s],i)=>[w,[i,s]]));
export function route(model,text,score=dot) {
    const x=input(features(text.slice(0,560)),indices(model.vocabulary));
    if (!x.length) return null;
    const active=predict(model.gate,x,score).map((p,i)=>({p,i})).sort((a,b)=>b.p-a.p).slice(0,2);
    const scores=active.flatMap(({p,i})=>predict(model.experts[i],x,score).map((v,j)=>({
        area:model.gate.labels[i],tool:model.experts[i].labels[j],score:p*v
    }))).sort((a,b)=>b.score-a.score);
    const first=scores[0];
    if (!first || first.score<.55 || first.score-scores[1].score<.09) return null;
    return {...first,score:Math.round(first.score*100)};
}
export function grade(model,lessons) {
    return lessons.map(([,expected,,question])=>({question,expected,actual:route(model,question)?.tool ?? ''}));
}
const sha=async data=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(data))),
    x=>x.toString(16).padStart(2,'0')).join('');
const courses = async () => {
    const response=await fetch(new URL('./expert-lessons.json',import.meta.url),{cache:'no-cache'});
    if (!response.ok) throw Error('Training pack unavailable');
    return await response.json();
};
export async function targets() {
    return (await courses()).lessons.map(l=>l[1]);
}
// Imported weights can rank only the known training labels. Tool policy is
// separately applied to the live descriptor when a prediction is reviewed.
export function validateWeights(model,lessons) {
    const fail=()=>{throw TypeError('Invalid expert weights');};
    const shape=(obj,keys)=>obj && !Array.isArray(obj) && Object.keys(obj).sort().join(',')===keys;
    if (!shape(model,'experts,gate,schema,vocabulary') || model.schema!==1 ||
        !Array.isArray(model.vocabulary) || !model.vocabulary.length || model.vocabulary.length>4096) fail();
    const names=new Set();
    for (const pair of model.vocabulary) {
        if (!Array.isArray(pair) || pair.length!==2 || typeof pair[0]!=='string' || pair[0].length>241 ||
            names.has(pair[0]) || !Number.isFinite(pair[1]) || pair[1]<=0 || pair[1]>20) fail();
        names.add(pair[0]);
    }
    const check=layer=>{
        if (!shape(layer,'labels,weights') || !Array.isArray(layer.labels) || !Array.isArray(layer.weights) ||
            !layer.labels.length || layer.labels.length>lessons.length || new Set(layer.labels).size!==layer.labels.length ||
            layer.weights.length!==layer.labels.length || layer.weights.some(w=>!Array.isArray(w) ||
                w.length!==names.size || w.some(v=>!Number.isFinite(v) || Math.abs(v)>100))) fail();
    };
    check(model.gate);
    if (!Array.isArray(model.experts) || model.experts.length!==model.gate.labels.length || model.experts.length<2) fail();
    const set=[];
    model.experts.forEach((head,i)=>{
        check(head);
        for (const tool of head.labels) {
            const lesson=lessons.find(([area,id])=>area===model.gate.labels[i] && id===tool);
            if (!lesson) fail();
            set.push(lesson);
        }
    });
    return set;
}
export function workshop() {
    let candidate, digest;
    async function prepare(course,model,lessons) {
        const bytes=JSON.stringify(model);
        const hash=await sha(bytes);
        const checks=grade(model,lessons);
        candidate=model;
        digest=hash;
        return {hash,suite:course.suite,bytes:new TextEncoder().encode(bytes).length,
            groups:model.gate.labels,checks};
    }
    return {
        async open(input) {
            const file=input.files[0];
            if (!file || file.size>2000000) throw RangeError();
            const course=await courses();
            const model=JSON.parse(await file.text());
            return prepare(course,model,validateWeights(model,course.lessons));
        },
        async build(scope,corrections) {
            const course=await courses();
            const lessons=course.lessons.filter(l=>scope==='Both' || (l[1].startsWith('publisher.')?'PublisherStudio':'LocalGPT')===scope);
            if (corrections.some(c=>!lessons.some(l=>l[1]===c.tool) || !c.example?.trim() || c.example.length>240 ||
                lessons.some(l=>l[3].toLowerCase()===c.example.trim().toLowerCase()))) throw RangeError();
            const model=train(lessons,corrections);
            return prepare(course,model,lessons);
        },
        predict(text) { return route(candidate,text); },
        save(hash) {
            if (!candidate || digest!==hash) throw Error();
            localStorage.setItem(key,JSON.stringify({hash,model:candidate}));
        },
        download(hash) {
            if (!candidate || digest!==hash) throw Error();
            const link=document.createElement('a');
            link.download='localgpt-'+hash.slice(0,12)+'.weights.json';
            link.href=URL.createObjectURL(new Blob([JSON.stringify(candidate)],{type:'application/json'}));
            try { link.click(); } finally { setTimeout(()=>URL.revokeObjectURL(link.href),1000); }
        }
    };
}
export async function recommend(text) {
    const stored=localStorage.getItem(key);
    if (!stored || stored.length>2000000) return null;
    const {hash,model}=JSON.parse(stored);
    if (!model || model.schema!==1 || hash!==await sha(JSON.stringify(model))) throw Error('Rebuild local weights');
    validateWeights(model,(await courses()).lessons);
    return route(model,text);
}

const avatars='localgpt.expert.avatars.v1';
export async function avatar(team,member,value) {
    const id=await sha(JSON.stringify([team,member]));
    const list=JSON.parse(localStorage.getItem(avatars) ?? '{}');
    if (value) {
        list[id]=value;
        if (Object.keys(list).length>256) throw RangeError();
        localStorage.setItem(avatars,JSON.stringify(list));
    }
    return list[id] ?? null;
}
export function collection() {
    try { return Object.values(JSON.parse(localStorage.getItem(avatars) ?? '{}')).slice(0,256); }
    catch { return []; }
}

export async function speak(wobble) {
    const {wordCues,voiceClip}=await import('../js/peanut.js');
    const chatty=wobble>=8;
    const cues=wordCues(chatty?'Bla bla blippity oops! Blah blah tada!':'Bip bop, tada!');
    const face=document.querySelector('[data-expert-emblem]');
    if (face && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
        face.getAnimations().forEach(a=>a.cancel());
        face.animate([0,-1,1,-1.7,.5,0].map((step,i)=>({
            transform:'rotate('+step*wobble+'deg) translateY('+(i===3?wobble:-Math.abs(step)*4)+'px)'
        })),{duration:chatty?1500:700,easing:'ease-in-out'});
    }
    if (localStorage.getItem('product-voice')==='off') return false;
    const url=URL.createObjectURL(voiceClip(cues.map((cue,i)=>({...cue,pitch:cue.pitch*(chatty ? (i===3 ? .67 : 1.28) : .91)}))));
    const player=new Audio(url);
    const cleanup=()=>URL.revokeObjectURL(url);
    player.onended=player.onerror=cleanup;
    try { await player.play(); return true; } catch { cleanup(); return false; }
}
