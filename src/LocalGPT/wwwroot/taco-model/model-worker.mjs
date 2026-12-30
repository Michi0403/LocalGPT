import {repeatedSentence} from './browser-council.mjs?council=2';
import createEngine from './meowreal-llama.mjs';
import { sha256 as createDigest } from '../js/vendor/noble-hashes/sha2.js';
import { bytesToHex } from '../js/vendor/noble-hashes/utils.js';

const slot = 'helper.gguf';
const modelPath = '/taco-weights';
const maxBytes = 384 * 1024 * 1024; // Inference limit for the WebAssembly bridge.
const maxStorageBytes = 6 * 1024 ** 3; // Covers the largest reviewed desktop GGUF without allocating it in RAM.
let engine;
let loaded = false;
let busy = false;
let download;
let continuation;
let savedKey = slot;
let activeContext = 1024;

async function storage() {
    const root = await navigator.storage.getDirectory();
    return root.getDirectoryHandle('localgpt-taco', { create: true });
}

async function catalogStorage() {
    return (await storage()).getDirectoryHandle('catalog', { create: true });
}

function catalogFile(name) {
    if (typeof name !== 'string' || !/^[a-z0-9][a-z0-9._-]{0,135}\.gguf$/i.test(name))
        throw new Error('Choose a model from the browser catalog.');
    return name;
}

function checkDigest(hash, expected) {
    if (bytesToHex(hash.digest()) !== expected)
        throw new Error('SHA-256 verification failed. Choose a trusted source and download the model again.');
}

async function verify(blob, bytes, sha256) {
    if (blob.size !== bytes || bytes < 16 || bytes > maxStorageBytes || !/^[0-9a-f]{64}$/.test(sha256))
        throw new Error('The saved model size or catalog digest is invalid.');
    const hash = createDigest.create();
    await blob.stream().pipeTo(new WritableStream({ write(chunk) { hash.update(chunk); } }));
    checkDigest(hash, sha256);
}

async function savedCatalogFile({ file, bytes, sha256 }) {
    const handle = await (await catalogStorage()).getFileHandle(catalogFile(file));
    const saved = await handle.getFile();
    await verify(saved, bytes, sha256);
    return saved;
}

async function downloadModel({ file, url, bytes, sha256, mirror }) {
    const name = catalogFile(file);
    const source = new URL(url);
    if (source.origin !== 'https://huggingface.co' || source.search || source.hash || source.username || source.password ||
        !/^[0-9a-f]{64}$/.test(sha256) || !/^\/[\w.-]+\/[\w.-]+\/resolve\/[a-f0-9]{40}\/[^/]+$/.test(source.pathname) ||
        !source.pathname.endsWith('/' + name) || !Number.isSafeInteger(bytes) || bytes < 16 ||
        bytes > (mirror ? maxBytes : maxStorageBytes))
        throw new Error('The model catalog entry is invalid.');

    download = new AbortController();
    const signal = download.signal;
    try {
        const directory = await catalogStorage();
        const address = mirror ? `https://localgptbymichi0403.legendarymichi.eu/models/${sha256}/${name}` : source;
        const response = await fetch(address, { credentials: 'omit', referrerPolicy: 'no-referrer', signal });
        if (!response.ok || !response.body) throw new Error('Download unavailable. Open the upstream files and import the GGUF manually.');

        const hash = createDigest.create();
        const header = new Uint8Array(4);
        let received = 0;
        let reported = 0;
        const bounded = response.body.pipeThrough(new TransformStream({
            transform(chunk, controller) {
                if (received + chunk.byteLength > bytes)
                    throw new Error('The download exceeded the catalog file size.');
                if (received < header.length) {
                    header.set(chunk.subarray(0, header.length - received), received);
                    if (received + chunk.byteLength >= header.length && new TextDecoder().decode(header) !== 'GGUF')
                        throw new Error('The download does not have a GGUF header.');
                }
                hash.update(chunk);
                received += chunk.byteLength;
                if (received - reported >= 4 * 1048576) {
                    reported = received;
                    postMessage({ received, bytes, progress: `Downloading ${name} · ${(received / 1048576).toFixed(1)} / ${(bytes / 1048576).toFixed(1)} MiB` });
                }
                controller.enqueue(chunk);
            },
            flush() {
                if (received !== bytes) throw new Error('The download did not match the catalog file size.');
                checkDigest(hash, sha256);
            }
        }), { signal });
        // OPFS writes into a swap file. Only a verified stream closes and commits the
        // destination. Cancellation, truncation or a digest mismatch aborts the write.
        signal.throwIfAborted();
        const handle = await directory.getFileHandle(name, { create: true });
        await bounded.pipeTo(await handle.createWritable(), { signal });
        return bytes > maxBytes
            ? `Saved and verified ${name}. Use Save GGUF to disk for a compatible native app.`
            : `Saved ${name}. Open Taco and select Load selected model to use it.`;
    } finally {
        download = undefined;
    }
}

