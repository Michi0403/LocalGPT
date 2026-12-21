// javascript-diagnostics: guarded
// Share the ring geometry between the pointer capture target and the visual overlay.
export function wheelLayout(x, y, width, height, count, portraitSize) {
    if (!count || Math.min(width, height) < 160) return null;
    const growth = Math.max(0, Math.min(1, (Math.min(width, height) - 620) / 620));
    const radius = Math.min(Math.min(width, height) / 2 - 12,
        Math.max(108, portraitSize / 2 + 72, 32 + count * 10) + growth * 46);
    const clamp = (value, bound) => Math.max(radius + 10, Math.min(value, bound - radius - 10));
    const cx = clamp(x, width), cy = clamp(y, height);
    const band = Math.min(64 + growth * 22, radius * .52);
    const orbit = radius - band / 2;
    // Let a quick pull overshoot the visible rim a little, especially on wide
    // displays. Keep the empty center and a release far away as cancellation.
    const outerTolerance = Math.min(16, band / 5);
    const step = 2 * Math.PI / count;
    const slots = Array.from({length:count}, (_, index) => ({
        x:cx + orbit * Math.sin(index * step), y:cy - orbit * Math.cos(index * step)
    }));
    function hit(px, py) {
        const distance = Math.hypot(px - cx, py - cy);
        if (distance < radius - band || distance > radius + outerTolerance) return -1;
        return (Math.round(Math.atan2(px - cx, cy - py) / step) + count) % count;
    }
    return {cx, cy, radius, band, slots, hit};
}

function showWheel(layout, choices, current) {
    const {cx, cy, radius, band, slots} = layout;
    const ring = document.createElement('div');
    ring.className = 'taco-wheel';
    ring.setAttribute('aria-hidden', 'true');
    Object.assign(ring.style, {left:cx-radius+'px', top:cy-radius+'px', width:radius*2+'px'});
    ring.style.setProperty('--band', band+'px');
    ring.style.setProperty('--step', 360/choices.length+'deg');
    const caption = document.createElement('span');
    ring.append(caption);
    const icons = slots.map(({x,y}, index) => {
        const icon = document.createElement('span');
        const choice = choices[index];
        icon.dataset.slot = choice.dataset.prop;
        icon.classList.toggle('equipped', choice === current);
        icon.textContent = choice.querySelector('[data-prop-icon]').textContent;
        Object.assign(icon.style, {left:x-cx+radius+'px', top:y-cy+radius+'px',
            fontSize:Math.min(band*.48, radius*2.7/choices.length)+'px'});
        ring.append(icon);
        return icon;
    });
    document.body.append(ring);
    let hover = -1;
    return {
        move(x,y) {
            const index = layout.hit(x,y);
            if (index !== hover) {
                icons[hover]?.classList.remove('aimed');
                hover = index;
                icons[index]?.classList.add('aimed');
                ring.style.setProperty('--aim', index*360/choices.length+'deg');
                ring.classList.toggle('aiming', index >= 0);
                caption.textContent = index < 0 ? '' : choices[index].querySelector('[data-prop-name]').textContent;
            }
            return choices[index];
        },
        remove:() => ring.remove()
    };
}

