// A portable Council contains only role assignments to known SHA-256 identities.
// Notes, file paths, executable actions and tool permissions are never part of a recipe.
const storageKey = 'localgpt.advisers.team.v1';
const tasks = new Map([['install','Setup'], ['application','Connected app'], ['check','Review'], ['summary','Summary']]);

export function parseTeam(text) {
    if (typeof text !== 'string' || text.length > 65536) throw TypeError();
    const team = JSON.parse(text);
    if (team?.schema !== 1 || Object.keys(team).length !== 2 ||
        !team.roles || Array.isArray(team.roles) || typeof team.roles !== 'object') throw TypeError();
    const roles = {};
    for (const [task, ids] of Object.entries(team.roles)) {
        if (!tasks.has(task) || !Array.isArray(ids) || !ids.length || new Set(ids).size !== ids.length ||
            ids.some(id => typeof id !== 'string' || !/^[a-f0-9]{64}$/.test(id))) throw TypeError();
        roles[task] = ids;
    }
    return {schema:1, roles};
}

export function bindTeam(panel, disk, signal) {
    const find = name => panel.querySelector('[data-team-' + name + ']');
    const label = find('status');
    const apply = find('apply');
    const selectedTask = () => panel.querySelector('[data-adviser-task]').dataset.adviserTask;
    const rows = () => Array.from(panel.querySelectorAll('[data-choice]:not([hidden])'));
    const digest = row => row.dataset.sha256 ?? row.dataset.key?.slice(0,64);
    const options = {signal};
    let pending;
    const current = () => parseTeam(localStorage.getItem(storageKey) ?? '{"schema":1,"roles":{}}');
    function list() {
        const choices = new Map();
        for (const row of rows()) {
            const id = digest(row);
            if (id && !choices.has(id)) choices.set(id,row.querySelector('button'));
        }
        return choices;
    }
    function describe(team) {
        const choices = list();
        return Object.entries(team.roles).map(([task, ids]) => tasks.get(task) + ' · ' +
            ids.map(id => choices.get(id)?.textContent.trim() || 'unavailable ' + id.slice(0,12)).join(', '));
    }
    function refresh() {
        try {
            find('summary').replaceChildren(...describe(current()).map(line => {
                const item = document.createElement('li');
                item.textContent = line;
                return item;
            }));
        } catch { label.textContent = 'Cannot read this browser’s Council. Check site storage.'; }
    }
    function write(team) {
        const text = JSON.stringify(team);
        parseTeam(text);
        if (Object.keys(team.roles).length) localStorage.setItem(storageKey,text);
        else localStorage.removeItem(storageKey);
        refresh();
    }
    function action(name, run) {
        find(name).addEventListener('click', () => {
            try {
                const task = selectedTask();
                if (!tasks.has(task)) return;
                const proposal = pending;
                pending = undefined;
                apply.hidden = true;
                label.textContent = run(current(),task,proposal);
            } catch { label.textContent = 'Could not update the Council. Check the recipe and browser storage.'; }
        },options);
    }
    action('save', (team,task) => {
        const ids = [...new Set(rows().filter(row => row.querySelector('button').getAttribute('aria-pressed') === 'true').map(digest))];
        if (disk.files.length || !ids.length || ids.includes(undefined))
            return 'Select saved models only. Save disk models in Taco before assigning them.';
        team.roles[task] = ids;
        write(team);
        return 'Saved ' + tasks.get(task) + ' in this browser.';
    });
    action('forget', (team,task) => {
        delete team.roles[task];
        write(team);
        return 'Removed this task assignment. Model files are unchanged.';
    });
    action('load', (team,task) => {
        const choices = list();
        const ids = team.roles[task];
        if (!ids) return 'No team saved for this task. Selection unchanged.';
        if (disk.files.length) return 'Clear the disk selection before loading a saved team.';
        if (ids.some(id => !choices.has(id))) return 'A required model is unavailable. Selection unchanged.';
        for (const button of panel.querySelectorAll('[data-choice] button')) button.setAttribute('aria-pressed','false');
        for (const id of ids) choices.get(id).setAttribute('aria-pressed','true');
        return 'Selected ' + ids.length + ' for ' + tasks.get(task) + '. Review before asking.';
    });
    action('export', team => {
        if (!Object.keys(team.roles).length) return 'Save a team first.';
        const link = document.createElement('a');
        link.download = 'localgpt-browser-council.json';
        link.href = URL.createObjectURL(new Blob([JSON.stringify(team,null,2)],{type:'application/json'}));
        link.click();
        setTimeout(() => URL.revokeObjectURL(link.href), 30000);
        return 'Exported assignments without model weights.';
    });
    const picker = document.createElement('input');
    picker.type = 'file';
    picker.accept = '.json';
    action('import', () => { picker.value = ''; picker.click(); return 'Choose a Council JSON file.'; });
    picker.addEventListener('change', async () => {
        try {
            const file = picker.files[0];
            if (!file || file.size > 65536) throw TypeError();
            const proposal = parseTeam(await file.text());
            if (signal.aborted) return;
            if (!Object.keys(proposal.roles).length) throw TypeError();
            pending = proposal;
            label.textContent = 'Replace the listed roles? ' + describe(proposal).join(' · ');
            apply.hidden = false;
        } catch {
            pending = undefined;
            apply.hidden = true;
            label.textContent = 'Invalid Council file. Saved teams unchanged.';
        }
    },options);
    action('apply', (team,task,proposal) => {
        if (!proposal) return 'Choose a Council file first.';
        write({schema:1,roles:{...team.roles,...proposal.roles}});
        return 'Saved reviewed assignments. Choose Load task team when ready.';
    });
    window.addEventListener('storage', e => { if (e.key === storageKey) refresh(); }, options);
    return refresh;
}
