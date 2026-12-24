// javascript-diagnostics: guarded
var localGptDiagnostics = globalThis.localGptJavaScriptDiagnostics || {
    report(context, error) { try { console.error(`LocalGPT JavaScript error in ${String(context || "browser-runtime")}.`, error); } catch (reportError) { console.error("LocalGPT fallback JavaScript diagnostics failed.", reportError); } },
    guard(context, callback) { try { return callback; } catch (error) { console.error(`LocalGPT fallback guard failed in ${String(context || "browser-runtime")}.`, error); return callback; } },
    guardObject(context, value) { try { return value; } catch (error) { console.error(`LocalGPT fallback object guard failed in ${String(context || "browser-runtime")}.`, error); return value; } },
    guardClass(context, value) { try { return value; } catch (error) { console.error(`LocalGPT fallback class guard failed in ${String(context || "browser-runtime")}.`, error); return value; } }
};
window.localGptOneWireSecurity = {
    renderQr(elementId, value, label) { try {
        const host = document.getElementById(elementId);
        if (!host) return;
        host.replaceChildren();
        if (!value) return;
        try {
            const qr = qrcode(0, 'M');
            qr.addData(String(value), 'Byte');
            qr.make();
            host.innerHTML = qr.createSvgTag({
                cellSize: 4,
                margin: 2,
                scalable: true,
                alt: { text: label || 'LocalGPT 1-Wire security QR code' }
            });
        } catch (error) {
            const message = document.createElement('span');
            message.className = 'onewire-security-error';
            message.textContent = `QR generation failed: ${error?.message || error}`;
            host.appendChild(message);
        }
     } catch (__javascriptError) { localGptDiagnostics.report('js/oneWireSecurityQr.js:renderQr@3', __javascriptError); throw __javascriptError; }}
};

// Invoke Web Share in the original click, before a Blazor server round trip loses user activation.
document.addEventListener("click", async function shareLanCertificate(event) {
    let status;
    try {
        const panel = event.target?.closest?.(".lan-share-file")?.closest(".lan-transfer");
        if (!panel || !event.isTrusted) return;
        event.preventDefault();
        status = panel.querySelector("[data-share-status]");
        const link = panel.querySelector("a[download]");
        const prefix = "data:application/x-x509-ca-cert;base64,";
        if (!status || !link || !/^LocalGPT-[0-9A-F]{12}\.cer$/.test(link.download) ||
            !link.href.startsWith(prefix) || link.href.length > 22000) return;
        status.textContent = "";
        const bytes = Uint8Array.from(atob(link.href.slice(prefix.length)), digit => digit.charCodeAt(0));
        const file = new File([bytes], link.download, { type: "application/x-x509-ca-cert" });
        const payload = { files: [file] };
        if (!navigator.share || !navigator.canShare?.(payload)) {
            status.textContent = status.dataset.unavailable;
            return;
        }
        await navigator.share(payload);
        status.textContent = status.dataset.finished;
    } catch (error) {
        if (status) status.textContent = error?.name === "AbortError" ? status.dataset.cancelled : status.dataset.unavailable;
        if (error?.name !== "AbortError") localGptDiagnostics.report("oneWireSecurityQr.shareLanCertificate", new Error("File sharing unavailable"));
    }
}, true);

// Guard browser entry points after initialization.
window.localGptOneWireSecurity = localGptDiagnostics.guard("oneWireSecurityQr.js.localGptOneWireSecurity", window.localGptOneWireSecurity);