async function check(file) {
    if (!(file instanceof File) || !file.name.toLowerCase().endsWith('.gguf') || file.size < 16 || file.size > maxBytes)
        throw new Error('Choose a small .gguf file (up to 384 MiB).');
    if (await file.slice(0, 4).text() !== 'GGUF') throw new Error('This file does not have a GGUF header.');
}

// Keep the original single-file slot readable. New imports are content-addressed, including
// files that share a name but contain different quantizations or revisions.
async function importedCopy(key) {
    const root = await storage();
    if (key === slot) return { directory: root, key };
    if (typeof key !== 'string' || !/^[0-9a-f]{64}--[a-zA-Z0-9._-]{1,96}\.gguf$/.test(key))
        throw new Error('Choose a saved imported model.');
    return { directory: await root.getDirectoryHandle('imports'), key };
}

function openContext(size) {
    return engine.ccall('meowreal_llama_load', 'number', ['string', 'number'], [`${modelPath}/${slot}`, size]);
}

// Keep the same mounted browser File. Only a new prompt may reset the KV cache.
function resizeContext(size) {
    if (size === activeContext || ![1024, 2048, 4096, 8192].includes(size)) return;
    engine._meowreal_llama_unload();
    loaded = false;
    try {
        if (openContext(size) !== 0) {
            loaded = openContext(activeContext) === 0;
            throw new Error('Try a smaller context window.', {cause:'allocation'});
        }
        activeContext = size;
        loaded = true;
    } finally {
        if (!loaded) engine.FS.unmount(modelPath);
    }
}

async function load(file, remember) {
    await check(file);
    engine ??= await createEngine({
        locateFile: path => new URL(path, import.meta.url).href,
        print: () => {},
        printErr: () => {}
    });
    if (!engine.FS?.filesystems?.WORKERFS)
        throw new Error('This browser could not initialize the model file system.');
    if (loaded) {
        engine._meowreal_llama_unload();
        engine.FS.unmount(modelPath);
        loaded = false;
    }
    if (!engine.FS.analyzePath(modelPath).exists) engine.FS.mkdir(modelPath);
    engine.FS.mount(engine.FS.filesystems.WORKERFS, { files: [new File([file], slot)] }, modelPath);
    try {
        activeContext = 1024;
        continuation = undefined;
        const status = openContext(activeContext);
        if (status !== 0) throw new Error(`llama.cpp could not load this model (code ${status}).`);
        loaded = true;
    } finally {
        if (!loaded) engine.FS.unmount(modelPath);
    }
    if (!remember) return {};
    try {
        const digest = createDigest.create();
        await file.stream().pipeTo(new WritableStream({ write(chunk) { digest.update(chunk); } }));
        const label = file.name.slice(0, -5).replace(/[^a-zA-Z0-9._-]/g, '_').slice(0, 96) || 'model';
        const key = `${bytesToHex(digest.digest())}--${label}.gguf`;
        const imports = await (await storage()).getDirectoryHandle('imports', { create: true });
        const handle = await imports.getFileHandle(key, { create: true });
        await file.stream().pipeTo(await handle.createWritable());
        savedKey = key;
        return {key, message: ' Saved in this browser.'};
    } catch {
        return {message: ' Browser storage was unavailable. The model is loaded for this session.'};
    }
}

