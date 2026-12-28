// javascript-diagnostics: guarded
// Help stays in the page. Read semantic labels and declared symbols, never editor values or selections.
const source = document.getElementById('companion-catalog');
const root = document.documentElement;
const controls = '#peanut, .companion-logo, #touch-scratch, input, textarea, select, [contenteditable], [role=textbox], [role=slider], .monaco-editor, .cm-editor, canvas';
const topics = [
    ['.mcp-picker, [aria-labelledby=client-heading], .ChatMcpOptions', 'mcp'],
    ['.training-browser, .learning-exchange-fields, .LearningExchangePanel', 'training'],
    ['.provider-model-panel, .install-provider-model-grid, .first-run-profile', 'model'],
    ['.themeswitcher-container, [aria-label=Themes]', 'theme'],
    ['.human-inbox-launcher, .human-inbox-panel', 'approval'],
    ['.global-ascii-terminal-launcher, .ChatGameConsole', 'terminal'],
    ['#remote-knowledge', 'knowledge'],
    ['.chat-configuration-workbench, [data-testid=chat-quick-configuration-bar]', 'configuration'],
    ['.database-workbench-stage .knowledge-panel', 'database'],
    ['.database-workbench-stage', 'sql'],
    ['.first-run-status-card', 'install']
];
const guides = new Map([
    ...['getting-started','learning-exchange','chat-and-council','mcp-clients','projects-and-workspaces',
        'code-generation-and-dxfunctions','embedded-and-games','documentation'].map(name => [name, '/docs/guide/' + name + '.html']),
    ['publisher','/publisherstudio/features#together'], ['features','/features']
]);

// Section IDs in the bundled guide. External links always use a known published guide.
const chapters = new Map([
    ...['compose','provider','council','hardware','presets','memory','architecture','voice','sessions','feedback']
        .map(name => [name, 'chat-and-council']),
    ['sandbox','code-generation-and-dxfunctions'], ['approval','code-generation-and-dxfunctions'],
    ['files','projects-and-workspaces'], ['benchmark','learning-exchange'],
    ['terminal','embedded-and-games'], ['tools','mcp-clients']
]);
const setupChapters = new Map([
    ...['start','machine','ollama','models','runtime'].map(name => [name,'getting-started']),
    ['benchmark','chat-and-council'], ['training','learning-exchange'], ['exchange','learning-exchange'],
    ['access','mcp-clients']
]);
const setupSections = new Map([
    ...['guide','providers','remote','mcp','tls','toolchains','local-ai','languages','layout','log']
        .map(name => [name,'setup-'+name]),
    ['mcp-clients','mcp']
]);

// DxAIChat supplies these controls at runtime. Use its existing accessibility hooks, never button text.
const chatControls = [
    ['.localgpt-live-send-button','live-send'],
    ['.localgpt-send-button, [class*="send-button"], [class*="submit-button"]','send'],
    ['.localgpt-upload-button, [class*="upload-button"], [class*="attach-button"]','attach'],
    ['.localgpt-prompt-suggestion','suggest'],
    ['.localgpt-native-copy-always-visible','copy'],
    ['[class*="stop-button"], [class*="cancel-button"]','stop-response'],
    ['.localgpt-chat-composer','compose']
];

// A future browser-local provider can resolve the same keys without access to the page contents.
function seededProvider(template) {
    const rows = new Map(Array.from(template.content.querySelectorAll('span'), entry => [
        entry.dataset.component + '/' + entry.dataset.reaction,
        {title:entry.dataset.title, message:entry.textContent, guide:entry.dataset.guide}
    ]));
    return (component, reaction = 'help') => rows.get(component + '/' + reaction) ?? rows.get(component + '/help');
}

