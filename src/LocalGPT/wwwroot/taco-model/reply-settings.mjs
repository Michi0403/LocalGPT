// The operator's sizing policy comes from Council. The prompt never leaves this tab.
function profileKey(id) { return 'localgpt.gent.budget.v1.' + id; }

export function readProfile(budget, id, fallback = 96) {
    const ceiling = Number(budget?.dataset.maxOutput);
    const maximum = Number.isSafeInteger(ceiling) && ceiling >= 64 ? Math.min(8192, ceiling) : 256;
    const ratio = Number(budget?.dataset.charactersPerToken);
    let saved, stored = true;
    try { saved = JSON.parse(sessionStorage.getItem(profileKey(id))); }
    catch { stored = false; }
    const contextSize = [1024, 2048, 4096, 8192].includes(saved?.contextSize) ? saved.contextSize : 1024;
    const valid = [64, 128, 256, 512, 1024, 2048, 4096, 8192];
    const tokens = valid.includes(saved?.tokens) && saved.tokens <= Math.min(contextSize, maximum)
        ? saved.tokens : fallback <= maximum ? fallback : valid.filter(n => n <= maximum).at(-1);
    return {contextSize, tokens, stored, maximum, charactersPerToken:ratio > 0.5 && ratio < 16 ? ratio : 3.2};
}

export function replySettings(box, signal, short) {
    const budget = box.querySelector('[data-agent-budget]');
    const note = box.querySelector('[data-agent-sizing]');
    let profile;
    const contexts = Array.from(budget.querySelectorAll('[data-agent-context]'));
    const sections = Array.from(budget.querySelectorAll('[data-agent-tokens]'));
    let key, contextSize, tokens, busy = false, stored = true;
    const contextOf = button => Number(button.dataset.agentContext);
    const tokensOf = button => Number(button.dataset.agentTokens);
    const effective = () => short() ? Math.min(48, tokens) : tokens;
    function refresh() {
        for (const button of contexts) {
            button.disabled = busy;
            button.setAttribute('aria-pressed', String(contextOf(button) === contextSize));
        }
        for (const button of sections) {
            button.disabled = busy || tokensOf(button) > contextSize;
            button.setAttribute('aria-pressed', String(tokensOf(button) === tokens));
        }
        note.textContent = (short() ? 'Short replies is on. ' : '') + 'Up to ' + effective() +
            ' tokens per section, subject to space left in the context.' +
            (stored ? '' : ' Storage unavailable. Changes last until the model is unloaded.');
    }
    function save() {
        try {
            sessionStorage.setItem(key, JSON.stringify({contextSize, tokens}));
            stored = true;
        } catch { stored = false; }
        refresh();
    }
    for (const button of contexts) button.addEventListener('click', () => {
        contextSize = contextOf(button);
        tokens = Math.min(tokens, contextSize);
        save();
    }, {signal});
    for (const button of sections) button.addEventListener('click', () => {
        tokens = tokensOf(button);
        save();
    }, {signal});
    function select(id) {
        key = profileKey(id);
        profile = readProfile(budget, id, 256);
        ({contextSize, tokens, stored} = profile);
        refresh();
    }
    function request(personal = true, requested, windowSize) {
        const size = windowSize ?? contextSize;
        const count = requested ?? (personal ? effective() : tokens);
        if (!Number.isInteger(count) || count < 1 || count > Math.min(size, profile.maximum))
            throw RangeError('The requested output exceeds the active model budget.');
        return {contextSize:size, tokens:count, charactersPerToken:profile.charactersPerToken};
    }
    function disable(value) {
        busy = value;
        if (key) refresh();
    }
    return {request, select, refresh, disable};
}
