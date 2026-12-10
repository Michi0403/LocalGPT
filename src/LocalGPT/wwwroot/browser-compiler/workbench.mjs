import {createReviewedGuestSource} from './guest-export.mjs';
// The page has no Blazor circuit, upload endpoint, or connection to a server execution service.
const element = id => document.getElementById(id);
const query = new URLSearchParams(location.search);
const embedded = query.get('embedded') === '1';
const fixedLanguage = embedded && ['c', 'cpp'].includes(query.get('language')) ? query.get('language') : undefined;
document.documentElement.classList.toggle('embedded', embedded);
if (fixedLanguage) {
    element('languageLabel').hidden = true;
    element('language').hidden = true;
    element('workbenchTitle').textContent = fixedLanguage === 'cpp' ? 'Browser C++ compiler' : 'Browser C compiler';
}
const controls = ['language', 'standard', 'sourceFile', 'source', 'moduleFile', 'checkOutput', 'expectedOutput'];
let policy, artifact, compilation, receipt, activeWorker, timeout, moduleUrl, receiptUrl, guestUrl;
let ready = false;
const status = text => { element('status').textContent = text; };
const output = text => { element('output').textContent = text; };
function update() {
    for (const name of controls) element(name).disabled = !policy || !!activeWorker;
    element('compile').disabled = !ready || !!activeWorker;
    element('run').disabled = !ready || !!activeWorker || !artifact;
    element('stop').disabled = !activeWorker;
    element('guestExport').disabled = !ready || !!activeWorker || !artifact;
    element('guestDownload').hidden = !guestUrl;
    element('moduleDownload').hidden = !artifact;
    element('receiptDownload').hidden = !receipt;
}
function clearReceipt() {
    receipt = undefined;
    if (receiptUrl) URL.revokeObjectURL(receiptUrl);
    receiptUrl = undefined;
    element('receiptDownload').removeAttribute('href');
}
function setArtifact(bytes, compileReceipt) {
    artifact = bytes;
    compilation = compileReceipt;
    if (guestUrl) URL.revokeObjectURL(guestUrl);
    guestUrl = undefined;
    element('guestDownload').removeAttribute('href');
    if (moduleUrl) URL.revokeObjectURL(moduleUrl);
    moduleUrl = undefined;
    element('moduleDownload').removeAttribute('href');
    if (bytes) {
        moduleUrl = URL.createObjectURL(new Blob([bytes], {type: 'application/wasm'}));
        element('moduleDownload').href = moduleUrl;
    }
    update();
}
function showReceipt(value) {
    clearReceipt();
    receipt = {...value, receivedAtUtc: new Date().toISOString()};
    if (receipt.operation === 'execute' && compilation && compilation.artifactSha256 === receipt.artifactSha256)
        receipt.compilation = compilation;
    receiptUrl = URL.createObjectURL(new Blob([JSON.stringify(receipt, null, 2)], {type: 'application/json'}));
    element('receiptDownload').href = receiptUrl;
    output([receipt.diagnostics, receipt.stdout, receipt.stderr, `Exit code: ${receipt.exitCode}`, receipt.artifactSha256 ? `WASM SHA-256: ${receipt.artifactSha256}` : ''].filter(Boolean).join('\n'));
    const executionStatus = receipt.ok ? `${receipt.operation} succeeded in the browser.` : `${receipt.operation} failed in the browser.`;
    status(receipt.expectedOutputSha256 ? `${executionStatus} Expected stdout check: ${receipt.outputMatchesExpected === null ? 'unmeasured' : receipt.outputMatchesExpected ? 'passed' : 'failed'}.` : executionStatus);
    update();
}
function stopWorker(message) {
    if (activeWorker) activeWorker.terminate();
    activeWorker = undefined;
    clearTimeout(timeout);
    if (message) status(message);
    update();
}
function launch(request) {
    if (!ready || activeWorker) return;
    clearReceipt();
    if (request.operation === 'compile') setArtifact(undefined);
    output('');
    const worker = new Worker(new URL('./compiler-worker.mjs', import.meta.url), {type: 'module'});
    activeWorker = worker;
    update();
    status('Starting isolated browser worker…');
    timeout = setTimeout(() => stopWorker('Browser operation timed out. No server fallback or success receipt.'), policy.timeoutMilliseconds);
    worker.onmessage = ({data}) => {
        if (activeWorker !== worker) return;
        if (data.progress) { status(data.progress); return; }
        stopWorker();
        if (data.error) { status('Browser operation failed.'); output(data.error); return; }
        if (!data.result?.receipt) { status('Browser operation returned no receipt.'); return; }
        if (data.result.bytes) setArtifact(data.result.bytes, data.result.receipt);
        showReceipt(data.result.receipt);
    };
    worker.onerror = event => {
        if (activeWorker !== worker) return;
        stopWorker('Browser worker failed.'); output(event.message || 'Worker could not start.');
    };
    try { worker.postMessage(request); } catch (error) {
        stopWorker('Browser operation could not be submitted.'); output(String(error.message ?? error));
    }
}
function setStandards() {
    const language = policy.languages.find(item => item.key === element('language').value);
    element('standard').replaceChildren(...language.standards.map(value => new Option(value, value)));
    element('standard').value = language.defaultStandard;
}
function clearResult() {
    clearReceipt();
    output('');
}
function sourceChanged() {
    clearResult();
    setArtifact(undefined);
    if (ready) status('Source or settings changed. Compile again to run this version.');
}
element('language').onchange = () => { setStandards(); sourceChanged(); };
element('standard').onchange = sourceChanged;
element('source').oninput = sourceChanged;
element('sourceFile').onchange = async () => {
    const file = element('sourceFile').files[0];
    if (!file || activeWorker) return;
    if (file.size > policy.maximumSourceBytes) { status('Source file too large.'); return; }
    try {
        const text = await file.text();
        if (activeWorker || element('sourceFile').files[0] !== file) return;
        element('language').value = fixedLanguage ?? (/\.c$/i.test(file.name) ? 'c' : 'cpp');
        setStandards(); element('source').value = text; sourceChanged();
    } catch (error) { status(String(error)); }
};
element('moduleFile').onchange = async () => {
    const file = element('moduleFile').files[0];
    if (!file || activeWorker) return;
    clearResult();
    setArtifact(undefined);
    try {
        if (file.size > policy.maximumModuleBytes) throw new Error('WASM file too large.');
        const bytes = new Uint8Array(await file.arrayBuffer());
        if (activeWorker || element('moduleFile').files[0] !== file) return;
        if (!WebAssembly.validate(bytes)) throw new Error('Invalid WebAssembly module.');
        setArtifact(bytes); status(ready ? 'File loaded. Select Run module to try it.' : 'File loaded. The browser toolchain is unavailable.');
    } catch (error) { status(String(error)); }
};
element('compile').onclick = () => launch({operation: 'compile', source: element('source').value, language: element('language').value, standard: element('standard').value});
function expectedOutputChanged() {
    if (receipt?.operation !== 'execute') return;
    clearResult();
    status('Output check changed. Run the module again to check the result.');
    update();
}
element('checkOutput').onchange = () => {
    element('expectedOutputFields').hidden = !element('checkOutput').checked;
    expectedOutputChanged();
};
element('expectedOutput').oninput = expectedOutputChanged;
element('run').onclick = () => {
    if (artifact) launch({operation: 'execute', bytes: artifact,
        expectedOutput: element('checkOutput').checked ? element('expectedOutput').value : null});
};
element('stop').onclick = () => stopWorker('Browser operation cancelled. No success receipt.');
element('guestExport').onclick = async () => {
    if (!artifact || activeWorker) return;
    const selected = artifact;
    try {
        const source = await createReviewedGuestSource(selected, policy.maximumHyperlightSnippetCharacters);
        if (artifact !== selected || activeWorker) return;
        if (guestUrl) URL.revokeObjectURL(guestUrl);
        guestUrl = URL.createObjectURL(new Blob([source], {type: 'text/javascript'}));
        element('guestDownload').href = guestUrl;
        status('Guest source prepared for explicit review. No Hyperlight execution has occurred.');
    } catch (error) { status(String(error.message ?? error)); }
    update();
};
window.addEventListener('pagehide', () => stopWorker());
async function initialize() {
    try {
        const descriptorResponse = await fetch('./runtime.json', {cache: 'no-store', credentials: 'omit', redirect: 'error'});
        if (!descriptorResponse.ok) throw new Error('Browser compiler language descriptor is unavailable.');
        const descriptor = await descriptorResponse.json();
        if (!Array.isArray(descriptor.languages) || !descriptor.languages.some(item => item.key === 'c') || !descriptor.languages.some(item => item.key === 'cpp'))
            throw new Error('Browser compiler language descriptor is invalid.');
        // Language capability and local editing do not imply that an execution toolchain is installed.
        policy = descriptor;
        element('language').replaceChildren(...policy.languages.map(value => new Option(value.compilerLanguage, value.key)));
        element('language').value = fixedLanguage ?? 'cpp'; setStandards();
        element('source').value = '#include <stdio.h>\nint main() { puts("Hello from Potato Prime"); return 0; }\n';
        update();
        if (!window.isSecureContext || !window.crossOriginIsolated) throw new Error('Browser requires HTTPS or localhost plus cross-origin isolation. Reload the current page or open the workbench in a separate tab.');
        const manifestResponse = await fetch('./toolchain/manifest.json', {cache: 'no-store', credentials: 'omit', redirect: 'error'});
        if (!manifestResponse.ok) throw new Error('Reviewed browser toolchain not provisioned. Language selection and source editing are available, but compile/execute are disabled. See docs/reference/browser-wasix-compiler.md.');
        const installed = await manifestResponse.json();
        if (descriptor.sdkVersion !== installed.sdkVersion || descriptor.compilerPackage !== installed.compilerPackage || descriptor.compilerSha256 !== installed.compilerSha256) throw new Error('Installed toolchain does not match the release descriptor.');
        ready = true; status('Browser toolchain ready. Compile the example or enter your own code.');
    } catch (error) { status(String(error.message ?? error)); }
    update();
}
void initialize();
