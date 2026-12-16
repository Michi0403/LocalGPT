// javascript-diagnostics: guarded
// Only fixed component identifiers cross the help boundary. Never collect selection, form or chat text.
const source = document.getElementById('companion-catalog');
const root = document.documentElement;
const controls = '#peanut, .companion-logo, input, textarea, select, [contenteditable], [role=textbox], [role=slider], .monaco-editor, .cm-editor, canvas';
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

// A future browser-local provider can resolve the same keys without access to the page contents.
function seededProvider(template) {
    const rows = new Map(Array.from(template.content.querySelectorAll('span'), entry => [
        entry.dataset.component + '/' + entry.dataset.reaction,
        {title:entry.dataset.title, message:entry.textContent, guide:entry.dataset.guide}
    ]));
    return (component, reaction = 'help') => rows.get(component + '/' + reaction) ?? rows.get('help/help');
}

function topic(target) {
    for (const [selector, name] of topics) if (target.closest(selector)) return name;
    const link = target.closest('a.welcome-card, a.first-run-quickstart, a.localgpt-navigation-button, [data-testid=main-navigation] a');
    if (link?.origin === location.origin) return link.pathname.slice(1) || 'home';
    return location.pathname.slice(1) || 'home';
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
    const panel = document.createElement('aside');
    panel.id = 'peanut';
    panel.hidden = true;
    panel.setAttribute('aria-label', 'LocalGPT companion');
    panel.innerHTML = `<div class="peanut-bubble">
        <div class="peanut-bar">
          <button type="button" id="peanut-replay">Replay</button>
          <button type="button" class="peanut-voice" aria-label="Companion voice"></button>
          <button type="button" id="touch-scratch" aria-label="Scratch paw"></button>
          <button type="button" id="peanut-close" aria-label="Close companion">×</button>
        </div>
        <div role="status" aria-atomic="true"><strong id="peanut-task"></strong><p id="peanut-tip"></p></div>
        <div class="peanut-links"><a target="_blank" rel="noopener noreferrer">Open guide ↗</a>
        <button type="button">PublisherStudio</button></div>
    </div>`;
    document.body.append(panel);
    const mascot = new Image();
    mascot.alt = '';
    mascot.src = 'images/TacosLogos.svg';
    const voice = createPeanut({mascot});
    const guide = panel.querySelector('a');
    const paw = panel.querySelector('#touch-scratch');
    const publisher = panel.querySelector('.peanut-links button');
    function show(key, y, speak = true, reaction = 'help') {
        const answer = explain(key, reaction);
        if (!answer) return;
        const path = guides.get(answer.guide);
        guide.hidden = !path;
        if (path) guide.href = 'https://localgptbymichi0403.legendarymichi.eu' + path;
        else guide.removeAttribute('href');
        publisher.hidden = key === 'publisher';
        voice.show({model:'LocalGPT'}, {description:answer.title}, answer.message, y, speak);
    }
    publisher.addEventListener('click', () => show('publisher', 0));
    document.addEventListener('click', event => {
        if (event.target.closest('.companion-logo')) show(topic(document.body), 0);
    });
    document.addEventListener('keydown', event => {
        if (event.key !== 'F1' || event.altKey || event.ctrlKey || event.metaKey || event.repeat ||
            (event.target.closest(controls) && !event.target.closest('.companion-logo'))) return;
        event.preventDefault();
        show(topic(event.target), event.target.getBoundingClientRect().top);
    });

    const contrast = matchMedia('(forced-colors: active)');
    let enabled = read('paw') === 'on';
    let effects;
    function updatePaw() {
        const active = enabled && !contrast.matches;
        root.toggleAttribute('data-companion-paw', active);
        paw.disabled = contrast.matches;
        paw.setAttribute('aria-pressed', String(active));
        paw.textContent = active ? 'Paw on' : 'Paw off';
        if (active) effects ??= import(new URL(source.dataset.effects, document.baseURI).href).catch(() => null);
    }
    paw.addEventListener('click', () => {
        enabled = !enabled;
        save('paw', enabled ? 'on' : 'off');
        updatePaw();
    });
    contrast.addEventListener('change', updatePaw);
    updatePaw();
    installScratch(show, () => effects);

    if (location.pathname === '/' && !read('welcomed')) {
        // Wait for the interactive UI. Browsers require a gesture for voice, so offer Replay first.
        const ready = () => {
            if (!document.querySelector('.page[data-testid="main-layout"]') ||
                document.getElementById('interactive-startup-overlay')?.getClientRects().length) return;
            observer.disconnect();
            save('welcomed','yes');
            if (panel.hidden) show('home', 0, false, 'welcome');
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
