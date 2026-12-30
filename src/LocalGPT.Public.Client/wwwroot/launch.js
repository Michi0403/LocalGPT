// Consume a QR fragment once, before loading the site modules.
(() => {
    const parts = new URLSearchParams(location.hash.slice(1));
    if (parts.has('invite')) history.replaceState(null, '', location.pathname);
    window.takeInvitation = () => {
        delete window.takeInvitation;
        return {address:parts.get('host') || '', invitation:parts.get('invite') || ''};
    };
    // Capture the browser's one-use prompt before WebAssembly finishes starting.
    let prompt, button, options, status, check, installed = window.matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
    const caption = () => {
        if (button) button.textContent = installed ? 'Offline settings' : prompt ? 'Install My LocalGPTs' : 'Install options';
    };
    window.addEventListener('beforeinstallprompt', event => {
        event.preventDefault();
        prompt = event;
        caption();
    });
    window.addEventListener('appinstalled', () => {
        installed = true;
        prompt = null;
        caption();
    });
    let generation = 0;
    async function offlineStatus(repair = false) {
        if (!status) return;
        const request = ++generation;
        const done = text => {
            if (request !== generation) return;
            check.disabled = false;
            status.textContent = text;
        };
        if (!navigator.serviceWorker || !window.isSecureContext)
            return done('Offline access needs a secure browser connection.');
        if (document.documentElement.dataset.offline === 'unavailable')
            return done('Offline setup failed. Reconnect and reload.');
        const worker = navigator.serviceWorker.controller;
        if (!worker) return done('Offline files are not ready. Stay online for the first visit.');
        check.disabled = true;
        status.textContent = repair ? 'Checking and restoring missing files…' : 'Checking offline files…';
        const channel = new MessageChannel();
        const finish = text => {
            clearTimeout(timeout);
            channel.port1.close();
            done(text);
        };
        const timeout = setTimeout(() => finish('Offline access unconfirmed. Reconnect and reload.'), repair ? 120000 : 10000);
        channel.port1.onmessage = ({data}) => finish(data?.ready === true
            ? 'Workspace available offline'
            : 'Offline files incomplete. Check your connection and storage.');
        try {
            worker.postMessage({type: repair ? 'repair-companion' : 'check-companion'}, [channel.port2]);
        } catch { finish('Offline access unavailable in this tab.'); }
    }
    document.addEventListener('companion-ready', () => {
        button = document.getElementById('companion-install');
        options = document.getElementById('install-options');
        status = document.getElementById('install-status');
        check = document.getElementById('offline-check');
        const shortcut = document.getElementById('kde-shortcut');
        if (!button || !options || !status || !check || !shortcut) return;
        // A fixed public URL keeps pairing fragments and host addresses out of the downloaded link.
        shortcut.href = 'data:text/plain;charset=utf-8,' + encodeURIComponent(
            '[Desktop Entry]\nType=Link\nName=My LocalGPTs\nIcon=web-browser\nURL=https://localgptbymichi0403.legendarymichi.eu/companion/\n');
        shortcut.hidden = false;
        caption();
        button.addEventListener('click', async () => {
            const current = prompt;
            prompt = null;
            caption();
            if (current && !installed) {
                try {
                    const result = await current.prompt();
                    if ((result || await current.userChoice)?.outcome === 'accepted') return;
                } catch { /* The browser may revoke its prompt. Keep manual steps available. */ }
            }
            options.open = true;
            options.querySelector('summary').focus();
        });
        check.addEventListener('click', () => offlineStatus(true));
        const update = document.getElementById('check-client-update');
        const result = document.getElementById('client-update-status');
        // An active tab may own an authenticated session. Only the operator can choose to reload it.
        update?.addEventListener('click', async () => {
            if (!result || update.disabled) return;
            update.disabled = true;
            result.textContent = 'Checking for an update…';
            try {
                const registration = await navigator.serviceWorker?.getRegistration();
                if (!registration) {
                    result.textContent = 'Update checks need a secure connection and an installed offline workspace.';
                    return;
                }
                const ready = () => document.getElementById('companion-update')?.hidden === false;
                if (!ready() && !registration.installing) await registration.update();
                const installing = registration.installing || registration.waiting;
                if (ready()) result.textContent = 'Update ready. Finish your work before reloading.';
                else if (installing) {
                    result.textContent = 'Downloading the update. Keep this app open.';
                    installing.addEventListener('statechange', () => {
                        if (installing.state === 'redundant')
                            result.textContent = 'Update failed. Check your connection and free storage.';
                        if (installing.state === 'activated')
                            result.textContent = 'Update installed. Finish your work before reloading.';
                    });
                } else result.textContent = 'No newer version found.';
            } catch {
                result.textContent = 'Could not check for an update. Reconnect and try again.';
            } finally {
                update.disabled = false;
            }
        });
        navigator.serviceWorker?.addEventListener('controllerchange', () => offlineStatus());
        window.addEventListener('pageshow', () => offlineStatus());
        offlineStatus();
    }, {once:true});
    if ('serviceWorker' in navigator) {
        if (navigator.serviceWorker.controller) {
            navigator.serviceWorker.addEventListener('controllerchange', () => {
                const show = () => {
                    const notice = document.getElementById('companion-update');
                    if (!notice || !notice.hidden) return;
                    notice.hidden = false;
                    notice.querySelector('button').addEventListener('click', () => location.reload(), {once:true});
                };
                if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded',show,{once:true});
                else show();
            });
        }
        navigator.serviceWorker.register('service-worker.js', {updateViaCache:'none'})
            .then(registration => {
                const worker = registration.installing;
                worker?.addEventListener('statechange', () => {
                    if (worker.state === 'redundant' && !navigator.serviceWorker.controller) {
                        document.documentElement.dataset.offline = 'unavailable';
                        offlineStatus();
                    }
                });
            })
            .catch(() => {
                document.documentElement.dataset.offline = 'unavailable';
                offlineStatus();
            });
    }
    window.addEventListener('error', () => {
        const boot = document.getElementById('boot');
        if (boot) boot.textContent='If startup stalls, reconnect and reload the app to finish downloading it.';
    });
})();