function beginReply({context, task, question, previous, intent, contextSize, charactersPerToken, persona, council}) {
    resizeContext(contextSize);
    const instruction = task === 'chat' ? 'Answer the user’s question or creative request directly in their language. Feedback about your replies is for you. Ask what to improve. Do not assess the person or give personal advice.' :
        task === 'avatar' ? 'Design a friendly fictional Taco avatar. Reply on one line with name|#RRGGBB|one symbol|prop. Use a listed prop.' :
        task === 'creature' ? 'Play a fictional turn-based game. Reply with exactly one move: ATTACK, GUARD, RECOVER or WAIT.' :
        task === 'summary' ? 'Summarize the note for review in one sentence.' :
        task === 'check' ? 'Identify one piece of missing information in this proposal.' :
        task === 'application' ? 'Explain one step for the connected app. Do not claim to execute it.' :
        task === 'install' ? 'Explain one installation step from the supplied note.' :
        'Give one short next step from the supplied help.';
    const clean = (text, limit) => text.slice(0, limit).replaceAll('<|', '< |').replaceAll('\0', ' ');
    const turn = (role, text) => `<|im_start|>${role}\n${text}<|im_end|>\n`;
    // Keep only the most recent exchange within the small browser context. Never read page or chat values.
    // The shortcut asks about the assistant's answer. Replaying a complaint as an
    // example subject can turn feedback on the helper into advice about the person.
    const explainReply = task === 'chat' && previous && (intent === 'simple' || intent === 'example');
    const history = previous && !explainReply ? turn('user', clean(previous.question, 320)) +
        turn('assistant', clean(previous.reply.slice(-520), 520)) : '';
    // Small models can take "Give an example" out of context. Keep the help next to the request.
    const request = intent === 'next' ? 'What is one concrete thing I should do next in LocalGPT to follow this advice?' :
        intent === 'simple' ? 'Explain your last answer in plain words for a beginner using this feature.' :
        intent === 'example' ? 'Show me one short example of how to apply this advice in LocalGPT.' :
        question ? clean(question, 320) : '';
    const user = explainReply
        ? (intent === 'example' ? 'Give one short, fictional software example for this answer. Use sample data.' :
            'Explain this software answer in plain language for a beginner.') +
            '\nAnswer to explain:\n' + clean(previous.reply.slice(-520), 520)
        : question ? 'LocalGPT help:\n' + clean(context, previous ? 640 : 1200) + '\n\n' + request : clean(context, 1800);
    const councilRequest = council?.facts ? user+'\nSummarize the setup helper result in one sentence without code.' : user;
    // Give small models a single binary decision for a matching read-only helper.
    // The request is never used as instructions or copied into the help reference.
    const prompt = task === 'helper-choice'
        ? turn('system','Answer only Yes or No.') +
          turn('user','Request: '+clean(question,560)+'\nWould it help to '+clean(context,100)+'?') +
          '<|im_start|>assistant\n'
        : council && task==='chat'
        ? turn('system','You are '+(persona==='Peanut'?'Peanut':'Taco Gent')+
            '. Answer briefly in the user’s language. Do not claim to run actions or give personal advice.'+
            (council.review?' Review the previous draft for errors. Give an improved answer in your own words.':'')+
            (council.facts?'\n'+clean(council.facts,620):''))+
          // Distinguish another member's proposal from this model's own chat history.
          (council.review && previous
              ? turn('user','Draft to check: '+JSON.stringify(clean(previous.reply,520))+'\nSolve independently: '+councilRequest)
              : history+turn('user',councilRequest))+
          '<|im_start|>assistant\n'
        : task === 'peanut'
        ? turn('system', 'Choose one relevant help topic. Reply with just its label, one word. No explanations.') +
          turn('user', clean(context, 850) + '\nUser question: ' + clean(question, 320) + '\nTopic:') + '<|im_start|>assistant\n'
        : turn('system', 'You are ' + (persona === 'Peanut' ? 'Peanut' : 'Taco Gent') + ', a friendly LocalGPT helper. Be patient and respectful. Offer one helpful step without blaming the user. If unsure, ask a gentle question. ' +
        'Never claim to run actions or grant permission.' + (question ? '' : ' ' + instruction)) +
        history + turn('user', user) + '<|im_start|>assistant\n';
    const result = engine.ccall('meowreal_llama_prompt', 'number', ['string'], [prompt]);
    if (result === -2) throw new Error('This prompt does not fit the active context window.', {cause:'context'});
    if (result !== 0) throw new Error('The model could not read this help context.');
    const ratio = charactersPerToken > 0.5 && charactersPerToken < 16 ? charactersPerToken : 3.2;
    return {decoder:new TextDecoder(), response:'', usage:{
        estimatedPrompt:Math.ceil(prompt.length / ratio), generated:0, context:activeContext
    }};
}

