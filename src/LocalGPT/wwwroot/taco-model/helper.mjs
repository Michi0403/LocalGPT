import { bindGent } from './gent.mjs?council=3';
import { readLibrary } from './library.mjs';

const pickers = new WeakMap();
const changed = 'localgpt-browser-library';

// A running server can still have the previous Blazor component while static assets refresh.
export function attachStorageCatalog(root) {
    if (!pickers.has(root)) pickers.set(root, bindModelControls(root, () => '').dispose);
}
export { detachPicker as detachStorageCatalog };

export async function attachPicker(root, observer, storageOnly) {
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
        if (selected) {
            selected.toggleAttribute('data-saved', stored);
            if (!stored || selected.dataset.replace !== selected.dataset.file) {
                selected.removeAttribute('data-replace');
                selected.querySelector('[data-taco-replace]')?.setAttribute('aria-expanded','false');
            }
        }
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
        return catalog;
    }
    // The catalog selection is a preference, never permission to start a worker or a transfer.
    const choiceKey = storageOnly ? 'localgpt.install.selection' : 'localgpt.gent.selection';
    const known = file => Array.from(choices).some(row => row.dataset.tacoStored === file);
    const selection = new MutationObserver(() => {
        select();
        const file = root.querySelector('[data-taco-catalog]')?.dataset.file;
        if (file && known(file)) {
            try { sessionStorage.setItem(choiceKey, file); } catch { /* Optional tab preference. */ }
            try { localStorage.setItem(choiceKey, file); } catch { /* Optional browser preference. */ }
        }
    });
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
    const initial = refresh();
    let previous;
    try { previous = sessionStorage.getItem(choiceKey); } catch { /* Use the durable preference. */ }
    if (previous && known(previous)) return previous;
    try { previous = localStorage.getItem(choiceKey); } catch { /* Browser storage disabled. */ }
    if (previous && known(previous)) return previous;
    // An upgrade may have no selection yet. Prefer a complete local download over
    // a prompt for the first catalog item. Selecting never starts a model.
    const catalog = await initial;
    if (!catalog || listeners.signal.aborted) return null;
    return Array.from(choices).find(row =>
        catalog.get(row.dataset.tacoStored) === Number(row.dataset.size))?.dataset.tacoStored ?? null;
}

export function detachPicker(root) {
    pickers.get(root)?.();
    pickers.delete(root);
}

function formatSize(bytes) {
    return bytes >= 1073741824 ? (bytes / 1073741824).toFixed(2) + ' GiB' : (bytes / 1048576).toFixed(1) + ' MiB';
}

export function attachModelHelper(panel, getContext, speak) {
    return bindModelControls(panel, getContext, speak).updateContext;
}