function topic(target) {
    if (target.closest('#localgpt-chat-host')) {
        for (const [selector, name] of chatControls)
            if (target.closest(selector)) return 'chat-' + name;
    }
    // The nearest control wins over its section. Some sections also appear on Install.
    const control = target.closest('[data-companion], [data-workbench-section], .chat-quick-team, .chat-quick-models, .chat-quick-performance, .chat-quick-voice, .provider-model-panel, .companion-chat-output, .companion-chat-context');
    if (control?.dataset.companion) return control.dataset.companion;
    if (control?.matches('.companion-chat-output')) return 'chat-output';
    if (control?.matches('.companion-chat-context')) return 'chat-context';
    if (control?.closest('.install-workbench') && control.dataset.workbenchSection)
        return setupSections.get(control.dataset.workbenchSection) ?? 'install';
    if (control?.closest('[data-testid=chat-configuration-ribbon]') && control.dataset.workbenchSection)
        return 'chat-' + control.dataset.workbenchSection;
    if (control?.matches('.chat-quick-team')) return 'chat-team';
    if (control?.matches('.chat-quick-models')) return 'chat-preset';
    if (control?.matches('.chat-quick-performance')) return 'chat-performance';
    if (control?.matches('.chat-quick-voice')) return 'chat-microphone';
    for (const [selector, name] of topics) if (target.closest(selector)) return name;
    const link = target.closest('a.welcome-card, a.first-run-quickstart, a.localgpt-navigation-button, [data-testid=main-navigation] a');
    // The drawer links to /Chat while the Razor route and the catalog use /chat.
    const path = link?.origin === location.origin ? link.pathname : location.pathname;
    return path.replace(/^\/+|\/+$/g, '').toLowerCase() || 'home';
}

const helpElements = '.chat-quick-team, .chat-quick-models, .chat-quick-performance, .chat-quick-voice, ' +
    '[data-companion], [data-companion-symbol], label, button, summary, a[href], ' +
    'input, textarea, select, [role=button], [role=combobox], [role=tab], [role=checkbox], ' +
    '[role=switch], [role=slider], [role=spinbutton], [data-workbench-section]';
const editorElements = 'input, textarea, select, [role=combobox], [role=checkbox], [role=switch], [role=slider], [role=spinbutton]';

function hitElement(target) {
    if (!target || target.closest('#peanut, .companion-logo, #touch-scratch')) return null;
    const hit = target.closest(helpElements);
    if (!hit?.matches(editorElements) || hit.matches('[data-companion], [data-companion-symbol]')) return hit;
    return hit.closest('label') ?? (hit instanceof HTMLInputElement ? hit.labels?.[0] : null) ?? hit;
}

function elementHelp(element, explain) {
    const key = element.dataset.companion;
    const inferred = topic(element);
    const seeded = key ? explain(key) : /^(chat|setup)-/.test(inferred) && !element.dataset.companionSymbol
        ? explain(inferred) : undefined;
    const name = element.getAttribute('aria-label') || element.querySelector(':scope > span:not([role])')?.textContent ||
        (element.matches('button, summary, [role=tab], [role=button]') ? element.textContent : '') || element.getAttribute('title');
    const title = name?.replace(/\s+/g, ' ').trim().slice(0, 140);
    const symbol = element.dataset.companionSymbol;
    const kind = element.dataset.companionKind ?? 'property';
    if (seeded) return symbol ? {...seeded, symbol} : seeded;

    const editor = element.matches(editorElements) ? element : element.querySelector(editorElements);
    let message = '';
    if (symbol && kind === 'interface') message = 'An interface declares the members an implementation must provide.';
    else if (symbol && kind === 'class') message = 'A class defines the fields and behavior for this part of the application.';
    else if (editor?.matches('input[type=checkbox], [role=checkbox], [role=switch]')) message = 'Toggle this option on or off.';
    else if (editor?.matches('select, [role=combobox]')) message = 'Open this list and choose a value for the field.';
    else if (editor?.matches('input[type=number], [role=spinbutton], [role=slider]')) message = 'Set the numeric value using the arrows or keyboard.';
    else if (editor) message = 'Enter or edit the value for this field.';
    else if (element.matches('summary')) message = 'Expand this section to see its settings, or collapse it to make room.';
    else if (element.matches('[role=tab]')) message = 'Open this panel of settings.';
    else if (element.matches('a[href]')) message = 'Follow this link to open its destination.';
    else if (element.matches('button, [role=button]')) message = 'Activate this control to perform the named action.';
    if (editor?.matches(':disabled, [aria-disabled=true]') || element.matches(':disabled, [aria-disabled=true]'))
        message += ' This control is currently unavailable.';
    if (element.dataset.companionHelp) message = element.dataset.companionHelp;
    if (message && (title || symbol)) return {title: title || symbol, message: message.trim(), symbol, displayOnly: true};
    return key || element.dataset.workbenchSection ? explain(topic(element)) : undefined;
}
function read(key) {
    try { return localStorage.getItem('LocalGPT.Peanut.' + key); }
    catch { return null; }
}
function save(key, value) {
    try { localStorage.setItem('LocalGPT.Peanut.' + key, value); }
    catch { /* The current page still works in private browsing. */ }
}