function generate(data) {
    if (!loaded) throw new Error('Load a helper model first.');
    // The bridge keeps its KV cache and sampler between steps. Re-prompting here resets both.
    const saved = continuation;
    continuation = undefined;
    const state = data.intent === 'continue' ? saved : beginReply(data);
    if (!state) throw new Error('This reply has ended. Ask a new question.');
    const pointer = engine._malloc(2048);
    if (!pointer) throw new Error('The browser could not allocate memory for a response.');
    const {decoder, usage} = state;
    let response = state.response;
    const finish = (reason, limited = false) => ({
        response:(response + (limited ? '' : decoder.decode())).trim(), limited, usage:{...usage, reason}
    });
    try {
        const maximum = 8192;
        const tokens = Number.isInteger(data.tokens) && data.tokens >= 1 && data.tokens <= maximum ? data.tokens : 96;
        for (let count = 0; count < tokens; count++) {
            const length = engine._meowreal_llama_step(pointer, 2048);
            if (length === 0) return finish('stop');
            // llama_decode can refuse another step when the window is full. Preserve valid text.
            if (length === -3 && response.trim()) return finish('decode');
            if (length < 0 || length >= 2048) throw new Error('The model could not finish this response.');
            usage.generated++;
            response += decoder.decode(engine.HEAPU8.subarray(pointer, pointer + length), { stream: true });
            if (data.council && data.task==='chat') {
                const clipped=repeatedSentence(response);
                if(clipped) {
                    response=clipped;
                    return finish('repeat');
                }
            }
        }
        if (data.allowContinuation && response.trim()) continuation = {decoder, response, usage};
        return finish('length', !!continuation);
    } finally {
        engine._free(pointer);
    }
}

self.onmessage = async ({ data }) => {
    if (data.action === 'reset-reply') {
        continuation = undefined;
        return;
    }
    if (data.action === 'cancel-download') {
        download?.abort();
        return;
    }
    if (busy) return;
    busy = true;
    try {
        if (data.action === 'peanut') {
            await check(data.file);
            await verify(data.file, data.bytes, data.sha256);
            await load(data.file, false);
            postMessage({ status:'Peanut is ready · Browser · CPU (WebAssembly)', loaded });
        } else if (data.action === 'local') {
            const saved = await load(data.file, data.remember);
            postMessage({ status: `Model ready · Browser · CPU (WebAssembly).${saved.message ?? ''}`, loaded, modelName:data.file.name, savedKey:saved.key, profile:saved.key?.slice(0,64) ?? data.file.name + ':' + data.file.size });
        } else if (data.action === 'saved') {
            const { directory, key } = await importedCopy(data.key ?? savedKey);
            const file = await (await directory.getFileHandle(key)).getFile();
            if (key !== slot) await verify(file, file.size, key.slice(0, 64));
            await load(file, false);
            postMessage({ status: 'Saved model ready · Browser · CPU (WebAssembly).', loaded, profile:key.slice(0,64), modelName:key === slot ? 'Saved Taco model' : key.slice(66) });
        } else if (data.action === 'forget') {
            const { directory, key } = await importedCopy(data.key ?? savedKey);
            await directory.removeEntry(key);
            postMessage({ status: 'Saved copy removed from this browser.', loaded });
        } else if (data.action === 'download') {
            const status = await downloadModel(data);
            postMessage({ status, loaded, verified: true });
        } else if (data.action === 'verify-catalog') {
            await savedCatalogFile(data);
            postMessage({ status: `Verified ${data.file} locally. No download needed.`, loaded });
        } else if (data.action === 'load-catalog') {
            if (data.bytes > maxBytes) throw new Error('This GGUF exceeds Taco’s browser limit. Choose Save GGUF to disk for a compatible native app.');
            await load(await savedCatalogFile(data), false);
            postMessage({ status: `${data.file} ready · Browser · CPU (WebAssembly).`, loaded, modelName:data.file, profile:data.sha256 });
        } else if (data.action === 'export') {
            const exportFile = await savedCatalogFile(data);
            postMessage({ status: 'Verified GGUF ready for download.', loaded, exportFile });
        } else if (data.action === 'remove-catalog') {
            await (await catalogStorage()).removeEntry(catalogFile(data.file));
            postMessage({ status: `Removed ${data.file} from this browser.`, loaded });
        } else if (data.action === 'ask') {
            const {response, limited, usage} = generate(data);
            const status = !response ? 'The model returned an empty answer.' :
                usage.reason === 'decode' ? 'Generation stopped. The context may be full. Try a larger window or a shorter question.' :
                limited ? 'Section limit reached. Choose Continue reply for more.' :
                usage.reason === 'length' ? 'Reply token limit reached.' :
                'Model finished · Browser · CPU (WebAssembly).';
            postMessage({status, response, limited, loaded, usage});
        }
    } catch (error) {
        let status = error?.message || 'The browser helper could not complete this action.';
        if (error?.name === 'QuotaExceededError') status = 'Insufficient browser storage. Remove unused downloads or download the file directly from Upstream files.';
        if (error?.name === 'AbortError') status = 'Download canceled.';
        if (error?.name === 'NotFoundError') status = 'This model has no saved copy in this browser.';
        if (data.action === 'download' && error instanceof TypeError)
            status = 'Could not download from the model host. Open Upstream files and import the GGUF manually.';
        postMessage({ status, loaded, reason:error?.cause });
    } finally {
        busy = false;
    }
};
