import {readLibrary} from './library.mjs';

// Only a requested catalog transfer contacts the selected model host. Chat stays in this tab.
class PeanutGuide extends HTMLElement {
    connectedCallback() {
        this.life=new AbortController();
        const signal=this.life.signal;
        queueMicrotask(()=>{
            if(signal.aborted) return;
            const guide=this.querySelector('.nut-guide');
            const wake=()=>{ if(location.hash==='#peanut-setup') guide.open=true; };
            window.addEventListener('hashchange',wake,{signal});
            guide.addEventListener('toggle',()=>{
                this.session?.abort();
                if(!guide.open) return;
                const current=this.session=new AbortController();
                this.start(current.signal).catch(()=>{
                    if(!current.signal.aborted) this.querySelector('[data-engine]').textContent='Reload the page to try again';
                });
            },{signal});
            wake();
        });
    }
    disconnectedCallback() { this.life?.abort(); this.session?.abort(); }
    async start(signal) {
        const get=selector=>this.querySelector(selector);
        const each=selector=>Array.from(this.querySelectorAll(selector));
        const on=(el,event,handler)=>el.addEventListener(event,handler,{signal});
        const engine=get('[data-engine]'), output=get('[data-result]'), fileStatus=get('[data-file]');
        const platform=get('[data-platform]'), limit=get('[data-limit]'), checks=each('.nut-goals input');
        const preview=get('[data-commands]'), copy=get('[data-copy]'), save=get('[data-save]'), open=get('[data-open]');
        const field=get('[type=text]'), send=get('[data-send]'), history=get('.nut-history'), runtime=get('[data-runtime]');
        const input=get('[data-model]'), stop=get('[data-stop]'), speak=get('[data-speak]');
        let data,plan,reply,previous,topic,worker,busy=false,audio,url,timer,deadline;
        engine.textContent='Starting in this tab…';
        const {adviser,recommendPlan,openPlan,commands,roles,help,topics,topicPrompt,readVote}=await import('./peanut-plan.mjs');
        if(signal.aborted) return;
        let classify;
        try { classify=adviser(); engine.textContent='Two local voters · WebAssembly'; }
        catch { engine.textContent='Manual planner · WebAssembly unavailable'; }
        const training=get('[data-practice]');
        if(training) {
            training.hidden=!classify;
            if(classify) import('./peanut-practice.mjs').then(({practice})=>{
                if(!signal.aborted) practice(training,signal,next=>{classify=next;});
            }).catch(()=>{ if(!signal.aborted) get('[data-report]').textContent='Training unavailable. Reopen to retry.'; });
        }
        const silence=()=>{
            clearInterval(timer);
            if(audio) audio.pause();
            if(url) URL.revokeObjectURL(url);
            audio=url=null;
            reply?.querySelectorAll('mark').forEach(m=>m.replaceWith(m.textContent));
            this.removeAttribute('data-talking');
        };
        const line=(who,text)=>{
            silence();
            const p=document.createElement('p');
            p.textContent=text;
            p.dataset.by=who;
            history.append(p);
            while(history.children.length>12) history.firstElementChild.remove();
            history.scrollTop=history.scrollHeight;
            if(who!=='you') reply=p;
        };
        reply=history.lastElementChild;
        on(speak,'click',async()=>{
            if(audio) { silence(); return; }
            const target=reply;
            try {
                const {wordCues,voiceClip}=await import(this.dataset.voice);
                if(signal.aborted || target!==reply || audio) return;
                const cues=wordCues(target.textContent);
                url=URL.createObjectURL(voiceClip(cues));
                audio=new Audio(url);
                audio.onended=audio.onerror=silence;
                await audio.play();
                if(!audio || signal.aborted) return;
                this.setAttribute('data-talking','');
                let current=-1;
                timer=setInterval(()=>{
                    const index=cues.findLastIndex(c=>c.start<=audio.currentTime);
                    if(index===current) return;
                    current=index;
                    target.replaceChildren(...cues.map(({word},i)=>{
                        if(i!==index) return word+' ';
                        const mark=document.createElement('mark');
                        mark.textContent=word+' ';
                        return mark;
                    }));
                },60);
            } catch { silence(); }
        });

        function render() {
            plan=null;
            preview.textContent='';
            preview.hidden=copy.disabled=save.disabled=true;
            if(!data) return;
            const goals=checks.filter(c=>c.checked).map(c=>c.value);
            if(!goals.length) { output.textContent='Pick one or more tasks.'; return; }
            const result=recommendPlan(data,{platform:platform.value,limit:Number(limit.value),goals});
            output.textContent=result.choices.map((choice,i)=>roles[goals[i]][0]+' · '+(choice
                ? choice.tag+' · '+choice.passed+'/'+choice.total+' passed ('+choice.first+' first try)'
                : 'No qualifying result. Raise the limit or deselect this task.')).join('\n');
            if(result.choices.includes(null)) return;
            preview.textContent=commands(result.bundle);
            preview.hidden=copy.disabled=save.disabled=false;
            plan=result.bundle;
        }
        for(const el of [platform,limit,...checks]) on(el,'change',()=>{ fileStatus.textContent=''; render(); });
        on(copy,'click',async()=>{
            if(!plan) return;
            try { await navigator.clipboard.writeText(commands(plan)); fileStatus.textContent='Commands copied. Review them before running.'; }
            catch { fileStatus.textContent='Copy the commands from the preview above.'; }
        });
        on(save,'click',()=>{
            if(!plan) return;
            const link=document.createElement('a');
            link.download='peanut-plan.json';
            link.href=URL.createObjectURL(new Blob([JSON.stringify(plan,null,2)],{type:'application/json'}));
            try { link.click(); } finally { setTimeout(()=>URL.revokeObjectURL(link.href),1000); }
        });
        on(open,'change',async()=>{
            const file=open.files[0];
            open.value='';
            if(!file) return;
            try {
                if(!data || file.size>4096) throw RangeError();
                const {bundle}=openPlan(await file.text(),data);
                if(signal.aborted) return;
                platform.value=bundle.platform;
                limit.value=String(bundle.limit);
                checks.forEach(c=>c.checked=bundle.goals.includes(c.value));
                render();
                fileStatus.textContent='Plan checked against this catalog. Review before copying.';
            } catch { fileStatus.textContent='Choose an unchanged setup JSON plan up to 4 KiB from this catalog. Your selections are unchanged.'; }
        });

        const picker=get('[data-catalog]'), options=Array.from(picker.options).filter(o=>o.value);
        const transfer=get('[data-transfer]'), source=get('[data-source]'), progress=get('[data-progress]');
        const download=get('[data-download]'), load=get('[data-load]'), remove=get('[data-remove]');
        const choiceKey='localgpt.setup.selection', changed='localgpt-browser-library';
        const selected=()=>options.find(o=>o.selected);
        let inventory={catalog:new Map(),available:false}, generation=0, pending='';
        for(const option of options) option.dataset.label=option.textContent;
        try {
            const saved=localStorage.getItem(choiceKey) ?? localStorage.getItem('localgpt.gent.selection');
            if(saved==='' || options.some(o=>o.value===saved)) picker.value=saved;
        } catch { /* Preferences are optional. */ }
        function showSelection() {
            const entry=selected(), meta=entry?.dataset;
            transfer.hidden=!entry;
            if(!entry) {
                get('[data-fit]').textContent='Two built-in voters choose a setup topic. Add a GGUF for a second opinion.';
                return;
            }
            const stored=inventory.catalog.get(entry.value)===Number(meta.bytes);
            get('[data-fit]').textContent=[meta.use,meta.memory,stored?'Saved in this browser · verified again on load':
                inventory.available?'Optional third voter':'Browser storage unavailable · save manually and use Open GGUF'].join(' · ');
            get('[data-upstream]').href=meta.url+'?download=true';
            source.options[0].disabled=meta.mirror!=='yes';
            if(source.options[0].disabled) source.value='upstream';
            get('[data-source-label]').hidden=download.hidden=stored || !inventory.available;
            load.hidden=remove.hidden=!stored;
        }
        async function refresh() {
            const id=++generation;
            const next=await readLibrary();
            if(signal.aborted || id!==generation) return;
            inventory=next;
            for(const o of options) o.textContent=(next.catalog.get(o.value)===Number(o.dataset.bytes)?'✓ ':'')+o.dataset.label;
            showSelection();
        }
        function waiting(value) {
            busy=value;
            send.disabled=field.disabled=input.disabled=picker.disabled=source.disabled=value;
            for(const el of [load,download,remove,get('[data-fit-small]'),get('[data-fit-code]')]) el.disabled=value;
            clearTimeout(deadline);
            if(value) deadline=setTimeout(()=>unload('No response. Retry or use the built-in council.'),90000);
        }
        function unload(message) {
            worker?.terminate();
            worker=null; previous=null; pending='';
            stop.disabled=progress.hidden=true;
            stop.textContent='Stop and unload';
            waiting(false);
            runtime.textContent=message;
        }
        function choose() {
            unload(selected()?'Select a source or load a saved copy.':'Built-in council ready.');
            try { localStorage.setItem(choiceKey,picker.value); } catch { /* Optional preference. */ }
            showSelection();
        }
        function smallest(code) {
            const candidates=options.filter(o=>!code || o.dataset.use==='Coding help');
            const best=candidates.sort((a,b)=>Number(a.dataset.bytes)-Number(b.dataset.bytes))[0];
            if(best) { picker.value=best.value; choose(); }
        }
        on(get('[data-fit-small]'),'click',()=>smallest(false));
        on(get('[data-fit-code]'),'click',()=>smallest(true));
        on(picker,'change',choose);
        on(window,changed,refresh);
        on(window,'focus',refresh);
        showSelection();
        void refresh();
        on(stop,'click',()=>{
            if(pending==='download') worker?.postMessage({action:'cancel-download'});
            unload('Stopped. Your verified files stay in browser storage.');
            void refresh();
        });
        function startWorker(action,entry,file) {
            if(busy || !entry) return;
            const meta=entry.dataset;
            const request={file:entry.value,bytes:Number(meta.bytes),sha256:meta.sha,url:meta.url,mirror:source.value==='mirror'};
            if(action==='download' && request.mirror && meta.mirror!=='yes') return;
            unload(action==='download'?'Starting download…':action==='remove-catalog'?'Removing the saved copy…':'Checking the GGUF in this browser…');
            pending=action;
            try {
                const current=worker=new Worker(new URL('./model-worker.mjs',import.meta.url),{type:'module'});
                stop.disabled=false;
                if(action==='download') {
                    progress.hidden=false;
                    progress.value=0;
                    stop.textContent='Cancel download';
                }
                current.onerror=()=>{ if(current===worker) unload('Could not start the optional model. Built-in help is available.'); };
                current.onmessage=({data:message})=>{
                    if(signal.aborted || current!==worker) return;
                    if(message.progress) {
                        progress.value=message.received/message.bytes;
                        runtime.textContent=message.progress;
                        waiting(true);
                        return;
                    }
                    progress.hidden=true;
                    stop.textContent='Stop and unload';
                    if(pending==='download' && message.verified) {
                        window.dispatchEvent(new Event(changed));
                        runtime.textContent='Verified and saved. Loading locally…';
                        pending='load-catalog';
                        waiting(true);
                        current.postMessage({...request,action:pending});
                        return;
                    }
                    waiting(false);
                    if(!message.loaded) {
                        const removing=pending==='remove-catalog';
                        unload((message.status || 'The model could not load.')+(pending==='download'?' Try the other source or Open GGUF.':''));
                        if(removing) window.dispatchEvent(new Event(changed));
                        return;
                    }
                    pending='';
                    runtime.textContent=entry.value+' · CPU WebAssembly ready';
                    if('response' in message) {
                        // Accept one exact label only. Generated instructions never enter the page or plan.
                        const vote=readVote(message.response,classify,topic);
                        runtime.textContent=!vote ? 'The model abstained. Try the suggested questions.' :
                            vote===topic ? 'The local model matched the topic.' : 'The local model suggested another help topic.';
                        if(vote && vote!==topic) {
                            const button=document.createElement('button');
                            button.type='button';
                            button.textContent='Suggested · '+topics[vote];
                            on(button,'click',()=>{ if(!busy) { line('peanut',answerFor(vote)); previous=vote; button.remove(); } });
                            history.append(button);
                            history.scrollTop=history.scrollHeight;
                        }
                    }
                };
                waiting(true);
                current.postMessage({...request,action,file:file ?? request.file});
            } catch { unload('The browser could not start a local worker.'); }
        }
        on(download,'click',()=>startWorker('download',selected()));
        on(load,'click',()=>startWorker('load-catalog',selected()));
        on(remove,'click',()=>{
            const entry=selected();
            if(entry && window.confirm('Remove '+entry.value+' from this browser?')) startWorker('remove-catalog',entry);
        });
        on(input,'change',()=>{
            const file=input.files[0];
            input.value='';
            if(!file || busy) return;
            const match=options.find(o=>Number(o.dataset.bytes)===file.size);
            if(!match) { runtime.textContent='Choose a supported GGUF from the model library.'; return; }
            picker.value=match.value;
            choose();
            startWorker('peanut',match,file);
        });
        function answerFor(id) {
            const recommendation=roles[id] && data ? recommendPlan(data,{
                platform:platform.value,limit:Number(limit.value),goals:[id]}).choices[0] : null;
            return help[id]+(recommendation?' For this reference, try '+recommendation.tag+'.':'');
        }
        function ask(question) {
            if(busy || !question) return;
            field.value='';
            line('you',question);
            topic=classify?.(question) ?? 'uncertain';
            line('peanut',answerFor(topic));
            if(worker) {
                waiting(true);
                runtime.textContent='Thinking in this tab…';
                worker.postMessage({action:'ask',task:'peanut',question,context:topicPrompt(previous),tokens:12,contextSize:1024});
            }
            if(topic!=='uncertain') previous=topic;
        }
        on(field,'keydown',event=>{
            if(event.key==='Enter' && !event.isComposing) { event.preventDefault(); ask(field.value.trim()); }
        });
        on(send,'click',()=>ask(field.value.trim()));
        each('[data-ask]').forEach(button=>on(button,'click',()=>ask(button.textContent)));
        on(get('[data-reset]'),'click',()=>{
            if(busy) unload('Stopped.');
            previous=null;
            field.value='';
            history.replaceChildren();
            line('peanut','Ready for a new setup question.');
        });
        signal.addEventListener('abort',()=>{
            silence();
            unload('Optional. No download starts automatically.');
            field.value='';
            plan=null;
            preview.hidden=copy.disabled=save.disabled=true;
        },{once:true});
        try {
            const response=await fetch(new URL('../council-results.json',import.meta.url),{credentials:'omit',signal});
            if(!response.ok) throw Error();
            data=await response.json();
            if(!signal.aborted) render();
        } catch { output.textContent='The reference results are unavailable. Try again after a reload.'; }
    }
}
if(!customElements.get('localgpt-peanut')) customElements.define('localgpt-peanut',PeanutGuide);
