import { readLibrary } from './library.mjs';

const pickers = new WeakMap();
const changed = 'localgpt-browser-library';

// A running server can still have the previous Blazor component while static assets refresh.
export function attachStorageCatalog(root) {
    if (!pickers.has(root)) pickers.set(root, bindModelControls(root, () => '').dispose);
}
export { detachPicker as detachStorageCatalog };

export function attachPicker(root, observer, storageOnly) {
    detachPicker(root);
    const listeners = new AbortController();
    const options = {signal: listeners.signal};
    const controls = storageOnly ? bindModelControls(root, () => '') : null;
    const library = root.querySelector('[data-taco-library]');
    const origin = root.querySelector('[data-taco-origin]');
    if (origin) origin.textContent = location.origin;
    const choices = root.querySelectorAll('[data-taco-stored]');
    let generation = 0;
    function select() {
        const selected = root.querySelector('[data-taco-catalog]');
        const stored = Array.from(choices).some(row => !row.hidden && row.dataset.tacoStored === selected?.dataset.file);
        const badge = root.querySelector('[data-taco-stored-badge]');
        if (badge) badge.hidden = !stored;
    }
    async function refresh() {
        const version = ++generation;
        const {catalog, available} = await readLibrary();
        if (version !== generation || listeners.signal.aborted) return;
        let count = 0;
        let total = 0;
        for (const row of choices) {
            const size = Number(row.dataset.size);
            row.hidden = catalog.get(row.dataset.tacoStored) !== size;
            if (!row.hidden) { count++; total += size; }
        }
        library.hidden = count === 0;
        const empty = root.querySelector('[data-taco-empty]');
        const unavailable = root.querySelector('[data-taco-unavailable]');
        if (empty) empty.hidden = count > 0 || !available;
        if (unavailable) unavailable.hidden = available;
        root.querySelector('[data-taco-count]').textContent = count + ' · ' + formatSize(total);
        select();
    }
    const selection = new MutationObserver(select);
    selection.observe(root, {attributes:true, attributeFilter:['data-file'], subtree:true});
    root.addEventListener('taco-progress', event => {
        observer.invokeMethodAsync('UpdateDownloadProgress', event.detail).catch(() => {
            // Text and storage controls still work during a circuit reconnect.
        });
    }, options);
    window.addEventListener(changed, refresh, options);
    root.querySelector('[data-taco-refresh]')?.addEventListener('click', () => window.dispatchEvent(new Event(changed)), options);
    window.addEventListener('focus', refresh, options);
    root.closest('details[data-taco-model]')?.addEventListener('toggle', refresh, options);
    pickers.set(root, () => { listeners.abort(); selection.disconnect(); controls?.dispose(); });
    void refresh();
}

export function detachPicker(root) {
    pickers.get(root)?.();
    pickers.delete(root);
}

function formatSize(bytes) {
    return bytes >= 1073741824 ? (bytes / 1073741824).toFixed(2) + ' GiB' : (bytes / 1048576).toFixed(1) + ' MiB';
}

export function attachModelHelper(panel, getContext, presentReply) {
    const bubble = panel.closest('#peanut');
    return bindModelControls(bubble?.querySelector('[data-taco-dialog]') ? bubble : panel, getContext, presentReply).updateContext;
}

