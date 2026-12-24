import {websiteGuide} from './peanut.js?v=1.6.9-scratch';

// WebKit needs the native editor to receive focus during the original tap, before any async interop.
document.addEventListener('click', event => {
    if (event.defaultPrevented || event.metaKey || event.ctrlKey || event.altKey || event.shiftKey) return;
    const trigger = event.target.closest?.('[data-open-peanut],a[href="#peanut-setup"],#peanut-setup .nut-guide > summary');
    if (!trigger) return;
    const guide = document.querySelector('#peanut-setup .nut-guide');
    const field = guide?.querySelector('.nut-ask input[type=text]');
    if (!field || (trigger.matches('summary') && guide.open)) return;
    // A native summary toggle or anchor jump after focus would hide the editor on small screens.
    event.preventDefault();
    guide.open = true;
    if (field.disabled) { guide.scrollIntoView({block:'start'}); return; }
    field.inputMode = 'text';
    field.enterKeyHint = 'send';
    field.focus({preventScroll:true});
    field.scrollIntoView({block:'center', behavior:'instant'});
}, true);

const root = document.documentElement;
const reduced = matchMedia('(prefers-reduced-motion: reduce)');
const theme = document.getElementById('theme');
const effects = document.getElementById('effects');
const cursor = document.getElementById('paw');
const contrast = matchMedia('(forced-colors: active)');
const read = key => {
    try { return localStorage.getItem('product-' + key); }
    catch { return null; }
};
let animate = read('effects') !== 'off';
// A historic 'on' was also saved by theme changes. Only an explicit play action
// may opt this browser into sky motion while the system asks for reduced motion.
let playSky = read('play-sky') === 'yes';
let pawPreference = read('paw');
let day = read('theme') === 'day';
function update(save) {
    root.dataset.theme = day ? 'day' : 'night';
    root.dataset.effects = animate && !reduced.matches && effects.dataset.unavailable !== 'true' ? 'on' : 'off';
    const showCursor = !contrast.matches && (pawPreference === 'on' || (pawPreference !== 'off' && !reduced.matches));
    root.dataset.cursor = showCursor ? 'on' : 'off';
    cursor.setAttribute('aria-pressed', String(showCursor));
    cursor.disabled = contrast.matches;
    cursor.title = contrast.matches ? 'System pointer in high contrast' : 'Turn cat paw cursor ' + (showCursor ? 'off' : 'on');
    theme.setAttribute('aria-pressed', String(day));
    const playing = animate && (!reduced.matches || playSky) && effects.dataset.unavailable !== 'true';
    root.dataset.skyPlaying = playing ? 'yes' : 'no';
    effects.setAttribute('aria-pressed', String(playing));
    effects.disabled = effects.dataset.unavailable === 'true';
    effects.title = effects.disabled ? 'Animation unavailable' : reduced.matches
        ? (playing ? 'Pause the sky' : 'Reduced motion is on. Play the sky on this site only')
        : (playing ? 'Pause animated stars, trails and scratch sounds' : 'Play animated stars, trails and scratch sounds');
    effects.setAttribute('aria-label', effects.title);
    if (save) {
        try {
            localStorage.setItem('product-theme', root.dataset.theme);
            localStorage.setItem('product-effects', animate ? 'on' : 'off');
            if (pawPreference) localStorage.setItem('product-paw', pawPreference);
        } catch { /* Continue with tab-local preferences. */ }
    }
}
theme.onclick = () => { day = !day; update(true); };
effects.onclick = () => {
    animate = root.dataset.skyPlaying !== 'yes';
    playSky = reduced.matches && animate;
    try { localStorage.setItem('product-play-sky', playSky ? 'yes' : 'no'); }
    catch { /* The control still works without persistent storage. */ }
    update(true);
};
cursor.onclick = () => { pawPreference = root.dataset.cursor === 'on' ? 'off' : 'on'; update(true); };
reduced.addEventListener('change', () => update(false));
contrast.addEventListener('change', () => update(false));
update(false);
document.querySelector('.tools').hidden = false;

