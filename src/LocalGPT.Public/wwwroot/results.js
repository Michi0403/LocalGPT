const get = id => document.getElementById(id);
function tag(name, text, style) {
    const element = document.createElement(name);
    if (text !== undefined) element.textContent = text;
    if (style) element.className = style;
    return element;
}

// Exact deployment names matter. Other tags containing "lora" or "all57" may have unrelated weights.
const archive = {
    query: 'all57',
    title: 'all57 · Why are there two rows?',
    model: 'Llama 19K',
    explanation: 'The all57 tag links two versions of one archived Llama test model with about 19,000 parameters. The base has no adapter. The second version includes a small update called a LoRA adapter (rank 4), trained on three examples. Merging it left all 21 weight tensors unchanged.',
    result: 'The tokenizer had only four special tokens and no ordinary words. Ollama returned a server error for both exports. Each ! means there was no answer to grade, so this test tells us nothing about a training gain.',
    evidence: '10d3759350f592005bf65eb3a0b2db9c2e674bfa/maintenance/validation/VALIDATION-20261206-NUTS-INSTALLED.md'
};
const router = {
    query: 'codex-nuts-rtx-20261210',
    title: 'Qwen2.5 · Routing experiment',
    model: 'Qwen2.5 0.5B Instruct',
    explanation: 'The base is Qwen2.5 0.5B Instruct without an adapter. The second version includes a LoRA adapter trained on 160 synthetic examples of choosing where to send a request. Both exports use the same Q4_K_M quantization.',
    result: 'These models returned answers. Compare the same role across the two rows. A first-try check describes the answer on that run and cannot by itself establish a training gain.',
    evidence: 'v8.8.3/maintenance/validation/VALIDATION-20261210-RTX-SERVING-AND-WORKBENCH.md#rtx-training-and-artifact-verification'
};
const variants = new Map([
    ['codex-nuts-gguf-base:all57', [archive, 'base · no adapter']],
    ['codex-nuts-gguf-lora:all57', [archive, 'merged LoRA · rank 4']],
    ['codex-nuts-rtx-20261210:base', [router, 'base · no adapter']],
    ['codex-nuts-rtx-20261210:lora', [router, 'merged routing LoRA']]
]);
export function configuration(model, host) {
    const match = host === 'RTX' && variants.get(model);
    if (!match) return {label:model};
    const [pair, kind] = match;
    return {pair, label:pair.model + ' · ' + kind};
}

// Scores contain completed, correct, correct on the first attempt, and ungraded.
// The direct runs never supply evidence for an improvement after training.
export function grade(score, planned) {
    if (!score) return ['—', 'pending', 'Pending'];
    const [done, passed, first, unknown] = score;
    if (done < planned) return ['…', 'partial', 'In progress'];
    if (unknown === done) return ['!', 'unknown', 'No cases could be graded'];
    if (unknown) return ['!', 'unknown', 'Includes ungraded cases'];
    if (first === planned) return ['✓', 'direct', 'All passed on first try'];
    if (passed === planned) return ['↻', 'retry', 'All passed with retries'];
    return passed ? ['◐', 'mixed', 'Some passed'] : ['×', 'miss', 'None passed'];
}

function countOutcomes(codes) {
    const counts = [0,0,0,0,0,0];
    for (const code of codes) {
        if (code !== '-') counts[code === '?' ? 5 : Number(code)]++;
    }
    return counts;
}

// Only a single uninterrupted measurement can earn a role grade.
export function recoveryRole(recovery, field) {
    const parts = [];
    let graded = false, uncertain = false, result;
    for (const [label, measurement] of [['Original', recovery.original], ['Recovery', recovery.continuation]]) {
        const [first, retry, format, wrong, unknown, open] =
            countOutcomes(field.cases.map(task => measurement.taskOutcomes[task.index]).join(''));
        const done = first + retry + format + wrong + unknown;
        if (!done && !open) continue;
        graded ||= done > unknown;
        uncertain ||= open > 0;
        parts.push(label + ' · ' + first + ' first try, ' + retry + ' retry passes, ' + format +
            ' format failures, ' + wrong + ' wrong, ' + unknown + ' ungraded, ' + open + ' uncertain.');
        result = grade([done, first + retry, first, unknown], field.planned);
    }
    const [symbol, style] = uncertain ? ['?', 'unknown'] : parts.length > 1 ? ['◧', 'mixed'] : result;
    return {symbol, style, text:parts.join(' '), graded};
}