function bindModelControls(panel, getContext, presentReply) {
    const file = panel.querySelector('[data-taco-weights]');
    const browse = panel.querySelector('[data-taco-browse]');
    const filename = panel.querySelector('[data-taco-filename]');
    const emptyFilename = filename?.textContent;
    const remember = panel.querySelector('[data-taco-remember]');
    const status = panel.querySelector('[data-taco-model-status]');
    const settings = panel.querySelector('[data-taco-model]');
    const settingsStatus = panel.querySelector('[data-taco-settings-status]');
    const legacyAnswer = panel.querySelector('[data-taco-model-answer]');
    const dialog = panel.querySelector('[data-taco-dialog]');
    const prompt = dialog?.querySelector('[data-taco-prompt]');
    const submit = dialog?.querySelector('[data-taco-send]');
    const reset = dialog?.querySelector('[data-taco-reset]');
    const question = panel.querySelector('[data-taco-question]');
    const load = panel.querySelector('[data-taco-load]');
    const reload = panel.querySelector('[data-taco-reload]');
    const forget = panel.querySelector('[data-taco-forget]');
    const imports = panel.querySelector('[data-taco-imports]');
    const ask = panel.querySelector('[data-taco-ask]');
    const stop = panel.querySelector('[data-taco-stop]');
    let worker;
    let ready = false;
    let pending = false;
    let downloading = false;
    let activeModel = '';
    let previous;
    let requested;
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    let lastProgress = -1;
    let transfer;
    let generation = 0;
    let imported = [];
    let currentImport = 0;

    function report(message) {
        status.textContent = message;
        if (settingsStatus) settingsStatus.textContent = message;
    }

    function clearConversation(showTip = true) {
        if (legacyAnswer) legacyAnswer.textContent = '';
        if (previous?.limited || requested) worker?.postMessage({action:'reset-reply'});
        requested = undefined;
        if (!dialog) return;
        prompt.value = '';
        question.hidden = true;
        question.querySelector('span').textContent = '';
        if (previous && showTip) presentReply('');
        previous = undefined;
    }

    function resetTopic(showTip = true) {
        if (ready && !pending && previous) report('Model ready · CPU WebAssembly.');
        clearConversation(showTip);
        render();
    }

    function askTaco(text, intent) {
        const context = getContext();
        if (!ready || pending || !text || (!context && !dialog)) return;
        const resume = intent === 'continue';
        if (resume && !previous?.limited) return;
        requested = {question:resume ? previous.question : text, context, resume};
        send({ action:'ask', context, question:text, previous, intent }, 'Generating on this device…');
    }

    function receiveReply(response, limited) {
        const turn = requested;
        requested = undefined;
        if (previous) previous.limited = false;
        if (!turn || turn.context !== getContext() || !response || panel.hidden) return;
        if (!dialog) {
            if (legacyAnswer) legacyAnswer.textContent = response;
            return;
        }
        // The shared voice renders text nodes only. Drop common Markdown decoration before speaking.
        const reply = response.replace(/^#{1,6}\s+/gm, '').replace(/\*\*([^*\n]+)\*\*/g, '$1')
            .replace(/^\s*[-*] /gm, '• ').trim() || response;
        previous = {question:turn.question, reply, limited};
        question.querySelector('span').textContent = turn.question;
        question.hidden = false;
        if (!turn.resume && prompt.value.trim() === turn.question) prompt.value = '';
        presentReply(reply);
    }

    function selectImport(index) {
        currentImport = imported.length ? (index + imported.length) % imported.length : 0;
        const label = imported[currentImport]?.[1];
        imports.hidden = !label;
        imports.querySelector('[data-taco-import-nav]').hidden = imported.length < 2;
        imports.querySelector('[data-taco-import-name]').textContent = label ? `${currentImport + 1} / ${imported.length} · ${label}` : '';
    }

    async function refreshImports(preferred) {
        if (!imports) return;
        const version = ++generation;
        const {imports: saved} = await readLibrary();
        if (version !== generation || listeners.signal.aborted) return;
        const key = preferred ?? imported[currentImport]?.[0];
        imported = Array.from(saved);
        selectImport(Math.max(0, imported.findIndex(([id]) => id === key)));
        render();
    }

    function progress(received, complete = false) {
        const chart = panel.querySelector('[data-taco-transfer]');
        if (!chart || !transfer) return;
        chart.hidden = false;
        const percent = complete ? 100 : Math.min(99, Math.floor(100 * received / transfer.bytes));
        if (percent === lastProgress) return;
        lastProgress = percent;
        chart.querySelector('[data-taco-transfer-name]').textContent = transfer.file;
        chart.querySelector('[data-taco-percent]').textContent = percent + '%';
        chart.querySelector('[data-taco-transfer-size]').textContent = formatSize(received) + ' / ' + formatSize(transfer.bytes);
        chart.closest('[data-taco-picker]').dispatchEvent(new CustomEvent('taco-progress', {detail:percent}));
    }

    function render() {
        if (file) {
            browse.disabled = remember.disabled = pending;
            filename.textContent = file.files[0]?.name ?? emptyFilename;
            load.disabled = pending || !file.files.length;
            reload.disabled = forget.disabled = pending || (!!imports && !imported.length);
            imports?.querySelectorAll('button').forEach(button => { button.disabled = pending; });
            ask.disabled = pending || !ready || !getContext();
            stop.disabled = !worker;
            if (dialog) {
                dialog.hidden = !ready && (!pending || downloading);
                dialog.querySelector('[data-taco-active]').textContent = activeModel;
                dialog.querySelector('[data-taco-topic]').textContent = getContext().split('\n')[0].slice(0, 100);
                prompt.disabled = pending || !ready;
                submit.disabled = pending || !ready || !prompt.value.trim();
                reset.hidden = !previous;
                reset.disabled = pending;
                dialog.querySelectorAll('[data-taco-follow]').forEach(button => {
                    button.hidden = !previous || (button.dataset.tacoFollow === 'continue' && !previous.limited);
                    button.disabled = pending;
                });
            }
        }
        panel.querySelectorAll('[data-taco-download], [data-taco-mirror], [data-taco-load-catalog], [data-taco-remove-catalog], [data-taco-export]')
            .forEach(button => { button.disabled = pending; });
        const cancel = panel.querySelector('[data-taco-cancel-download]');
        if (cancel) cancel.disabled = !downloading;
    }

    function release(message) {
        worker?.terminate();
        worker = undefined;
        ready = pending = downloading = false;
        activeModel = '';
        clearConversation();
        const chart = panel.querySelector('[data-taco-transfer]');
        if (chart) chart.hidden = true;
        report(message);
        render();
    }

    function send(data, message) {
        if (pending) return;
        try {
            if (!worker) {
                worker = new Worker(new URL('./model-worker.mjs', import.meta.url), { type: 'module' });
                worker.addEventListener('message', ({ data, currentTarget }) => {
                    if (currentTarget !== worker) return;
                    if (downloading && typeof data?.progress === 'string') {
                        if (Number.isFinite(data.received)) progress(data.received);
                        else report(data.progress);
                    }
                    if (typeof data?.loaded !== 'boolean' || typeof data?.status !== 'string') return;
                    if (downloading) {
                        if (data.verified) progress(transfer.bytes, true);
                        else panel.querySelector('[data-taco-transfer]')?.setAttribute('hidden', '');
                    }
                    pending = downloading = false;
                    ready = data.loaded;
                    report(data.response !== undefined && !requested && dialog ? 'Model ready · CPU WebAssembly.' : data.status);
                    if (data.modelName || !ready) {
                        activeModel = data.modelName || '';
                        clearConversation();
                    }
                    if (data.exportFile instanceof File) {
                        const link = document.createElement('a');
                        link.href = URL.createObjectURL(data.exportFile);
                        link.download = data.exportFile.name;
                        link.click();
                        setTimeout(() => URL.revokeObjectURL(link.href), 60000);
                    }
                    if (requested) receiveReply(data.response, data.limited);
                    if (data.response === undefined) {
                        window.dispatchEvent(new Event(changed));
                        void refreshImports(data.savedKey);
                    }
                    render();
                    if (dialog && data.modelName && ready) {
                        settings.open = false;
                        panel.querySelector('.peanut-bubble').scrollTop = 0;
                        if (!panel.hidden) ask.focus({preventScroll:true});
                    }
                });
                worker.addEventListener('error', event => {
                    if (event.currentTarget === worker) release('The browser helper stopped. Built-in help is available.');
                });
            }
            pending = true;
            downloading = data.action === 'download';
            lastProgress = -1;
            if (downloading) {
                transfer = data;
                progress(0);
            } else {
                panel.querySelector('[data-taco-transfer]')?.setAttribute('hidden', '');
            }
            report(message);
            worker.postMessage(data);
            render();
        } catch {
            release('This browser could not start the local helper.');
        }
    }

    browse?.addEventListener('click', () => file.click(), options);
    remember?.addEventListener('click', () => remember.setAttribute('aria-pressed', remember.getAttribute('aria-pressed') !== 'true'), options);
    load?.addEventListener('click', () => send({ action: 'local', file: file.files[0], remember: remember.getAttribute('aria-pressed') === 'true' }, 'Loading the model on this device…'), options);
    panel.querySelector('[data-taco-previous]')?.addEventListener('click', () => selectImport(currentImport - 1), options);
    panel.querySelector('[data-taco-next]')?.addEventListener('click', () => selectImport(currentImport + 1), options);
    reload?.addEventListener('click', () => send({ action: 'saved', key: imported[currentImport]?.[0] }, 'Opening the saved model…'), options);
    forget?.addEventListener('click', () => send({ action: 'forget', key: imported[currentImport]?.[0] }, 'Removing the saved copy…'), options);
    ask?.addEventListener('click', () => askTaco(ask.textContent.trim(), 'next'), options);
    dialog?.querySelectorAll('[data-taco-follow]').forEach(button => {
        button.addEventListener('click', () => askTaco(button.textContent.trim(), button.dataset.tacoFollow), options);
    });
    prompt?.addEventListener('input', () => { submit.disabled = pending || !ready || !prompt.value.trim(); }, options);
    prompt?.addEventListener('keydown', event => {
        if (event.key !== 'Enter' || event.isComposing) return;
        event.preventDefault();
        event.stopPropagation();
        askTaco(prompt.value.trim());
    }, options);
    submit?.addEventListener('click', () => askTaco(prompt.value.trim()), options);
    reset?.addEventListener('click', () => {
        resetTopic();
        prompt.focus();
    }, options);
    function cancelDownload() {
        worker.postMessage({ action: 'cancel-download' });
        report('Canceling download…');
    }

    panel.addEventListener('click', event => {
        const button = event.target.closest('button');
        const model = button?.closest('[data-taco-catalog]')?.dataset;
        if (!model) return;
        const entry = { file: model.file, sha256: model.sha256, bytes: Number(model.bytes) };
        if (button.matches('[data-taco-download], [data-taco-mirror]'))
            send({ action: 'download', ...entry, url: model.download, mirror: button.hasAttribute('data-taco-mirror') }, 'Downloading to this browser…');
        if (button.hasAttribute('data-taco-export'))
            send({ action: 'export', ...entry }, 'Verifying the selected download…');
        if (button.hasAttribute('data-taco-load-catalog'))
            send({ action: 'load-catalog', ...entry }, 'Loading the selected download…');
        if (button.hasAttribute('data-taco-remove-catalog'))
            send({ action: 'remove-catalog', file: model.file }, 'Removing the selected download…');
        if (button.hasAttribute('data-taco-cancel-download') && downloading)
            cancelDownload();
    }, options);

    stop?.addEventListener('click', () => {
        if (downloading) cancelDownload();
        else release('Helper stopped. You can load a model again.');
    }, options);
    file?.addEventListener('change', render, options);
    if (imports) {
        window.addEventListener(changed, () => refreshImports(), options);
        window.addEventListener('focus', () => refreshImports(), options);
        (settings ?? panel).addEventListener('toggle', () => refreshImports(), options);
        void refreshImports();
    }
    render();
    return {
        updateContext(newTip = false) { resetTopic(!newTip); },
        dispose() { listeners.abort(); worker?.terminate(); }
    };
}