if (document.getElementById('matrix')) {
    import('./results.js?v=1.6.9-scratch').then(module => module.showResults()).catch(() => {
        document.getElementById('snapshot').textContent = 'The table could not load. Download the results JSON or try again later.';
    });
}
const lessons = document.querySelectorAll('.lesson');
for (const section of lessons) {
    const lesson = section.querySelector('video');
    const chapters = [...section.querySelectorAll('.chapters button[data-start]')];
    const guide = section.querySelector('.guide');
    const mode = section.querySelector('.guide-mode');
    if (!lesson || !guide || !mode || !chapters.length) continue;
    lesson.addEventListener('play', () => {
        for (const other of lessons) {
            if (other !== section) other.querySelector('video')?.pause();
        }
    });
    const setExpanded = expanded => {
        guide.classList.toggle('following', !expanded);
        mode.setAttribute('aria-expanded', String(expanded));
        mode.textContent = expanded ? 'Follow the video' : 'Read all steps';
    };
    mode.addEventListener('click', () => {
        const expanded = mode.getAttribute('aria-expanded') !== 'true';
        if (expanded) lesson.pause();
        setExpanded(expanded);
        mode.scrollIntoView({block: 'nearest'});
    });
    for (const chapter of chapters) {
        chapter.disabled = false;
        chapter.addEventListener('click', () => {
            setExpanded(false);
            lesson.currentTime = Number(chapter.dataset.start);
            lesson.scrollIntoView({block: 'nearest'});
            lesson.play().catch(() => lesson.focus());
        });
    }
    let active;
    const showChapter = () => {
        const current = chapters.findLast(item => Number(item.dataset.start) <= lesson.currentTime);
        if (active === current) return;
        active = current;
        for (const chapter of chapters) {
            const step = document.getElementById(chapter.getAttribute('aria-controls').split(' ')[1]);
            step.classList.toggle('current', chapter === current);
            if (chapter === current) chapter.setAttribute('aria-current', 'step');
            else chapter.removeAttribute('aria-current');
        }
    };
    lesson.addEventListener('seeking', showChapter);
    lesson.addEventListener('timeupdate', showChapter);
    showChapter();
    setExpanded(false);
    mode.hidden = false;
}
const preview = document.querySelector('dialog');
if (preview?.showModal) {
    for (const link of document.querySelectorAll('.gallery a')) {
        link.addEventListener('click', event => {
            if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
            event.preventDefault();
            const image = preview.querySelector('img');
            image.src = link.href;
            image.alt = link.querySelector('img').alt;
            preview.querySelector('strong').textContent = link.closest('article').querySelector('h3').textContent;
            preview.showModal();
        });
    }
}
// Basic controls and the CSS cursor work even when Edge cannot load the optional effects module.
const sky = await import('./docfx-sky.js?v=1.6.8').catch(() => null);
if (sky) attachEffects(sky);
else {
    effects.dataset.unavailable = 'true';
    effects.disabled = true;
    update(false);
    effects.title = 'Animation unavailable';
}

