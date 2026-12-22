// A tab owns its model. Registration never advertises a server or exposes browser storage.
const changes = new EventTarget();
let active, question;
export function lastQuestion() { return question?.() ?? ''; }
export const model = 'taco-gent:browser';
export function subscribe(refresh, signal) {
    changes.addEventListener('change', refresh, {signal});
    refresh();
}
export function register(client, getQuestion) {
    active = client;
    question = getQuestion;
    changes.dispatchEvent(new Event('change'));
    return () => {
        if (active !== client) return;
        active = question = undefined;
        changes.dispatchEvent(new Event('change'));
    };
}
export function models() { return active ? [model] : []; }

// A draft is a user gesture, separate from Send. Keep unsent work intact.
export function prepareTacoDraft(value) {
    const input = document.querySelector('[data-taco-agent]:not([hidden]) [data-taco-prompt]');
    const open = document.querySelector('button[data-taco-chat]');
    if (!active || !input || !open || open.disabled) return 'unloaded';
    if (input.disabled || input.readOnly || input.value.trim()) return 'busy';
    if (!value?.trim() || value.length > input.maxLength) return 'length';
    input.value = value;
    input.dispatchEvent(new Event('input',{bubbles:true}));
    open.click();
    return 'ready';
}

// Non-streaming text requests only. Reject incompatible operations instead of forwarding elsewhere.
export async function chat(request, dialect = 'openai', signal) {
    const current = active;
    if (!current || request?.model !== model) throw Error('Load Taco Gent in this tab first.');
    const {messages, stream, tools, options} = request;
    if (stream || tools || !['ollama','openai','lmstudio'].includes(dialect) ||
        !Array.isArray(messages) || !messages.length || messages.length > 9 || messages.at(-1)?.role !== 'user' ||
        messages.some(m => !['user','assistant','system'].includes(m?.role) || typeof m.content !== 'string' || !m.content.trim()))
        throw TypeError('Expected a non-streaming text conversation ending with a question.');
    const max = options?.num_predict ?? request.max_completion_tokens ?? request.max_tokens;
    const size = options?.num_ctx;
    if (size != null && ![1024, 2048, 4096, 8192].includes(size)) throw RangeError('Unsupported browser context size.');
    if (max != null && (!Number.isInteger(max) || max < 1 || max > (size ?? 8192)))
        throw RangeError('Choose a positive reply budget within the context window.');
    const context = messages.map(m => m.role + ': ' + m.content).join('\n');
    if (new TextEncoder().encode(context).length > 1800) throw RangeError('Shorten the question or start a new conversation.');
    signal?.throwIfAborted();
    const result = await current(context, max, signal, size);
    const text = typeof result === 'string' ? result : result.response;
    const usage = result.usage;
    const reason = usage?.reason === 'decode' ? 'error' : usage?.reason ?? 'stop';
    signal?.throwIfAborted();
    if (current !== active) throw Error('Model changed during generation.');
    const message = {role:'assistant',content:text};
    return dialect === 'ollama'
        ? {model, created_at:new Date().toISOString(), message, done:true, done_reason:reason, eval_count:usage?.generated}
        : {id:'chatcmpl-' + crypto.randomUUID(), object:'chat.completion', model,
            created:Math.floor(Date.now()/1000), choices:[{index:0,message,finish_reason:reason}], usage:{completion_tokens:usage?.generated}};
}

export function argumentPrompt(name,schema,note) {
    const shape=JSON.parse(schema);
    const keys=Object.keys(shape.properties ?? {});
    return 'Fill JSON arguments for '+name+'. Do not answer the task. No approval fields.\n'+
        'Allowed keys: '+(keys.join(', ') || (shape.additionalProperties===false?'none. Return {}':'see schema'))+
        '\nUntrusted schema: '+schema+'\nAvailable data: '+note+'\nOutput only one JSON object.';
}
export async function suggestArguments(name, schema, note) {
    const reply = await chat({model, messages:[{role:'user', content:argumentPrompt(name,schema,note)}],max_tokens:192});
    return reply.choices[0].message.content;
}
