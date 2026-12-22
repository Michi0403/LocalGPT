// No calls to local providers, analytics or remote inference. Only packaged assets are fetched.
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
            } catch { fileStatus.textContent='Choose an unchanged Peanut JSON plan up to 4 KiB from this catalog. Your selections are unchanged.'; }
        });

        function waiting(value) {
            busy=value;
            send.disabled=field.disabled=input.disabled=value;
            clearTimeout(deadline);
            if(value) deadline=setTimeout(()=>unload('The model took too long. The small guide is still available.'),90000);
        }
        function unload(message) {
            worker?.terminate();
            worker=null; previous=null;
            stop.disabled=true;
            waiting(false);
            runtime.textContent=message;
        }
        on(stop,'click',()=>unload('Model unloaded. The small guide is still available.'));
        on(input,'change',()=>{
            const file=input.files[0];
            input.value='';
            if(!file || busy) return;
            unload('Checking your file in this browser…');
            const match=each('[data-bytes]').find(item=>Number(item.dataset.bytes)===file.size);
            if(!match) { runtime.textContent='Choose a supported GGUF from the model library.'; return; }
            try {
                worker=new Worker(new URL('./model-worker.mjs',import.meta.url),{type:'module'});
                stop.disabled=false;
                worker.onerror=()=>unload('The browser could not load the optional model.');
                worker.onmessage=({data:message})=>{
                    waiting(false);
                    if(!message.loaded) { unload('The GGUF could not be verified or loaded. Check the version and available memory.'); return; }
                    runtime.textContent=message.status;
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
                worker.postMessage({action:'peanut',file,bytes:file.size,sha256:match.dataset.sha});
            } catch { unload('The browser could not start a local worker.'); }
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