function attachEffects({createKawaiiSky, makeKawaiiGalaxyPaw, kawaiiTearGeometry, kawaiiTearDefinitions, kawaiiTearMarks,
    prepareKawaiiScratchSound, playKawaiiScratchSound}) {
    createKawaiiSky();
    // Windows fonts and zoom change how many rows the navigation occupies.
    const header = document.querySelector('body > header');
    if (header && typeof ResizeObserver !== 'undefined') {
        // A deployment notice can precede the header even when its size is unchanged.
        const positionOrbit = () => {
            const bottom = header.getBoundingClientRect().bottom + window.scrollY;
            document.body.style.setProperty('--sky-orbit-top', (Math.ceil(bottom) + 9) + 'px');
        };
        const layout = new ResizeObserver(positionOrbit);
        layout.observe(header);
        layout.observe(document.body);
        window.addEventListener('load', positionOrbit, {once:true});
    }
    const overlay = document.createElement('div');
    overlay.className = 'paw-overlay';
    overlay.setAttribute('aria-hidden', 'true');
    const paw = document.createElement('div');
    paw.className = 'localgpt-cursor-paw';
    paw.innerHTML = makeKawaiiGalaxyPaw();
    // The site has a root <base>, but the gradient IDs belong to this page.
    for (const part of paw.querySelectorAll('[fill^="url(#"]')) {
        const paint = part.getAttribute('fill');
        const page = location.href.split('#')[0];
        part.setAttribute('fill', 'url("' + page + paint.slice(4, -1) + '")');
    }
    paw.hidden = true;
    const trails = document.createElement('div');
    // Every live stroke shares the same DocFX gradient IDs, including while earlier marks fade.
    const paints = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    paints.setAttribute('width', '0');
    paints.setAttribute('height', '0');
    paints.innerHTML = kawaiiTearDefinitions();
    overlay.append(trails, paw, paints);
    document.body.append(overlay);
    let drawing;
    let lastTrail = -Infinity;
    let waitingForPointer = false;
    let touchMode = matchMedia('(pointer:coarse) and (hover:none)').matches;
    const hasFinePointer = matchMedia('(any-pointer:fine)');
    let dockTimer;
    function hidePaw() {
        clearTimeout(dockTimer);
        delete root.dataset.paw;
        paw.hidden = true;
        trails.replaceChildren();
    }
    // Keep the tap target clear while there is no finger on screen.
    function restPaw() {
        hidePaw();
        if (!touchMode || root.dataset.cursor !== 'on' || preview?.open || document.hidden) return;
        paw.style.removeProperty('left');
        paw.style.removeProperty('top');
        root.dataset.paw = 'rest';
        paw.hidden = false;
    }
    restPaw();
    function overScrollbar(event) {
        if (event.clientX >= root.clientWidth || event.clientY >= root.clientHeight) return true;
        // Native grid scrollbars belong to the scroll container, outside its client area.
        const panel = event.target;
        if (!panel.matches('.scroll')) return false;
        const bounds = panel.getBoundingClientRect();
        const x = event.clientX - bounds.left - panel.clientLeft;
        const y = event.clientY - bounds.top - panel.clientTop;
        return x < 0 || y < 0 || x >= panel.clientWidth || y >= panel.clientHeight;
    }
    function follow(event) {
        if (!event.isPrimary && event.pointerType !== 'mouse') return;
        if (root.dataset.cursor !== 'on') return;
        // After scrolling, WebKit can synthesize mouse hover at the last tap coordinate.
        if (touchMode && event.pointerType === 'mouse' && !hasFinePointer.matches && event.type !== 'pointerdown') return;
        if (waitingForPointer && (event.type === 'pointerover' ||
            (event.type === 'pointermove' && overScrollbar(event)))) return;
        waitingForPointer = false;
        clearTimeout(dockTimer);
        touchMode = event.pointerType === 'touch';
        if (preview?.open || overScrollbar(event) ||
            event.target.closest('input,textarea,select,video,[contenteditable=true]')) {
            hidePaw();
            return;
        }
        if (paw.hidden || root.dataset.paw !== event.pointerType) {
            paw.hidden = false;
            // Only replace the native pointer when the SVG and its stylesheet are actually visible.
            const layer = getComputedStyle(overlay);
            const bounds = paw.querySelector('svg')?.getBoundingClientRect();
            if (layer.position !== 'fixed' || layer.visibility !== 'visible' ||
                !bounds?.width || !bounds.height || getComputedStyle(paw).visibility !== 'visible') {
                hidePaw();
                return;
            }
            root.dataset.paw = event.pointerType;
        }
        paw.style.left = event.clientX + 'px';
        paw.style.top = event.clientY + 'px';
        if (root.dataset.effects !== 'on' || event.pointerType === 'touch' || event.timeStamp - lastTrail < 95) return;
        lastTrail = event.timeStamp;
        const mark = document.createElement('span');
        mark.className = 'localgpt-paw-trail';
        mark.textContent = Math.random() < .75 ? '🐾' : 'ฅ^•ﻌ•^ฅ';
        mark.style.left = paw.style.left;
        mark.style.top = paw.style.top;
        mark.style.setProperty('--localgpt-trail-rotate', Math.round(Math.random() * 34 - 17) + 'deg');
        if (trails.childElementCount >= 12) trails.firstElementChild.remove();
        trails.append(mark);
        setTimeout(() => mark.remove(), 1180);
    }
    document.documentElement.addEventListener('pointerleave', event => {
        if (!touchMode && event.pointerType !== 'touch' && !waitingForPointer) hidePaw();
    });
    document.addEventListener('pointerover', follow, {passive:true});
    cursor.addEventListener('click', restPaw);
    contrast.addEventListener('change', restPaw);
    preview?.addEventListener('beforetoggle', hidePaw);
    preview?.addEventListener('close', restPaw);
    effects.addEventListener('click', restPaw);
    reduced.addEventListener('change', restPaw);
    window.addEventListener('focus', restPaw);
    document.addEventListener('visibilitychange', restPaw);
    const table = document.getElementById('scores');
    const touch = document.getElementById('touch-scratch');
    touch?.addEventListener('click', () => {
        const enabled = table.classList.toggle('finger-scratch');
        touch.setAttribute('aria-pressed', String(enabled));
        touch.textContent = enabled ? 'Return to scrolling' : 'Free scratching';
        if (enabled && root.dataset.effects === 'on') void prepareKawaiiScratchSound();
    });
    const cell = target => target?.closest('#scores tbody td, #scores tbody th');
    function sound(stroke) {
        if (root.dataset.effects !== 'on' || document.hidden) return;
        const now = performance.now();
        if (now - stroke.lastSound < 230) return;
        void playKawaiiScratchSound(stroke.points.length > 1);
        stroke.lastSound = now;
    }
    function paint(stroke) {
        const claws = [0, 1, 2].map(i => kawaiiTearGeometry(stroke.points, i));
        stroke.svg.innerHTML = kawaiiTearMarks(claws);
    }
    function extend(event) {
        if (drawing?.id !== event.pointerId) return;
        const {points} = drawing;
        const {x,y} = points.at(-1);
        if (Math.hypot(event.clientX - x, event.clientY - y) < 5) return;
        points.push({x:event.clientX, y:event.clientY});
        if (points.length > 200) points.splice(1,1);
        // A normal touch may still become a pan. Wait for pointerup unless scrolling is explicitly disabled.
        if (event.pointerType !== 'touch' || drawing.freehand) sound(drawing);
        if (drawing.frame) return;
        const stroke = drawing;
        stroke.frame = requestAnimationFrame(() => {
            stroke.frame = 0;
            paint(stroke);
        });
    }
    // Only curated hints are spoken. Never read a form, a chat message or a visitor's filenames.
    const guidance = [
        ['#downloads', 'Downloads', 'Choose your system and chip first. On a Mac, check About This Mac for Apple Silicon or Intel. Use the checksum beside the download to check the file.'],
        ['#docs', 'Documentation', 'Open the web handbook for step-by-step help, or keep the downloadable edition for offline use.'],
        ['#changes,#news', 'Release history', 'Match the version shown in your app with the changelog to see which fixes you already have.'],
        ['#taco-models', 'Browser models', 'Start with a small download. In LocalGPT open Taco, choose the saved model, and load it. Removing browser storage also removes saved weights.'],
        ['localgpt-peanut,.nut-guide', 'Setup plans', 'Tell me the job and how much memory you have. Check the suggested models before saving a plan. The browser does not run installation commands.'],
        ['#learn-dotnet,.lesson', 'Learning workflow', 'Compare both answers with the same prompt. Read the source passages and check the final build before trusting the recommendation.'],
        ['#media-results,#training-results,#training,#learning-results,.evidence', 'Training evidence', 'Compare the same model, task and hardware before and after training. A successful retry alone is not proof of learning.'],
        ['#models,#workbook-example', 'Council capabilities', 'Scratch a specific result to compare models for that role. A blank cell means we still need evidence.'],
        ['.guide,.lesson,.guide-step,.walkthrough', 'Walkthrough', 'Pause the recording at a step or choose Read all steps to follow the whole workflow at your own pace.'],
        ['header,nav', 'Page controls', 'Use the sun to change contrast, the sparkle to control motion, and the paw to change the pointer. Hold Shift while dragging to select text.'],
        ['footer', 'Contact and source', 'Open Impressum for contact information or use the GitHub link to browse the source.'],
        ['.hero,.intro', 'Getting started', 'Start with Downloads for the app. Open Features to follow a worked example, or Documentation for the complete guide.']
    ];
    function explain(element, y) {
        const match = guidance.find(([selector]) => element.closest(selector));
        const fallback = location.pathname === '/impressum'
            ? ['Contact', 'This page identifies the project operator and gives you a contact address. Please remove private information from support logs.']
            : location.pathname.includes('features')
            ? ['Feature examples', 'Use the illustrated steps and clips to repeat this example in your own project. Pause the video to inspect each setting.']
            : ['Page help', 'Scratch a heading, model or example for a hint. Use the navigation to reach Downloads, Features and Documentation.'];
        const [title, help] = match ? match.slice(1) : fallback;
        websiteGuide().show({model:title}, {description:''}, help, y, true);
    }
    function cancelStroke() {
        if (!drawing) return;
        cancelAnimationFrame(drawing.frame);
        drawing.svg.remove();
        drawing = null;
    }
    document.addEventListener('pointerdown', event => {
        follow(event);
        if (!event.isPrimary || event.button !== 0 || event.shiftKey || event.defaultPrevented || overScrollbar(event)) return;
        const start = cell(event.target);
        if (!start && (root.dataset.cursor !== 'on' && root.dataset.effects !== 'on' ||
            event.target.closest('a,button,input,textarea,select,label,summary,dialog,code,video,audio,#peanut,.nut-history,[contenteditable=true]'))) return;
        // Native panning cancels the tentative stroke. Don't suppress a trusted tap
        // or a scroll while waiting to learn which gesture the user intended.
        if (event.pointerType !== 'touch' && (!start || !event.target.closest('button'))) event.preventDefault();
        cancelStroke();
        const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
        svg.setAttribute('class','scratch');
        drawing = {id:event.pointerId, origin:event.target, start, svg, frame:0, lastSound:-Infinity,
            freehand: Boolean(start && table?.classList.contains('finger-scratch')),
            points:[{x:event.clientX, y:event.clientY}]};
        if (overlay.childElementCount >= 10) overlay.querySelector('.scratch')?.remove();
        overlay.append(svg);
        if (!start && event.pointerType !== 'touch') {
            paint(drawing);
            sound(drawing);
        }
    }, {passive:false});
    document.addEventListener('pointermove', event => {
        follow(event);
        if (event.pointerType === 'touch' || event.buttons & 1) extend(event);
    }, {passive:true});
    document.addEventListener('pointerup', event => {
        if (event.pointerType === 'touch' && event.isPrimary && touchMode)
            dockTimer = setTimeout(restPaw, 850);
        if (drawing?.id !== event.pointerId) return;
        extend(event);
        const stroke = drawing;
        drawing = null;
        cancelAnimationFrame(stroke.frame);
        const tap = stroke.points.length === 1;
        if (stroke.start && tap && event.pointerType !== 'touch') {
            stroke.svg.remove();
            return;
        }
        if (stroke.lastSound === -Infinity) sound(stroke);
        paint(stroke);
        stroke.svg.classList.add('finished');
        setTimeout(() => stroke.svg.remove(), 5200);
        // A tap leaves a short claw print. Its trusted click starts the voice once.
        if (tap) return;
        const end = cell(document.elementFromPoint(event.clientX, event.clientY));
        const target = stroke.start?.matches('th') && end?.parentElement === stroke.start.parentElement
            ? end : stroke.start ?? end;
        if (!target && stroke.points.some(p => Math.hypot(p.x - stroke.points[0].x, p.y - stroke.points[0].y) >= 10))
            explain(stroke.origin, event.clientY);
        target?.dispatchEvent(new CustomEvent('paw-scratch', {bubbles:true, detail:{y:event.clientY}}));
    }, {passive:true});
    document.addEventListener('pointercancel', () => { cancelStroke(); restPaw(); });
    window.addEventListener('blur', () => { cancelStroke(); hidePaw(); });
    // Native scrollbar drags can swallow every pointermove. Derive a visible thumb
    // position from the actual scroller, also for wheel, keyboard and inertial scrolling.
    const offsets = new WeakMap();
    function trackScroll(panel) {
        const page = panel === root;
        const previous = offsets.get(panel) ?? {left:0, top:0};
        const left = panel.scrollLeft, top = panel.scrollTop;
        offsets.set(panel, {left, top});
        if (root.dataset.cursor !== 'on' || preview?.open || document.hidden) return;
        const horizontal = Math.abs(left - previous.left) > Math.abs(top - previous.top);
        const width = panel.clientWidth, height = panel.clientHeight;
        const bounds = page ? {left:0,top:0} : panel.getBoundingClientRect();
        const x = bounds.left + panel.clientLeft, y = bounds.top + panel.clientTop;
        const length = horizontal ? width : height;
        const total = horizontal ? panel.scrollWidth : panel.scrollHeight;
        if (total <= length) return;
        const border = horizontal ? panel.clientTop : panel.clientLeft;
        const outside = horizontal ? (page ? innerHeight : panel.offsetHeight) : (page ? innerWidth : panel.offsetWidth);
        const gutter = Math.max(0, outside - (horizontal ? height : width) - 2 * border);
        const track = Math.max(0, length - 2 * gutter);
        const thumb = Math.min(track, Math.max(24, track * length / total));
        const ratio = Math.max(0, Math.min(1, (horizontal ? left : top) / (total - length)));
        const center = gutter + thumb / 2 + ratio * (track - thumb);
        clearTimeout(dockTimer);
        trails.replaceChildren();
        waitingForPointer = true;
        root.dataset.paw = 'scroll';
        paw.hidden = false;
        paw.style.left = Math.max(18, Math.min(root.clientWidth - 18, x + (horizontal ? center : width - 18))) + 'px';
        paw.style.top = Math.max(18, Math.min(root.clientHeight - 18, y + (horizontal ? height - 18 : center))) + 'px';
    }
    document.addEventListener('scroll', event => {
        const panel = event.target === document ? root : event.target;
        if (panel !== root && !panel.matches?.('.scroll')) return;
        cancelStroke();
        overlay.querySelectorAll('.scratch').forEach(mark => mark.remove());
        trackScroll(panel);
    }, {capture:true, passive:true});
}

