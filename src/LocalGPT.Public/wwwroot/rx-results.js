const status = document.getElementById('rx-calibration-status');
const formatNumber = new Intl.NumberFormat('en-US');
const outcomeDisplay = {
    firstTryPasses: ['First-try pass', 'direct'],
    retryPasses: ['Retry pass', 'retry'],
    formatFailures: ['Format failure', 'miss'],
    wrongAnswers: ['Wrong answer', 'miss'],
    ungraded: ['Ungraded', 'unknown']
};
const scoreColumns = ['firstTryPasses', 'retryPasses', 'retryCalls', 'formatFailures', 'wrongAnswers', 'ungraded'];

function cell(tag, text, scope) {
    const element = document.createElement(tag);
    element.textContent = text;
    if (scope) element.scope = scope;
    return element;
}

function render(results) {
    const { models, tasks, tokenPairs, throughUtc, installedRoutes, outcomes } = results;
    if (results.schema !== 1 || !models.length || !tasks.length || !tokenPairs.length ||
        outcomes.some(outcome => !(outcome in outcomeDisplay))) {
        throw new Error('Unsupported RX calibration results');
    }

    const modelBody = document.getElementById('rx-model-scores');
    const select = document.getElementById('rx-task-model');
    const search = document.getElementById('rx-task-search');
    const taskCount = document.getElementById('rx-task-count');
    const taskTable = document.getElementById('rx-task-scores');
    const taskBody = taskTable.tBodies[0];
    for (const model of models) {
        const row = modelBody.insertRow();
        const modelHeading = cell('th', model.name, 'row');
        const provenance = document.createElement('small');
        provenance.textContent = model.historicalNameOn.length
            ? 'Historical name on ' + model.historicalNameOn.join(' and ')
            : 'RX-only model name';
        modelHeading.append(provenance);
        row.append(modelHeading);
        for (const key of scoreColumns) row.append(cell('td', formatNumber.format(model[key])));
        row.append(cell('td', model.medianSeconds.toFixed(3) + ' / ' + model.p95Seconds.toFixed(3) + ' s'));
        row.append(cell('td', model.sampledAllocation.replace('; sampled contexts ', ' · context samples ')));
        select.add(new Option(model.name, model.name));
    }

    for (const [context, output] of tokenPairs) {
        taskTable.tHead.rows[0].append(cell('th',
            formatNumber.format(context) + ' / ' + formatNumber.format(output), 'col'));
    }

    function showTasks() {
        const model = models.find(item => item.name === select.value);
        const query = search.value.trim().toLowerCase();
        const rows = document.createDocumentFragment();
        let visible = 0;
        tasks.forEach(({ name, role }, index) => {
            if (!`${name} ${role}`.toLowerCase().includes(query)) return;
            const row = document.createElement('tr');
            const heading = cell('th', name, 'row');
            const roleText = document.createElement('small');
            roleText.textContent = role;
            heading.append(roleText);
            row.append(heading);
            for (const code of model.taskOutcomes[index]) {
                const [label, css] = outcomeDisplay[outcomes[Number(code)]];
                const result = cell('td', label);
                result.className = css;
                row.append(result);
            }
            rows.append(row);
            visible++;
        });
        taskBody.replaceChildren(rows);
        taskCount.textContent = `${visible} of ${tasks.length} tasks for ${model.name}`;
    }

    select.addEventListener('change', showTasks);
    search.addEventListener('input', showTasks);
    showTasks();
    const positions = models.length * tasks.length * tokenPairs.length;
    const passes = models.reduce((total, model) => total + model.firstTryPasses, 0);
    status.textContent = `${models.length} of ${installedRoutes} installed routes complete · ${formatNumber.format(positions)} final positions · ${formatNumber.format(passes)} first-try passes · through ${throughUtc.slice(0, 10)} UTC`;
    document.getElementById('rx-calibration-tables').hidden = false;
}

try {
    const response = await fetch('/rx-nuts-calibration.json');
    if (!response.ok) throw new Error('RX calibration download failed');
    render(await response.json());
} catch {
    status.textContent = 'The RX table could not load. Download the results JSON or try again later.';
}
