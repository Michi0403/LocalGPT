// Only compare complete, graded runs of the exact same role. A retry isn't training.
export function advice(models, row, field) {
    const {index, planned} = field;
    const [done, passed, first, unknown] = row.scores[index] || [0,0,0,0];
    if (first === planned)
        return 'All ' + planned + ' passed on the first try! Try a harder example before training for this role.';
    let tip;
    if (done < planned)
        tip = 'Only ' + done + ' of ' + planned + ' finished. Let the remaining tests run before judging this model.';
    else if (unknown)
        tip = 'Some cases are ungraded. Check the run and retry those cases before choosing training examples.';
    else if (passed === planned)
        tip = 'A retry helped here. Save the tricky examples for practice and test again on fresh cases.';
    else if (passed)
        tip = passed + ' of ' + planned + ' passed. Train on similar examples, then retest with new ones.';
    else
        tip = 'Claws away! Give this model a few worked examples, train it, then test on fresh cases.';

    const alternatives = models.filter(other => other.model !== row.model &&
        other.scores[index]?.[0] === planned && other.scores[index][2] === planned && !other.scores[index][3]);
    const best = alternatives.find(other => other.platform === row.platform) ?? alternatives[0];
    return tip + (best ? ' Try ' + best.model + ' on ' + best.platform + '. It passed ' + planned + '/' +
        planned + ' first try.' : ' No other model has a complete first-try pass here yet.');
}

// For a name scratched without a column, prefer a measured gap over missing data.
export function suggestedField(row, columns) {
    function rank({index, planned}) {
        const [done, passed, first, unknown] = row.scores[index] || [0,0,0,0];
        if (done < planned || unknown) return 2;
        if (first === planned) return 3;
        return passed / planned;
    }
    return columns.reduce((weakest, field) => rank(field) < rank(weakest) ? field : weakest);
}

