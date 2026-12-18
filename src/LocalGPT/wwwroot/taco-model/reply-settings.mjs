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
    const noComparison = box.querySelector('[data-agent-unmeasured]');
    const families = Array.from(budget.querySelectorAll('[data-agent-family]'));
    const suggestion = box.querySelector('[data-agent-suggestion]');
    const fit = box.querySelector('[data-agent-fit]');
    let next;
    function supports(size, count) {
        return contexts.some(button => contextOf(button) === size) &&
            sections.some(button => tokensOf(button) === count) && count <= size;
    }
    function apply(size, count) {
        if (busy || !supports(size, count)) return;
        contextSize = size;
        tokens = count;
        recommend();
        save();
    }
    for (const preset of budget.querySelectorAll('[data-nuts-context]')) {
        const size = Number(preset.dataset.nutsContext);
        const count = Number(preset.dataset.nutsTokens);
        preset.hidden = !supports(size, count);
        preset.addEventListener('click', () => apply(size, count), {signal});
    }
    function compare(id) {
        noComparison.hidden = false;
        for (const family of families) {
            family.hidden = !family.dataset.agentFamily.split(' ').includes(id);
            if (!family.hidden) noComparison.hidden = true;
        }
    }
    function recommend(usage) {
        next = undefined;
        fit.hidden = true;
        suggestion.textContent = '';
        if (!usage || usage.reason === 'stop') return;
        const margin = Number(budget.dataset.margin);
        const reserve = Number.isSafeInteger(margin) && margin >= 0 ? margin : 512;
        const larger = sections.map(tokensOf).find(n => n > Math.max(usage.generated, tokens));
        const count = usage.reason === 'length' && !short() && larger ? larger : tokens;
        const size = contexts.map(contextOf).find(n => n >= contextSize &&
            (usage.reason !== 'decode' || n > usage.context) && n >= usage.estimatedPrompt + count + reserve);
        if (short()) {
            suggestion.textContent = 'Short replies is on. Turn it off for longer answers.';
        } else if (size && (size > contextSize || count > tokens)) {
            next = {size, count};
            suggestion.textContent = 'Try ' + size + ' context and ' + count +
                ' reply tokens on the next question. Includes an estimated prompt and ' + reserve + ' tokens of headroom.';
            fit.hidden = false;
        } else {
            suggestion.textContent = 'Ask for one checkable step at a time. Review the result before combining steps.';
        }
    }
    fit.addEventListener('click', () => { if (next) apply(next.size, next.count); }, {signal});
    function refresh() {
        fit.disabled = busy;
        for (const preset of budget.querySelectorAll('[data-nuts-context]')) preset.disabled = busy;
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
        apply(contextOf(button), Math.min(tokens, contextOf(button)));
    }, {signal});
    for (const button of sections) button.addEventListener('click', () => {
        apply(contextSize, tokensOf(button));
    }, {signal});
    function select(id) {
        key = profileKey(id);
        profile = readProfile(budget, id, 256);
        compare(id);
        recommend();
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
    return {request, select, refresh, disable, recommend};
}