function bindModelControls(panel, getContext, speak) {
    const file = panel.querySelector('[data-taco-weights]');
    const browse = panel.querySelector('[data-taco-browse]');
    const filename = panel.querySelector('[data-taco-filename]');
    const emptyFilename = filename?.textContent;
    const remember = panel.querySelector('[data-taco-remember]');
    const status = panel.querySelector('[data-taco-model-status]');
    const answer = panel.querySelector('[data-taco-model-answer]');
    const load = panel.querySelector('[data-taco-load]');
    const reload = panel.querySelector('[data-taco-reload]');
    const forget = panel.querySelector('[data-taco-forget]');
    const imports = panel.querySelector('[data-taco-imports]');
    const ask = panel.querySelector('[data-taco-ask]');
    const stop = panel.querySelector('[data-taco-stop]');
    let worker;
    let ready = false;
    let activeName = '';
    let pending = false;
    let downloading = false;
    let questionContext = '';
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    const gent = bindGent(panel, send, () => release('Taco Gent unloaded. Built-in help is available.'), speak, listeners.signal, () => worker?.postMessage({action:'reset-reply'}));
    let lastProgress = -1;
    let transfer;
    let generation = 0;
    let imported = [];
    let currentImport = 0;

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
        const library = await readLibrary();
        const saved = library.imports;
        if (version !== generation || listeners.signal.aborted) return;
        const key = preferred ?? imported[currentImport]?.[0];
        gent.library?.(library);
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
        panel.setAttribute('aria-busy',String(pending));
        gent.state?.(ready, pending);
        const running = panel.querySelector('[data-taco-running]');
        if (running) {
            running.textContent = ready ? activeName : '';
            running.hidden = !ready;
            panel.querySelector('[data-taco-idle]').hidden = ready;
        }
        if (answer?.parentElement?.hasAttribute('data-taco-last-answer')) answer.parentElement.hidden = !answer.textContent;
        if (file) {
            browse.disabled = remember.disabled = pending;
            filename.textContent = file.files[0]?.name ?? emptyFilename;
            load.disabled = pending || !file.files.length;
            reload.disabled = forget.disabled = pending || (!!imports && !imported.length);
            imports?.querySelectorAll('button').forEach(button => { button.disabled = pending; });
            ask.disabled = pending || !ready || !getContext();
            stop.disabled = !worker;
        }
        panel.querySelectorAll('[data-taco-download], [data-taco-mirror], [data-taco-switch], [data-taco-verify], [data-taco-replace], [data-taco-load-catalog], [data-taco-remove-catalog], [data-taco-export]')
            .forEach(button => { button.disabled = pending; });
        const cancel = panel.querySelector('[data-taco-cancel-download]');
        if (cancel) cancel.disabled = !downloading;
    }

    function release(message) {
        ready = false;
        gent.release?.();
        worker?.terminate();
        worker = undefined;
        pending = downloading = false;
        activeName = '';
        if (answer) answer.textContent = '';
        const chart = panel.querySelector('[data-taco-transfer]');
        if (chart) chart.hidden = true;
        status.textContent = message;
        render();
    }

    function send(data, message) {
        if (pending) return;
        try {
            if (!worker) {
                worker = new Worker(new URL('./model-worker.mjs?council=2', import.meta.url), { type: 'module' });
                worker.addEventListener('message', ({ data, currentTarget }) => {
                    if (currentTarget !== worker) return;
                    if (downloading && typeof data?.progress === 'string') {
                        if (Number.isFinite(data.received)) progress(data.received);
                        else status.textContent = data.progress;
                    }
                    if (typeof data?.loaded !== 'boolean' || typeof data?.status !== 'string') return;
                    if (downloading) {
                        if (data.verified) progress(transfer.bytes, true);
                        else panel.querySelector('[data-taco-transfer]')?.setAttribute('hidden', '');
                    }
                    pending = downloading = false;
                    ready = data.loaded;
                    status.textContent = data.status;
                    if (data.exportFile instanceof File) {
                        const link = document.createElement('a');
                        link.href = URL.createObjectURL(data.exportFile);
                        link.download = data.exportFile.name;
                        link.click();
                        setTimeout(() => URL.revokeObjectURL(link.href), 60000);
                    }
                    // Validation can fail before the worker replaces the previous model.
                    // Keep its name and conversation until a replacement is actually loaded.
                    if (data.loaded && data.modelName) {
                        // Dismissing a spoken reply refreshes the help context synchronously.
                        // That nested render must not register the next model during teardown.
                        ready = false;
                        gent.release?.();
                        ready = true;
                        activeName = data.modelName;
                        if (answer) answer.textContent = '';
                        gent.name?.(activeName, data.profile);
                    } else if (!data.loaded) activeName = '';
                    const fromChat = gent.accept?.(data);
                    if (!fromChat && answer && data.loaded && data.response && questionContext === getContext()) {
                        answer.textContent = data.response;
                        gent.remember?.(questionContext,data.response);
                        speak?.(data.response);
                    }
                    if (!data.response) {
                        window.dispatchEvent(new Event(changed));
                        void refreshImports(data.savedKey);
                    }
                    render();
                });
                worker.addEventListener('error', event => event.currentTarget === worker && release('The browser helper stopped. Built-in help is available.'));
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
            status.textContent = message;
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
    ask?.addEventListener('click', () => {
        answer.textContent = '';
        questionContext = getContext();
        send({ action: 'ask', context: questionContext }, 'Generating on this device…');
    }, options);
    function cancelDownload() {
        worker.postMessage({ action: 'cancel-download' });
        status.textContent = 'Canceling download…';
    }

    panel.addEventListener('click', event => {
        const button = event.target.closest('button');
        const saved = button?.closest('[data-taco-stored]');
        if (saved && button.hasAttribute('data-taco-switch') && !saved.hidden && !pending) {
            const { tacoStored: file, digest: sha256, size } = saved.dataset;
            send({ action: 'load-catalog', file, sha256, bytes: Number(size) }, 'Switching Taco to the saved model…');
            return;
        }
        const model = button?.closest('[data-taco-catalog]')?.dataset;
        if (!model) return;
        const entry = { file: model.file, sha256: model.sha256, bytes: Number(model.bytes) };
        if (button.hasAttribute('data-taco-verify'))
            send({action:'verify-catalog', ...entry}, 'Checking the saved file on this device…');
        if (button.hasAttribute('data-taco-replace') && !pending) {
            if (model.replace) delete model.replace;
            else model.replace = entry.file;
            button.setAttribute('aria-expanded', String(!!model.replace));
        }
        if (button.matches('[data-taco-download], [data-taco-mirror]')) {
            if (model.saved !== undefined && model.replace !== entry.file) return;
            delete model.replace;
            button.closest('[data-taco-catalog]').querySelector('[data-taco-replace]')?.setAttribute('aria-expanded','false');
            send({ action: 'download', ...entry, url: model.download, mirror: button.hasAttribute('data-taco-mirror') }, 'Downloading to this browser…');
        }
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
        panel.addEventListener('toggle', () => refreshImports(), options);
        void refreshImports();
    }
    render();
    return {
        updateContext() { if (answer) answer.textContent = ''; render(); },
        dispose() { listeners.abort(); worker?.terminate(); }
    };
}
