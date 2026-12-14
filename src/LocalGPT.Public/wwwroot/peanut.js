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

export function createPeanut() {
    const panel = document.getElementById('peanut');
    const face = document.querySelector('.hero .mascot').cloneNode(true);
    face.setAttribute('class','peanut-face');
    panel.prepend(face);
    const task = document.getElementById('peanut-task');
    const message = document.getElementById('peanut-tip');
    const switches = document.querySelectorAll('.peanut-voice');
    let enabled = true, audio, bus, timer, talking;
    try { enabled = localStorage.getItem('product-voice') !== 'off'; } catch { /* Tab only. */ }

    function stopVoice() {
        clearTimeout(talking);
        panel.classList.remove('talking');
        bus?.disconnect();
        bus = null;
    }
    function updateVoice() {
        for (const button of switches) {
            button.setAttribute('aria-pressed', String(enabled));
            button.textContent = enabled ? 'Voice on' : 'Voice off';
        }
    }
    updateVoice();
    for (const button of switches) button.addEventListener('click', () => {
        enabled = !enabled;
        stopVoice();
        updateVoice();
        try { localStorage.setItem('product-voice', enabled ? 'on' : 'off'); } catch { /* Tab only. */ }
    });

    // One short, pitched vowel per word, generated locally after an intentional drag.
    async function chatter(text) {
        if (!enabled || !window.AudioContext) return;
        try {
            audio ??= new AudioContext();
            const output = bus = audio.createGain();
            if (audio.state === 'suspended') await audio.resume();
            if (bus !== output || audio.state !== 'running') return;
            output.gain.value = .055;
            output.connect(audio.destination);
            let t = audio.currentTime + .02;
            for (const word of text.split(/\s+/)) {
                const voice = audio.createOscillator(), envelope = audio.createGain();
                const vowel = audio.createBiquadFilter();
                voice.type = 'triangle';
                const pitch = 205 + (word.length * 37) % 115;
                voice.frequency.setValueAtTime(pitch * .73, t);
                voice.frequency.linearRampToValueAtTime(pitch, t + .025);
                voice.frequency.exponentialRampToValueAtTime(pitch * .8, t + .085);
                vowel.type = 'peaking';
                vowel.frequency.value = pitch * 3;
                vowel.gain.value = 12;
                envelope.gain.setValueAtTime(0, t);
                envelope.gain.linearRampToValueAtTime(1, t + .014);
                envelope.gain.linearRampToValueAtTime(0, t + .092);
                voice.connect(vowel).connect(envelope).connect(output);
                voice.start(t);
                voice.stop(t + .095);
                t += /[.!?]$/.test(word) ? .22 : .115;
            }
            panel.classList.add('talking');
            talking = setTimeout(stopVoice, (t - audio.currentTime) * 1000);
        } catch { stopVoice(); } // Audio policies must never prevent the text appearing.
    }
    function dismiss() {
        clearTimeout(timer);
        stopVoice();
        panel.hidden = true;
    }
    document.getElementById('peanut-close').addEventListener('click', dismiss);
    document.addEventListener('keydown', event => { if (event.key === 'Escape') dismiss(); });
    document.addEventListener('visibilitychange', () => { if (document.hidden) dismiss(); });
    panel.addEventListener('focusin', () => clearTimeout(timer));
    panel.addEventListener('pointerenter', () => clearTimeout(timer));
    function expire() {
        clearTimeout(timer);
        if (!panel.contains(document.activeElement)) timer = setTimeout(dismiss, 16000);
    }
    panel.addEventListener('pointerleave', expire);
    panel.addEventListener('focusout', () => queueMicrotask(expire));
    function show(row, field, text, y, speak) {
        stopVoice();
        task.textContent = row.model + ' · ' + row.platform + ' · ' + field.description;
        message.textContent = text;
        panel.classList.toggle('above', y > innerHeight / 2);
        panel.hidden = false;
        expire();
        if (speak) void chatter(text);
    }
    return {show, dismiss};
}
