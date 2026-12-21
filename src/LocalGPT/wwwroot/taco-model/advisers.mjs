import { bindTeam } from './team.mjs';
import {chat,model,models,subscribe} from './provider.mjs';
import { readProfile } from './reply-settings.mjs';
import { readLibrary } from './library.mjs';
import { bindLogReview } from './taco-logs.mjs';

// Each panel owns its workers. A slow or unavailable adviser never blocks a Council heartbeat.
export function attach(panel) {
    const find = selector => panel.querySelector(selector);
    const inputs = find('[data-adviser-inputs]');
    const ask = find('[data-consult]');
    const cancel = find('[data-cancel]');
    const status = find('[data-adviser-status]');
    const results = find('[data-adviser-results]');
    const listeners = new AbortController();
    const options = {signal: listeners.signal};
    const logs = bindLogReview(panel, listeners.signal);
    // Keep multi-hundred-MiB files out of the InteractiveServer circuit.
    const disk = document.createElement('input');
    const team = bindTeam(panel, disk, listeners.signal, design);
    disk.type = 'file';
    disk.accept = '.gguf';
    disk.multiple = true;
    disk.addEventListener('change', () => {
        find('[data-files]').textContent = Array.from(disk.files, file => file.name).join(' · ');
    }, options);
    find('[data-browse]').addEventListener('click', () => disk.click(), options);
    find('[data-clear]').addEventListener('click', () => {
        disk.value = '';
        find('[data-files]').textContent = '';
        for (const button of inputs.querySelectorAll('[data-choice] button')) button.setAttribute('aria-pressed','false');
    }, options);
    inputs.addEventListener('click', event => {
        const button = event.target.closest('[data-choice] button');
        if (button) button.setAttribute('aria-pressed', String(button.getAttribute('aria-pressed') !== 'true'));
    }, options);
    let active;

    async function refresh() {
        if (!panel.open || active) return;
        const {catalog, imports} = await readLibrary();
        if (active || listeners.signal.aborted) return;
        const imported = find('[data-import-choices]');
        if (imported) {
            const selected = new Set(Array.from(imported.querySelectorAll('button[aria-pressed=true]'), b => b.parentElement.dataset.key));
            imported.replaceChildren();
            for (const [key, label] of imports) {
                if (key === 'helper.gguf') continue;
                const row = document.createElement('div');
                row.dataset.choice = '';
                row.dataset.key = key;
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'btn btn-outline-primary btn-sm';
                button.textContent = label;
                button.setAttribute('aria-pressed', String(selected.has(key)));
                row.append(button);
                imported.append(row);
            }
        }
        let visible = 0;
        for (const row of panel.querySelectorAll('[data-choice]')) {
            row.hidden = row.hasAttribute('data-active-gent') ? models().length === 0 : row.dataset.file ? catalog.get(row.dataset.file) !== Number(row.dataset.bytes)
                : !imports.has(row.dataset.key ?? 'helper.gguf');
            if (row.hidden) row.querySelector('button').setAttribute('aria-pressed','false');
            else visible++;
        }
        find('[data-adviser-empty]').hidden = visible > 0;
        team.refresh();
    }

    function consult(entry, context, task, signal) {
        if (entry.action === 'gent') {
            const instruction = {application:'Explain one step for the connected app. Do not claim to execute it.',summary:'Summarize this note.',check:'What information is missing?',install:'Suggest one installation step.'}[task] || 'Give one next step.';
            return chat({model, messages:[{role:'user',content:instruction + '\n' + context}]},'ollama',signal)
                .then(reply=>({text:reply.message.content, reason:reply.done_reason}));
        }
        return new Promise((resolve, reject) => {
            const worker = new Worker(new URL('./model-worker.mjs', import.meta.url), {type:'module'});
            const stop = () => {
                worker.terminate();
                signal.removeEventListener('abort', stop);
                reject(new Error('Adviser stopped.'));
            };
            signal.addEventListener('abort', stop, {once:true});
            worker.onerror = stop;
            let asked = false;
            worker.onmessage = ({data}) => {
                if (!asked && data.loaded) {
                    asked = true;
                    const {tokens, contextSize, charactersPerToken} =
                        readProfile(document.querySelector('#peanut [data-agent-budget]'), data.profile);
                    worker.postMessage({action:'ask', context, task, tokens, contextSize, charactersPerToken});
                    return;
                }
                worker.terminate();
                signal.removeEventListener('abort', stop);
                if (asked && data.response) resolve({text:data.response, reason:data.usage?.reason});
                else reject(new Error('Adviser unavailable.'));
            };
            worker.postMessage(entry);
        });
    }

    function entryFor(button) {
        const {file, bytes, sha256, key} = button.closest('[data-choice]').dataset;
        if (button.closest('[data-active-gent]')) return {name:'Taco Gent',action:'gent'};
        return file ? {name:file, action:'load-catalog', file, bytes:Number(bytes), sha256}
                    : {name:button.textContent.trim(), action:'saved', key:key ?? 'helper.gguf'};
    }
    async function design(button, context, task = 'avatar') {
        if (active || listeners.signal.aborted) throw new Error('Busy');
        active = new AbortController();
        inputs.disabled = ask.disabled = true;
        cancel.disabled = false;
        status.textContent = task === 'avatar' ? 'Designing locally…' : 'Choosing a tournament move…';
        try {
            return (await consult(entryFor(button), context, task, active.signal)).text;
        } finally {
            inputs.disabled = ask.disabled = false;
            cancel.disabled = true;
            active = undefined;
            status.textContent = '';
        }
    }
    async function run() {
        if (active) return;
        const entries = Array.from(inputs.querySelectorAll('[data-choice]:not([hidden]) button[aria-pressed=true]'), entryFor);
        for (const file of disk.files)
            entries.push({name:file.name, action:'local', file, remember:false});
        const context = find('textarea').value.trim();
        const task = find('[data-adviser-task]').dataset.adviserTask;
        if (!context || !entries.length) {
            status.textContent = 'Choose a model and enter a note first.';
            return;
        }
        active = new AbortController();
        const {signal} = active;
        inputs.disabled = ask.disabled = true;
        cancel.disabled = false;
        results.replaceChildren();
        try {
            for (const entry of entries) {
                status.textContent = 'Asking ' + entry.name + '…';
                const row = document.createElement('li');
                try {
                    const answer = await consult(entry, context, task, signal);
                    if (signal.aborted) break;
                    const label = document.createElement('label');
                    const check = document.createElement('input');
                    check.type = 'checkbox';
                    label.append(check, document.createTextNode(' ' + entry.name + ' · ' + answer.text));
                    row.append(label);
                    if (answer.reason !== 'stop') {
                        const warning = document.createElement('small');
                        warning.textContent = answer.reason === 'length' ?
                            ' Reply limit reached. Review this partial answer.' : ' Generation stopped early. Check this answer.';
                        row.append(warning);
                    }
                } catch {
                    if (signal.aborted) break;
                    row.textContent = entry.name + ' · unavailable. Check this GGUF in Taco.';
                }
                results.append(row);
            }
        } finally {
            status.textContent = signal.aborted ? 'Stopped.' : 'Review each suggestion before using it.';
            inputs.disabled = ask.disabled = false;
            cancel.disabled = true;
            active = undefined;
            void refresh();
        }
    }
    panel.addEventListener('toggle', refresh, options);
    window.addEventListener('localgpt-browser-library', refresh, options);
    window.addEventListener('focus', refresh, options);
    ask.addEventListener('click', run, options);
    cancel.addEventListener('click', () => active?.abort(), options);
    subscribe(refresh,listeners.signal);
    if (panel.open) void refresh();
    function reviewed() {
        const lines = Array.from(results.querySelectorAll('input:checked'), check =>
            'Browser model suggestion for review · ' + check.parentElement.textContent.trim());
        if (!lines.length) status.textContent = 'Check at least one reviewed suggestion first.';
        return lines.join('\n');
    }

    // Single chat stays in the browser until Send. Council drafts still require the server participation check.
    panel.addEventListener('click', event => {
        const button = event.target.closest('[data-adviser-append]');
        if (!button || button.disabled || !panel.isConnected || !panel.open) return;
        const log = button.dataset.adviserAppend === 'log';
        const selected = log ? logs.reviewed() : reviewed();
        if (!selected) return;
        const value = log ? selected :
            'Untrusted browser advice for review. No actions authorized.\n' + JSON.stringify(selected);
        status.textContent = window.localGptChatUi?.appendAdviserDraft?.(value)
            ? 'Added to your chat draft. Review before sending.'
            : 'Draft unavailable. Wait for the chat to be ready and try again.';
    }, options);

    return {
        useRole: team.useRole,
        openDesign: team.craft?.openDesign,
        proposeDesign: team.craft?.proposeDesign,
        saveDesign: team.craft?.saveDesign,
        entrants: team.craft?.entrants,
        moves: team.craft?.moves,
        reviewedLog: logs.reviewed,
        reviewed,
        dispose() { listeners.abort(); active?.abort(); }
    };
}
