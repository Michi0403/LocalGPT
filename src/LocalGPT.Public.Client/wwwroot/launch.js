// Consume a QR fragment once, before loading the site modules.
(() => {
    const parts = new URLSearchParams(location.hash.slice(1));
    if (parts.has('invite')) history.replaceState(null, '', location.pathname);
    window.takeInvitation = () => {
        delete window.takeInvitation;
        return {address:parts.get('host') || '', invitation:parts.get('invite') || ''};
    };
    if ('serviceWorker' in navigator)
        navigator.serviceWorker.register('service-worker.js', {updateViaCache:'none'})
            .catch(() => {document.documentElement.dataset.offline = 'unavailable';});
    window.addEventListener('error', () => {
        const boot = document.getElementById('boot');
        if (boot) boot.textContent='If startup stalls, reconnect and reload the app to finish downloading it.';
    });
})();
