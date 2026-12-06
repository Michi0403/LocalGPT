// BrowserCC compiles in transient Emscripten filesystems. Wasmer runs the resulting module.
const descriptorUrl = new URL('./runtime.json', import.meta.url);
const manifestUrl = new URL('./toolchain/manifest.json', import.meta.url);
const sdkUrl = new URL('./toolchain/sdk/index.mjs', import.meta.url);
const compilerDirectory = new URL('./toolchain/clang/', import.meta.url);

async function readJson(url) {
    const response = await fetch(url, {cache: 'no-store', credentials: 'omit', redirect: 'error'});
    if (!response.ok) throw new Error(`Resource unavailable: ${url.pathname} (${response.status}). Provision the reviewed toolchain.`);
    return response.json();
}
async function sha256(bytes) {
    return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), item => item.toString(16).padStart(2, '0')).join('');
}
function requireIsolation() {
    if (!self.isSecureContext || !self.crossOriginIsolated) throw new Error('A secure cross-origin-isolated browser is required. No other execution route will be used.');
}
async function loadPolicy() {
    requireIsolation();
    const policy = await readJson(descriptorUrl);
    const manifest = await readJson(manifestUrl);
    if (manifest.sdkVersion !== policy.sdkVersion || manifest.compilerPackage !== policy.compilerPackage || manifest.compilerSha256 !== policy.compilerSha256) {
        throw new Error('Installed compiler manifest does not match this source release.');
    }
    return policy;
}
function requireWasm(bytes, maximum) {
    if (!(bytes instanceof Uint8Array) || bytes.byteLength > maximum || bytes.byteLength < 8 || !WebAssembly.validate(bytes)) throw new Error('Invalid or oversized WebAssembly artifact.');
}
function bound(text, limit) {
    text = String(text ?? '');
    return text.length <= limit ? text : text.slice(0, limit) + '\n[output truncated]';
}
async function readCompilerAsset(name, policy) {
    const response = await fetch(new URL(name, compilerDirectory), {credentials: 'omit', redirect: 'error'});
    if (!response.ok) throw new Error(`Browser compiler asset unavailable: ${name}.`);
    const bytes = await response.arrayBuffer();
    if (bytes.byteLength > policy.maximumToolchainBytes || await sha256(bytes) !== policy.compilerFiles[name])
        throw new Error(`Browser compiler asset size or SHA-256 verification failed: ${name}.`);
    return bytes;
}

