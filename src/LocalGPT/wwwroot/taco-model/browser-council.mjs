// A round owns at most one temporary worker. Keep the current question and a
// bounded handoff in memory. Only the worker reads the verified model file.
export function catalogEntries(rows, inventory) {
    const seen=new Set();
    return Array.from(rows, row=>{
        const file=row.value || row.dataset.tacoStored;
        const bytes=Number(row.dataset.bytes ?? row.dataset.size);
        const sha256=row.dataset.sha ?? row.dataset.digest;
        if(!file || !/^[a-f0-9]{64}$/.test(sha256) || seen.has(sha256) ||
           !Number.isSafeInteger(bytes) || bytes<16 || bytes>384*1024*1024 ||
           inventory.catalog.get(file)!==bytes) return null;
        seen.add(sha256);
        return {name:file,action:'load-catalog',file,bytes,sha256};
    }).filter(Boolean);
}

export function consultWorker(entry, request, signal, loadedWorker) {
    return new Promise((resolve,reject)=>{
        signal.throwIfAborted();
        const worker=loadedWorker ?? new Worker(new URL('./model-worker.mjs?council=2',import.meta.url),{type:'module'});
        let asked=false, selection;
        function close() {
            signal.removeEventListener('abort',cancel);
            worker.onmessage=worker.onerror=null;
            worker.terminate();
        }
        function cancel() {
            close();
            reject(signal.reason ?? new Error('Model unavailable.'));
        }
        function ask(profile) {
            asked=true;
            try {
                const {select,answer,...payload}=request(profile);
                if(select) selection=answer;
                worker.postMessage({action:'ask',...(select ?? payload)});
            } catch { cancel(); }
        }
        signal.addEventListener('abort',cancel,{once:true});
        worker.onerror=cancel;
        worker.onmessage=({data})=>{
            if(!asked && data.loaded) { ask(data.profile); return; }
            if(selection && data.loaded) {
                try {
                    const payload=selection(data.response);
                    selection=null;
                    worker.postMessage({action:'ask',...payload});
                } catch { cancel(); }
                return;
            }
            close();
            if(asked && data.response?.trim()) resolve({text:data.response.trim(),reason:data.usage?.reason,usage:data.usage});
            else reject(new Error('No verified model response.'));
        };
        if(loadedWorker) ask(entry.sha256);
        else {
            // UI-only labels, callbacks and control references never cross this boundary.
            const {action,file,bytes,sha256,key,remember}=entry;
            try { worker.postMessage({action,file,bytes,sha256,key,remember}); }
            catch { cancel(); }
        }
    });
}

// Greedy decoding on very small models can get stuck. Check only a bounded
// suffix for three identical complete sentences. Preserve the first copy.
export function repeatedSentence(text) {
    if(!/[.!?。！？]\s*$/u.test(text.slice(-5))) return;
    const tail=text.slice(-600);
    const match=/(?:^|[.!?。！？]\s+)([^.!?。！？\n]{10,160}[.!?。！？])(?:\s+\1){2}\s*$/u.exec(tail);
    if(match) return text.slice(0,text.length-tail.length+match.index+match[0].indexOf(match[1])+match[1].length);
}

export async function councilRound({members,question,previous,signal,ask,onStart,onReply,onFailure}) {
    let last, completed=0, repeated=0;
    const replies=[];
    const available=new Map(members.map(m=>[m.sha256 || m.key || m.name,m]));
    const team=[...available.values()];
    for(const [index,member] of team.entries()) {
        signal.throwIfAborted();
        onStart?.(member,index,team.length);
        const handoff=last?.reason==='repeat' ? undefined : last ? {question:question.slice(0,320),reply:last.text.slice(0,520)} : previous;
        let reply;
        try {
            reply=await ask(member,handoff,completed);
            if(/^You are (?:Taco Gent|Peanut)\. Answer briefly in the user[’']s language\./i.test(reply?.text?.trim()))
                throw Error('Instruction echo');
            if(!reply?.text?.trim()) throw Error('Empty answer');
        } catch {
            signal.throwIfAborted();
            onFailure?.(member);
            continue;
        }
        signal.throwIfAborted();
        if(reply.reason==='repeat') repeated++;
        completed++;
        replies.push({name:member.name,...reply});
        last=reply;
        onReply?.(member,reply,completed);
    }
    // Keep the selected speaker for follow-ups. A later reviewer is not a deciding vote.
    const lead=replies.find(r=>!r.reason || r.reason==='stop') ?? replies.find(r=>r.reason!=='repeat');
    return {replies,completed,repeated,expected:team.length,last,lead};
}

export function expertQuestion(question,facts,review) {
    return {context:question.slice(0,560),council:{facts:facts.slice(0,620),review}};
}
