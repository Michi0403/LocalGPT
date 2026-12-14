import {createKawaiiSky, makeKawaiiGalaxyPaw, kawaiiTearGeometry, kawaiiTearOutline} from './docfx-sky.js?v=1.4.4';

const root = document.documentElement;
const reduced = matchMedia('(prefers-reduced-motion: reduce)');
const theme = document.getElementById('theme');
const effects = document.getElementById('effects');
const read = key => {
    try { return localStorage.getItem('product-' + key); }
    catch { return null; }
};
let animate = read('effects') !== 'off';
let day = read('theme') === 'day';
function update(save) {
    root.dataset.theme = day ? 'day' : 'night';
    root.dataset.effects = animate && !reduced.matches ? 'on' : 'off';
    theme.setAttribute('aria-pressed', String(day));
    effects.setAttribute('aria-pressed', String(root.dataset.effects === 'on'));
    effects.disabled = reduced.matches;
    if (save) {
        try {
            localStorage.setItem('product-theme', root.dataset.theme);
            localStorage.setItem('product-effects', animate ? 'on' : 'off');
        } catch { /* Continue with tab-local preferences. */ }
    }
}
theme.onclick = () => { day = !day; update(true); };
effects.onclick = () => { animate = !animate; update(true); };
reduced.addEventListener('change', () => update(false));
update(false);
document.querySelector('.tools').hidden = false;

if (document.getElementById('matrix')) {
    import('./results.js?v=1.4.4').then(module => module.showResults()).catch(() => {
        document.getElementById('snapshot').textContent = 'The table could not load. Download the results JSON or try again later.';
    });
}
const lesson = document.getElementById('learn-film');
if (lesson) {
    const chapters = [...document.querySelectorAll('.chapters button[data-start]')];
    for (const chapter of chapters) {
        chapter.addEventListener('click', () => {
            lesson.currentTime = Number(chapter.dataset.start);
            lesson.scrollIntoView({block: 'nearest'});
            lesson.play().catch(() => lesson.focus());
        });
    }
    const showChapter = () => {
        const current = chapters.filter(item => Number(item.dataset.start) <= lesson.currentTime).at(-1);
        for (const chapter of chapters) {
            if (chapter === current) chapter.setAttribute('aria-current', 'step');
            else chapter.removeAttribute('aria-current');
        }
    };
    lesson.addEventListener('timeupdate', showChapter);
    showChapter();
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
            hidePaw();
            preview.showModal();
        });
    }
}
createKawaiiSky();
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
overlay.append(trails, paw);
document.body.append(overlay);
let drawing;
let lastTrail = -Infinity;
function hidePaw() {
    delete root.dataset.paw;
    paw.hidden = true;
    trails.replaceChildren();
    drawing = null;
}
function follow(event) {
    if (!event.isPrimary) return;
    if (root.dataset.effects !== 'on' || preview?.open ||
        event.target.closest('input,textarea,select,video,[contenteditable=true]')) {
        hidePaw();
        return;
    }
    if (paw.hidden || root.dataset.paw !== event.pointerType) {
        paw.hidden = false;
        // Only replace the native pointer when the SVG and its stylesheet are actually visible.
        if (getComputedStyle(overlay).position !== 'fixed' || !paw.querySelector('svg')?.getClientRects().length) {
            hidePaw();
            return;
        }
        root.dataset.paw = event.pointerType;
    }
    paw.style.left = event.clientX + 'px';
    paw.style.top = event.clientY + 'px';
    if (event.pointerType === 'touch' || event.timeStamp - lastTrail < 95) return;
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
document.documentElement.addEventListener('pointerleave', hidePaw);
document.addEventListener('pointerover', follow, {passive:true});
effects.addEventListener('click', hidePaw);
reduced.addEventListener('change', hidePaw);
function decorative(event) {
    return event.isPrimary && root.dataset.effects === 'on' &&
        !event.target.closest('a,button,input,select,label,summary,dialog,table,code,details,.scroll') &&
        (event.pointerType === 'mouse' || event.target.closest('.mascot'));
}
document.addEventListener('pointerdown', event => {
    follow(event);
    if (event.button !== 0 || !decorative(event)) return;
    drawing = {id:event.pointerId, points:[{x:event.clientX, y:event.clientY}]};
}, {passive:true});
document.addEventListener('pointermove', event => {
    follow(event);
    if (!decorative(event)) {
        drawing = null;
        return;
    }
    const x = event.clientX, y = event.clientY;
    if (drawing?.id === event.pointerId) {
        const last = drawing.points.at(-1);
        if (drawing.points.length < 60 && Math.hypot(last.x-x,last.y-y) > 5) drawing.points.push({x,y});
    }
}, {passive:true});
document.addEventListener('pointercancel', hidePaw);
window.addEventListener('blur', hidePaw);
document.addEventListener('pointerup', event => {
    const stroke = drawing;
    drawing = null;
    if (event.pointerType === 'touch') hidePaw();
    if (stroke?.id !== event.pointerId || !decorative(event) || !getSelection()?.isCollapsed) return;
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('class','scratch');
    for (let i=0; i<3; i++) {
        const path = document.createElementNS(svg.namespaceURI, 'path');
        path.setAttribute('d', kawaiiTearOutline(kawaiiTearGeometry(stroke.points, i)));
        svg.append(path);
    }
    if (overlay.childElementCount > 5) overlay.lastElementChild.remove();
    overlay.insertBefore(svg,paw.nextSibling);
    setTimeout(() => svg.remove(), 1150);
}, {passive:true});
