import {model, register, chat} from './provider.mjs';

// The transcript stays in this tab. The model receives only a submitted question and optional last turn.
export function bindGent(panel, send, stop, speak, signal) {
    const box = panel.closest('#peanut')?.querySelector('[data-taco-agent]');
    if (!box) return {};
    const get = name => box.querySelector('[data-agent-' + name + ']');
    const history = get('history').querySelector('ol');
    const question = () => get('question').querySelector('input');
    const selected = name => get(name).getAttribute('aria-pressed') === 'true';
    let unregister, pending, turn, revision = 0;
    for (const name of ['short','memory'])
        get(name).addEventListener('click', () => get(name).setAttribute('aria-pressed',String(!selected(name))), {signal});
    function clear() {
        revision++;
        history.replaceChildren();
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
        unregister?.();
        unregister = undefined;
        clear();
        box.hidden = true;
        panel.closest('#peanut').removeAttribute('data-agent-ready');
    }
    function client(context, tokens, cancellation) {
        return new Promise((resolve,reject) => {
            if (pending || panel.getAttribute('aria-busy') === 'true') return reject(Error('Taco is busy.'));
            const cancel = () => {
                if (pending?.resolve === resolve) stop();
            };
            pending = {resolve,reject,cleanup:()=>cancellation?.removeEventListener('abort',cancel)};
            cancellation?.addEventListener('abort',cancel,{once:true});
            send({action:'ask',task:'chat',context,tokens}, 'Thinking on this device…');
        });
    }
    function state(loaded, busy) {
        if (!loaded && unregister) release();
        if (loaded && !unregister) {
            unregister = register(client);
            panel.closest('#peanut').setAttribute('data-agent-ready','');
            box.hidden = false;
        }
        get('badge').textContent = busy ? 'Thinking…' : 'On this device';
        get('send').disabled = busy || !loaded;
        get('clear').disabled = busy;
    }
    function accept(data) {
        if (!pending) return false;
        const request = pending;
        pending = undefined;
        request.cleanup();
        if (data.loaded && data.response) request.resolve(data.response);
        else request.reject(Error('No answer.'));
        return true;
    }
    function append(role, text) {
        const row = document.createElement('li');
        row.textContent = role + ' · ' + text;
        history.append(row);
    }
    async function ask() {
        const text = question()?.value.trim();
        if (!text || get('send').disabled) return;
        const current = revision;
        const user = {role:'user', content:text};
        const messages = selected('memory') && turn ? [...turn,user] : [user];
        get('status').textContent = 'Thinking on this device…';
        try {
            const reply = await chat({model, messages, max_tokens:selected('short') ? 48 : 128});
            if (current !== revision) return;
            const answer = reply.choices[0].message;
            turn = [user,answer];
            append('You',text);
            append('Taco Gent',answer.content);
            const input = question();
            if (input && input.value.trim() === text) {
                input.value = '';
                input.dispatchEvent(new Event('input',{bubbles:true}));
            }
            get('status').textContent = 'Saved in this tab until you clear or unload.';
            speak?.(answer.content);
        } catch (error) {
            if (current === revision) get('status').textContent = error instanceof RangeError ?
                'Shorten the question or turn off Include last turn.' : 'No answer. Check the loaded model and try again.';
        }
    }
    get('clear').addEventListener('click',clear,{signal});
    get('stop').addEventListener('click',stop,{signal});
    get('send').addEventListener('click',ask,{signal});
    get('question').addEventListener('keydown',event=>{
        if (event.key === 'Enter' && !event.isComposing && !event.repeat) {
            event.preventDefault();
            event.stopPropagation();
            void ask();
        }
    },{signal});
    signal.addEventListener('abort',release,{once:true});
    return {state,accept,release};
}