async function compile(source, languageKey, standard) {
    const policy = await loadPolicy();
    const language = policy.languages.find(item => item.key === languageKey);
    if (!language || !language.standards.includes(standard)) throw new Error('Unsupported language standard.');
    if (typeof source !== 'string' || !source.trim()) throw new Error('Source is empty.');
    const sourceBytes = new TextEncoder().encode(source);
    if (sourceBytes.byteLength > policy.maximumSourceBytes) throw new Error('Source exceeds the configured size limit.');
    const name = `workshop.${language.extension}`;
    const flags = [...language.driverFlags, '-O2', '-x', language.compilerLanguage, `-std=${standard}`, '-Wl,--strip-debug', '-o', 'workshop.wasm'];
    const receipt = {
        providerId: policy.providerId, executionLocation: policy.executionLocation, verifiedByServer: false,
        operation: 'compile', language: languageKey, standard, sdkVersion: policy.sdkVersion,
        compilerPackage: policy.compilerPackage, compilerSha256: policy.compilerSha256,
        sourceSha256: await sha256(sourceBytes), exitCode: 0, ok: false, diagnostics: ''
    };
    const appendDiagnostic = line => {
        if (receipt.diagnostics.length < policy.maximumOutputCharacters)
            receipt.diagnostics = bound(receipt.diagnostics + line + '\n', policy.maximumOutputCharacters);
    };
    self.postMessage({progress: 'Checking offline Clang and its WASI libraries…'});
    const [clangWasm, lldWasm, sysroot] = await Promise.all(
        ['clang.wasm', 'lld.wasm', 'sysroot.tar'].map(name => readCompilerAsset(name, policy)));
    const {Clang, LLD, getCompilerInvocation, setUpSysroot} = await import(new URL('index.js', compilerDirectory).href);
    // The pinned driver plans the two invocations from fixed paths and flags. Supply source only to the frontend.
    const invocation = await getCompilerInvocation(name, '', flags);
    const clang = await Clang({thisProgram: 'clang', wasmBinary: clangWasm, print: appendDiagnostic, printErr: appendDiagnostic});
    setUpSysroot(clang, sysroot);
    clang.FS.writeFile(name, sourceBytes);
    self.postMessage({progress: `Compiling ${standard} for WASI…`});
    receipt.exitCode = clang.callMain(invocation.compilerArgs);
    receipt.compileExitCode = receipt.exitCode;
    if (receipt.exitCode !== 0) return {receipt};
    const objectCode = clang.FS.readFile(invocation.compilerArtifact);
    self.postMessage({progress: 'Linking the WASI module…'});
    const linker = await LLD({thisProgram: 'wasm-ld', wasmBinary: lldWasm, print: appendDiagnostic, printErr: appendDiagnostic});
    setUpSysroot(linker, sysroot);
    linker.FS.writeFile(invocation.compilerArtifact, objectCode);
    receipt.exitCode = linker.callMain(invocation.linkerArgs);
    receipt.linkExitCode = receipt.exitCode;
    if (receipt.exitCode !== 0) return {receipt};
    const bytes = linker.FS.readFile('workshop.wasm');
    requireWasm(bytes, policy.maximumModuleBytes);
    receipt.artifactSha256 = await sha256(bytes);
    receipt.ok = true;
    return {bytes, receipt};
}
function digestOutput(value) {
    let normalized = value.replaceAll('\r\n', '\n');
    if (normalized.endsWith('\n')) normalized = normalized.slice(0, -1);
    return sha256(new TextEncoder().encode(normalized));
}
async function execute(bytes, expectedOutput) {
    const policy = await loadPolicy();
    requireWasm(bytes, policy.maximumModuleBytes);
    if (expectedOutput != null && (typeof expectedOutput !== 'string' || expectedOutput.length > policy.maximumOutputCharacters))
        throw new Error('Expected stdout exceeds the browser capture limit or has the wrong type.');
    const expectedOutputSha256 = expectedOutput == null ? null : await digestOutput(expectedOutput);
    const sdk = await import(sdkUrl.href);
    await sdk.init();
    const program = await sdk.Wasmer.fromFile(bytes);
    if (!program.entrypoint) throw new Error('Module has no executable WASIX/WASI entrypoint.');
    self.postMessage({progress: 'Executing module inside browser WASIX…'});
    const instance = await program.entrypoint.run({stdin: ''});
    const result = await instance.wait();
    const ok = result.ok && result.code === 0;
    const streamsComplete = typeof result.stdout === 'string' && typeof result.stderr === 'string';
    const outputTruncated = streamsComplete && (result.stdout.length > policy.maximumOutputCharacters || result.stderr.length > policy.maximumOutputCharacters);
    const observedOutputSha256 = expectedOutputSha256 && ok && streamsComplete && !outputTruncated ? await digestOutput(result.stdout) : null;
    return {receipt: {providerId: policy.providerId, executionLocation: policy.executionLocation, verifiedByServer: false,
        operation: 'execute', artifactSha256: await sha256(bytes), sdkVersion: policy.sdkVersion, exitCode: result.code, ok,
        stdout: bound(result.stdout, policy.maximumOutputCharacters), stderr: bound(result.stderr, policy.maximumOutputCharacters),
        outputTruncated, outputEvaluatorRevision: expectedOutputSha256 ? 'stdout-sha256-v1' : null,
        expectedOutputSha256, observedOutputSha256,
        outputMatchesExpected: observedOutputSha256 === null ? null : observedOutputSha256 === expectedOutputSha256}};
}
self.onmessage = async ({data}) => {
    try {
        const result = data.operation === 'compile' ? await compile(data.source, data.language, data.standard) : data.operation === 'execute' ? await execute(data.bytes, data.expectedOutput) : (() => { throw new Error('Unknown browser operation.'); })();
        self.postMessage({result}, result.bytes ? [result.bytes.buffer] : []);
    } catch (error) {
        self.postMessage({error: String(error?.message ?? error).slice(0, 65536)});
    }
};
