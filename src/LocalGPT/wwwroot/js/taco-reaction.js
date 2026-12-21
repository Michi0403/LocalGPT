// javascript-diagnostics: guarded
// Only the little portrait accepts input. The stage and the glass marks never take focus or clicks.
export function installTacoReaction(panel, tossUrl, armoryUrl, explain) {
    const button = panel.querySelector('#taco-poke');
    const portrait = button.querySelector('[data-taco-portrait]');
    const original = portrait.querySelector('img');
    const torso = new Image();
    torso.alt = '';
    torso.draggable = false;
    torso.src = tossUrl;
    portrait.append(torso);
    const reduced = matchMedia('(prefers-reduced-motion: reduce), (forced-colors: active)');
    const audible = () => panel.querySelector('.peanut-voice')?.getAttribute('aria-pressed') === 'true';
    const cracks = new Map();
    let active, audio, art, armory;
    const resting = document.createElement('canvas');
    resting.width = resting.height = 512;
    resting.hidden = true;
    resting.setAttribute('aria-hidden', 'true');
    const ink = resting.getContext('2d');
    if (armoryUrl && ink) {
        Promise.all([import(new URL(armoryUrl, document.baseURI).href), original.decode(), torso.decode()])
            .then(([module]) => {
                art = module;
                portrait.append(resting);
                armory = art.installArmory(panel, drawResting, explain);
            })
            .catch(error => globalThis.localGptJavaScriptDiagnostics?.report('Taco Armory', error));
    }

    function drawResting(prop) {
        if (active?.pointer != null) return false;
        if (prop === 'Noodle') {
            delete panel.dataset.equipped;
            resting.hidden = true;
            return true;
        }
        ink.save();
        ink.scale(resting.width/1254, resting.height/1254);
        ink.clearRect(0,0,1254,1254);
        ink.save();
        ink.translate(730,965);
        ink.rotate(-.2);
        const painted = art.drawProp(ink, prop, 770);
        ink.restore();
        drawHands(ink, 730, 965, -.2, 0);
        ink.restore();
        if (!painted) return false;
        panel.dataset.equipped = prop;
        resting.hidden = false;
        return true;
    }

    function drawHands(c, cx, cy, angle, offset) {
        // Use the two actual mittens from the approved resting portrait in its 1254-unit artboard.
        for (const [x,y,side] of [[590,1050,-1],[960,975,1]]) {
            const grip = side * 190;
            const px = cx + Math.cos(angle)*grip, py = cy + Math.sin(angle)*grip + 43 + offset;
            c.save();
            c.translate(px,py);
            c.rotate(angle+.2);
            c.beginPath();
            c.ellipse(0,0,side<0 ? 44 : 27,27,-.55,0,Math.PI*2);
            c.clip();
            c.drawImage(original,-x,-y,1254,1254);
            c.restore();
        }
    }

    function hitCount(anger, pull) {
        if (anger === 'Mild') return 1;
        if (anger === 'Annoyed') return 2;
        if (anger === 'Furious') return 3;
        const roll = Math.random();
        return roll < .06 + .15*pull ? 3 : roll < .36 + .32*pull ? 2 : 1;
    }

    function finish(completed = false) {
        if (!active) return;
        const {frame, stage, pointer, pulled, wheel} = active;
        active = null;
        wheel?.remove();
        cancelAnimationFrame(frame);
        stage.remove();
        if (pointer != null && button.hasPointerCapture(pointer)) button.releasePointerCapture(pointer);
        delete panel.dataset.trick;
        portrait.style.removeProperty('--taco-lean');
        if (completed && pulled) armory?.open();
        panel.dispatchEvent(new Event('taco-end'));
    }

    function clear() {
        finish();
        for (const [glass, timer] of cracks) {
            clearTimeout(timer);
            glass.remove();
        }
        cracks.clear();
    }

    // Broken glass has paired dark/light edges. Draw thin radial fractures first, then
    // connect neighbouring rays with broken arcs and scatter chips around the impact.
    function fracture(point, size) {
        const glass = document.createElement('canvas');
        const radius = Math.max(86, Math.min(163, size * (.87 + Math.random() * .28)));
        const side = Math.ceil(2 * radius);
        const ratio = Math.min(3, Math.max(2, devicePixelRatio));
        glass.className = 'taco-stage taco-crack';
        glass.setAttribute('aria-hidden', 'true');
        glass.width = glass.height = Math.ceil(side * ratio);
        Object.assign(glass.style, {width:side+'px', height:side+'px',
            left:point.x-radius+'px', top:point.y-radius+'px'});
        const c = glass.getContext('2d');
        if (!c) return;
        c.scale(ratio, ratio);
        c.translate(radius, radius);
        if (panel.dataset.equipped && art) {
            glass.dataset.mark = panel.dataset.equipped;
            const accent = getComputedStyle(panel).getPropertyValue('--localgpt-sky-tint').trim();
            art.printMark(c, panel.dataset.equipped, accent || getComputedStyle(panel).color);
        } else fractureLines(c, radius);
        document.body.append(glass);
        const remove = () => { glass.remove(); cracks.delete(glass); };
        cracks.set(glass, setTimeout(remove, 3100));
    }

    function fractureLines(c, radius) {
        const rand = (low, high) => low + (high-low) * Math.random();
        const polar = (a, r) => [Math.cos(a)*r, Math.sin(a)*r];
        function edge(vertices, width, opacity) {
            c.beginPath();
            c.moveTo(...vertices[0]);
            for (const p of vertices.slice(1)) c.lineTo(...p);
            c.globalAlpha = opacity;
            c.lineWidth = width + .48;
            c.strokeStyle = '#091221';
            c.stroke();
            c.translate(-.38, -.56);
            c.lineWidth = width;
            c.strokeStyle = '#f6ffff';
            c.stroke();
            c.translate(.38, .56);
        }
        const count = Math.floor(rand(13, 19));
        const spacing = 2 * Math.PI / count, rotation = rand(0, 6);
        const rays = [];
        for (let i=0; i<count; i++) {
            const angle = rotation + spacing * (i + rand(-.32, .32));
            const length = radius * (i%3 ? rand(.19,.73) : rand(.71,.95));
            const ray = [];
            for (let r=0; r<length; r+=rand(4,12)) {
                const a = angle + rand(-.056,.056);
                const p = polar(a,r);
                if (ray.length) edge([ray.at(-1),p], rand(.32,1.15)*(1-r/length)+.15, rand(.42,.91));
                ray.push(p);
                if (r > 12 && Math.random() < .32) {
                    const fork = a + (Math.random()<.5 ? 1 : -1)*rand(.2,.8);
                    const span = Math.min(radius-r-2, rand(9,43));
                    edge([p, ...[.31,.61,1].map(t => {
                        const [x,y] = polar(fork + rand(-.1,.1),span*t);
                        return [p[0]+x,p[1]+y];
                    })], .38, rand(.22,.62));
                }
            }
            rays.push(ray);
        }
        for (let i=0; i<count; ++i) {
            const a = rays[i], b = rays[(i+1)%count];
            for (let j=1; j<Math.min(a.length,b.length,7); j++) {
                if (Math.random() > 1.15/j) continue;
                const p=a[j], q=b[j], inner=a[j-1];
                const mid=[(p[0]+q[0])*.48+rand(-2,2),(p[1]+q[1])*.48+rand(-2,2)];
                edge([p,mid,q],rand(.35,.8),rand(.38,.93));
                c.lineTo(...inner);
                c.closePath();
                c.globalAlpha = rand(.07,.32);
                c.fillStyle = i%2 ? '#cceaff' : '#0f253e';
                c.fill();
            }
        }
        for (let n=0; n<96; ++n) {
            const [x,y] = polar(rand(0,Math.PI*2), 1+Math.random()**3*16);
            c.globalAlpha = rand(.33,.96);
            c.fillStyle = n%4 ? '#f5ffff' : '#1c3547';
            c.beginPath();
            c.moveTo(x,y);
            c.lineTo(x+rand(-3,3),y+rand(-3,3));
            c.lineTo(x+rand(-3,3),y+rand(-3,3));
            c.fill();
        }
    }

    function snap(point, size) {
        fracture(point, size);
        if (!active.sound || !audible() || audio?.state !== 'running') return;
        // A short filtered noise burst and a fast downward pitch sweep, synthesized locally.
        const t = audio.currentTime;
        const noise = audio.createBuffer(1, Math.ceil(audio.sampleRate * .14), audio.sampleRate);
        const samples = noise.getChannelData(0);
        for (let i=0; i<samples.length; ++i) samples[i] = Math.random() * 2 - 1;
        const burst = audio.createBufferSource(), filter = audio.createBiquadFilter(), gain = audio.createGain();
        burst.buffer = noise;
        filter.type = 'bandpass';
        filter.frequency.setValueAtTime(6200, t);
        filter.frequency.exponentialRampToValueAtTime(420, t+.105);
        gain.gain.setValueAtTime(.001,t);
        gain.gain.linearRampToValueAtTime(.39,t+.004);
        gain.gain.exponentialRampToValueAtTime(.001,t+.13);
        burst.connect(filter).connect(gain).connect(audio.destination);
        burst.start(t);
        const thump = audio.createOscillator();
        thump.frequency.setValueAtTime(320,t);
        thump.frequency.exponentialRampToValueAtTime(82,t+.09);
        thump.connect(gain);
        thump.start(t);
        thump.stop(t+.13);
    }

    function animate(now) {
        if (!active) return;
        const a = active;
        if (panel.hidden || document.hidden || reduced.matches) return clear();
        // A busy renderer can miss an entire swing. Advance at most one part of a swing per frame.
        a.elapsed += Math.min(.075, Math.max(0, (now - a.previous) / 1000));
        a.previous = now;
        const dt = a.elapsed;
        const held = a.pointer != null;
        const drag = Math.min(1, Math.hypot(a.x, a.y) / 300);
        const pull = held ? 1 : Math.max(0, 1-dt/.16);
        const tug = Math.sin(dt * 29) * drag * pull;
        const flight = held ? 0 : Math.min(1, dt / .52);
        const lift = 4 * flight * (1-flight);
        // Keep the noodle level during its parabolic toss. Pivot only in the fast final swing.
        const round = Math.max(0, Math.min(a.count-1, Math.floor((dt-.53)/a.interval)));
        const beat = dt - round * a.interval;
        const swing = held ? 0 : Math.max(0, Math.min(1, (beat-.53)/.12));
        // Even at a slow frame rate, show the point of contact once before recoil.
        const recoil = a.hit === round ? Math.max(0, Math.min(1, (beat-.65)/.21)) : 0;
        const strike = swing*swing*(1-recoil)**2;
        if (!held && beat >= .94) return finish(true);
        const angle = -.2*(1-lift) - (1.24+a.angles[round])*strike;
        const dx = a.x*pull + 23*tug, dy = a.y*pull;
        const cx = 730 + dx - 110*lift - 125*strike;
        const cy = 965 + dy - lift*a.height - a.reach*strike;
        const length = 770 + 140*drag*pull + 224*strike;
        const bend = 36 + 70*tug - 95*strike;
        const c = a.context;
        c.clearRect(-1800,-2100,4850,5000);
        // A little cartoon frustration mark above the brow grows as the noodle stretches.
        if (drag * pull > .12) {
            c.save();
            c.translate(980-dx/3, 280-dy/5);
            c.rotate(.28+tug*.15);
            c.scale(drag*pull, drag*pull);
            c.lineCap = 'round';
            for (let i=0; i<4; i++) {
                c.beginPath();
                c.moveTo(15, -82);
                c.quadraticCurveTo(13,-15,82,-15);
                c.lineWidth = 28;
                c.strokeStyle = '#fff4df';
                c.stroke();
                c.lineWidth = 15;
                c.strokeStyle = '#d82739';
                c.stroke();
                c.rotate(Math.PI/2);
            }
            c.restore();
        }
        portrait.style.setProperty('--taco-lean', 'translate(' + (-dx/40) + '%, ' + (-dy/55) + '%) rotate(' + (tug*4+strike*5) + 'deg)');
        c.save();
        c.translate(cx,cy);
        c.rotate(angle);
        if (!art?.drawProp(c, panel.dataset.equipped, length)) {
            const foam = c.createLinearGradient(0,-55,0,85);
            for (const [stop,color] of [[0,'#ffb3da'],[.25,'#ff78ae'],[.7,'#ed377e'],[1,'#aa1249']])
                foam.addColorStop(stop,color);
            c.strokeStyle = foam;
            c.lineWidth = 105 + strike*38;
            c.lineCap = 'round';
            c.beginPath();
            c.moveTo(-length/2,0);
            c.quadraticCurveTo(0,bend,length/2,0);
            c.stroke();
            c.beginPath();
            c.ellipse(-length/2,0,21,34,0,0,Math.PI*2);
            c.fillStyle = '#ac124f';
            c.fill();
        }
        c.restore();
        drawHands(c, cx, cy, angle, lift*a.height*.91);
        if (swing === 1 && a.hit !== round) {
            a.hit = round;
            panel.dataset.trick = 'smack';
            snap({x:a.left+(cx+Math.cos(angle)*length/2)*a.scale,
                y:a.top+(cy+Math.sin(angle)*length/2)*a.scale}, a.scale*1254);
        }
        a.frame = requestAnimationFrame(animate);
    }

    function begin(event, sound = true, anger = 'Automatic') {
        if (active || panel.hidden || reduced.matches || !torso.naturalWidth || !original.naturalWidth) return;
        clear();
        const stage = document.createElement('canvas');
        const context = stage.getContext('2d');
        if (!context) return;
        if (sound && audible()) {
            try {
                audio ??= new AudioContext();
                void audio.resume().catch(() => {});
            } catch { /* Silent animation remains available. */ }
        }
        panel.dataset.trick = event ? 'tug' : 'toss';
        panel.dispatchEvent(new Event('taco-start'));
        const box = portrait.getBoundingClientRect();
        const size = box.height, left = box.x+(box.width-size)/2, top = box.y;
        const scale = size/1254;
        const resolution = Math.min(3, devicePixelRatio);
        stage.className = 'taco-stage';
        stage.setAttribute('aria-hidden','true');
        stage.width = stage.height = Math.ceil(3*size*resolution);
        Object.assign(stage.style, {width:3*size+'px',height:3*size+'px',left:(left-size)+'px',top:(top-size)+'px'});
        context.scale(resolution*scale,resolution*scale);
        context.translate(1254,1254);
        document.body.append(stage);
        active = {stage,context,scale,left,top,sound,previous:performance.now(),elapsed:0,x:0,y:0,
            count:hitCount(anger,0), interval:.34 + Math.random()*.056,
            angles:[Math.random()*.28-.14, .29+Math.random()*.16, -.32-Math.random()*.15],
            height:Math.min(1260, 860+top/scale), reach:Math.min(523, 365+top/scale),
            pointer:event?.pointerId,fromX:event?.clientX,fromY:event?.clientY};
        active.frame = requestAnimationFrame(animate);
    }

    button.addEventListener('pointerdown', event => {
        if (!event.isPrimary || event.button !== 0 || active) return;
        begin(event);
        if (active) button.setPointerCapture(event.pointerId);
    });
    button.addEventListener('pointermove', event => {
        if (active?.pointer !== event.pointerId) return;
        const x = event.clientX-active.fromX, y = event.clientY-active.fromY;
        const length = Math.hypot(x,y);
        const stiffness = 330 / (330*active.scale+length);
        active.x = x*stiffness;
        active.y = y*stiffness;
        if (armory && !active.wheel && length >= Math.max(18, 320 * active.scale)) {
            const size = active.scale * 1254;
            active.wheel = armory.wheel(active.left + size/2, active.top + size/2, size);
        }
        active.wheel?.move(event.clientX, event.clientY);
    });
    button.addEventListener('pointerup', event => {
        if (active?.pointer !== event.pointerId) return;
        // Require an intentional pull at release. A tap or a notification still plays only the trick.
        active.pulled = Math.hypot(event.clientX-active.fromX, event.clientY-active.fromY) >=
            Math.max(18, 320 * active.scale);
        active.count = hitCount('Automatic', Math.min(1,Math.hypot(active.x,active.y)/300));
        active.pointer = null;
        if (active.wheel) {
            const choice = active.wheel.move(event.clientX, event.clientY);
            active.wheel.remove();
            active.wheel = null;
            if (active.pulled && choice && armory.equip(choice)) active.pulled = false;
        }
        active.previous = performance.now();
        active.elapsed = 0;
        panel.dataset.trick = 'toss';
    });
    button.addEventListener('pointercancel', event => {
        if (active?.pointer === event.pointerId) clear();
    });
    button.addEventListener('lostpointercapture', event => {
        if (active?.pointer === event.pointerId) clear();
    });
    button.addEventListener('click', event => { if (!event.detail) begin(); });
    document.addEventListener('keydown', event => {
        if (event.key === 'Escape' && active?.pointer != null) {
            event.stopPropagation();
            event.preventDefault();
            clear();
        }
    }, true);
    for (const type of ['blur','resize','pagehide']) window.addEventListener(type,clear);
    document.addEventListener('visibilitychange',clear);
    reduced.addEventListener('change',clear);
    new MutationObserver(() => { if (panel.hidden) clear(); })
        .observe(panel,{attributes:true,attributeFilter:['hidden']});
    return (sound, anger) => begin(undefined, sound, anger);
}
