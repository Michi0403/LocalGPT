const get = id => document.getElementById(id);
function tag(name, text, style) {
    const element = document.createElement(name);
    if (text !== undefined) element.textContent = text;
    if (style) element.className = style;
    return element;
}

// Scores contain completed, correct, correct on the first attempt, and ungraded.
// The direct runs never supply evidence for an improvement after training.
export function grade(score, planned) {
    if (!score) return ['—', 'pending', 'Pending'];
    const [done, passed, first, unknown] = score;
    if (done < planned) return ['…', 'partial', 'In progress'];
    if (unknown) return ['!', 'unknown', 'Includes ungraded cases'];
    if (first === planned) return ['✓', 'direct', 'All passed on first try'];
    if (passed === planned) return ['↻', 'retry', 'All passed with retries'];
    return passed ? ['◐', 'mixed', 'Some passed'] : ['×', 'miss', 'None passed'];
}

export async function showResults() {
    const response = await fetch('/council-results.json');
    if (!response.ok) throw Error('Council results unavailable');
    const {schema, through, roles, models} = await response.json();
    if (schema !== 1) throw Error('Unknown score schema');
    const format = number => number.toLocaleString('en-US');
    const fields = roles.map(({key, planned}, index) => {
        const [suite, team, ...title] = key.split('/');
        const name = suite === 'workbook' ? 'Stock workbook' : team.replaceAll('-', ' ');
        const role = title.join('/');
        const label = name[0].toUpperCase() + name.slice(1);
        const description = label + ' · ' + role;
        get('capability').add(new Option(description, index));
        return {index, planned, suite, label, description, role};
    });
    const totals = fields.reduce((result, {suite, planned, index}) => {
        const entry = result[suite] ??= {done:0, planned:0, passed:0};
        entry.planned += planned * models.length;
        for (const {scores} of models) {
            entry.done += scores[index]?.[0] ?? 0;
            entry.passed += scores[index]?.[1] ?? 0;
        }
        return result;
    }, {});
    const {council, workbook} = totals;
    get('snapshot').textContent = new Set(models.map(row => row.model)).size + ' models · ' + models.length +
        ' configurations · ' + format(council.done) + ' of ' + format(council.planned) +
        ' NUTS cases finished (' + format(council.passed) + ' passed) · Stock workbook ' +
        workbook.passed + ' passed of ' + workbook.done + ' finished · Snapshot ' +
        new Date(through).toISOString().slice(0,16).replace('T',' ') + ' UTC';

    const table = get('scores');
    const info = get('cell-info');
    const hint = info.textContent;
    const search = get('find-model'), platform = get('platform'), capability = get('capability'), coverage = get('coverage');
    const filters = [search, platform, capability, coverage];
    let columns, peanut;
    const sources = new WeakMap();
    function render() {
        peanut?.dismiss();
        const query = search.value.trim().toLowerCase();
        columns = fields.filter(f => !capability.value || f.index === Number(capability.value));
        const rows = [];
        for (const {model, platform:host, scores} of models) {
            if (!model.toLowerCase().includes(query) || (platform.value && host !== platform.value)) continue;
            let passed = 0, graded = 0, pending = false;
            for (const {index, planned} of columns) {
                const [total, correct, , unknown] = scores[index] || [0,0,0,0];
                if (correct === planned) passed++;
                graded += total - unknown;
                if (total < planned) pending = true;
            }
            if ((coverage.value === 'passed' && !passed) || (coverage.value === 'graded' && !graded) ||
                (coverage.value === 'pending' && !pending)) continue;
            rows.push({model, host, scores, passed, graded});
        }
        rows.sort((a,b) => b.passed - a.passed || b.graded - a.graded || a.model.localeCompare(b.model));
        const header = tag('thead'), body = tag('tbody');
        const head = header.insertRow();
        for (const field of [{label:'Model', role:'Platform · roles passed'}, ...columns]) {
            const th = tag('th', field.label);
            th.scope = 'col';
            th.append(tag('small', field.role));
            head.append(th);
        }
        for (const {model, host, scores, passed} of rows) {
            const row = body.insertRow();
            sources.set(row, {model, platform:host, scores});
            const name = tag('th', model);
            name.scope = 'row';
            name.append(tag('small', host + ' · ' + passed + '/' + columns.length));
            row.append(name);
            for (const {index, planned, description} of columns) {
                const [symbol, style, text] = grade(scores[index], planned);
                const [done, correct, first, unknown] = scores[index] || [0,0,0,0];
                const control = tag('button', symbol, style);
                control.type = 'button';
                control.title = model + ' (' + host + ') · ' + description + ' · ' + text + '. ' +
                    done + '/' + planned + ' finished, ' + first + ' first try, ' + (correct - first) +
                    ' after retry, ' + (done - correct - unknown) + ' failed, ' + unknown + ' ungraded.';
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
        if (event.target.matches('button')) info.textContent = event.target.title;
    });
    get('reset').addEventListener('click', () => {
        filters.forEach(input => input.value = '');
        render();
    });
    filters.forEach(input => input.addEventListener('input', render));
    render();
    get('matrix').hidden = false;
    showWorkbookComparison(models, fields.find(field => field.suite === 'workbook'));
    // Keep the filters, case counts and workbook usable if the optional mascot fails to load.
    import('./peanut.js?v=1.4.10').then(({createPeanut, advice, suggestedField}) => {
        peanut = createPeanut();
        function explain(cell, y, speak) {
            const row = sources.get(cell?.parentElement);
            if (!row || !columns.length) return;
            const field = cell.cellIndex ? columns[cell.cellIndex - 1] : suggestedField(row, columns);
            const button = cell.parentElement.cells[columns.indexOf(field) + 1].querySelector('button');
            info.textContent = button.title;
            peanut.show(row, field, advice(models, row, field), y, speak);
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
    const anchor = location.hash;
    if (anchor === '#training' || anchor === '#workbook-example') {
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
            select.add(new Option(row.model + ' · ' + row.platform, index, selected, selected));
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