function install(createPeanut, explain) {
    const panel = document.getElementById('peanut');
    const portrait = panel.querySelector('#taco-poke');
    const voice = createPeanut({mascot: portrait});
    let defend;
    if (source.dataset.reaction) import(new URL(source.dataset.reaction, document.baseURI).href)
        .then(module => { defend = module.installTacoReaction(panel, source.dataset.toss,
            source.dataset.armory, key => show(key, 0)); })
        .catch(error => globalThis.localGptJavaScriptDiagnostics?.report('Taco reaction', error));
    // A cached layout can still carry the previous, single-link version of the bubble.
    const guide = panel.querySelector('[data-guide-link]') ?? panel.querySelector('.peanut-links a');
    const details = panel.querySelector('[data-controls-link]');
    const publisher = panel.querySelector('.peanut-links button');
    const meeting = panel.querySelector('[data-meeting-links]');
    function meetingLinks(occurrence, chat, session) {
        if (!meeting) return;
        // Only local, fixed routes. File links and report checks stay in the scheduled result.
        const valid = id => typeof id === 'string' && /^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(id) &&
            id !== '00000000-0000-0000-0000-000000000000';
        meeting.hidden = !valid(occurrence);
        for (const [name, id, path] of [
            ['result', occurrence, '/schedule?eventId='],
            ['chat', chat, '/chat?rejoinConversationId='],
            ['session', session, '/chat?rejoinCouncilRunId=']
        ]) {
            const link = meeting.querySelector('[data-meeting-' + name + ']');
            link.hidden = meeting.hidden || !valid(id);
            if (link.hidden) link.removeAttribute('href');
            else link.href = path + id;
        }
    }
    const hits = panel.querySelector('.peanut-hits');
    const modelHelper = panel.querySelector('[data-taco-model]');
    const planner = panel.querySelector('[data-taco-plan]');
    let updateModelContext, agentSpeaking = false, lastAgentReply = '';
    let modelContext = '';
    // Only the authored instructions belong in the worker. Never collect storage, pairing or editor values.
    const helperContext = () => planner?.open
        ? planner.querySelector('[data-taco-brief]')?.textContent?.trim() || modelContext
        : modelContext;
    if (planner) {
        planner.addEventListener('toggle', () => updateModelContext?.());
        new MutationObserver(records => {
            if (planner.open && records.some(record => record.target.closest?.('[data-taco-brief]') ||
                record.target.parentElement?.closest('[data-taco-brief]'))) updateModelContext?.();
        }).observe(planner, { childList: true, characterData: true, subtree: true });
    }
    modelHelper?.addEventListener('toggle', async () => {
        if (!modelHelper.open || updateModelContext || !source.dataset.modelHelper) return;
        try {
            const helper = await import(new URL(source.dataset.modelHelper, document.baseURI).href);
            updateModelContext ??= helper.attachModelHelper(modelHelper, helperContext, text => {
                if (!panel.isConnected) return;
                lastAgentReply = text ?? '';
                if (text == null) {
                    if (agentSpeaking) {
                        agentSpeaking = false;
                        const hidden = panel.hidden;
                        show('help', 0, false);
                        if (hidden) voice.dismiss();
                    }
                    return;
                }
                if (panel.hidden) return;
                agentSpeaking = true;
                meetingLinks();
                if (hits) hits.hidden = true;
                voice.show({model:'Taco Gent'}, {description:'Browser model · advice'}, text,
                    panel.classList.contains('above') ? innerHeight : 0, true, true);
            });
        } catch (error) {
            modelHelper.querySelector('[data-taco-model-status]').textContent = 'Local model controls are unavailable. Built-in help is available.';
            globalThis.localGptJavaScriptDiagnostics?.report('Taco local helper', error);
        }
    });
    function show(key, y, speak = true, reaction = 'help', answers = []) {
        const answer = answers.length > 1 ? {title: panel.dataset.multipleTitle, message: panel.dataset.multipleMessage} :
            answers[0] ?? explain(key, reaction) ?? explain('help');
        meetingLinks();
        if (!answer) return;
        const [book, section] = (answer.guide ?? '').split('#');
        const chapter = book === 'chat-controls' ? chapters.get(section) :
            book === 'setup-controls' ? setupChapters.get(section) : undefined;
        const local = book === 'setup-controls' ? source.dataset.setupGuide : source.dataset.controlsGuide;
        if (details) {
            details.hidden = !chapter || !local;
            if (details.hidden) details.removeAttribute('href');
            else details.href = local + '#' + section;
        }
        const path = guides.get(chapter ?? answer.guide);
        if (guide) {
            guide.hidden = !path;
            if (path) guide.href = 'https://localgptbymichi0403.legendarymichi.eu' + path;
            else guide.removeAttribute('href');
        }
        publisher.hidden = key === 'publisher';
        panel.dataset.cue = !speak && key.startsWith('setup-') ? 'connected' : reaction;
        if (hits) {
            hits.replaceChildren();
            hits.hidden = answers.length < 2;
            if (!hits.hidden) for (const entry of answers) {
                const row = document.createElement('div');
                const term = document.createElement('dt');
                const description = document.createElement('dd');
                term.textContent = entry.title;
                description.textContent = entry.message;
                if (entry.symbol) {
                    const code = document.createElement('code');
                    code.textContent = entry.symbol;
                    description.append(code);
                }
                row.append(term, description);
                hits.append(row);
            }
        }
        const title = answer.symbol && answer.symbol !== answer.title ? `${answer.title} · ${answer.symbol}` : answer.title;
        // Dynamic button labels, symbols and editor hints may contain user data.
        const references = (answers.length ? answers : [answer]).filter(entry => !entry.displayOnly);
        if (!references.length) references.push(explain(key) ?? explain('help'));
        modelContext = references.filter(Boolean).map(entry => `${entry.title}\n${entry.message}`).join('\n\n');
        updateModelContext?.();
        agentSpeaking = false;
        voice.show({model:'Weaponized Taco'}, {description:title}, answer.message, y, speak);
    }
    // Tie the projector to the same words Taco actually highlights, including muted playback and replay.
    // Only catalog keys enter this path. Never read project names, wiring labels or file contents.
    function explainProjection(button) {
        const scope = button.closest('[data-projector]');
        const drawing = scope?.querySelector('svg .acetate')?.ownerSVGElement;
        if (!drawing) return;
        const steps = Array.from(drawing.querySelectorAll('[data-trace-help]'), target => ({
            target, entry: explain('trace-' + target.dataset.traceHelp)
        }));
        if (!steps.length || steps.some(step => !step.entry)) return;
        const text = steps.map(step => step.entry.message).join(' ');
        const paragraph = panel.querySelector('#peanut-tip');
        const rect = drawing.getBoundingClientRect();
        show('projects', rect.top + rect.height / 2, true, 'help',
            [{...steps[0].entry, message:text, displayOnly:true}]);

        const words = Array.from(paragraph.children);
        const targets = steps.flatMap(step => (step.entry.message.match(/\S+/gu) ?? []).map(() => step.target));
        if (words.length !== targets.length || !words.length) return;
        const byWord = new Map(words.map((word, i) => [word, targets[i]]));
        let active;
        function highlight(next) {
            if (next === active) return;
            active?.removeAttribute('data-narrated');
            next?.setAttribute('data-narrated', '');
            active = next;
        }
        const sync = new MutationObserver(() => {
            const replaced = paragraph.firstElementChild !== words[0];
            const stale = !drawing.isConnected || steps.some(step => !step.target.isConnected) ||
                drawing.querySelectorAll('[data-trace-help]').length !== steps.length;
            if (replaced || stale || panel.hidden) {
                sync.disconnect();
                highlight(null);
                if (stale && !replaced && !panel.hidden) voice.dismiss();
                return;
            }
            const word = paragraph.querySelector('.spoken');
            if (word) highlight(byWord.get(word));
            else if (!panel.classList.contains('talking')) highlight(null);
        });
        sync.observe(paragraph, {childList:true, subtree:true, attributes:true, attributeFilter:['class']});
        sync.observe(panel, {attributes:true, attributeFilter:['hidden','class']});
        // Removing the projector itself when switching projects must also cancel playback.
        const page = scope.closest('.projects-page');
        sync.observe(page ?? scope, {childList:true, subtree:true});
    }
    publisher.addEventListener('click', () => show('publisher', 0));
    // Both Blazor signals and gestures use the same presentation rules. Only gestures request audio.
    function notify(cue, target, y = 0, anger = 'Automatic') {
        if (document.hidden || (!panel.hidden && target === undefined)) return;
        switch (cue) {
            case 'Greeting': show('home', 0, false, 'welcome'); break;
            case 'ProviderConnected': show('install', 0, false, 'connected'); break;
            case 'OllamaReady': show('setup-inventory', 0, false); break;
            case 'ModelInstalled': show('setup-ready', 0, false); break;
            case 'BenchmarkTeamReady': show('setup-team-ready', 0, false); break;
            case 'BenchmarkCompleted': show('setup-bench-ready', 0, false); break;
            case 'MeetingCompleted': show('meeting-ready', 0, false); break;
            case 'MeetingAttention': show('meeting-attention', 0, false); break;
            case 'Scratch':
                show(target ?? topic(document.body), y, target !== undefined);
                defend?.(target !== undefined, anger);
                break;
        }
    }
    window.localGptCompanion = Object.freeze({
        notify: (cue, anger) => notify(cue, undefined, 0, anger),
        meeting(cue, occurrence, chat, session) {
            if (document.hidden || (!panel.hidden && (!meeting || meeting.hidden))) return;
            if (cue !== 'MeetingCompleted' && cue !== 'MeetingAttention') return;
            show(cue === 'MeetingAttention' ? 'meeting-attention' : 'meeting-ready', 0, false);
            meetingLinks(occurrence, chat, session);
        }
    });
    document.addEventListener('click', event => {
        const walkthrough = event.target.closest('[data-explain-projection]');
        if (walkthrough) {
            try { explainProjection(walkthrough); }
            catch (error) { globalThis.localGptJavaScriptDiagnostics?.report('Projection help', error); }
        }
        if (event.target.closest('[data-taco-chat]') && modelHelper) {
            const agent = panel.querySelector('[data-taco-agent]');
            if (agent && !agent.hidden && lastAgentReply) {
                agentSpeaking = true;
                meetingLinks();
                if (hits) hits.hidden = true;
                voice.show({model:'Taco Gent'}, {description:'Browser model · advice'}, lastAgentReply, 0, false, true);
            } else show('help', 0, false);
            if (agent && !agent.hidden) agent.querySelector('[data-agent-question] input')?.focus();
            else {
                modelHelper.open = true;
                modelHelper.scrollIntoView({block:'nearest'});
            }
        }
        if (event.target.closest('.companion-logo')) show(topic(document.body), 0);
    });
    document.addEventListener('keydown', event => {
        if (event.key !== 'F1' || event.altKey || event.ctrlKey || event.metaKey || event.repeat ||
            event.target.closest('#peanut, [contenteditable], .monaco-editor, .cm-editor, canvas')) return;
        event.preventDefault();
        // A focused editor keeps its selection. F1 supplies the same guidance without a drag.
        const element = hitElement(event.target);
        const answer = element && elementHelp(element, explain);
        show(topic(event.target), event.target.getBoundingClientRect().top, true, 'help', answer ? [answer] : []);
    });

    const contrast = matchMedia('(forced-colors: active)');
    let enabled = read('paw') === 'on';
    let effects;
    function updatePaw() {
        const active = enabled && !contrast.matches;
        root.toggleAttribute('data-companion-paw', active);
        const paw = document.getElementById('touch-scratch');
        if (paw) {
            paw.disabled = contrast.matches;
            paw.setAttribute('aria-pressed', String(active));
        }
        if (active) effects ??= import(new URL(source.dataset.effects, document.baseURI).href).catch(() => null);
    }
    // MenuIsland mounts after the static shell and may reconnect independently.
    document.addEventListener('click', event => {
        if (!event.target.closest('#touch-scratch') || contrast.matches) return;
        enabled = !enabled;
        save('paw', enabled ? 'on' : 'off');
        updatePaw();
    });
    contrast.addEventListener('change', updatePaw);
    const menu = document.querySelector('.page[data-testid="main-layout"]');
    if (menu) {
        const observer = new MutationObserver(records => {
            if (records.some(record => Array.from(record.addedNodes).some(node =>
                node.nodeType === 1 && (node.id === 'touch-scratch' || node.querySelector('#touch-scratch')))))
                updatePaw();
        });
        observer.observe(menu, {childList:true, subtree:true});
    }
    updatePaw();
    installScratch((elements, key, y) => {
        // A single stroke can cross several nested DOM elements for the same topic.
        const answers = [...new Set([...elements].map(element => elementHelp(element, explain)).filter(Boolean))];
        show(key, y, true, 'help', answers);
        defend?.(true, 'Automatic');
    }, () => effects ??= import(new URL(source.dataset.effects, document.baseURI).href).catch(() => null));

    if (location.pathname === '/' && !read('welcomed')) {
        // Wait for the interactive UI. Browsers require a gesture for voice, so offer Replay first.
        const ready = () => {
            if (!document.querySelector('.page[data-testid="main-layout"]') ||
                document.getElementById('interactive-startup-overlay')?.getClientRects().length) return;
            observer.disconnect();
            save('welcomed','yes');
            notify('Greeting');
        };
        const observer = new MutationObserver(ready);
        observer.observe(document.body, {subtree:true, childList:true, attributes:true, attributeFilter:['class','hidden','style']});
        ready();
        setTimeout(() => observer.disconnect(), 60000);
    }
}