const mediaTypes = {
    exchange:'Adapter rollback', image:'Text to image', edit:'Image editing',
    video:'Text to video', animate:'Image to video', audio:'Text to speech', speech:'Speech recognition',
    blue:'Blue pixels', motion:'Matching video frames', errors:'Word errors'
};

const reports = {
    exchange:'LEARNING-EXCHANGE.md#exchange', blue:'GRAFT-EDIT-TASK.md',
    motion:'GRAFT-MOTION.md', errors:'GRAFT-WHISPER-RELOAD.md'
};
function mediaTerms(kind) {
    return ['audio','speech','errors'].includes(kind) ? 'audio speech' : 'diffusion diffusers';
}

// A decodable file says nothing about the answer quality or accelerator used.
export function mediaResult({kind, requests, files, verified, change}) {
    if (change) {
        const {before, after, total} = change;
        const context = {
            blue:'blue square pixels at seed 981753. Both scored zero at seed 981852. Neither preserved the line or background.',
            motion:'matching frames per clip for both video modes. No leftward steps out of eight.',
            errors:'word errors across three clips. Lower is better. The transcripts were unchanged.'
        };
        return [before + '→' + after, 'miss',
            'CPU diagnostic. Base ' + before + ', adapter ' + after + ' of ' + total + ' ' + context[kind]];
    }
    if (kind === 'exchange') return ['5/5', 'mixed',
        'CPU test model. All five renders matched the reference RGB hashes. Removing the adapters restored the original pixels.'];
    if (!requests) return ['·', 'pending', 'Installed. No matching execution receipt was found.'];
    return [files + '/' + requests, files ? 'mixed' : 'miss',
        files + (files === 1 ? ' decoded file' : ' decoded files') + ' from ' + requests + ' requests. ' +
        (requests - files) + ' failed. ' + verified + (verified === 1 ? ' file matched its saved hash.' :
        ' files matched saved hashes.') + ' Historical runs, quality and GPU use unverified.'];
}

// Use the same eligibility rule for a summary cell and its underlying model rows.
function completeScore(row, field) {
    if (row.recovery && field.cases.length) return false;
    const score = row.scores[field.index];
    return score?.[0] === field.planned && score[3] === 0;
}

export function hardwareTotals(models, field) {
    const totals = new Map();
    for (const row of models) {
        if (!completeScore(row, field)) continue;
        const total = totals.get(row.platform) ?? {passed:0, graded:0};
        total.graded++;
        if (row.scores[field.index][1] === field.planned) total.passed++;
        totals.set(row.platform, total);
    }
    return totals;
}

// Friendly titles for the short view. The complete view takes every role from the feed.
const examples = new Map([
    ['council/general', 'Answer general questions'],
    ['council/csharp-modern-host-development', 'Write C# code'],
    ['council/powershell-build-development', 'Write PowerShell scripts'],
    ['council/whisper-assistant', 'Review transcripts'],
    ['council/spreadsheet-team', 'Reason about formulas'],
    ['workbook/spreadsheet-team', 'Build a stock workbook']
]);

