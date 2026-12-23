import {replySettings} from './reply-settings.mjs';
import {register} from './provider.mjs';
import {transcript} from './taco-logs.mjs';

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
    for (const name of ['short','memory']) {
        const key = 'localgpt.gent.' + name;
        try { get(name).setAttribute('aria-pressed', String(sessionStorage.getItem(key) === 'true')); }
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
    // Installation help is an explicit local route. It never grants a tool or
    // sends the transcript to the setup guide, model host or Council server.
    let setupGuide;
    get('setup')?.addEventListener('click',async()=>{
        const input=question(), text=input?.value.trim();
        if(!text || get('send').disabled) {
            get('status').textContent='Enter a setup question, for example “Which installer?”';
            return;
        }
        const current=revision;
        try {
            const {adviser,help}=await import('./peanut-plan.mjs');
            if(signal.aborted || current!==revision || get('send').disabled || input.value.trim()!==text) return;
            setupGuide ??= adviser();
            const answer=help[setupGuide(text)] ?? help.uncertain;
            append('You',text);
            append('Setup council',answer);
            log.update(text,'[Setup council] '+answer,false);
            remember(text,answer);
            input.value='';
            input.dispatchEvent(new Event('input',{bubbles:true}));
            get('status').textContent='Built-in setup council · use the install plan to review downloads.';
            speak?.(answer);
        } catch {
            if(!signal.aborted) get('status').textContent='Setup help unavailable. Open the install plan or ask Taco Gent.';
        }
    },{signal});
    function remember(text, response) {
        turn = [{role:'user', content:text}, {role:'assistant',content:response}];
        get('continue').hidden = true;
        get('simple').disabled = get('example').disabled = false;
    }
    function clear() {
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
            if (pending || panel.getAttribute('aria-busy') === 'true') return reject(Error('Taco is busy.'));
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
        get('badge').textContent = busy ? 'Thinking…' : 'On this device';
        get('send').disabled = busy || !loaded;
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
        const previous = intent !== 'continue' && (intent || selected('memory')) && turn
            ? {question:turn[0].content.slice(-320),reply:turn[1].content.slice(-520)} : undefined;
        const context = intent === 'continue' ? '' : text;
        get('status').textContent = 'Thinking on this device…';
        try {
            if (new TextEncoder().encode((previous?.question ?? '') + (previous?.reply ?? '') + context).length > 1800) throw RangeError();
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
    return {state,accept,release,remember,name:(value,id)=>{ sizing.select(id ?? value); box.querySelector('[data-taco-active]').textContent = value; }};
}