// A single score drives the voice, the word highlight and the mascot's expression.
export function wordCues(text) {
    let time = 0, beat = 0, phrase = 0, lastBurst = -Infinity;
    return (text.match(/\S+/gu) ?? []).map((word, index, words) => {
        const start = time;
        const ending = /[.!?…]["'”’)]?$/u.test(word) || index === words.length - 1;
        const question = /\?["'”’)]?$/u.test(word);
        const pause = /[,;:—]$/u.test(word);
        // Wind up, race through a few syllables, snap and then mutter. Vary
        // the break point so a long answer doesn't loop the same tune.
        const peak = 4 + phrase % 3;
        const outburst = time - lastBurst > 1.6 && (/!["'”’)]?$/u.test(word) ||
            (phrase % 3 !== 1 && !question && (beat === peak || (ending && beat >= 3 && beat < peak))));
        if (outburst) lastBurst = time;
        const fast = !ending && !pause && beat >= 2 && beat < peak;
        const accent = beat === 0 || outburst;
        const duration = outburst ? .32 + .035 * (word.length % 5) : fast ? .13 + .018 * (peak - beat)
            : .18 + Math.min(word.length, 10) * .009 + (ending ? .14 : accent ? .105 : 0);
        const pitch = (outburst ? 286 : fast ? 165 + 17 * beat : accent ? 183 : ending ? 139 : 158)
            + (word.length * 13 + beat * 7) % 37;
        time += duration + (ending ? .27 : outburst ? .19 : pause ? .15 : !beat ? .115 : fast ? 0 : .02);
        if (ending || pause || beat >= peak + 2) {
            beat = 0;
            phrase++;
        } else beat++;
        const vowel = /[ie]/iu.test(word) ? 'ee' : /[ou]/iu.test(word) ? 'oo' : 'ah';
        return {word, start, duration, pitch, accent, question, ending, vowel, outburst};
    });
}

// Speech synthesis sets pitch and rate per utterance. Keep natural clauses
// together, including their whitespace, so the device reads the exact reply.
export function speechPhrases(text) {
    const parts = [];
    let start = 0, words = 0;
    for (const match of text.matchAll(/\S+\s*/gu)) {
        const end = match.index + match[0].length;
        const punctuation = /[.!?…]["'”’)]?\s*$/u.test(match[0]);
        const pause = /[,;:—]\s*$/u.test(match[0]);
        words++;
        if (end < text.length && !punctuation && !(pause && words >= 3) && words < 9) continue;
        const chunk = text.slice(start, end);
        const emphatic = /!["'”’)]?\s*$/u.test(chunk);
        const quick = emphatic || parts.length % 3 === 1;
        parts.push({text: chunk, rate: emphatic ? 1.18 : quick ? 1.1 : .84,
            pitch: emphatic ? 1.16 : quick ? 1.04 : .87, quick});
        start = end;
        words = 0;
    }
    return parts;
}

// Desktop and touch use exactly the same voice. Bend each vowel upwards before
// the grumble, letting questions lift at the end instead of trailing down.
const sampleRate = 22050;
function voiceSamples(cues) {
    const last = cues.at(-1);
    const samples = new Float32Array(last ? Math.ceil((last.start + last.duration + .1) * sampleRate) : 0);
    const tau = 2 * Math.PI;
    for (const {start, duration, pitch, accent, question, ending, vowel, outburst} of cues) {
        const offset = Math.round(start * sampleRate);
        const length = Math.floor((duration - .035) * sampleRate);
        const scoop = accent ? .3 : vowel === 'ee' ? .08 : .16;
        const tail = question ? .33 : outburst ? -.55 : ending ? -.39 : vowel === 'ee' ? .07 : -.2;
        let phase = 0;
        for (let i = 0; i < length; i++) {
            const u = i / length, t = i / sampleRate;
            const rise = Math.min(1, u / .24), fall = Math.max(0, (u - .24) / .76);
            const bend = 1 - scoop * (1 - rise) + tail * fall + (outburst ? .16 * Math.sin(Math.PI * u) : 0);
            const growl = Math.sin(tau * (outburst ? 43 - 21 * u : 26) * t);
            phase += tau * pitch * (bend + .04 * growl) / sampleRate;
            const envelope = Math.min(1, t / .012, (1 - u) * 3.2) * (1 + .22 * growl);
            const open = rise * (1 - fall);
            const color = vowel === 'ee' ? .65 * Math.sin(phase * 2) + .38 * Math.sin(phase * 10)
                : vowel === 'oo' ? .52 * Math.sin(phase * 2) + .4 * Math.sin(phase * 4)
                : .76 * Math.sin(phase * 4) + .55 * Math.sin(phase * 6);
            const tone = Math.sin(phase) + .47 * Math.sin(phase * 3) + .31 * Math.sin(phase * .5)
                + (.5 + open) * color + (outburst ? .35 * Math.sin(phase * 1.48) : 0);
            samples[offset + i] = (accent ? .13 : .103) * envelope * tone;
        }
    }
    return samples;
}

// A single short mono WAV lets a touch gesture start normal media playback.
// The same cues drive its syllables and the highlights. No text leaves the page.
export function voiceClip(cues) {
    const samples = voiceSamples(cues);
    const rate = sampleRate, count = samples.length;
    const buffer = new ArrayBuffer(44 + count * 2);
    const header = new DataView(buffer);
    const label = (offset, text) => {
        for (let i = 0; i < text.length; i++) header.setUint8(offset + i, text.charCodeAt(i));
    };
    const word = (offset, value) => header.setUint16(offset, value, true);
    const size = (offset, value) => header.setUint32(offset, value, true);
    label(0, 'RIFF'); size(4, buffer.byteLength - 8); label(8, 'WAVEfmt ');
    size(16, 16); word(20, 1); word(22, 1); size(24, rate); size(28, rate * 2);
    word(32, 2); word(34, 16); label(36, 'data'); size(40, count * 2);
    for (let i = 0; i < count; i++)
        header.setInt16(44 + i * 2, Math.round(32767 * samples[i]), true);
    return new Blob([buffer], {type:'audio/wav'});
}

export function createPeanut({ mascot = document.querySelector('.hero .mascot') } = {}) {
    const panel = document.getElementById('peanut');
    const replay = document.getElementById('peanut-replay');
    let currentCues = [], hovering = false, reading = false;
    // The LocalGPT shell provides its own interactive portrait in Blazor.
    if (mascot && !panel.contains(mascot)) {
        // Only the website needs to escape the results table's stacking context.
        document.body.append(panel);
        const face = mascot.cloneNode(true);
        face.setAttribute('class','peanut-face');
        panel.prepend(face);
    }
    const task = document.getElementById('peanut-task');
    const message = document.getElementById('peanut-tip');
    const read = panel.querySelector('[data-taco-read]');
    const synth = read && window.speechSynthesis;
    let utterance;
    const switches = document.querySelectorAll('.peanut-voice');
    let enabled = true, audio, source, timer, frame, highlighted, session = 0;
    const player = navigator.maxTouchPoints > 0 || matchMedia('(any-pointer:coarse)').matches ? new Audio() : null;
    let clip;
    try { enabled = localStorage.getItem('product-voice') !== 'off'; } catch { /* Tab only. */ }

    function stopClip() {
        source?.stop();
        source?.disconnect();
        source = null;
        if (!clip) return;
        player.pause();
        player.removeAttribute('src');
        URL.revokeObjectURL(clip);
        clip = null;
    }
    function stopVoice() {
        reading = false;
        if (utterance) {
            utterance = null;
            synth.cancel();
            read.textContent = readLabel;
        }
        ++session;
        cancelAnimationFrame(frame);
        highlighted?.classList.remove('spoken');
        highlighted = null;
        panel.classList.remove('talking', 'accent', 'voicing');
        stopClip();
    }
    function updateVoice() {
        if (read) read.disabled = !enabled;
        for (const button of switches) {
            button.setAttribute('aria-pressed', String(enabled));
            button.textContent = enabled ? 'Voice on' : 'Voice off';
        }
    }
    // Request audio directly from the gesture. WebKit can interrupt a running context
    // when the phone changes apps and may need a fresh tap to resume it.
    async function resumeVoice() {
        const Context = window.AudioContext || window.webkitAudioContext;
        if (!enabled || player || !Context) return false;
        try {
            if (!audio || audio.state === 'closed') audio = new Context();
            if (audio.state !== 'running')
                await Promise.race([audio.resume(), new Promise(resolve => setTimeout(resolve, 750))]);
            return audio.state === 'running';
        } catch { return false; }
    }
    updateVoice();
    for (const button of switches) button.addEventListener('click', () => {
        enabled = !enabled;
        updateVoice();
        if (!panel.hidden && enabled) play();
        else if (enabled) void resumeVoice();
        else {
            stopVoice();
            replay.textContent = 'Replay';
            expire();
        }
        try { localStorage.setItem('product-voice', enabled ? 'on' : 'off'); } catch { /* Tab only. */ }
    });
    replay.addEventListener('click', play);
    // The usual Taco sound stays local. A separate gesture can request words from a device voice.
    const readLabel = read?.textContent;
    if (read) {
        const deviceVoice = () => {
            const language = (document.documentElement.lang || navigator.language).split('-')[0];
            return synth?.getVoices().find(voice => voice.localService && voice.lang.split('-')[0] === language);
        };
        const checkVoice = () => { read.hidden = !deviceVoice(); };
        checkVoice();
        synth?.addEventListener('voiceschanged', checkVoice);
        read.addEventListener('click', () => {
            if (utterance) { stopVoice(); return; }
            const voice = deviceVoice();
            if (!enabled || !voice || synth.speaking || synth.pending) return;
            stopVoice();
            const parts = speechPhrases(message.textContent);
            if (!parts.length) return;
            reading = true;
            read.textContent = read.dataset.stopLabel;
            panel.classList.add('talking', 'voicing');
            speakPart(0);

            function speakPart(index) {
                const part = parts[index];
                const request = new SpeechSynthesisUtterance(part.text);
                request.voice = voice;
                request.lang = voice.lang;
                request.rate = part.rate;
                request.pitch = part.pitch;
                panel.classList.toggle('accent', part.quick);
                request.onend = () => {
                    if (utterance !== request) return;
                    if (index + 1 < parts.length && !synth.pending) speakPart(index + 1);
                    else finish();
                };
                function finish() {
                    if (utterance !== request) return;
                    utterance = null;
                    read.textContent = readLabel;
                    stopVoice();
                    expire();
                }
                request.onerror = finish;
                utterance = request;
                try { synth.speak(request); } catch { finish(); }
            }
        });
    }
    document.addEventListener('click', event => {
        // Check the switch after its own handler has run, regardless of module load order.
        if (event.target.id === 'touch-scratch' && event.target.getAttribute('aria-pressed') === 'true')
            void resumeVoice();
    });

    function play() {
        hold();
        stopVoice();
        reading = true;
        void chatter(currentCues);
    }
    async function chatter(cues) {
        const id = session;
        let start;
        try {
            if (enabled && player) {
                clip = URL.createObjectURL(voiceClip(cues));
                player.src = clip;
                // Call play directly in the trusted gesture, before any async work.
                const started = await Promise.race([player.play().then(() => true),
                    new Promise(resolve => setTimeout(() => resolve(false), 1800))]);
                if (session !== id) return;
                if (started && !player.paused) start = 0;
                else stopClip();
            } else if (await resumeVoice()) {
                if (session !== id) return;
                const samples = voiceSamples(cues);
                const buffer = audio.createBuffer(1, samples.length, sampleRate);
                buffer.copyToChannel(samples, 0);
                source = audio.createBufferSource();
                source.buffer = buffer;
                source.connect(audio.destination);
                start = audio.currentTime + .04;
                source.start(start);
            }
        } catch {
            if (session !== id) return;
            stopClip();
            start = undefined;
        }
        if (session !== id) return;
        replay.textContent = enabled && start === undefined ? 'Retry sound' : 'Replay';
        const silentStart = performance.now();
        let index = -1;
        panel.classList.add('talking');
        function advance(now) {
            if (id !== session) return;
            if (start !== undefined && (player ? player.paused || player.error || now - silentStart > player.currentTime * 1000 + 1200
                : audio.state !== 'running')) {
                stopClip();
                start = undefined;
                replay.textContent = 'Retry sound';
            }
            const elapsed = start === undefined ? (now - silentStart) / 1000 : (player ?? audio).currentTime - start;
            while (index + 1 < cues.length && cues[index + 1].start <= elapsed) index++;
            if (index >= 0) {
                const cue = cues[index], age = elapsed - cue.start;
                if (age >= cue.duration && index === cues.length - 1) {
                    stopVoice();
                    expire();
                    return;
                }
                const current = age < cue.duration ? message.children[index] : null;
                if (highlighted !== current) {
                    highlighted?.classList.remove('spoken');
                    current?.classList.add('spoken');
                    highlighted = current;
                    panel.classList.toggle('accent', !!current && cue.accent);
                }
                panel.classList.toggle('voicing', age < cue.duration - .035);
            }
            frame = requestAnimationFrame(advance);
        }
        frame = requestAnimationFrame(advance);
    }

    function hold() {
        clearTimeout(timer);
        panel.classList.remove('fading');
    }
    function dismiss() {
        hold();
        stopVoice();
        hovering = false;
        panel.hidden = true;
    }
    const close = document.getElementById('peanut-close');
    close.addEventListener('click', dismiss);
    // Edge can omit the click on the first tap after a scratch. Consume only a completed tap
    // on the close button so it cannot activate the score underneath the dismissed bubble.
    let closeTap = false;
    close.addEventListener('touchstart', event => { closeTap = event.touches.length === 1; }, {passive:true});
    close.addEventListener('pointercancel', () => { closeTap = false; });
    close.addEventListener('touchend', event => {
        const finger = event.changedTouches[0];
        if (!closeTap || event.touches.length || !event.cancelable ||
            !close.contains(document.elementFromPoint(finger.clientX, finger.clientY))) return;
        event.preventDefault();
        dismiss();
    }, {passive:false});
    document.addEventListener('keydown', event => { if (event.key === 'Escape') dismiss(); });
    document.addEventListener('visibilitychange', () => { if (document.hidden) dismiss(); });
    panel.addEventListener('focusin', hold);
    panel.addEventListener('pointerenter', event => {
        if (event.pointerType === 'mouse' && matchMedia('(any-hover:hover)').matches) {
            hovering = true;
            hold();
        }
    });
    function expire() {
        hold();
        if (panel.hidden || reading || hovering || panel.hasAttribute('data-trick') || panel.querySelector(':focus-visible, [data-taco-dialog]:not([hidden]), [data-taco-model][open]')) return;
        timer = setTimeout(() => {
            panel.classList.add('fading');
            timer = setTimeout(dismiss, 420);
        }, 2200);
    }
    panel.addEventListener('pointerleave', () => {
        if (!hovering) return;
        hovering = false;
        expire();
    });
    panel.addEventListener('focusout', () => queueMicrotask(expire));
    panel.addEventListener('taco-start', hold);
    panel.addEventListener('taco-end', expire);
    function show(row, field, text, y, speak, keepLines = false) {
        hold();
        stopVoice();
        replay.textContent = 'Replay';
        task.textContent = [row.model, row.platform, field.description].filter(Boolean).join(' · ');
        currentCues = wordCues(text);
        // Keep the entire sentence available to assistive technology even before playback.
        const words = document.createDocumentFragment();
        const separators = keepLines ? text.trim().split(/\S+/gu) : null;
        for (const [index, cue] of currentCues.entries()) {
            if (index) words.append(separators?.[index] ?? ' ');
            const span = document.createElement('span');
            span.textContent = cue.word;
            words.append(span);
        }
        message.replaceChildren(words);
        panel.classList.toggle('above', y > innerHeight / 2);
        panel.hidden = false;
        panel.querySelector('.peanut-bubble').scrollTop = 0;
        if (speak && currentCues.length) play();
        else timer = setTimeout(expire, 13500);
    }
    return {show, dismiss};
}
