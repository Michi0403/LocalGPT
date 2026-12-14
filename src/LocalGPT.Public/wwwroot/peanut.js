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

export function createPeanut() {
    const panel = document.getElementById('peanut');
    // Keep both pieces together above the scrolling results and sticky column headers.
    document.body.append(panel);
    const replay = document.getElementById('peanut-replay');
    let currentCues = [], hovering = false, reading = false;
    const face = document.querySelector('.hero .mascot').cloneNode(true);
    face.setAttribute('class','peanut-face');
    panel.prepend(face);
    const task = document.getElementById('peanut-task');
    const message = document.getElementById('peanut-tip');
    const switches = document.querySelectorAll('.peanut-voice');
    let enabled = true, audio, bus, timer, frame, highlighted, session = 0;
    try { enabled = localStorage.getItem('product-voice') !== 'off'; } catch { /* Tab only. */ }

    function stopVoice() {
        reading = false;
        ++session;
        cancelAnimationFrame(frame);
        highlighted?.classList.remove('spoken');
        highlighted = null;
        panel.classList.remove('talking', 'accent', 'voicing');
        bus?.disconnect();
        bus = null;
    }
    function updateVoice() {
        for (const button of switches) {
            button.setAttribute('aria-pressed', String(enabled));
            button.textContent = enabled ? 'Voice on' : 'Voice off';
        }
    }
    // Request audio directly from the gesture. WebKit can interrupt a running context
    // when the phone changes apps and may need a fresh tap to resume it.
    async function resumeVoice() {
        const Context = window.AudioContext || window.webkitAudioContext;
        if (!enabled || !Context) return false;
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
        const ready = await resumeVoice();
        if (session !== id) return;
        try {
            if (ready) {
                bus = audio.createGain();
                bus.gain.value = .055;
                bus.connect(audio.destination);
                start = audio.currentTime + .04;
                for (const cue of cues) vowel(cue.pitch, start + cue.start);
            }
        } catch {
            if (session !== id) return;
            bus?.disconnect();
            bus = null;
            start = undefined;
        }
        replay.textContent = enabled && start === undefined ? 'Retry sound' : 'Replay';
        const silentStart = performance.now();
        let index = -1;
        panel.classList.add('talking');
        function advance(now) {
            if (id !== session) return;
            if (start !== undefined && audio.state !== 'running') {
                bus?.disconnect();
                start = undefined;
                replay.textContent = 'Retry sound';
            }
            const elapsed = start === undefined ? (now - silentStart) / 1000 : audio.currentTime - start;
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
    document.getElementById('peanut-close').addEventListener('click', dismiss);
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
        if (panel.hidden || reading || hovering || panel.querySelector(':focus-visible')) return;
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
    function show(row, field, text, y, speak) {
        hold();
        stopVoice();
        replay.textContent = 'Replay';
        task.textContent = row.model + ' · ' + row.platform + ' · ' + field.description;
        currentCues = wordCues(text);
        // Keep the entire sentence available to assistive technology even before playback.
        const words = document.createDocumentFragment();
        for (const cue of currentCues) {
            if (words.childNodes.length) words.append(' ');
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
