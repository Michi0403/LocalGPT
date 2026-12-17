const storageCatalogs = new WeakMap();

export function attachStorageCatalog(panel) {
    if (!storageCatalogs.has(panel))
        storageCatalogs.set(panel, bindModelControls(panel, () => '').dispose);
}

export function detachStorageCatalog(panel) {
    storageCatalogs.get(panel)?.();
    storageCatalogs.delete(panel);
}

export function attachModelHelper(panel, getContext) {
    return bindModelControls(panel, getContext).updateContext;
}

function bindModelControls(panel, getContext) {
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
    const ask = panel.querySelector('[data-taco-ask]');
    const stop = panel.querySelector('[data-taco-stop]');
    let worker;
    let ready = false;
    let pending = false;
    let downloading = false;
    let questionContext = '';
    const listeners = new AbortController();
    const options = { signal: listeners.signal };

    function render() {
        if (file) {
            browse.disabled = remember.disabled = pending;
            filename.textContent = file.files[0]?.name ?? emptyFilename;
            load.disabled = pending || !file.files.length;
            reload.disabled = forget.disabled = pending;
            ask.disabled = pending || !ready || !getContext();
            stop.disabled = !worker;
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
        status.textContent = message;
        render();
    }

    function send(data, message) {
        if (pending) return;
        try {
            if (!worker) {
                worker = new Worker(new URL('./model-worker.mjs', import.meta.url), { type: 'module' });
                worker.addEventListener('message', ({ data }) => {
                    if (downloading && typeof data?.progress === 'string') status.textContent = data.progress;
                    if (typeof data?.loaded !== 'boolean' || typeof data?.status !== 'string') return;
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
                    if (answer && data.response && questionContext === getContext()) answer.textContent = data.response;
                    render();
                });
                worker.addEventListener('error', () => release('The browser helper stopped. Built-in help is available.'));
            }
            pending = true;
            downloading = data.action === 'download';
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
    reload?.addEventListener('click', () => send({ action: 'saved' }, 'Opening the saved model…'), options);
    forget?.addEventListener('click', () => send({ action: 'forget' }, 'Removing the saved copy…'), options);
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
    render();
    return {
        updateContext() { if (answer) answer.textContent = ''; render(); },
        dispose() { listeners.abort(); worker?.terminate(); }
    };
}
