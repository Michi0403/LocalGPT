import {catalogEntries,consultWorker,councilRound,expertQuestion} from './browser-council.mjs?council=2';
import {downloadPlan,setupRequest,selectionRequest,showSetup,toolInstruction,steps,accelerator,localDestination} from './setup-tools.mjs?council=3';
import {readLibrary} from './library.mjs';
import {bindBudget,readSizes,budgetRequest} from './model-budget.mjs';

// Only a requested catalog transfer contacts the selected model host. Chat stays in this tab.
class PeanutGuide extends HTMLElement {
    connectedCallback() {
        this.life=new AbortController();
        const signal=this.life.signal;
        queueMicrotask(()=>{
            if(signal.aborted) return;
            const guide=this.querySelector('.nut-guide');
            const wake=()=>{ if(location.hash.split('?')[0]==='#peanut-setup') guide.open=true; };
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
        let data,plan,reply,previous,round,loadedEntry,worker,busy=false,audio,url,timer,deadline;
        engine.textContent='Starting in this tab…';
        const {adviser,recommendPlan,openPlan,commands,roles,help,hardware,limits,referenceNote,modelSize}=await import('./peanut-plan.mjs?council=3');
        if(signal.aborted) return;
        if(!platform.options.length) {
            for(const [key,device] of Object.entries(hardware)) platform.add(new Option(device.label,key));
            for(const size of limits) limit.add(new Option(size+' B parameters',String(size)));
            limit.value=String(hardware[platform.value].limit);
        }
        on(platform,'change',()=>{ limit.value=String(hardware[platform.value].limit); });
        let classify;
        try { classify=adviser(); engine.textContent='Setup guide · loading saved models'; }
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
            p.textContent=who==='you' ? text : who+' · '+text;
            p.dataset.by=who;
            history.append(p);
            while(history.children.length>48) history.firstElementChild.remove();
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

        const step=get('[data-step]'),address=get('[data-address]'),launch=get('[data-continue]');
        const variants=get('[data-options]'), selections=new Map();
        const budget=bindBudget(get,on,signal,()=>({data,platform:platform.value,limit:Number(limit.value),
            goals:checks.filter(c=>c.checked).map(c=>c.value)}),destination);
        if(!step.options.length) for(const [key,[title]] of Object.entries(steps)) step.add(new Option(title,key));
        function destination() {
            const status=get('[data-destination]');
            launch.hidden=true;
            launch.removeAttribute('href');
            get('[data-step-help]').textContent=steps[step.value][1];
            status.textContent='';
            if(address && !address.value) return;
            try {
                const request=address && step.value==='providers' && budget.handoff();
                const handoff=address && step.value==='providers' && plan;
                launch.href=address ? localDestination(address.value,step.value,handoff,request)
                    : step.value==='teams' ? '/council-teams?findModels=true' : '/install#'+step.value;
                launch.textContent=request?'Recalculate budget in LocalGPT ↗':handoff?'Review plan in LocalGPT ↗':'Open '+steps[step.value][0]+' ↗';
                if(request) status.textContent='Only your preferences travel with the link. Check installed tags again in LocalGPT.';
                launch.hidden=false;
            } catch { status.textContent='Use the running app’s localhost or 127.0.0.1 address, including its port.'; }
        }
        on(step,'change',destination);
        if(address) on(address,'input',destination);
        function showPlan(result) {
            plan=result && !result.choices.includes(null) ? result.bundle : null;
            preview.textContent=plan?commands(plan):'';
            preview.hidden=copy.disabled=save.disabled=!plan;
            destination();
        }
        function render() {
            budget.refresh();
            get('[data-reference]').textContent=referenceNote(platform.value,Number(limit.value));
            const gpu=accelerator(platform.value);
            get('[data-gpu]').textContent=gpu.text;
            get('[data-hardware-links]').replaceChildren(...gpu.links.map(([text,url])=>{
                const a=document.createElement('a');
                a.href=url;
                a.textContent=text+' ↗';
                a.target='_blank';
                a.rel='noopener noreferrer';
                return a;
            }));
            variants.replaceChildren();
            showPlan(null);
            if(!data) return;
            const goals=checks.filter(c=>c.checked).map(c=>c.value);
            if(!goals.length) { output.textContent='Pick one or more tasks.'; return; }
            const request={platform:platform.value,limit:Number(limit.value),goals};
            const {rankings}=recommendPlan(data,request);
            const scores=[];
            function update() {
                const result=recommendPlan(data,{...request,picks:goals.map(goal=>selections.get(goal))});
                result.choices.forEach((choice,i)=>{
                    scores[i].textContent=choice ? choice.passed+'/'+choice.total+' passed · '+choice.first+' first try'
                        : 'No qualifying result. Change the limit or deselect the task.';
                });
                output.textContent=result.choices.includes(null)?'Complete each selection to create a plan.'
                    : result.bundle.models.length+' distinct models for '+goals.length+' tasks. Compare sizes below.';
                showPlan(result);
            }
            rankings.forEach((rows,i)=>{
                const goal=goals[i], label=document.createElement('label'),select=document.createElement('select');
                label.textContent=roles[goal][0]+' · '+rows.length+' options';
                const bands=new Map();
                for(const row of rows) {
                    const size=modelSize(row.tag);
                    const band=size<=4?'Up to 4B':size<=14?'Over 4B to 14B':'Over 14B';
                    if(!bands.has(band)) {
                        const group=document.createElement('optgroup');
                        group.label=band;
                        bands.set(band,group);
                        select.append(group);
                    }
                    bands.get(band).append(new Option(row.tag+' · '+row.passed+'/'+row.total,row.tag));
                }
                select.disabled=!rows.length;
                if(!rows.some(row=>row.tag===selections.get(goal))) selections.set(goal,rows[0]?.tag);
                select.value=selections.get(goal)??'';
                select.onchange=()=>{selections.set(goal,select.value); fileStatus.textContent=''; update();};
                scores[i]=document.createElement('small');
                label.append(select,scores[i]);
                variants.append(label);
            });
            update();
        }
        for(const el of [platform,limit,...checks]) on(el,'change',()=>{
            if(el===platform || el===limit) selections.clear();
            fileStatus.textContent='';
            render();
        });
        function applyPlan({bundle,choices}) {
            platform.value=bundle.platform;
            limit.value=String(bundle.limit);
            selections.clear();
            for(const choice of choices) selections.set(choice.goal,choice.tag);
            checks.forEach(c=>c.checked=bundle.goals.includes(c.value));
            render();
        }
        on(copy,'click',async()=>{
            if(!plan) return;
            try { await navigator.clipboard.writeText(commands(plan)); fileStatus.textContent='Commands copied. Review them before running.'; }
            catch { fileStatus.textContent='Copy the commands from the preview above.'; }
        });
        on(save,'click',()=>{
            if(!plan) return;
            downloadPlan(plan);
        });
        on(open,'change',async()=>{
            const file=open.files[0];
            open.value='';
            if(!file) return;
            try {
                if(!data || file.size>4096) throw RangeError();
                const incoming=openPlan(await file.text(),data);
                if(signal.aborted) return;
                applyPlan(incoming);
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
        const thisGuide=this, members=get('[data-members]'), excluded=new Set();
        function participants() {
            const saved=catalogEntries(options,inventory).filter(m=>m.sha256!==loadedEntry?.sha256);
            return loadedEntry ? [loadedEntry,...saved] : saved;
        }
        function showMembers() {
            const entries=participants();
            members.hidden=!entries.length;
            members.replaceChildren();
            for(const member of entries) {
                const label=document.createElement('label'), check=document.createElement('input');
                check.type='checkbox';
                check.checked=!excluded.has(member.sha256);
                check.addEventListener('change',()=>{
                    if(check.checked) excluded.delete(member.sha256);
                    else excluded.add(member.sha256);
                    previous=null;
                });
                label.append(check,member.name);
                members.append(label);
            }
            engine.textContent=entries.length ? 'Saved models take turns · uncheck to skip' : 'Setup guide · no model selected';
        }
        function showSelection() {
            const entry=selected(), meta=entry?.dataset;
            transfer.hidden=!entry;
            if(!entry) {
                get('[data-fit]').textContent='Select a GGUF to add a voice to your council. The guide works without a download.';
                return;
            }
            const stored=inventory.catalog.get(entry.value)===Number(meta.bytes);
            get('[data-fit]').textContent=[meta.use,'Browser · CPU (WebAssembly)',meta.memory,stored?'Saved in this browser · verified again on load':
                inventory.available?'Optional local language model':'Browser storage unavailable · save manually and use Open GGUF'].join(' · ');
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
            showMembers();
            for(const o of options) o.textContent=(next.catalog.get(o.value)===Number(o.dataset.bytes)?'✓ ':'')+o.dataset.label;
            showSelection();
        }
        function waiting(value) {
            busy=members.disabled=value;
            send.disabled=field.disabled=input.disabled=picker.disabled=source.disabled=value;
            for(const el of [load,download,remove,get('[data-fit-small]'),get('[data-fit-code]')]) el.disabled=value;
            clearTimeout(deadline);
            if(value) deadline=setTimeout(()=>unload('No response. Try again with fewer models.'),90000);
        }
        function unload(message) {
            round?.abort();
            round=null;
            loadedEntry=null;
            showMembers();
            worker?.terminate();
            worker=null; previous=null; pending='';
            stop.disabled=progress.hidden=true;
            stop.textContent='Stop and unload';
            waiting(false);
            runtime.textContent=message;
        }
        function choose() {
            unload(selected()?'Select a source or load a saved copy.':'Setup guide ready.');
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
                const current=worker=new Worker(new URL('./model-worker.mjs?council=2',import.meta.url),{type:'module'});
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
                    runtime.textContent=entry.value+' ready · Browser · CPU (WebAssembly)';
                    loadedEntry={name:entry.value,action:file?'peanut':'load-catalog',file:file ?? entry.value,
                        bytes:request.bytes,sha256:request.sha256};
                    excluded.delete(entry.dataset.sha);
                    showMembers();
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
        const draft=get('[data-draft]'), useDraft=get('[data-use-draft]');
        let suggested='';
        async function ask(question, drafting=false) {
            if(busy || !question || signal.aborted) return;
            if(useDraft) { useDraft.disabled=true; suggested=''; }
            field.value='';
            line('you',question);
            if(drafting) {
                previous=null;
                question='Rewrite this task as one clear prompt addressed to my LocalGPT Council. State the goal, desired deliverable and how to verify it. Preserve facts. Return only the prompt, do not perform the task. Task: '+question;
            }
            const current=round=new AbortController();
            stop.disabled=false;
            waiting(true);
            try {
                await refresh();
                current.signal.throwIfAborted();
                const team=participants().filter(m=>!excluded.has(m.sha256));
                const topic=classify?.(question) ?? 'uncertain';
                const preferences={...budget.preferences(),platform:platform.value,limit:Number(limit.value),goals:checks.filter(c=>c.checked).map(c=>c.value)};
                const setup=drafting?null:setupRequest(question,topic,data,preferences,thisGuide.dataset.product==='publisher');
                let delivered,cardElement;
                const responses=new Map();
                function deliver(source,card) {
                    if(delivered || !card) return;
                    delivered=card;
                    if(card.request) applyBudget(card.request);
                    if(card.bundle) {
                        applyPlan(openPlan(JSON.stringify(card.bundle),data));
                        fileStatus.textContent='Plan prepared in chat. Check the reference hardware before copying.';
                    }
                    reply=showSetup(history,card,source);
                    cardElement=reply.parentElement;
                }
                if (!team.length) {
                    if(setup) deliver('Setup guide',setup.review());
                    else line('Guide','For open chat, select Smallest model below and choose Download & load, or check a saved model above. '+help.uncertain);
                    runtime.textContent='Guide only · select a saved model for generated replies.';
                    return;
                }
                if(worker && team[0].sha256!==loadedEntry?.sha256) {
                    worker.terminate();
                    worker=null;
                }
                const result=await councilRound({members:team,question,previous,signal:current.signal,
                    onStart(member,index,total) {
                        runtime.textContent=(index+1)+'/'+total+' · '+member.name+' · CPU (WebAssembly)'+(index?' · reviewing…':' · answering…');
                        waiting(true);
                    },
                    ask(member,handoff,index) {
                        const ready=worker;
                        worker=null;
                        const answer=choice=>{
                            if(choice) deliver(member.name+' requested',setup.invoke(choice));
                            return {task:'chat',persona:thisGuide.dataset.persona,
                                ...expertQuestion(question,toolInstruction(delivered),index>0 && !!handoff),
                                previous:handoff,tokens:128,contextSize:1024};
                        };
                        const select=!delivered && selectionRequest(setup,question);
                        return consultWorker(member,()=>select ? {select,answer} : answer(),current.signal,ready);
                    },
                    onReply(member,response) {
                        line(member.name+(setup?' · unverified':''),response.text+(response.reason==='repeat'?' [repetition stopped]':response.reason==='length'?' … [reply limit]':''));
                        responses.set(member.name,reply);
                    },
                    onFailure(member) { line('status',member.name+' could not answer. Check the saved file and available memory.'); }
                });
                if(!delivered && setup) deliver('Setup guide',setup.review());
                const answer=delivered?.text || result.lead?.text;
                if(drafting && useDraft && answer?.trim()) {
                    suggested=answer.trim();
                    useDraft.disabled=false;
                }
                previous=answer ? {question,reply:answer.slice(-520)} : null;
                if(cardElement) {
                    reply=cardElement.querySelector('p') ?? reply;
                    history.append(cardElement);
                    history.scrollTop=history.scrollHeight;
                } else if(result.lead) reply=responses.get(result.lead.name);
                runtime.textContent=result.completed+'/'+result.expected+' models replied · '+
                    (!delivered && result.lead && team.length>1 ? 'Follow-up · '+result.lead.name+'. ' : '')+(result.repeated ? result.repeated+' repetitive. Try a different model.' : 'generated locally. Small models can make mistakes.');
            } catch {
                if(!current.signal.aborted) runtime.textContent='Could not finish the round. Check your model selection and retry.';
            } finally {
                if(current===round) {
                    round=null;
                    waiting(false);
                    stop.disabled=!worker && !loadedEntry;
                }
            }
        }
        on(field,'keydown',event=>{
            if(event.key==='Enter' && !event.isComposing) { event.preventDefault(); ask(field.value.trim()); }
        });
        on(send,'click',()=>ask(field.value.trim()));
        if(draft && useDraft) {
            useDraft.disabled=true;
            on(draft,'click',()=>ask(field.value.trim(),true));
            on(useDraft,'click',()=>{
                if(suggested && !busy) thisGuide.dispatchEvent(new CustomEvent('companion-draft',{detail:suggested,bubbles:true}));
            });
        }
        each('[data-ask]').forEach(button=>on(button,'click',()=>ask(button.textContent)));
        on(get('[data-reset]'),'click',()=>{
            if(useDraft) { suggested=''; useDraft.disabled=true; }
            if(busy) unload('Stopped.');
            previous=null;
            field.value='';
            history.replaceChildren();
            line('Guide','Ready for a new setup question.');
        });
        signal.addEventListener('abort',()=>{
            silence();
            unload('Optional. No download starts automatically.');
            // Collapse releases the worker. Keep the unsent draft in the same editor until reset or removal.
            if(!thisGuide.isConnected) field.value='';
            plan=null;
            preview.hidden=copy.disabled=save.disabled=true;
        },{once:true});
        function applyBudget(request) {
            platform.value=request.platform;
            limit.value=String(request.limit);
            checks.forEach(c=>c.checked=request.goals.includes(c.value));
            selections.clear();
            budget.apply(request);
            render();
        }
        function reviewLink() {
            const isBudget=location.hash.startsWith('#peanut-setup?budget=');
            const prefix=isBudget?'#peanut-setup?budget=':'#peanut-setup?plan=';
            if(address || !location.hash.startsWith(prefix)) return;
            try {
                if(location.hash.length>12288) throw RangeError();
                const text=decodeURIComponent(location.hash.slice(prefix.length));
                if(isBudget) applyBudget(budgetRequest(JSON.parse(text)));
                else applyPlan(openPlan(text,data));
                fileStatus.textContent='Plan from a link. Review each task and tag before copying. No commands were run.';
            } catch {
                showPlan(null);
                fileStatus.textContent='This plan did not pass the local catalog check. Select tasks manually.';
            }
            variants.scrollIntoView({block:'nearest'});
        }
        render();
        try {
            const response=await fetch(new URL('../council-results.json',import.meta.url),{credentials:'omit',signal});
            if(!response.ok) throw Error();
            data=await response.json();
            data.downloads=await readSizes(signal);
            if(!signal.aborted) {
                render();
                reviewLink();
                on(window,'hashchange',reviewLink);
            }
        } catch { output.textContent='The reference results are unavailable. Try again after a reload.'; }
    }
}
if(!customElements.get('localgpt-peanut')) customElements.define('localgpt-peanut',PeanutGuide);