// Cosmetic, panel-local choices. Only the explicit help button asks for a catalog entry.
export function installArmory(panel, drawResting, explain) {
    const menu = panel.querySelector('#taco-armory');
    const toggle = panel.querySelector('[data-armory-toggle]');
    const face = panel.querySelector('#taco-poke');
    if (!menu || !toggle || !globalThis.Path2D?.prototype.roundRect) return;
    const choices = [...menu.querySelectorAll('button[data-prop]')];
    const options = [...menu.querySelectorAll('[data-wheel-prop]')];
    const storageKey = 'localgpt.taco.hiddenProps.v1';
    try {
        const hidden = JSON.parse(localStorage.getItem(storageKey) || '[]');
        if (Array.isArray(hidden))
            for (const option of options) option.setAttribute('aria-pressed',String(!hidden.includes(option.dataset.wheelProp)));
    } catch { /* The full wheel also works without storage. */ }
    for (const option of options) option.addEventListener('click', () => {
        option.setAttribute('aria-pressed',String(option.getAttribute('aria-pressed') !== 'true'));
        const hidden = options.filter(o => o.getAttribute('aria-pressed') === 'false').map(o => o.dataset.wheelProp);
        try { localStorage.setItem(storageKey, JSON.stringify(hidden)); }
        catch { /* Keep this tab's choices in restricted browsers. */ }
    });
    function wheel(x,y,size) {
        const visible = choices.filter(c => !options.some(o => o.dataset.wheelProp === c.dataset.prop && o.getAttribute('aria-pressed') === 'false'));
        const layout = wheelLayout(x,y,innerWidth,innerHeight,visible.length,size);
        return layout && showWheel(layout, visible, selected);
    }
    const label = face.getAttribute('aria-label');
    const title = face.getAttribute('title');
    if (!choices.length) return;
    let selected = choices[0], pendingOpen = false;
    const close = (restore = true) => {
        menu.hidden = true;
        toggle.setAttribute('aria-expanded', 'false');
        if (restore && !panel.hidden) toggle.focus();
    };
    function open() {
        if (panel.hidden) return;
        if (panel.hasAttribute('data-trick')) { pendingOpen = true; return; }
        pendingOpen = false;
        menu.hidden = false;
        toggle.setAttribute('aria-expanded', 'true');
        selected.focus({preventScroll:true});
        panel.querySelector('.peanut-bubble').scrollTop = 0;
        selected.scrollIntoView({block:'nearest'});
    }
    toggle.hidden = false;
    toggle.addEventListener('click', () => menu.hidden ? open() : close());
    menu.querySelector('[data-prop-close]').addEventListener('click', () => close());
    menu.querySelector('[data-prop-help]').addEventListener('click', () => {
        close();
        explain(selected.dataset.topic);
    });
    panel.addEventListener('keydown', event => {
        if (event.key !== 'Escape' || menu.hidden) return;
        event.stopPropagation();
        event.preventDefault();
        close();
    });
    panel.addEventListener('taco-start', () => close(false));
    panel.addEventListener('taco-end', () => { if (pendingOpen) open(); });
    new MutationObserver(() => { if (panel.hidden) { pendingOpen = false; close(false); } })
        .observe(panel, {attributes:true, attributeFilter:['hidden']});
    function equip(choice, fromTeam = false) {
        if ((panel.hidden && !fromTeam) || !choices.includes(choice)) return false;
        const prop = choice.dataset.prop;
        try {
            if (!drawResting(prop)) return false;
        } catch (error) {
            globalThis.localGptJavaScriptDiagnostics?.report('Taco prop preview', error);
            return false;
        }
        for (const option of choices) option.setAttribute('aria-pressed', String(option === choice));
        selected = choice;
        if (!fromTeam) {
            try { localStorage.setItem('localgpt.taco.prop.v1', prop); }
            catch { /* The choice remains active for this page. */ }
        }
        const name = selected.querySelector('[data-prop-name]').textContent;
        toggle.querySelector('[data-current-icon]').textContent = selected.querySelector('[data-prop-icon]').textContent;
        const ordinary = prop === 'Noodle';
        face.setAttribute('aria-label', ordinary ? label : name);
        face.title = ordinary ? title : name;
        toggle.title = name;
        return true;
    }
    for (const choice of choices) choice.addEventListener('click', () => {
        if (!menu.hidden && equip(choice)) close();
    });
    panel.addEventListener('taco-team-prop', event => {
        const choice = choices.find(c => c.dataset.prop === event.detail);
        if (!choice || panel.hasAttribute('data-trick')) return;
        equip(choice, true);
    });
    try {
        const last = localStorage.getItem('localgpt.taco.prop.v1');
        const match = choices.find(c => c.dataset.prop === last);
        if (match) equip(match, true);
    } catch { /* Storage is optional. Restore a visual choice only. */ }
    return {open, wheel, equip};
}

