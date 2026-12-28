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
    let time = 0;
    return (text.match(/\S+/gu) ?? []).map(word => {
        const start = time;
        const duration = .14 + Math.min(word.length, 12) * .007;
        time += duration + (/[.!?]$/.test(word) ? .135 : /[,;:]$/.test(word) ? .055 : 0);
        return {word, start, duration, pitch: 205 + (word.length * 37) % 115};
    });
}

// A single short mono WAV lets a touch gesture start normal media playback.
// The same cues drive its syllables and the highlights. No text leaves the page.
export function voiceClip(cues) {
    const rate = 22050, last = cues.at(-1);
    const count = Math.ceil((last.start + last.duration + .1) * rate);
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
    for (const {start, pitch} of cues) {
        let phase = 0;
        const offset = Math.round(start * rate);
        for (let i = 0; i < .095 * rate; i++) {
            const t = i / rate;
            const glide = t < .025 ? .73 + 10.8 * t : 1 - 3 * (t - .025);
            phase += 2 * Math.PI * pitch * glide / rate;
            const envelope = Math.min(t / .014, (.095 - t) / .081);
            const tone = Math.sin(phase) + .42 * Math.sin(phase * 3) + .18 * Math.sin(phase * 5);
            header.setInt16(44 + (offset + i) * 2, Math.round(9600 * envelope * tone), true);
        }
    }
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
    const hostRead = panel.querySelector('[data-host-read]');
    const status = panel.querySelector('[data-speech-status]');
    let utterance, speechAbort, hostAudio, speechUrl, pendingPlay, speechTimer;
    const switches = document.querySelectorAll('.peanut-voice');
    let enabled = true, audio, bus, timer, frame, highlighted, session = 0;
    const player = navigator.maxTouchPoints > 0 || matchMedia('(any-pointer:coarse)').matches ? new Audio() : null;
    let clip;
    try { enabled = localStorage.getItem('product-voice') !== 'off'; } catch { /* Tab only. */ }

    function stopClip() {
        if (!clip) return;
        player.pause();
        player.removeAttribute('src');
        URL.revokeObjectURL(clip);
        clip = null;
    }
    function stopVoice() {
        reading = false;
        ++session;
        clearTimeout(speechTimer);
        speechAbort?.abort();
        speechAbort = null;
        pendingPlay = false;
        if (hostRead) hostRead.textContent = hostLabel;
        if (hostAudio) {
            hostAudio.onplaying = hostAudio.onerror = hostAudio.onended = null;
            hostAudio.pause();
            hostAudio.removeAttribute('src');
            hostAudio = null;
        }
        if (speechUrl) URL.revokeObjectURL(speechUrl);
        speechUrl = null;
        if (status) status.textContent = '';
        if (utterance) {
            utterance = null;
            synth.cancel();
            read.textContent = readLabel;
        }
        cancelAnimationFrame(frame);
        highlighted?.classList.remove('spoken');
        highlighted = null;
        panel.classList.remove('talking', 'accent', 'voicing');
        stopClip();
        bus?.disconnect();
        bus = null;
    }
    function updateVoice() {
        for (const button of switches) {
            button.setAttribute('aria-pressed', String(enabled));
            button.textContent = enabled ? (button.dataset.on || 'Sound on') : (button.dataset.off || 'Sound off');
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
    // Never send browser-model text away from this tab automatically. Speech and effects have separate controls.
    const readLabel = read?.textContent, hostLabel = hostRead?.textContent;
    const speechStatus = key => { if (status) status.textContent = status.dataset[key] || ''; };
    const deviceVoice = () => {
        const lang = (document.documentElement.lang || navigator.language).split('-')[0].toLowerCase();
        return synth?.getVoices().find(voice => voice.localService && voice.lang.toLowerCase().split(/[-_]/)[0] === lang);
    };
    const checkVoice = () => {
        try {
            read.hidden = !deviceVoice();
            if (!reading) speechStatus(read.hidden && !hostRead ? 'unavailable' : '');
        } catch { read.hidden = true; if (!hostRead) speechStatus('unavailable'); }
    };
    function finishReading(id, result) {
        if (id !== session) return;
        stopVoice();
        speechStatus(result);
        expire();
    }
    if (read) {
        checkVoice();
        synth?.addEventListener('voiceschanged', checkVoice);
        read.addEventListener('click', () => {
            if (utterance) { finishReading(session,''); return; }
            hold();
            stopVoice();
            const id = session;
            try {
                const voice = deviceVoice();
                if (!voice || synth.speaking || synth.pending) { finishReading(id,'unavailable'); return; }
                const request = new SpeechSynthesisUtterance(message.textContent);
                request.voice = voice;
                request.lang = voice.lang;
                request.onstart = () => {
                    if (session !== id) return;
                    clearTimeout(speechTimer);
                    speechStatus('playing');
                    panel.classList.add('talking','voicing');
                };
                request.onend = () => finishReading(id,'ended');
                request.onerror = () => finishReading(id,'failed');
                utterance = request;
                reading = true;
                read.textContent = read.dataset.stopLabel;
                speechStatus('preparing');
                speechTimer = setTimeout(() => finishReading(id,'failed'), 6000);
                synth.speak(request);
            } catch { finishReading(id,'failed'); }
        });
    }
    if (hostRead) hostRead.addEventListener('click', async event => {
        if (!event.isTrusted) return;
        if (hostAudio?.paused && pendingPlay) {
            pendingPlay = false;
            const id = session;
            try { await hostAudio.play(); }
            catch { finishReading(id,'failed'); }
            return;
        }
        if (speechAbort) { finishReading(session,''); return; }
        hold();
        stopVoice();
        const id = session;
        try {
            reading = true;
            speechAbort = new AbortController();
            speechStatus('preparing');
            hostRead.textContent = hostRead.dataset.stopLabel;
            const excerpt = message.textContent.trim();
            const response = await fetch('/api/taco/speech', {
                method:'POST', mode:'same-origin', redirect:'error', cache:'no-store', credentials:'same-origin',
                headers:{'Content-Type':'text/plain;charset=UTF-8', 'X-Taco-Voice':'read',
                    'X-Taco-Language':(document.documentElement.lang || 'en').split('-')[0].toLowerCase()},
                body:excerpt.slice(0,480), signal:speechAbort.signal
            });
            if (!response.ok || response.headers.get('Content-Type')?.split(';')[0] !== 'audio/wav') throw new Error('No speech');
            const blob = await response.blob();
            if (id !== session) return;
            speechUrl = URL.createObjectURL(blob);
            const player = hostAudio = new Audio(speechUrl);
            player.onplaying = () => {
                if (id !== session) return;
                hostRead.textContent = hostRead.dataset.stopLabel;
                speechStatus(excerpt.length > 480 ? 'short' : 'playing');
                panel.classList.add('talking','voicing');
            };
            player.onended = () => finishReading(id,'ended');
            player.onerror = () => finishReading(id,'failed');
            try { await player.play(); }
            catch (error) {
                if (id !== session) return;
                if (error.name !== 'NotAllowedError') throw error;
                pendingPlay = true;
                hostRead.textContent = hostRead.dataset.playLabel;
                speechStatus('');
            }
        } catch { finishReading(id,'failed'); }
    });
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
                bus = audio.createGain();
                bus.gain.value = .15;
                bus.connect(audio.destination);
                start = audio.currentTime + .04;
                for (const cue of cues) vowel(cue.pitch, start + cue.start);
            }
        } catch {
            if (session !== id) return;
            stopClip();
            bus?.disconnect();
            bus = null;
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
                bus?.disconnect();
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
                    panel.classList.toggle('accent', index % 2 === 0);
                }
                panel.classList.toggle('voicing', age < .098);
            }
            frame = requestAnimationFrame(advance);
        }
        frame = requestAnimationFrame(advance);
    }

    function vowel(pitch, t) {
        const voice = audio.createOscillator(), envelope = audio.createGain();
        const filter = audio.createBiquadFilter();
        voice.type = 'triangle';
        voice.frequency.setValueAtTime(pitch * .73, t);
        voice.frequency.linearRampToValueAtTime(pitch, t + .025);
        voice.frequency.exponentialRampToValueAtTime(pitch * .8, t + .085);
        filter.type = 'peaking';
        filter.frequency.value = pitch * 3;
        filter.gain.value = 12;
        envelope.gain.setValueAtTime(0, t);
        envelope.gain.linearRampToValueAtTime(1, t + .014);
        envelope.gain.linearRampToValueAtTime(0, t + .092);
        voice.connect(filter).connect(envelope).connect(bus);
        voice.start(t);
        voice.stop(t + .095);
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
        if (read) checkVoice();
        if (speak && currentCues.length) play();
        else timer = setTimeout(expire, 13500);
    }
    return {show, dismiss};
}

// Shared by the capability grid and general page hints so two voices never compete.
let siteGuide;
export function websiteGuide() {
    return siteGuide ??= createPeanut({mascot:null});
}