export async function showResults() {
    const latest = async () => {
        const response = await fetch('/results/latest', {cache:'no-cache'});
        if (!response.ok) throw Error('Council results unavailable');
        return response.json();
    };
    const snapshot = await latest().catch(async () => {
        get('download-results').href = '/council-results.json';
        return (await fetch('/council-results.json')).json();
    });
    let {schema, through, roles, models} = snapshot;
    if (schema !== 1) throw Error('Unknown score schema');
    const format = number => number.toLocaleString('en-US');
    const hardware = new Map(snapshot.hardware.map(system => [system.platform, system]));
    const tasks = snapshot.tasks.map((task, index) => ({...task, index}));
    const fields = roles.map(({key, planned}, index) => {
        const [suite, team, ...title] = key.split('/');
        const name = suite === 'workbook' ? 'Stock workbook' : team.replaceAll('-', ' ');
        const role = title.join('/');
        const label = name[0].toUpperCase() + name.slice(1);
        const description = label + ' · ' + role;
        get('capability').add(new Option(description, index));
        const cases = tasks.filter(task => task.role === index);
        const terms = [description, ...cases.map(task => task.name)].join(' ').toLowerCase();
        return {index, planned, suite, label, description, role, cases, terms, example:examples.get(suite + '/' + team)};
    });
    const search = get('find-model'), platform = get('platform'), capability = get('capability');
    const taskSearch = get('find-task'), coverage = get('coverage');
    const filters = [search, platform, capability, taskSearch, coverage];
    const buttons = new Map();
    for (const [host, system] of hardware) {
        const heading = tag('th', system.device);
        heading.scope = 'col';
        heading.append(tag('small', system.memory));
        get('case-devices').append(heading);
        platform.add(new Option(host, host));
        const button = tag('button');
        button.type = 'button';
        button.setAttribute('aria-controls', 'scores');
        button.append(tag('strong', host + ' · ' + system.device), tag('span', system.memory), tag('small'));
        button.addEventListener('click', () => {
            platform.value = platform.value === host ? '' : host;
            render();
        });
        buttons.set(host, button);
        get('hardware').append(button);
    }
    const moreCases = get('more-cases');
    let expanded = false;
    function showCasesByDevice() {
        const rows = get('case-rows');
        const featured = fields.filter(f => f.example);
        moreCases.hidden = !featured.length || featured.length === fields.length;
        moreCases.setAttribute('aria-expanded', String(expanded));
        moreCases.textContent = expanded ? 'Show common uses' : 'Show all ' + fields.length + ' roles';
        rows.replaceChildren();
        for (const field of expanded || !featured.length ? fields : featured) {
            const title = field.example ?? field.description;
            const tr = tag('tr');
            const heading = tag('th', title);
            heading.scope = 'row';
            tr.append(heading);
            const totals = hardwareTotals(models, field);
            for (const [host, system] of hardware) {
                const td = tag('td');
                tr.append(td);
                const total = totals.get(host);
                if (!total) {
                    td.textContent = '—';
                    continue;
                }
                const {passed, graded} = total;
                const button = tag('button', passed + ' / ' + graded);
                button.type = 'button';
                button.setAttribute('aria-controls', 'scores');
                button.setAttribute('aria-label', system.device + ' · ' + title + ' · ' + passed + ' of ' + graded + ' passed. Show models.');
                const bar = tag('meter');
                bar.max = graded;
                bar.value = passed;
                bar.setAttribute('aria-hidden', 'true');
                button.append(bar);
                button.addEventListener('click', () => {
                    search.value = taskSearch.value = '';
                    platform.value = host;
                    capability.value = String(field.index);
                    coverage.value = 'complete';
                    render();
                    capability.focus({preventScroll:true});
                    capability.scrollIntoView({block:'center'});
                });
                td.append(button);
            }
            rows.append(tr);
        }
    }
    moreCases.addEventListener('click', () => {
        expanded = !expanded;
        showCasesByDevice();
    });
    function summarize() {
        showCasesByDevice();
        const counters = new Map();
        let done = 0, passed = 0, unknown = 0, workbookPassed = 0, workbookDone = 0;
        for (const {platform, scores, recovery} of models) {
            const host = counters.get(platform) ?? {done:0, planned:0, original:0, recovery:0, uncertain:0};
            counters.set(platform, host);
            if (recovery) {
                for (const [key, measurement] of [['original', recovery.original], ['recovery', recovery.continuation]]) {
                    const counts = countOutcomes(measurement.taskOutcomes.join(''));
                    host.uncertain += counts.pop();
                    host[key] += counts.reduce((a,b) => a+b, 0);
                }
            }
            for (const {suite, planned, index} of fields) {
                const [total, correct, , ungraded] = scores[index] || [0,0,0,0];
                if (suite === 'workbook') {
                    workbookPassed += correct;
                    workbookDone += total;
                } else {
                    host.planned += planned;
                    host.done += total;
                    done += total;
                    passed += correct;
                    unknown += ungraded;
                }
            }
        }
        let separate = 0, uncertain = 0;
        for (const [host, counts] of counters) {
            const split = counts.original + counts.recovery;
            separate += split;
            uncertain += counts.uncertain;
            buttons.get(host).lastElementChild.textContent =
                format(counts.done + split) + ' of ' + format(counts.planned) + ' NUTS cases finished' +
                (split || counts.uncertain ? ' · ' + format(counts.done) + ' uninterrupted · ' +
                    format(counts.original) + ' before interruption · ' + format(counts.recovery) +
                    ' on recovery · ' + format(counts.uncertain) + ' uncertain' : '');
        }
        get('snapshot').textContent = new Set(models.map(row => row.model)).size + ' NUTS models · ' + models.length +
            ' configurations · ' + format(done + separate) + ' NUTS cases finished · ' +
            (separate || uncertain ? format(separate) + ' from interrupted runs count toward coverage only · ' +
                format(uncertain) + ' uncertain and excluded · ' : '') +
            format(passed) + ' passed of ' + format(done - unknown) + ' graded · ' + format(unknown) + ' ungraded · ' +
            'Stock workbook ' + workbookPassed + ' passed of ' + workbookDone + ' finished · NUTS snapshot ' +
            new Date(through).toISOString().slice(0,16).replace('T',' ') + ' UTC';
    }
    summarize();
    const media = snapshot.media ?? [];
    const mediaFields = Object.entries(mediaTypes).filter(([kind]) => media.some(m => m.kind === kind))
        .map(([kind, role], i) => {
            const index = fields.length + i;
            const label = reports[kind] ? 'CPU test' : 'Media';
            const description = label + ' · ' + role;
            capability.add(new Option(description, index));
            const terms = (description + ' ' + mediaTerms(kind)).toLowerCase();
            return {index, kind, suite:'media', label, role, description, terms, cases:[]};
        });

    const table = get('scores');
    const info = get('cell-info');
    const hint = info.textContent;
    const detail = get('case-detail');
    let columns, peanut;
    const sources = new WeakMap();
    function showCases(button) {
        info.textContent = button.title;
        const cell = button.closest('td');
        const row = sources.get(cell.parentElement);
        const field = columns[cell.cellIndex - 1];
        const {calibration, recovery} = row;
        detail.replaceChildren();
        if (row.media && field.kind === row.media.kind) {
            const mac = reports[field.kind] && row.platform === 'Mac';
            const source = tag('a', mac ? 'Mac test and evidence ↗' : 'Windows media evidence ↗');
            source.href = 'https://github.com/Michi0403/LocalGPT/blob/main/maintenance/validation/' +
                (mac ? 'VALIDATION-20261213-' + reports[field.kind] : 'VALIDATION-20261217-RX-MEDIA.md');
            detail.append(source);
            detail.hidden = false;
            return;
        }
        detail.hidden = !(calibration || recovery) || !field.cases.length;
        if (detail.hidden) return;
        const measurements = recovery ? [['Original', recovery.original], ['Recovery', recovery.continuation]] :
            [['All calibration tasks', calibration]];
        if (recovery) detail.append(tag('p', 'An interruption split this run. Both sets of results are excluded from calibration totals. Uncertain deliveries were never replayed.'));
        const labels = ['First try', 'Retry pass', 'Format failure', 'Wrong answer', 'Ungraded'];
        const styles = ['direct', 'retry', 'miss', 'miss', 'unknown'];
        for (const [title, measurement] of measurements) {
            const {taskOutcomes, retryCalls, medianSeconds, p95Seconds, sampledAllocation} = measurement;
            const totals = countOutcomes(taskOutcomes.join(''));
            detail.append(tag('strong', title + ' · ' + row.model + ' · ' + row.platform),
                tag('p', totals[0] + ' first try · ' + totals[1] + ' retry passes · ' + retryCalls + ' retry calls · ' +
                    totals[2] + ' format failures · ' + totals[3] + ' wrong answers · ' + totals[4] + ' ungraded' +
                    (totals[5] ? ' · ' + totals[5] + ' uncertain' : '')),
                tag('p', 'Median ' + medianSeconds + ' s · P95 ' + p95Seconds + ' s · ' + sampledAllocation));
        }
        for (const task of field.cases) {
            const list = tag('ul');
            for (const [i, {context, output}] of snapshot.settings.entries()) {
                const [title, measurement] = measurements.find(([,m]) => m.taskOutcomes[task.index][i] !== '-');
                const code = measurement.taskOutcomes[task.index][i];
                const item = tag('li', context + '/' + output);
                item.append(tag('strong', (recovery ? title + ' · ' : '') +
                    (code === '?' ? 'Delivery uncertain' : labels[code]), code === '?' ? 'unknown' : styles[code]));
                list.append(item);
            }
            detail.append(tag('strong', task.name + ' · requested context/output'), list);
        }
    }
    const note = tag('aside');
    note.id = 'pair-info';
    note.tabIndex = -1;
    note.hidden = true;
    table.parentElement.before(note);
    function compareButton(pair, text) {
        const button = tag('button', text, 'jump');
        button.type = 'button';
        button.setAttribute('aria-controls', 'pair-info scores');
        button.addEventListener('click', event => {
            event.stopPropagation();
            search.value = pair?.query ?? '';
            coverage.value = '';
            if (pair) platform.value = '';
            render();
            const target = pair ? note : search;
            target.focus({preventScroll:true});
            target.scrollIntoView({block:'center', behavior:'instant'});
        });
        return button;
    }
    function describePair(pair) {
        note.hidden = !pair;
        note.replaceChildren();
        if (!pair) return;
        const source = tag('a', 'View the original test record ↗');
        source.href = 'https://github.com/Michi0403/LocalGPT/blob/' + pair.evidence;
        const actions = tag('div', undefined, 'actions');
        actions.append(compareButton(pair === archive ? router : archive, pair === archive ?
            'Compare the working Qwen2.5 pair' : 'See the archived all57 pair'),
            compareButton(null, 'Clear model filter'), source);
        note.append(tag('strong', pair.title), tag('p', pair.explanation), tag('p', pair.result), actions);
    }
    function render() {
        peanut?.dismiss();
        for (const [host, button] of buttons)
            button.setAttribute('aria-pressed', String(platform.value === host));
        detail.hidden = true;
        detail.replaceChildren();
        const query = search.value.trim().toLowerCase();
        const term = taskSearch.value.trim().toLowerCase();
        const matches = f => (!capability.value || f.index === Number(capability.value)) && f.terms.includes(term);
        columns = coverage.value === 'media' ? [] : fields.filter(matches);
        const rows = [];
        for (const row of models) {
            const {model, platform:host, scores, calibration, recovery} = row;
            if (!columns.length) break;
            const {label, pair} = configuration(model, host);
            if (platform.value && host !== platform.value) continue;
            if (!model.toLowerCase().includes(query) && !label.toLowerCase().includes(query)) continue;
            let passed = 0, graded = 0, finished = 0, pending = false, applicable = 0;
            const separate = new Map();
            for (const field of columns) {
                const {index, planned, suite} = field;
                if (suite === 'workbook' && !scores[index]) continue;
                applicable++;
                if (recovery && field.cases.length) {
                    separate.set(index, recoveryRole(recovery, field));
                    continue;
                }
                const [total, correct, , unknown] = scores[index] || [0,0,0,0];
                finished += total;
                if (correct === planned) passed++;
                graded += total - unknown;
                if (total < planned) pending = true;
            }
            if ((coverage.value === 'complete' && !columns.some(field => completeScore(row, field))) ||
                (coverage.value === 'passed' && !passed) ||
                (coverage.value === 'graded' && !graded && ![...separate.values()].some(s => s.graded)) ||
                (coverage.value === 'pending' && !pending)) continue;
            rows.push({model, host, scores, passed, graded, finished, applicable, label, pair, calibration, recovery, separate});
        }
        rows.sort((a,b) => b.passed - a.passed || b.graded - a.graded || a.model.localeCompare(b.model));
        if (!coverage.value || coverage.value === 'media') {
            const visible = mediaFields.filter(matches);
            const entries = media.filter(m => (!platform.value || platform.value === m.platform) &&
                (m.model.toLowerCase().includes(query) || mediaTerms(m.kind).split(' ').includes(query)) &&
                visible.some(f => f.kind === m.kind));
            if (!rows.length) columns = [];
            columns.push(...visible.filter(f => entries.some(m => m.kind === f.kind)));
            for (const entry of entries) {
                rows.push({model:entry.model, host:entry.platform, label:entry.model, media:entry,
                    scores:[], separate:new Map()});
            }
        }
        const pairShown = rows[0]?.pair;
        describePair(pairShown && rows.every(row => row.pair === pairShown) ? pairShown : null);
        const header = tag('thead'), body = tag('tbody');
        const head = header.insertRow();
        for (const field of [{label:'Model', role:'Platform · results'}, ...columns]) {
            const th = tag('th', field.label);
            th.scope = 'col';
            th.append(tag('small', field.role));
            head.append(th);
        }
        for (const {model, host, scores, passed, graded, finished, applicable, label, pair, calibration, recovery, separate, media} of rows) {
            const row = body.insertRow();
            sources.set(row, {model, platform:host, scores, label, pair, calibration, recovery, media});
            const name = tag('th', label);
            name.scope = 'row';
            if (pair) name.append(tag('small', model));
            const ungraded = finished > 0 && !graded;
            const status = media ? mediaTypes[media.kind] + ' · ' + (reports[media.kind] ? 'CPU' :
                media.requests ? media.files + '/' + media.requests + ' files' : 'Installed only') :
                !applicable ? 'Not tested' : separate.size ? 'Original and recovery shown separately' : !finished ? 'Pending' :
                ungraded ? (pair === archive ? 'Server error · ungraded' : 'Ungraded') : passed + '/' + applicable;
            const system = hardware.get(host);
            name.append(tag('small', host + ' · ' + system.device + ' · ' + status, ungraded ? 'unknown' : ''));
            name.append(tag('small', system.memory));
            if (pair && (rows.length === 1 || note.hidden))
                name.append(compareButton(pair, pair === archive ? 'Explain all57' : 'Compare pair'));
            row.append(name);
            for (const {index, planned, description, suite, kind} of columns) {
                const untested = (media || kind) ? media?.kind !== kind : suite === 'workbook' && !scores[index];
                const split = separate.get(index);
                const [symbol, style, text] = split ? [split.symbol, split.style, split.text] :
                    untested ? ['·', 'pending', 'Not tested'] : media ? mediaResult(media) : grade(scores[index], planned);
                const [done, correct, first, unknown] = scores[index] || [0,0,0,0];
                const control = tag('button', symbol, style);
                control.type = 'button';
                const reason = pair === archive && unknown && unknown === done ?
                    'Ollama returned a server error. No answer to grade' : text;
                control.title = label + ' (' + host + ' · ' + system.device + ' · ' + system.memory + ') · ' +
                    description + ' · ' + reason + (split || (media && !untested) ? '' : '.') + (untested || split || media ? '' :
                    ' ' + done + '/' + planned + ' finished, ' + first + ' first try, ' + (correct - first) +
                    ' after retry, ' + (done - correct - unknown) + ' failed, ' + unknown + ' ungraded.');
                control.setAttribute('aria-label', control.title);
                row.insertCell().append(control);
            }
        }
        table.replaceChildren(header, body);
        table.parentElement.scrollTo(0,0);
        info.textContent = hint;
        get('showing').textContent = rows.length ? rows.length + (rows.length === 1 ? ' configuration · ' : ' configurations · ') +
            columns.length + (columns.length === 1 ? ' column' : ' columns') : 'No matches. Try resetting the filters.';
    }
    table.addEventListener('click', event => {
        // A wrapped model name can make the cell taller than the symbol button in WebKit.
        const score = event.target.closest('td')?.querySelector('button');
        if (score) showCases(score);
    });
    get('reset').addEventListener('click', () => {
        filters.forEach(input => input.value = '');
        render();
    });
    filters.forEach(input => input.addEventListener('input', render));
    const params = new URLSearchParams(location.search);
    const requested = params.get('pair');
    const initial = [archive, router].find(pair => pair.query === requested);
    if (initial) search.value = initial.query;
    else if (params.get('coverage') === 'media') coverage.value = 'media';
    get('show-media').addEventListener('click', event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        event.preventDefault();
        filters.forEach(input => input.value = '');
        coverage.value = 'media';
        render();
        coverage.focus();
    });
    render();
    get('matrix').hidden = false;
    showWorkbookComparison(models, fields.find(field => field.suite === 'workbook'));
    // Keep a reader's position and active comparison until they choose to reorder the grid.
    const refresh = get('refresh-results');
    let pending;
    async function checkResults() {
        if (document.hidden) return;
        try {
            const next = await latest();
            get('download-results').href = '/results/latest';
            if (next.schema === schema && Date.parse(next.through) > Date.parse(through)) {
                pending = next;
                refresh.hidden = false;
            }
        } catch { /* The displayed snapshot remains usable offline. */ }
    }
    refresh.addEventListener('click', () => {
        if (!pending) return;
        ({models, through} = pending);
        pending = null;
        refresh.hidden = true;
        info.textContent = hint;
        summarize();
        render();
        search.focus({preventScroll:true});
    });
    setInterval(checkResults, 5 * 60 * 1000);
    // Keep the filters, case counts and workbook usable if the optional mascot fails to load.
    import('./peanut.js?v=1.6.9-scratch').then(({websiteGuide, advice, suggestedField}) => {
        peanut = websiteGuide();
        function explain(cell, y, speak) {
            const row = sources.get(cell?.parentElement);
            if (!row || !columns.length) return;
            const field = cell.cellIndex ? columns[cell.cellIndex - 1] : row.media ?
                columns.find(f => f.kind === row.media.kind) : suggestedField(row, columns.filter(f => !f.kind));
            const button = cell.parentElement.cells[columns.indexOf(field) + 1].querySelector('button');
            showCases(button);
            const score = row.scores[field.index];
            const unavailable = row.pair === archive && score?.[3] && score[3] === score[0];
            const message = row.media || field.kind ? (row.media?.kind === field.kind ?
                mediaResult(row.media)[2] : 'No result for this model and capability.') :
                field.suite === 'workbook' && !score ?
                'This configuration has no stock workbook result. Its NUTS scores are separate.' : row.recovery && field.cases.length ?
                'An interruption split this run. ' + recoveryRole(row.recovery, field).text : unavailable ?
                'The all57 test model and its merged LoRA both hit a server error. No answer could be graded. Compare the Qwen2.5 pair to see a working example.' :
                advice(models, row, field);
            peanut.show({...row, model:row.label}, field, message, y, speak);
        }
        // A tap generates a trusted click even on WebKit versions where click has no pointerType.
        // A real scratch may generate a second click on release. Speak only once per gesture.
        let touchTap = false;
        table.addEventListener('pointerdown', event => {
            touchTap = event.isPrimary && event.pointerType === 'touch';
        }, {passive:true});
        table.addEventListener('pointercancel', () => { touchTap = false; });
        table.addEventListener('paw-scratch', event => {
            touchTap = false;
            explain(event.target, event.detail.y, true);
        });
        table.addEventListener('click', event => {
            const tapped = touchTap;
            touchTap = false;
            if (tapped && event.detail !== 0)
                explain(event.target.closest('tbody td, tbody th'), event.clientY, true);
            else if (event.detail === 0 && event.target.matches('button'))
                explain(event.target.closest('td'), event.target.getBoundingClientRect().top, false);
        });
        get('matrix').classList.add('has-peanut');
    }).catch(() => { get('cell-info').textContent = 'Peanut is unavailable. Select a score for the case counts.'; });
    // Let the browser finish anchoring the original layout before aligning the expanded grid.
    function openSharedGrid() {
        if (location.hash !== '#rx-calibration') return;
        history.replaceState(history.state, '', '#models');
        get('models').scrollIntoView({behavior: 'instant', block: 'start'});
    }
    window.addEventListener('hashchange', openSharedGrid);
    openSharedGrid();
    const anchor = location.hash;
    if (anchor === '#training' || anchor === '#workbook-example' || anchor === '#models') {
        await document.fonts.ready;
        requestAnimationFrame(() => requestAnimationFrame(() => {
            if (location.hash === anchor) get(anchor.slice(1))?.scrollIntoView({behavior: 'instant', block: 'start'});
        }));
    }
}

function showWorkbookComparison(models, workbook) {
    const pair = get('stock-pair');
    if (!pair || !workbook) return;
    const choices = models.filter(row => row.scores[workbook.index]?.[0] === workbook.planned);
    if (!choices.length) return;
    for (const select of pair.querySelectorAll('select')) {
        const output = select.nextElementSibling;
        for (const [index, row] of choices.entries()) {
            const selected = row.platform === 'Mac' && row.model === select.dataset.model;
            const {label, pair} = configuration(row.model, row.platform);
            select.add(new Option(label + (pair ? ' · ' + row.model : '') + ' · ' + row.platform, index, selected, selected));
        }
        function showScore() {
            const [, , first, ungraded] = choices[select.value].scores[workbook.index];
            const graded = workbook.planned - ungraded;
            output.textContent = !graded ? ungraded + ' ungraded' :
                first + ' of ' + graded + ' passed' + (ungraded ? ' · ' + ungraded + ' ungraded' : '');
            output.className = ungraded ? 'unknown' : first === workbook.planned ? 'direct' : first ? 'mixed' : 'miss';
        }
        select.addEventListener('change', showScore);
        showScore();
    }
    pair.hidden = false;
}