const packFilters = document.querySelector('.pack-options');
if (packFilters) {
    const choices = [...packFilters.querySelectorAll('select')];
    const packs = [...document.querySelectorAll('.pack-grid article')];
    function filterTraining() {
        let count = 0;
        for (const pack of packs) {
            pack.hidden = !choices.every(({value, dataset: {field}}) => {
                if (!value) return true;
                const actual = pack.dataset[field];
                if (field === 'hardware') {
                    const targets = JSON.parse(actual);
                    return targets.includes('*') || targets.includes(value);
                }
                return actual === value || (field === 'model' && actual === '*');
            });
            if (!pack.hidden) count++;
        }
        document.getElementById('pack-count').textContent = count
            ? count + ' of ' + packs.length + ' packs' : 'No matches. Try clearing a filter.';
    }
    packFilters.hidden = false;
    packFilters.addEventListener('change', filterTraining);
    document.getElementById('reset-packs').addEventListener('click', () => {
        for (const select of choices) select.value = '';
        filterTraining();
    });
    filterTraining();
}

const cardBuilder = document.getElementById('model-card-builder');
if (cardBuilder) {
    const repository = cardBuilder.querySelector('input[type=text]');
    const rights = cardBuilder.querySelector('input[type=checkbox]');
    const format = document.getElementById('weight-format');
    const license = document.getElementById('weight-license');
    const status = document.getElementById('model-card-status');
    const actions = document.getElementById('model-card-actions');
    const card = document.getElementById('download-card');
    const upload = document.getElementById('open-upload');
    function updateModelCard() {
        const name = repository.value.trim();
        const parts = name.split('/');
        const valid = parts.length === 2 && parts.every(part =>
            /^[A-Za-z0-9_][A-Za-z0-9_.-]{0,95}$/.test(part) && !/(\.\.|--|[.-]$|\.git$)/i.test(part));
        actions.hidden = !valid || !license.value || !rights.checked;
        if (actions.hidden) {
            card.removeAttribute('href');
            upload.removeAttribute('href');
            status.textContent = !valid ? 'Enter a repository in the form account/model.' : 'Choose a license and confirm your rights to continue.';
            return;
        }
        const template = [
            '---', 'license: ' + license.value, '---', '', '# ' + name, '',
            'Format: ' + format.value, '', '## Intended use and limitations', '',
            '## Base checkpoint, revision and license', '', '## Runtime and loading instructions', '',
            '## Evaluation and hardware', ''
        ].join('\n');
        card.href = 'data:text/markdown;charset=utf-8,' + encodeURIComponent(template);
        upload.href = 'https://huggingface.co/' + name + '/upload/main';
        status.textContent = 'Review the card before uploading it to ' + name + '.';
    }
    cardBuilder.addEventListener('input', updateModelCard);
    cardBuilder.hidden = false;
    updateModelCard();
}

document.querySelector('#find-expert')?.addEventListener('input', event => {
    const term = event.target.value.trim().toLowerCase();
    let matches = 0;
    for (const card of document.querySelectorAll('[data-expert-card]')) {
        card.hidden = !card.textContent.toLowerCase().includes(term);
        if (!card.hidden) ++matches;
    }
    document.getElementById('expert-count').textContent = matches + (matches === 1 ? ' combination' : ' combinations');
});