// Hand positions are fixed on the original 1254-unit artboard. Each tip ends at x = length/2.
export function drawProp(c, prop, length) {
    if (!prop || prop === 'Noodle') return false;
    c.save();
    c.scale(length / 770, length / 770);
    const ink = '#39253c', gold = '#ffbf4a', wood = '#ffd8a1', steel = '#9bbed6';
    function shape(path, color) {
        c.fillStyle = color;
        c.fill(path);
        c.strokeStyle = ink;
        c.lineWidth = 12;
        c.stroke(path);
    }
    function box(x,y,w,h,color,r=12) {
        const path = new Path2D();
        path.roundRect(x,y,w,h,r);
        shape(path,color);
    }
    function dot(x,y,r,color) {
        const path = new Path2D();
        path.arc(x,y,r,0,Math.PI*2);
        shape(path,color);
    }
    function outline(data,color) { shape(new Path2D(data), color); }
    switch (prop) {
        case 'Pencil':
            box(-385,-47,650,94,gold);
            box(-385,-47,90,94,'#ff8798',30);
            box(-312,-49,55,98,steel);
            outline('M265 -47 L385 0 L265 47 Z',wood);
            outline('M340 -17 L385 0 L340 17 Z',ink);
            break;
        case 'Brush':
            box(-385,-42,620,84,'#53c5b6',40);
            box(156,-58,103,116,steel);
            outline('M255 -50 Q304 -96 385 0 Q306 106 255 50 Z','#b96c45');
            outline('M319 -54 Q362 -40 385 0 Q350 47 317 55 Q339 16 319 -54','#ff688a');
            break;
        case 'Palette':
            outline('M-341 70 C-485 -144 116 -267 325 -98 Q385 -60 385 0 C358 136 68 13 0 94 Q-85 191 -341 70Z',wood);
            dot(-242,20,36,ink);
            for (const [i,color] of ['#ee7369',gold,'#65c584','#73adfa','#b474db'].entries())
                dot(-208 + i*116, -130 + (i-2)**2*15, 43,color);
            break;
        case 'Camera':
            box(-280,-66,485,151,'#526987',36);
            outline('M205 -27 L385 -92 V76 L205 42Z',gold);
            for (const x of [-134,28]) {
                dot(x,-116,74,steel);
                dot(x,-116,17,ink);
                for (const side of [-1,1]) dot(x+side*42,-116,8,ink);
            }
            box(-368,-16,88,30,wood);
            box(-385,-64,40,115,gold);
            box(-105,-10,162,53,'#bfdbeb',17);
            dot(109,16,24,'#ed6961');
            break;
        case 'Projector':
            box(-385,-54,685,108,'#fff2dc',26);
            box(-385,-56,125,112,'#6c73c9');
            box(184,-54,106,108,'#6c73c9');
            outline('M298 -42 L385 -9 L385 8 L298 42Z',ink);
            break;
        case 'Ruler':
            box(-385,-87,770,156,wood);
            for (let x=-340;x<=340;x+=40) box(x,-85,3,x%80 ? 35 : 67,ink,1);
            break;
        case 'Magnifier':
            box(-385,-39,524,78,'#ed9065',32);
            dot(238,0,147,gold);
            dot(238,0,113,'#90d9f6');
            outline('M144 -20 Q180 -114 267 -82 Q201 -54 144 -20Z','#fff');
            break;
        default: c.restore(); return false;
    }
    c.restore();
    return true;
}

export function printMark(c, prop, accent) {
    c.save();
    c.scale(.72,.72);
    c.lineJoin = c.lineCap = 'round';
    c.lineWidth = 5;
    c.fillStyle = c.strokeStyle = accent;
    switch (prop) {
        case 'Pencil':
            c.strokeStyle = '#767683';
            c.stroke(new Path2D('M0 0 Q-76 -55 -36 -51 T32 -20 T-29 37 T20 17 L64 52'));
            break;
        case 'Brush':
        case 'Palette':
            for (let i=0;i<6;i++) {
                if (prop === 'Palette') c.fillStyle = ['#e26062','#e89430','#d7bb33','#4aba86','#5383cf','#b66bd6'][i];
                c.rotate(1.047);
                c.beginPath();
                c.ellipse(32,0,prop === 'Brush' ? 43 : 14,12,.25,0,2*Math.PI);
                c.fill();
            }
            break;
        case 'Camera':
            c.rotate(-.27);
            for (let x=-75; x<70; x+=50) {
                c.strokeRect(x,-25,50,50);
                for (let i=0;i<3;i++) for (const y of [-36,30]) c.fillRect(x+5+i*16,y,7,6);
            }
            break;
        case 'Projector':
            c.stroke(new Path2D('M-67 -29 H-30 V6 H28 V-29 H67 M-67 29 H67'));
            c.strokeRect(-80,-46,160,92);
            break;
        case 'Ruler':
            for (let i=-5;i<=5;i++) c.fillRect(i*14,0,4,i%2 ? -14 : -29);
            break;
        case 'Magnifier':
            c.beginPath();
            c.arc(0,0,41,0,2*Math.PI);
            c.moveTo(-29,29);
            c.lineTo(-64,64);
            c.stroke();
            break;
    }
    c.restore();
}
