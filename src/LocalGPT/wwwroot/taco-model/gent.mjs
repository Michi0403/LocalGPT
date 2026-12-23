import {catalogEntries,consultWorker,councilRound,expertQuestion} from './browser-council.mjs?council=2';
import {setupRequest,selectionRequest,setupIntent,showSetup,toolInstruction} from './setup-tools.mjs?council=3';
import {adviser,help} from './peanut-plan.mjs?council=3';
import {readSizes,storageRequest} from './model-budget.mjs';
import {readLibrary} from './library.mjs';
import {readProfile,replySettings} from './reply-settings.mjs';
import {register} from './provider.mjs';
import {transcript} from './taco-logs.mjs?council=2';

// The transcript stays in this tab. The model receives only a submitted question and optional last turn.
export function bindGent(panel, send, stop, speak, signal, reset) {
    const box = panel.closest('#peanut')?.querySelector('[data-taco-agent]');
    if (!box) return {};
    const get = name => box.querySelector('[data-agent-' + name + ']');
    const history = get('history').querySelector('ol');
    const log = transcript(box, signal);
    const question = () => get('question').querySelector('input');
    const selected = name => get(name).getAttribute('aria-pressed') === 'true';
    const sizing = replySettings(box, signal, () => selected('short'));
    let unregister, pending, turn, revision = 0;
    for (const name of ['short','memory','council']) {
        const key = 'localgpt.gent.' + name;
        try { get(name).setAttribute('aria-pressed', String((sessionStorage.getItem(key) ?? String(name==='council')) === 'true')); }
        catch { /* Use the initial setting when browser storage is disabled. */ }
        get(name).addEventListener('click', () => {
            const value = String(!selected(name));
            get(name).setAttribute('aria-pressed', value);
            if (name === 'short') { sizing.refresh(); sizing.recommend(); }
            try { sessionStorage.setItem(key, value); }
            catch { get('status').textContent = 'This preference will reset when you reload.'; }
        }, {signal});
    }
    get('tools')?.addEventListener('click', () => {
        const tools = document.querySelector('button[data-taco-tools]');
        if (!tools || tools.disabled) {
            get('status').textContent = 'Open Chat to review a tool request.';
            return;
        }
        document.getElementById('peanut-close')?.click();
        tools.focus();
        tools.click();
    }, {signal});
    // The active model retains its continuation state. Each reviewer uses a
    // short-lived worker and the preceding reply, never the main Chat transcript.
    let setupGuide, activeProfile, round, savedMembers=[];
    function library(inventory) {
        savedMembers=catalogEntries(panel.querySelectorAll('[data-taco-stored]'),inventory);
        if(!unregister && !round) state(false,panel.getAttribute('aria-busy')==='true');
    }
    get('setup')?.addEventListener('click',()=>void ask('setup'),{signal});
    async function runCouncil(text,settings,previous,explicit) {
        const current=round=new AbortController();
        const abort=current.signal;
        const status=get('status');
        state(!!unregister,true);
        const first={name:box.querySelector('[data-taco-active]').textContent,sha256:activeProfile};
        let primary;
        try {
            const saved=!unregister || selected('council')
                ? catalogEntries(panel.closest('#peanut').querySelectorAll('[data-taco-stored]'),await readLibrary())
                : [];
            abort.throwIfAborted();
            let topic;
            try { setupGuide ??= adviser(); topic=setupGuide(text); } catch { topic='uncertain'; }
            const tool=setupIntent(text,topic);
            let data;
            if(tool==='bundle') {
                try {
                    const response=await fetch(new URL('../council-results.json',import.meta.url),{credentials:'omit',signal:abort});
                    if(response.ok) {
                        data=await response.json();
                        if(storageRequest(text)) data.downloads=await readSizes(abort);
                    }
                } catch { /* The guide explains when reference data is missing. */ }
            }
            abort.throwIfAborted();
            const setup=setupRequest(text,topic,data);
            const team=unregister ? [first,...saved.filter(m=>m.sha256!==first.sha256 && m.name!==first.name)]
                : selected('council') ? saved : saved.slice(0,1);
            if(!team.length) {
                status.textContent='No saved model found. Refresh the browser library and try again.';
                return;
            }
            const transcript=[];
            let delivered,cardElement,record;
            function deliver(source,card) {
                if(delivered || !card) return;
                delivered=card;
                cardElement=showSetup(history,card,source).parentElement;
                record=source+' · '+card.text;
            }
            append('You',text);
            get('history').open=true;
            const input=question();
            if(input?.value.trim()===text) {
                input.value='';
                input.dispatchEvent(new Event('input',{bubbles:true}));
            }
            const result=await councilRound({members:team,question:text,previous,signal:abort,
                onStart(member,index,total) {
                    status.textContent=(index+1)+'/'+total+' · '+member.name+(index?' · reviewing…':' · answering…');
                },
                async ask(member,handoff,index) {
                    const select=!delivered && selectionRequest(setup,text);
                    function prompt(choice) {
                        if(choice) deliver(member.name+' requested',setup.invoke(choice));
                        return expertQuestion(text,toolInstruction(delivered),index>0 && !!handoff);
                    }
                    if(member===first) {
                        let choice;
                        if(select) {
                            try { choice=(await client(select.context,signal,true,undefined,undefined,select)).response; }
                            catch { abort.throwIfAborted(); }
                        }
                        const {context,council}=prompt(choice);
                        primary=await client(context,signal,true,undefined,handoff,{...settings,council});
                        sizing.recommend(primary.usage);
                        return {text:primary.response,reason:primary.usage?.reason,usage:primary.usage};
                    }
                    const response=await consultWorker(member,id=>{
                        const profile=readProfile(get('budget'),id);
                        const answer=choice=>({task:'chat',...prompt(choice),previous:handoff,contextSize:profile.contextSize,
                            tokens: selected('short') ? Math.min(48,profile.tokens) : profile.tokens,
                            charactersPerToken:profile.charactersPerToken});
                        return select ? {select,answer} : answer();
                    },abort);
                    if(!index) primary=response;
                    return response;
                },
                onReply(member,response) {
                    const message=(setup?'Unverified · ':'')+response.text+(response.reason==='repeat'?' [repetition stopped]':'');
                    append(member.name,message);
                    transcript.push(member.name+' · '+message);
                },
                onFailure(member) {
                    const failed='No answer. Check the file, available memory and context window.';
                    append(member.name,failed);
                    transcript.push(member.name+' · '+failed);
                }
            });
            if(!delivered) deliver('Setup guide',setup?.review());
            if(cardElement) {
                history.append(cardElement);
                history.scrollTop=history.scrollHeight;
                transcript.push(record);
            }
            if(explicit && !setup) append('Setup guide',help.uncertain);
            const last=delivered?.text || result.lead?.text;
            if(last) {
                remember(text,last);
                speak?.(last);
            }
            // Only the active worker can continue its generation.
            get('continue').hidden=!primary?.limited || team.length>1 || !!setup;
            if(!get('continue').hidden) turn[1].content=primary.response;
            log.update(text,transcript.join('\n\n'),false,primary?.usage);
            status.textContent=result.completed+'/'+result.expected+' models replied. '+
                (!delivered && result.lead && team.length>1 ? 'Follow-up · '+result.lead.name+'. ' : '')+(result.repeated?result.repeated+' repetitive. ':'')+
                (primary?.usage ? 'Prompt ≈'+primary.usage.estimatedPrompt+' · Generated '+primary.usage.generated+
                ' · Context '+primary.usage.context+' tokens for '+team[0].name+'. ' : '')+
                (primary?.limited ? 'Section limit reached. See Context and reply length. ' : '')+
                'In memory until you clear, switch models, unload or reload.';
        } finally {
            if(round===current) {
                round=null;
                state(!!unregister,!!pending);
            }
        }
    }
    function remember(text, response) {
        turn = [{role:'user', content:text}, {role:'assistant',content:response}];
        get('continue').hidden = true;
        get('simple').disabled = get('example').disabled = false;
    }
    function clear() {
        round?.abort();
        round=null;
        reset?.();
        get('continue').hidden = true;
        get('simple').disabled = get('example').disabled = true;
        sizing.recommend();
        revision++;
        history.replaceChildren();
        log.reset();
        const last = panel.querySelector('[data-taco-model-answer]');
        if (last) {
            last.textContent = '';
            const details = last.closest('[data-taco-last-answer]');
            if (details) details.hidden = true;
        }
        speak?.(null);
        get('status').textContent = '';
        turn = undefined;
        const input = question();
        if (input) { input.value = ''; input.dispatchEvent(new Event('input',{bubbles:true})); }
    }
    function release() {
        pending?.cleanup();
        pending?.reject(Error('Model unloaded.'));
        pending = undefined;
        box.querySelector('[data-taco-active]').textContent = '';
        unregister?.();
        unregister = undefined;
        clear();
        box.hidden = true;
        panel.closest('#peanut').removeAttribute('data-agent-ready');
    }
    function client(context, cancellation, personal, intent, previous, settings) {
        return new Promise((resolve,reject) => {
            if ((!personal && round) || pending || panel.getAttribute('aria-busy') === 'true') return reject(Error('Taco is busy.'));
            const cancel = () => {
                if (pending?.resolve === resolve) stop();
            };
            get('continue').hidden = true;
            pending = {resolve,reject,personal,cleanup:()=>cancellation?.removeEventListener('abort',cancel)};
            cancellation?.addEventListener('abort',cancel,{once:true});
            send({action:'ask',task:'chat',context,intent,previous,allowContinuation:personal,...settings}, 'Thinking on this device…');
        });
    }
    function state(loaded, busy) {
        if (!loaded && unregister) release();
        if (loaded && !unregister) {
            unregister = register((text, count, cancellation, windowSize) =>
                client(text, cancellation, false, undefined, undefined, sizing.request(false, count, windowSize)), log.question);
            panel.closest('#peanut').setAttribute('data-agent-ready','');
            box.hidden = false;
        }
        const available=loaded || savedMembers.length>0;
        if(!loaded && !round) {
            box.hidden=!available;
            if(available) {
                const lead=savedMembers[0];
                if(activeProfile!==lead.sha256) sizing.select(lead.sha256);
                activeProfile=lead.sha256;
                box.querySelector('[data-taco-active]').textContent=lead.name+' · loaded on Send';
            }
        }
        busy ||= !!round;
        if(get('setup')) get('setup').disabled=busy || !available;
        if(get('council')) get('council').disabled=busy;
        get('badge').textContent = busy ? 'Thinking…' : 'On this device';
        get('send').disabled = busy || !available;
        get('clear').disabled = busy;
        get('simple').disabled = get('example').disabled = busy || !turn;
        get('continue').disabled = busy;
        sizing.disable(busy);
    }
    function accept(data) {
        if (!pending) return false;
        const request = pending;
        pending = undefined;
        request.cleanup();
        if (data.loaded && data.response) {
            if (request.personal) get('continue').hidden = !data.limited;
            request.resolve(data);
        }
        else request.reject(Error('No answer.', {cause:data.reason}));
        return true;
    }
    function append(role, text) {
        const row = document.createElement('li');
        row.textContent = role + ' · ' + text;
        history.append(row);
    }
    async function ask(intent) {
        const text = intent === 'simple' ? 'Explain that in plain language for a beginner.' :
            intent === 'example' ? 'Give one short example for that answer.' :
            intent === 'continue' ? turn?.[0].content : question()?.value.trim();
        if (!text || get('send').disabled) return;
        const settings = sizing.request();
        const current = revision;
        const user = {role:'user', content:text};
        const previous = intent !== 'continue' && ((intent && intent!=='setup') || selected('memory')) && turn
            ? {question:turn[0].content.slice(-320),reply:turn[1].content.slice(-520)} : undefined;
        const context = intent === 'continue' ? '' : text;
        get('status').textContent = 'Thinking on this device…';
        try {
            if (new TextEncoder().encode((previous?.question ?? '') + (previous?.reply ?? '') + context).length > 1800) throw RangeError();
            if(!intent || intent==='setup' || !unregister) {
                await runCouncil(text,settings,previous,intent==='setup');
                return;
            }
            const {response:content, usage, status} = await client(context,signal,true,intent,previous,settings);
            if (current !== revision) return;
            sizing.recommend(usage);
            const answer = {role:'assistant',content};
            turn = [user,answer];
            if (intent === 'continue') history.lastElementChild?.remove();
            else append('You',text);
            append('Taco Gent',answer.content);
            log.update(text,answer.content,intent === 'continue',usage);
            const input = question();
            if (!intent && input && input.value.trim() === text) {
                input.value = '';
                input.dispatchEvent(new Event('input',{bubbles:true}));
            }
            get('status').textContent = status + (usage ?
                ' Prompt ≈' + usage.estimatedPrompt + ' · Generated ' + usage.generated +
                ' · Context ' + usage.context + ' tokens.' : '') +
                (usage && usage.reason !== 'stop' ? ' See Context and reply length.' : '') +
                ' In memory until you clear, switch models, unload or reload.';
            speak?.(answer.content);
        } catch (error) {
            if (current === revision) get('status').textContent = error instanceof RangeError ?
                'Shorten the question or turn off Include last turn.' :
                error.cause === 'context' ? 'The prompt did not fit. Shorten it or increase the context window.' :
                error.cause === 'allocation' ? 'The model could not use this window. Choose a smaller context and retry.' :
                'No answer. Check the loaded model and try again.';
        }
    }
    get('clear').addEventListener('click',clear,{signal});
    get('stop').addEventListener('click',stop,{signal});
    get('send').addEventListener('click',()=>void ask(),{signal});
    for (const intent of ['simple','example','continue'])
        get(intent).addEventListener('click',()=>void ask(intent),{signal});
    get('question').addEventListener('keydown',event=>{
        if (event.key === 'Enter' && !event.isComposing && !event.repeat) {
            event.preventDefault();
            event.stopPropagation();
            void ask();
        }
    },{signal});
    signal.addEventListener('abort',release,{once:true});
    return {state,accept,release,remember,library,name:(value,id)=>{ activeProfile=id; sizing.select(id ?? value); box.querySelector('[data-taco-active]').textContent = value; }};
}