function installScratch(show, load) {
    let stroke, effects, suppress, fade;
    const marks = document.createElementNS('http://www.w3.org/2000/svg','svg');
    marks.setAttribute('class','companion-marks');
    marks.setAttribute('aria-hidden','true');
    document.body.append(marks);
    const audible = () => document.querySelector('#peanut .peanut-voice')?.getAttribute('aria-pressed') === 'true';
    const touchPaw = new Image();
    touchPaw.alt = '';
    touchPaw.src = 'images/paw-cursor.svg';
    touchPaw.className = 'companion-touch';
    touchPaw.hidden = true;
    document.body.append(touchPaw);
    function follow(event) {
        if (event.pointerType === 'mouse') return;
        touchPaw.style.transform = 'translate(' + (event.clientX - 6) + 'px,' + (event.clientY - 9) + 'px)';
        touchPaw.hidden = false;
    }
    function clear() { stroke = null; marks.replaceChildren(); touchPaw.hidden = true; }
    function collectHits(current, from, to) {
        const count = Math.max(1, Math.ceil(Math.hypot(to.x - from.x, to.y - from.y) / 5));
        for (let i = 1; i <= count; i++) {
            const target = document.elementFromPoint(from.x + (to.x - from.x) * i / count, from.y + (to.y - from.y) * i / count);
            const element = hitElement(target);
            if (element) current.hits.add(element);
        }
    }
    function draw() {
        if (!effects || !stroke || !stroke.started) return;
        const paths = [0,1,2].map(i => effects.kawaiiTearGeometry(stroke.points, i));
        marks.innerHTML = effects.kawaiiTearDefinitions() + effects.kawaiiTearMarks(paths);
    }
    function beginStroke(event) {
        suppress = null;
        if (!event.isPrimary || event.button !== 0 || (event.pointerType !== 'gamepad' && !root.hasAttribute('data-companion-paw')) ||
            event.target.closest(controls + ', [draggable=true], [role=scrollbar], .dxbl-grid, [role=grid]')) return;
        clearTimeout(fade);
        clear();
        marks.classList.remove('fading');
        const point = {x:event.clientX, y:event.clientY};
        follow(event);
        const element = hitElement(event.target);
        const pending = stroke = {id:event.pointerId, start:point, points:[point], key:topic(event.target), hits:new Set(element ? [element] : [])};
        load()?.then(module => {
            if (pending !== stroke || !module) return;
            effects = module;
            if (audible()) void effects.prepareKawaiiScratchSound();
            draw();
        });
    }
    function moveStroke(event) {
        if (event.pointerId !== stroke?.id) return;
        const point = {x:event.clientX, y:event.clientY};
        follow(event);
        const last = stroke.points.at(-1);
        if (Math.hypot(point.x - last.x, point.y - last.y) < 5) return;
        if (!stroke.started) {
            if (Math.hypot(point.x - stroke.start.x, point.y - stroke.start.y) < 16) return;
            stroke.started = true;
            if (audible() && effects) void effects.playKawaiiScratchSound(true);
        }
        collectHits(stroke, last, point);
        stroke.points.push(point);
        if (stroke.points.length > 100) stroke.points.shift();
        draw();
    }
    function endStroke(event) {
        if (stroke?.id !== event.pointerId) return;
        touchPaw.hidden = true;
        const completed = stroke;
        stroke = null;
        if (!completed.started) return;
        collectHits(completed, completed.points.at(-1), {x:event.clientX, y:event.clientY});
        if (event.pointerType !== 'gamepad') suppress = completed;
        setTimeout(() => { if (suppress === completed) suppress = null; }, 450);
        show(completed.hits, completed.key, event.clientY);
        marks.classList.add('fading');
        fade = setTimeout(clear, 950);
    }
    document.addEventListener('pointerdown', beginStroke, true);
    document.addEventListener('pointermove', moveStroke, {capture:true, passive:true});
    document.addEventListener('pointerup', endStroke, true);
    // Keep virtual scratches inside the companion. Never send a drag to a real button or editor.
    document.addEventListener('localgpt:controller-scratch', event => {
        try {
            const {phase,x,y} = event.detail;
            if (stroke && stroke.id !== 'gamepad') return;
            if (phase === 'cancel') { clear(); return; }
            const target = document.elementFromPoint(x,y);
            if (!target || matchMedia('(forced-colors: active)').matches) { clear(); return; }
            const point = {target, pointerId:'gamepad', pointerType:'gamepad', isPrimary:true, button:0, clientX:x, clientY:y};
            if (phase === 'start') beginStroke(point);
            if (phase === 'move') moveStroke(point);
            if (phase === 'end') endStroke(point);
        } catch (error) {
            clear();
            globalThis.localGptJavaScriptDiagnostics?.report('Companion controller scratch', error);
        }
    });
    // A scratch ending over a link or an approval button must never activate it.
    window.addEventListener('click', event => {
        if (!suppress || !event.detail) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        suppress = null;
    }, true);
    document.addEventListener('dragstart', event => {
        if (stroke && event.target.closest('a, img')) event.preventDefault();
    }, true);
    document.addEventListener('pointercancel', clear, true);
    window.addEventListener('blur', clear);
    // Touch pans produce pointercancel. A drawer or another scrolling panel can move
    // during a mouse stroke, so a scroll event is not a reason to release its click guard.
}

// Render the same non-interactive sky as DocFX and the public site, even when scratching is off.
const shell = document.querySelector('.page[data-testid="main-layout"]');
if (shell && source?.dataset.effects) {
    import(new URL(source.dataset.effects, document.baseURI).href).then(({createKawaiiSky}) => {
        if (!shell.isConnected || shell.querySelector('.localgpt-kawaii-sky')) return;
        createKawaiiSky();
        const sky = document.body.querySelector(':scope > .localgpt-kawaii-sky');
        if (sky) shell.prepend(sky);
    }).catch(error => globalThis.localGptJavaScriptDiagnostics?.report('Documentation sky', error));
}

try {
    const {createPeanut} = await import(new URL(source.dataset.voice, document.baseURI).href);
    install(createPeanut, seededProvider(source));
} catch (error) {
    globalThis.localGptJavaScriptDiagnostics?.report('LocalGPT companion initialization', error);
}
