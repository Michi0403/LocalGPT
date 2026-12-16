// javascript-diagnostics: guarded
// Only fixed component identifiers cross the help boundary. Never collect selection, form or chat text.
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
    return (component, reaction = 'help') => rows.get(component + '/' + reaction) ?? rows.get('help/help');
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
        .then(module => { defend = module.installTacoReaction(panel, source.dataset.toss); })
        .catch(error => globalThis.localGptJavaScriptDiagnostics?.report('Taco reaction', error));
    // A cached layout can still carry the previous, single-link version of the bubble.
    const guide = panel.querySelector('[data-guide-link]') ?? panel.querySelector('.peanut-links a');
    const details = panel.querySelector('[data-controls-link]');
    const publisher = panel.querySelector('.peanut-links button');
    function show(key, y, speak = true, reaction = 'help') {
        const answer = explain(key, reaction);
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
        voice.show({model:'Weaponized Taco'}, {description:answer.title}, answer.message, y, speak);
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
            case 'Scratch':
                show(target ?? topic(document.body), y, target !== undefined);
                defend?.(target !== undefined, anger);
                break;
        }
    }
    window.localGptCompanion = Object.freeze({notify: (cue, anger) => notify(cue, undefined, 0, anger)});
    document.addEventListener('click', event => {
        if (event.target.closest('.companion-logo')) show(topic(document.body), 0);
    });
    document.addEventListener('keydown', event => {
        if (event.key !== 'F1' || event.altKey || event.ctrlKey || event.metaKey || event.repeat ||
            (event.target.closest(controls) && !event.target.closest('.companion-logo, [data-companion], [data-workbench-section]'))) return;
        event.preventDefault();
        // A focused editor keeps its selection. F1 supplies the same guidance without a drag.
        show(topic(event.target), event.target.getBoundingClientRect().top);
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
    installScratch((key, y) => notify('Scratch', key, y), () => effects);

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
    function draw() {
        if (!effects || !stroke || !stroke.started) return;
        const paths = [0,1,2].map(i => effects.kawaiiTearGeometry(stroke.points, i));
        marks.innerHTML = effects.kawaiiTearDefinitions() + effects.kawaiiTearMarks(paths);
    }
    document.addEventListener('pointerdown', event => {
        suppress = null;
        if (!event.isPrimary || event.button !== 0 || !root.hasAttribute('data-companion-paw') ||
            event.target.closest(controls + ', [draggable=true], [role=scrollbar], .dxbl-grid, [role=grid]')) return;
        clearTimeout(fade);
        clear();
        marks.classList.remove('fading');
        const point = {x:event.clientX, y:event.clientY};
        follow(event);
        const pending = stroke = {id:event.pointerId, start:point, points:[point], key:topic(event.target)};
        load()?.then(module => {
            if (pending !== stroke || !module) return;
            effects = module;
            if (audible()) void effects.prepareKawaiiScratchSound();
            draw();
        });
    }, true);
    document.addEventListener('pointermove', event => {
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
        stroke.points.push(point);
        if (stroke.points.length > 100) stroke.points.shift();
        draw();
    }, {capture:true, passive:true});
    document.addEventListener('pointerup', event => {
        if (stroke?.id !== event.pointerId) return;
        touchPaw.hidden = true;
        const completed = stroke;
        stroke = null;
        if (!completed.started) return;
        suppress = completed;
        setTimeout(() => { if (suppress === completed) suppress = null; }, 450);
        show(completed.key, event.clientY);
        marks.classList.add('fading');
        fade = setTimeout(clear, 950);
    }, true);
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

try {
    const {createPeanut} = await import(new URL(source.dataset.voice, document.baseURI).href);
    install(createPeanut, seededProvider(source));
} catch (error) {
    globalThis.localGptJavaScriptDiagnostics?.report('LocalGPT companion initialization', error);
}
