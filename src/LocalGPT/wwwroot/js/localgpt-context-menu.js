// javascript-diagnostics: guarded
var localGptDiagnostics = globalThis.localGptJavaScriptDiagnostics || {
    report(context, error) { try { console.error(`LocalGPT JavaScript error in ${String(context || "browser-runtime")}.`, error); } catch (reportError) { console.error("LocalGPT fallback JavaScript diagnostics failed.", reportError); } },
    guard(context, callback) { try { return callback; } catch (error) { console.error(`LocalGPT fallback guard failed in ${String(context || "browser-runtime")}.`, error); return callback; } },
    guardObject(context, value) { try { return value; } catch (error) { console.error(`LocalGPT fallback object guard failed in ${String(context || "browser-runtime")}.`, error); return value; } },
    guardClass(context, value) { try { return value; } catch (error) { console.error(`LocalGPT fallback class guard failed in ${String(context || "browser-runtime")}.`, error); return value; } }
};
(() => { try {
    'use strict';
    window.localGptMediaTab = {
        async prepare(stream, type) {
            try {
                const bytes = await stream.arrayBuffer();
                return URL.createObjectURL(new Blob([bytes], { type }));
            } catch (error) {
                localGptDiagnostics.report("js/localgpt-context-menu.js:prepare-media", error);
                throw error;
            }
        }
    };
    const menuId = 'localgpt-context-menu';
    let controllerMenuOrigin;
    const editableSelector = 'input,textarea,select,[contenteditable="true"],[role="textbox"]';
    const copyableSelector = '[data-localgpt-copyable="true"],.demo-chat-content,.former-thought-content,pre,code';

    const routeLinks = [
        ['Home', '/'], ['Chat', '/chat'],
        ['Projects', '/projects'], ['Approvals & MFA', '/onewire-security'], ['Council teams', '/council-teams']
    ];


    // Hold Menu and point, then release. Keep raw input out of the editor until the controls return to neutral.
    function createControllerWheel(storageKey, diagnostics) {
        let identity = '', map = [], heldAt = null, overlay, bind, quiet = true, activeIndex = -1;
        const pressed = button => Boolean(button?.pressed || button?.value > .55);
        const label = key => document.querySelector?.('[data-pad-label="' + key + '"]')?.textContent;
        const words = ['Cursor', 'Next', 'Swap', 'Previous', 'Stick', 'First', 'Second', 'Cancel'].map(label);
        function dismiss() {
            overlay?.remove();
            overlay = undefined;
            heldAt = bind = null;
            quiet = true;
        }
        function present(choice, hint) {
            if (!overlay) {
                overlay = document.createElement('div');
                overlay.className = 'controller-action-wheel';
                overlay.setAttribute('role', 'status');
                overlay.setAttribute('aria-live', 'polite');
                for (const word of words.slice(0, 5)) {
                    const label = document.createElement('span');
                    label.textContent = word;
                    overlay.append(label);
                }
                document.body.append(overlay);
            }
            const center = overlay.lastChild;
            if (center.textContent !== hint) center.textContent = hint;
            for (let i = 0; i < 4; i++) overlay.children[i].classList.toggle('selected', i === choice);
        }
        function read() {
            try {
                const pads = Array.from(navigator.getGamepads() || []).filter(pad => pad && pad.connected !== false);
                let pad = pads.find(p => p.index === activeIndex);
                if (!pad || (!overlay && heldAt === null && !pad.buttons.some(pressed) && !pad.axes.some(a => Math.abs(a) > .35))) {
                    pad = pads.find(p => p.buttons.some(pressed) || p.axes.some(a => Math.abs(a) > .35)) || pad || pads[0];
                }
                if (!pad) {
                    if (identity) dismiss();
                    identity = '';
                    return null;
                }
                const key = storageKey + '.buttons.' + pad.mapping + '.' + pad.id + '.' + pad.buttons.length;
                if (identity !== key || activeIndex !== pad.index) {
                    dismiss();
                    identity = key;
                    activeIndex = pad.index;
                    map = Array.from(pad.buttons, (_, i) => i);
                    try {
                        const saved = JSON.parse(localStorage.getItem(key) || 'null');
                        if (Array.isArray(saved) && saved.length === map.length && map.every(i => saved.includes(i))
                            && saved[9] === 9 && (saved.length <= 16 || saved[16] === 16)) map = saved;
                    } catch (error) { diagnostics.report('controller.readBindings', error); }
                }
                // Linux raw layouts can expose D-pad axes and triggers resting at -1.
                const buttons = map.map(index => pad.buttons[index]);
                let axes = pad.axes;
                if (!pad.mapping && axes.length === 8 && [axes[6], axes[7]].every(a => a === 0 || Math.abs(a) === 1)) {
                    const hat = [axes[7] < 0, axes[7] > 0, axes[6] < 0, axes[6] > 0];
                    hat.forEach((value, i) => { if (value) buttons[12 + i] = { pressed: true, value: 1 }; });
                    axes = [axes[0], axes[1], axes[3], axes[4]];
                }
                return { buttons, axes, raw: pad.buttons,
                    physical: map, mapping: pad.mapping, index: pad.index,
                    layout: /dualsense|dualshock|playstation|054c/i.test(pad.id) ? 'sony'
                        : /nintendo|joy-con|057e/i.test(pad.id) ? 'nintendo' : 'standard' };
            } catch (error) {
                dismiss();
                diagnostics.report('controller.read', error);
                return null;
            }
        }
        function moveFocus(delta) {
            const scope = [...document.querySelectorAll('dialog[open],[aria-modal="true"]')].filter(el => el.getClientRects().length).at(-1) || document;
            const items = [...scope.querySelectorAll('button,a[href],input,textarea,select,[tabindex],[contenteditable="true"]')]
                .filter(el => el.tabIndex >= 0 && !el.matches(':disabled') && !el.closest('[inert],[hidden],[aria-hidden="true"],[aria-disabled="true"]')
                    && el.getClientRects().length && getComputedStyle(el).visibility === 'visible');
            const index = items.indexOf(document.activeElement);
            if (items.length) items[index < 0 ? (delta > 0 ? 0 : items.length - 1) : (index + delta + items.length) % items.length].focus();
        }
        function tick(pad, now, toggle, context) {
            try {
                if (navigation?.open || actions?.open || !document.hasFocus()) { dismiss(); return true; }
                const menu = pressed(pad.raw[9]);
                if (quiet) {
                    quiet = pad.buttons.some(pressed) || pad.axes.slice(0, 4).some(a => Math.abs(a) > .35);
                    return true;
                }
                if (bind != null) {
                    if (menu) {
                        if (pressed(pad.raw[8]) || bind === 8) {
                            localStorage.removeItem(identity);
                            map = map.map((_, i) => i);
                        }
                        dismiss();
                        return true;
                    }
                    const index = pad.raw.findIndex((b, i) => i !== 16 && pressed(b));
                    if (index < 0) return true;
                    if (bind < 0) {
                        bind = index;
                        present(-1, words[6] + ' · ' + words[7]);
                        quiet = true;
                    } else {
                        const a = map.indexOf(bind), b = map.indexOf(index);
                        const next = map.slice();
                        [next[a], next[b]] = [next[b], next[a]];
                        localStorage.setItem(identity, JSON.stringify(next));
                        map = next;
                        dismiss();
                    }
                    return true;
                }
                if (menu && heldAt === null) heldAt = now;
                if (heldAt === null) return false;
                if (now - heldAt < 360 && !overlay) {
                    if (!menu) { dismiss(); context(); }
                    return true;
                }
                const x = pressed(pad.buttons[14]) ? -1 : pressed(pad.buttons[15]) ? 1 : pad.axes[0] || 0;
                const y = pressed(pad.buttons[12]) ? -1 : pressed(pad.buttons[13]) ? 1 : pad.axes[1] || 0;
                const choice = Math.max(Math.abs(x), Math.abs(y)) < .55 ? -1
                    : Math.abs(x) > Math.abs(y) ? (x > 0 ? 1 : 3) : (y > 0 ? 2 : 0);
                if (menu) {
                    words[0] = label(localStorage.getItem(storageKey) === 'cursor' ? 'Direct' : 'Cursor');
                    present(choice, words[choice < 0 ? 4 : choice]);
                    return true;
                }
                heldAt = null;
                if (choice === 2) {
                    bind = -1;
                    quiet = true;
                    present(-1, words[5] + ' · ' + words[7]);
                } else {
                    dismiss();
                    if (choice === 0) toggle();
                    if (choice === 1 || choice === 3) moveFocus(choice === 1 ? 1 : -1);
                }
                return true;
            } catch (error) {
                dismiss();
                diagnostics.report('controller.wheel', error);
                return true;
            }
        }
        // Steam Input can deliver keyboard events even when the browser sees no Gamepad API device.
        const actions = document.querySelector?.('dialog.pad-actions');
        let navigate;
        const navigation = document.querySelector?.('dialog.pad-navigation');
        if (navigation) {
            let origin;
            function closeNavigation(command) {
                try {
                    if (!navigation.open) return;
                    navigation.close();
                    const target = origin?.isConnected ? origin : document.body;
                    origin = null;
                    target.focus?.({ preventScroll: true });
                    dismiss();
                    if (command === 'next' || command === 'previous') {
                        moveFocus(command === 'next' ? 1 : -1);
                    } else if (command === 'up' || command === 'down') {
                        const middle = document.elementFromPoint(innerWidth / 2, innerHeight / 2);
                        for (const start of [target, middle, document.scrollingElement]) {
                            for (let node = start; node; node = node.parentElement) {
                                if (node.scrollHeight <= node.clientHeight + 1) continue;
                                if (node !== document.scrollingElement && !/^(auto|scroll)$/.test(getComputedStyle(node).overflowY)) continue;
                                node.scrollBy({ top: (command === 'up' ? -.75 : .75) * node.clientHeight, behavior: 'instant' });
                                return;
                            }
                        }
                    }
                } catch (error) { diagnostics.report('controller.closeNavigation', error); }
            }
            function openNavigation(trigger) {
                try {
                    if (navigation.open || actions?.open) return;
                    dismiss();
                    origin = trigger || document.activeElement;
                    navigation.showModal();
                } catch (error) { diagnostics.report('controller.openNavigation', error); }
            }
            navigate = openNavigation;
            document.addEventListener('click', event => {
                try {
                    const trigger = event.target.closest?.('[data-pad-open]');
                    if (trigger) openNavigation(trigger);
                    else if (navigation.open && navigation.contains(event.target)) {
                        const button = event.target.closest?.('[data-pad-command]');
                        if (button) closeNavigation(button.dataset.padCommand);
                        else if (event.target === navigation) closeNavigation();
                    }
                } catch (error) { diagnostics.report('controller.navigationClick', error); }
            }, true);
            document.addEventListener('keydown', event => {
                try {
                    if (event.defaultPrevented || event.isComposing || event.altKey || event.ctrlKey || event.metaKey) return;
                    const shortcut = event.shiftKey && event.key === 'F8';
                    if (!navigation.open) {
                        if (!shortcut || event.repeat || event.target.closest?.('input, textarea, select, iframe, [role="textbox"], [role="slider"], [role="combobox"], [contenteditable]:not([contenteditable="false"]), .dxreControl, .dxreRoot')) return;
                        event.preventDefault();
                        event.stopImmediatePropagation();
                        openNavigation();
                        return;
                    }
                    const command = { ArrowUp: 'up', ArrowRight: 'next', ArrowDown: 'down', ArrowLeft: 'previous' }[event.key];
                    if (!command && !shortcut && event.key !== 'Escape') return;
                    event.preventDefault();
                    event.stopImmediatePropagation();
                    if (event.repeat) return;
                    if (command) navigation.querySelector('[data-pad-command="' + command + '"]')?.focus();
                    else closeNavigation();
                } catch (error) { diagnostics.report('controller.navigationKey', error); }
            }, true);
            navigation.addEventListener('cancel', () => closeNavigation());
            window.addEventListener('blur', () => closeNavigation());
        }
        window.addEventListener('blur', dismiss);
        window.addEventListener('gamepaddisconnected', event => { if (event.gamepad.index === activeIndex) dismiss(); });
        document.addEventListener('pointerdown', () => { if (overlay || heldAt !== null) dismiss(); }, true);
        document.addEventListener('keydown', event => { if (event.key === 'Escape') dismiss(); }, true);
        return { read, tick, dismiss, navigate, busy: () => Boolean(actions?.open || navigation?.open) || quiet || heldAt !== null || Boolean(overlay) || pressed(navigator.getGamepads?.()[activeIndex]?.buttons?.[9]) || !document.hasFocus() };
    }

    // The hosts supply action names and callbacks. Device-specific labels never decide what an action does.
    function createPadActions(wheel, diagnostics, host) {
        const menu = document.querySelector('dialog.pad-actions');
        const navigation = document.querySelector('dialog.pad-navigation');
        const prompts = document.querySelector('.pad-prompts');
        const labels = Object.fromEntries([...menu.querySelectorAll('[data-pad-label]')].map(el => [el.dataset.padLabel, el.textContent]));
        const targets = 'button,a[href],summary,[role="button"],[role="tab"],[role="menuitem"],[tabindex],input,textarea,select';
        const blocked = '[inert],[hidden],[aria-hidden="true"],[aria-disabled="true"],:disabled';
        const activeDialog = () => menu.open ? menu : navigation.open ? navigation : null;
        const visible = el => !el.closest(blocked) && el.getClientRects().length && getComputedStyle(el).visibility === 'visible';
        let previous = [], direction = '', repeatAt = 0, target, signature, device, origin, active = false;
        let bindings = new Map(), ready = false, nextPaint = 0;
        // Steam Input can report the same trigger as a mouse press or a raw gamepad button.
        // Label only the events we actually receive. Nothing here changes the editor or stores input.
        let feedback;
        function pulse(point, badge = '') {
            try {
                if (!document.body?.appendChild || !point || document.hidden) return;
                const rect = point.getBoundingClientRect?.();
                const x = rect ? rect.left + rect.width / 2 : point.clientX;
                const y = rect ? rect.top + rect.height / 2 : point.clientY;
                if (!Number.isFinite(x) || !Number.isFinite(y)) return;
                feedback?.remove();
                const paw = document.createElement('span');
                paw.className = 'pad-press-paw';
                paw.setAttribute('aria-hidden', 'true');
                const space = badge ? 87 : 22;
                const left = x + space + 24 <= innerWidth ? x + 24 : x - space - 8;
                paw.style.left = Math.max(20, Math.min(innerWidth - space, left)) + 'px';
                paw.style.top = Math.max(24, Math.min(innerHeight - 21, y < 50 ? y + 26 : y - 26)) + 'px';
                if (badge) paw.dataset.badge = badge;
                const done = () => { paw.remove(); if (feedback === paw) feedback = null; };
                paw.addEventListener('animationend', done, { once: true });
                paw.addEventListener('animationcancel', done, { once: true });
                feedback = paw;
                (document.querySelector('dialog[open]') || document.body).appendChild(paw);
            } catch (error) { diagnostics.report('controller.feedback', error); }
        }
        function pointerFeedback(event) {
            try {
                if (!event.isTrusted || event.button !== 0 || !event.isPrimary
                    || event.target?.closest?.('input,textarea,select,[role="textbox"],[contenteditable="true"],iframe')) return;
                pulse(event);
            } catch (error) { diagnostics.report('controller.pointerFeedback', error); }
        }
        document.addEventListener('pointerdown', pointerFeedback, { capture: true, passive: true });

        function glyph(pad, slot) {
            if (slot === '✚' && pad && [12, 13, 14, 15].some(i => pad.physical[i] !== i)) {
                return [12, 13, 14, 15].map(i => glyph(pad, i)).join(' ');
            }
            if (typeof slot !== 'number') return slot;
            const index = pad?.physical[slot] ?? slot;
            if (pad && pad.mapping !== 'standard') return 'B' + index;
            const symbols = pad?.layout === 'sony' ? ['×','○','□','△','L1','R1','L2','R2','Share','Options']
                : pad?.layout === 'nintendo' ? ['B','A','Y','X','L','R','ZL','ZR','−','+']
                : ['A','B','X','Y','LB','RB','LT','RT','View','Menu'];
            return symbols[index] || ['L3','R3','↑','↓','←','→'][index - 10] || 'B' + index;
        }
        // Only named destinations can be saved. Button swaps still decide which physical switch invokes a slot.
        const destinations = ['Actions', 'Setup', 'Chat', 'Projects', 'Providers', 'Runtime', 'Tools', 'Models', 'Navigation'];
        const jumpKey = 'localgpt.controllerJumps.v1';
        let jumps = destinations.slice(0, 2);
        try {
            const saved = JSON.parse(window.localStorage?.getItem(jumpKey) || 'null');
            if (Array.isArray(saved) && saved.length === 2 && saved.every(name => destinations.includes(name))) jumps = saved;
        } catch (error) { diagnostics.report('controller.readJumps', error); }
        function refreshJumps(pad) {
            for (const button of menu.querySelectorAll('[data-pad-jump]')) {
                const slot = Number(button.dataset.padJump);
                if (slot !== 0 && slot !== 1) continue;
                button.textContent = glyph(pad, slot + 10) + ' / Shift+F' + (slot + 6) + ' · ' + labels[jumps[slot]];
            }
        }
        function cycleJump(slot) {
            if (slot !== 0 && slot !== 1) return;
            const next = [...jumps];
            next[slot] = destinations[(destinations.indexOf(next[slot]) + 1) % destinations.length];
            window.localStorage.setItem(jumpKey, JSON.stringify(next));
            jumps = next;
            signature = '';
            refreshJumps(wheel.read());
        }
        function jump(slot) {
            const name = jumps[slot];
            if (name === 'Actions') { open(); return; }
            if (name === 'Navigation') { wheel.navigate(); return; }
            const routes = { Setup: '/install', Chat: '/chat', Projects: '/projects', Providers: '/install#providers',
                Runtime: '/install#local-ai', Tools: '/install#toolchains', Models: '/install#model-catalog' };
            const route = routes[name];
            if (route) {
                if (location.pathname === '/install' && route.includes('#')) {
                    const button = document.querySelector('[data-workbench-section="' + route.split('#')[1] + '"]');
                    if (button && visible(button)) { place(button); button.click(); return; }
                }
                location.assign(route);
            }
        }
        function contextual() {
            try {
                if (activeDialog()) return;
                if (!host.context()) open();
            } catch (error) { diagnostics.report('controller.context', error); }
        }
        // Steam Input desktop layouts can deliver arrow keys without any Gamepad API device.
        function desktopKey(event) {
            if (activeDialog() || event.defaultPrevented || event.isComposing || event.altKey || event.metaKey || event.ctrlKey ||
                host.editor(event.target) || event.target.closest?.('[data-pad-game="true"],[role="grid"],[role="tree"],[role="listbox"],[role="spinbutton"],[role="slider"],[role="application"],video,audio,.dxreRoot,.monaco-editor,.cm-editor')) return false;
            const modal = [...document.querySelectorAll('dialog[open],[aria-modal="true"]')].some(visible);
            if (!modal && event.shiftKey && (event.key === 'F6' || event.key === 'F7')) {
                if (!event.repeat) jump(event.key === 'F6' ? 0 : 1);
            } else if (!modal && !event.shiftKey && event.key === 'ContextMenu') {
                if (!event.repeat) contextual();
            } else if (!modal && !event.shiftKey && event.key === 'F9') {
                if (!event.repeat) open();
            } else if (!modal && !event.shiftKey && event.key === 'F8') {
                if (!event.repeat) host.toggle();
            } else if (!event.shiftKey && /^Arrow(Left|Right|Up|Down)$/.test(event.key)) {
                if (event.target.closest?.('[role="menubar"],[role="menu"],[role="tablist"]:not(.publication-ribbon *),canvas')) return false;
                focus(event.key.slice(5).toLowerCase(), null);
            } else return false;
            event.preventDefault();
            event.stopImmediatePropagation();
            return true;
        }
        function mark(next) {
            if (next === target) return;
            const rect = next?.getBoundingClientRect?.();
            if (rect && rect.bottom > innerHeight - 130 && rect.top > 100) prompts.dataset.edge = 'top';
            else delete prompts.dataset.edge;
            target?.removeAttribute('data-pad-target');
            target = next;
            target?.setAttribute('data-pad-target', '');
        }
        function hide() {
            active = false;
            signature = direction = '';
            mark(null);
            prompts.hidden = true;
            delete document.documentElement.dataset.padActive;
        }
        function item(name, key, pad, interactive) {
            const entry = document.createElement(interactive ? 'button' : 'span');
            if (interactive) {
                entry.type = 'button';
                entry.dataset.padAction = name;
            }
            if (key != null) {
                const badge = document.createElement('kbd');
                badge.textContent = glyph(pad, key);
                entry.append(badge);
            }
            entry.append(labels[name]);
            return entry;
        }
        function leave() {
            if (!menu.open) return;
            menu.close();
            if (origin?.isConnected) origin.focus?.({ preventScroll: true });
            origin = null;
            bindings.clear();
            wheel.dismiss();
            mark(null);
        }
        function open() {
            try {
                if (activeDialog()) return;
                const pad = wheel.read();
                origin = document.activeElement;
                const screen = host.screen(true);
                const mode = host.cursor() ? 'Direct' : 'Cursor';
                bindings = new Map([...screen.actions, ['Context', host.context], [mode, host.toggle],
                    ['Navigation', () => wheel.navigate()], ['Close', () => {}]]);
                refreshJumps(pad);
                const shortcuts = new Map([...screen.hints, [mode, 3], ['Context', 9], ['Close', 1]]);
                menu.querySelector('.pad-scope').textContent = labels[screen.scope];
                menu.querySelector('.pad-choices').replaceChildren(...[...bindings.keys()].map(name => item(name, shortcuts.get(name), pad, true)));
                menu.querySelector('footer').replaceChildren(item('Browse', '✚', pad), item('Choose', 0, pad), item('Back', 1, pad));
                prompts.hidden = true;
                signature = '';
                mark(null);
                ready = false;
                wheel.dismiss();
                menu.showModal();
            } catch (error) { diagnostics.report('controller.actions.open', error); }
        }
        function place(el) {
            el.focus({ preventScroll: true });
            el.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'instant' });
            if (host.cursor() && !activeDialog()) host.snap(el);
            mark(el);
            active = true;
            if (!document.documentElement.dataset.padActive) document.documentElement.dataset.padActive = 'true';
        }

        function focus(key, dialog) {
            const scope = dialog || [...document.querySelectorAll('dialog[open],[aria-modal="true"],[role="menu"],#localgpt-context-menu')].filter(visible).at(-1) || document;
            const here = !dialog && host.cursor() ? host.target()?.closest?.(targets) : null;
            const from = here || document.activeElement;
            const items = [...scope.querySelectorAll(targets)].filter(el => (el.tabIndex >= 0 || el.matches('[role="tab"],[role="menuitem"]')) && visible(el)
                && !el.closest('.pad-prompts') && !host.editor(el));
            if (!items.length) return;
            const horizontal = key === 'left' || key === 'right';
            const sign = key === 'up' || key === 'left' ? -1 : 1;
            const box = from.getBoundingClientRect();
            let best, score = Infinity;
            if (items.includes(from)) {
                for (const candidate of items) {
                    if (candidate === from) continue;
                    const rect = candidate.getBoundingClientRect();
                    const dx = rect.left - box.left + (rect.width - box.width) / 2;
                    const dy = rect.top - box.top + (rect.height - box.height) / 2;
                    const forward = sign * (horizontal ? dx : dy);
                    if (forward < 2) continue;
                    const offset = Math.abs(horizontal ? dy : dx);
                    const cost = forward + 2 * offset + offset * offset / forward;
                    if (cost < score) { best = candidate; score = cost; }
                }
            }
            const index = items.indexOf(from);
            best ??= items[index < 0 ? (sign > 0 ? 0 : items.length - 1) : (index + sign + items.length) % items.length];
            place(best);
        }
        function consume(pad, now, blockedInput) {
            try {
                const dialog = activeDialog();
                if (!pad || !document.hasFocus() || (blockedInput && !dialog)) {
                    if (active) hide();
                    if (menu.open && !document.hasFocus()) leave();
                    ready = false;
                    return true;
                }
                const down = pad.buttons.map(b => Boolean(b?.pressed || b?.value > .55));
                const digital = down[12] || down[13] || down[14] || down[15];
                const x = down[14] ? -1 : down[15] ? 1 : digital ? 0 : pad.axes[0] || 0;
                const y = down[12] ? -1 : down[13] ? 1 : digital ? 0 : pad.axes[1] || 0;
                const dir = Math.max(Math.abs(x), Math.abs(y)) < .55 ? '' :
                    Math.abs(x) > Math.abs(y) ? (x > 0 ? 'right' : 'left') : (y > 0 ? 'down' : 'up');
                const moving = down.some(Boolean) || dir || pad.axes.slice(0, 4).some(a => Math.abs(a) > .35);
                if (device !== pad.index) {
                    device = pad.index;
                    ready = false;
                    signature = '';
                    active = true;
                }
                const accept = (down[0] && !previous[0]) || (down[7] && !previous[7]), back = down[1] && !previous[1];
                const edge = down.findIndex((held, i) => held && !previous[i] && i !== 16);
                if (ready && edge >= 0) {
                    const point = dialog ? document.activeElement : host.cursor() ? host.target() : host.feedback?.() || document.activeElement;
                    pulse(!dialog && host.cursor() && host.point ? host.point() : point, glyph(pad, edge));
                }
                previous = down;
                if (moving) active = true;
                if (!ready) {
                    ready = !moving;
                    direction = '';
                    return true;
                }
                if (!active) return Boolean(dialog);
                if (!document.documentElement.dataset.padActive) document.documentElement.dataset.padActive = 'true';
                if (dialog) {
                    prompts.hidden = true;
                    signature = '';
                    mark(document.activeElement);
                    if (back) {
                        if (menu.open) leave();
                        else navigation.querySelector('[data-pad-command="close"]').click();
                        return true;
                    }
                    if (accept && dialog.contains(document.activeElement)) {
                        document.activeElement.click();
                        return true;
                    }
                } else if (wheel.busy()) {
                    return false;
                }
                // Limit idle DOM work. Input edges are always handled on the current animation frame.
                if (!dialog && !moving && !direction && signature && now < nextPaint) return false;
                nextPaint = now + 90;
                const screen = dialog ? null : host.screen();
                if (!dialog) {
                    const shortcutsAllowed = !screen.game && ![...document.querySelectorAll('dialog[open],[aria-modal="true"]')].some(visible);
                    if (shortcutsAllowed && !down[8] && (edge === 3 || edge === 10 || edge === 11)) {
                        if (edge === 3) host.toggle();
                        else jump(edge - 10);
                        signature = '';
                        return true;
                    }
                    const hints = [...screen.hints];
                    if (shortcutsAllowed) {
                        hints.push([host.cursor() ? 'Direct' : 'Cursor', 3], ['Context', 9]);
                        jumps.forEach((name, i) => hints.push([name, i + 10]));
                    } else hints.push([host.cursor() ? 'Direct' : 'Cursor', 8]);
                    const next = screen.scope + '|' + hints.map(([name, slot]) => name + glyph(pad, slot)).join('|');
                    if (next !== signature) {
                        prompts.dataset.mode = labels[screen.scope] || '';
                        prompts.replaceChildren(...hints.map(([name, slot]) => item(name, slot, pad)));
                        signature = next;
                    }
                    if (prompts.hidden) prompts.hidden = false;
                    const selected = host.cursor() ? host.target()?.closest?.(targets + ',[data-publication-element]') : document.activeElement;
                    mark(selected && selected !== document.body && !screen.owns ? selected : null);
                    if (host.cursor() || screen.owns || down[8]) {
                        if (digital && !down[8] && !screen.keepDirections) {
                            if (dir !== direction || now >= repeatAt) {
                                focus(dir, null);
                                repeatAt = now + (dir === direction ? 115 : 330);
                            }
                            direction = dir;
                        } else direction = '';
                        return false;
                    }
                    if (back) host.back();
                    else if (accept) {
                        if (screen.primary) screen.primary();
                        else if (selected?.matches(targets) && visible(selected)) selected.click();
                        else focus('right');
                    }
                }
                if (dir && (dir !== direction || now >= repeatAt)) {
                    if (navigation.open) {
                        const command = { left: 'previous', right: 'next', up: 'up', down: 'down' }[dir];
                        navigation.querySelector('[data-pad-command="' + command + '"]').focus();
                    } else focus(dir, dialog);
                    repeatAt = now + (dir === direction ? 115 : 330);
                }
                direction = dir;
                return Boolean(dialog);
            } catch (error) {
                diagnostics.report('controller.actions.input', error);
                hide();
                return true;
            }
        }
        document.addEventListener('click', event => {
            try {
                if (event.target.closest?.('[data-pad-actions]')) { open(); return; }
                if (!menu.open) return;
                const choice = event.target.closest?.('[data-pad-jump]');
                if (choice && menu.contains(choice)) { cycleJump(Number(choice.dataset.padJump)); event.stopPropagation(); return; }
                const button = event.target.closest?.('[data-pad-action]');
                const action = button && menu.contains(button) && bindings.get(button.dataset.padAction);
                if (action || event.target === menu) { leave(); event.stopPropagation(); }
                if (action) action();
            } catch (error) { diagnostics.report('controller.actions.click', error); }
        }, true);
        document.addEventListener('keydown', event => {
            try {
                if (desktopKey(event)) return;
                if (event.isTrusted && active) hide();
                if (!menu.open || event.isComposing || event.altKey || event.ctrlKey || event.metaKey) return;
                if (event.key === 'Escape') leave();
                else if (event.key.startsWith('Arrow')) focus(event.key.slice(5).toLowerCase(), menu);
                else if (event.key !== 'Enter' && event.key !== ' ') return;
                else { if (!event.repeat && menu.contains(document.activeElement)) document.activeElement.click(); }
                event.preventDefault();
                event.stopImmediatePropagation();
            } catch (error) { diagnostics.report('controller.actions.key', error); }
        }, true);
        menu.addEventListener('cancel', leave);
        window.addEventListener('blur', () => { leave(); hide(); ready = false; });
        window.addEventListener('gamepaddisconnected', event => {
            if (event.gamepad.index === device) { leave(); hide(); device = null; ready = false; }
        });
        document.addEventListener('pointerdown', hide, true);
        document.addEventListener('pointermove', event => { if (active && event.isTrusted && (event.movementX || event.movementY)) hide(); }, { passive: true });
        return { open, contextual, consume, hide };
    }

    const controllerStorageKey = 'localgpt.controllerMode';
    const actionWheel = createControllerWheel(controllerStorageKey, localGptDiagnostics);
    const controllerCursorId = 'localgpt-controller-cursor';
    const controllerBadgeId = 'localgpt-controller-mode-badge';
    const controllerState = {
        mode: localStorage.getItem(controllerStorageKey) === 'cursor' ? 'cursor' : 'control',
        frame: 0,
        buttons: [],
        x: Math.max(24, globalThis.innerWidth / 2),
        y: Math.max(24, globalThis.innerHeight / 2),
        lastFrameTime: 0,
        badgeTimer: 0
    };

    const padCommands = createPadActions(actionWheel, localGptDiagnostics, {
        cursor: () => controllerState.mode === 'cursor',
        toggle: () => setControllerMode(controllerState.mode === 'cursor' ? 'control' : 'cursor'),
        point: () => ({ clientX: controllerState.x, clientY: controllerState.y }),
        snap(el) {
            const rect = el.getBoundingClientRect();
            controllerState.x = Math.max(8, Math.min(innerWidth - 8, rect.left + rect.width / 2));
            controllerState.y = Math.max(8, Math.min(innerHeight - 8, rect.top + rect.height / 2));
        },
        target: controllerTarget,
        context: () => controllerState.mode === 'cursor' ? controllerContextAction() : controllerContextForControlMode(),
        editor: el => el.closest(editableSelector + ',iframe,[role="slider"],[role="combobox"],.dxreRoot'),
        back: () => {
            close();
            document.activeElement?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true, cancelable: true }));
        },
        screen(full) {
            const cursor = controllerState.mode === 'cursor';
            const owns = !cursor && Boolean(document.querySelector('[data-pad-game="true"]'));
            const install = document.querySelector('[data-install-workbench]');
            const hints = owns ? [] : [['Choose', 0], ['Back', 1], ['Browse', '✚']];
            if (cursor) hints.push(['Scratch', 7]);
            const actions = [];
            if (full && ![...document.querySelectorAll('dialog[open],[aria-modal="true"]')].some(el => el.getClientRects().length && getComputedStyle(el).visibility === 'visible')) {
                if (install) {
                    for (const [name, key] of [['Providers','providers'], ['Runtime','local-ai'], ['Tools','toolchains'], ['Models','model-catalog']]) {
                        const control = install.querySelector('button[data-workbench-section="' + key + '"]');
                        if (control && !control.disabled) actions.push([name, () => {
                            if (control.isConnected && !control.disabled) { control.focus(); control.click(); }
                        }]);
                    }
                } else actions.push(['Setup', () => location.assign('/install')]);
                if (location.pathname === '/chat') actions.push(['Chat', () => document.dispatchEvent(new CustomEvent('localgpt:focus-chat'))]);
                else actions.push(['Chat', () => location.assign('/chat')]);
                if (location.pathname !== '/projects') actions.push(['Projects', () => location.assign('/projects')]);
            }
            return { scope: cursor ? 'Cursor' : install ? 'Setup' : 'Direct', owns, game: owns, keepDirections: owns, hints, actions };
        }
    });

    function controllerGamepad() { try {
        if (typeof navigator.getGamepads !== 'function') return null;
        return actionWheel.read();
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerGamepad', __javascriptError); return null; }}

    function controllerButtonPressed(gamepad, index) { try {
        return Boolean(gamepad?.buttons?.[index]?.pressed || Number(gamepad?.buttons?.[index]?.value || 0) > .55);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerButtonPressed', __javascriptError); return false; }}

    function controllerButtonEdge(gamepad, index) { try {
        const pressed = controllerButtonPressed(gamepad, index);
        const previous = Boolean(controllerState.buttons[index]);
        controllerState.buttons[index] = pressed;
        return pressed && !previous;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerButtonEdge', __javascriptError); return false; }}

    function controllerAxis(value, deadzone = .18) { try {
        const numeric = Number(value) || 0;
        const magnitude = Math.abs(numeric);
        if (magnitude <= deadzone) return 0;
        const normalized = Math.min(1, (magnitude - deadzone) / Math.max(.01, 1 - deadzone));
        return Math.sign(numeric) * Math.pow(normalized, 1.35);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerAxis', __javascriptError); return 0; }}

    function ensureControllerCursor() { try {
        let cursor = document.getElementById(controllerCursorId);
        if (!cursor) {
            cursor = document.createElement('div');
            cursor.id = controllerCursorId;
            cursor.className = 'localgpt-controller-cursor';
            cursor.setAttribute('aria-hidden', 'true');
            document.body.appendChild(cursor);
        }
        return cursor;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:ensureControllerCursor', __javascriptError); throw __javascriptError; }}

    function updateControllerCursor() { try {
        const cursor = ensureControllerCursor();
        const visible = controllerState.mode === 'cursor' && Boolean(document.documentElement.dataset.padActive) && Boolean(controllerGamepad());
        cursor.hidden = !visible;
        if (visible) cursor.style.transform = `translate3d(${Math.round(controllerState.x)}px, ${Math.round(controllerState.y)}px, 0)`;
        document.documentElement.dataset.localgptControllerMode = controllerState.mode;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:updateControllerCursor', __javascriptError); throw __javascriptError; }}

    function showControllerModeBadge() { try {
        let badge = document.getElementById(controllerBadgeId);
        if (!badge) {
            badge = document.createElement('div');
            badge.id = controllerBadgeId;
            badge.className = 'localgpt-controller-mode-badge';
            badge.setAttribute('role', 'status');
            badge.setAttribute('aria-live', 'polite');
            document.body.appendChild(badge);
        }
        badge.textContent = controllerState.mode === 'cursor' ? 'Controller cursor mode · native mouse/touchpad stays active' : 'Controller control mode · keyboard and pointer stay active';
        badge.hidden = false;
        if (controllerState.badgeTimer) clearTimeout(controllerState.badgeTimer);
        controllerState.badgeTimer = setTimeout(() => { try { badge.hidden = true; } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerBadgeTimer', __javascriptError); } }, 1300);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:showControllerModeBadge', __javascriptError); throw __javascriptError; }}

    function setControllerMode(mode, announce = true) { try {
        controllerState.mode = mode === 'cursor' ? 'cursor' : 'control';
        localStorage.setItem(controllerStorageKey, controllerState.mode);
        updateControllerCursor();
        document.dispatchEvent(new CustomEvent('localgpt:controller-mode-changed', { detail: { mode: controllerState.mode } }));
        if (announce && !document.documentElement.dataset.padActive) showControllerModeBadge();
        return controllerState.mode;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:setControllerMode', __javascriptError); throw __javascriptError; }}

    function controllerTarget() { try {
        return document.elementFromPoint(controllerState.x, controllerState.y) || document.body;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerTarget', __javascriptError); return document.body; }}

    function controllerPrimaryAction() { try {
        const target = controllerTarget();
        const clickable = target?.closest?.('button,a,input,select,textarea,[role="button"],[role="menuitem"],[tabindex]');
        if (clickable instanceof HTMLElement && !clickable.hasAttribute('disabled')) {
            try { clickable.focus({ preventScroll: true }); } catch (__caughtJavaScriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerPrimaryAction-focus', __caughtJavaScriptError); }
            clickable.click();
            return true;
        }
        if (target instanceof HTMLElement) {
            target.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, clientX: controllerState.x, clientY: controllerState.y, view: globalThis }));
            return true;
        }
        return false;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerPrimaryAction', __javascriptError); throw __javascriptError; }}

    function controllerContextAction(target = controllerTarget(), x = controllerState.x, y = controllerState.y) { try {
        if (!(target instanceof Element)) return false;
        const event = new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2, buttons: 2, clientX: x, clientY: y, view: globalThis });
        Object.defineProperty(event, 'localGptControllerContext', { value: true });
        return !target.dispatchEvent(event);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerContextAction', __javascriptError); throw __javascriptError; }}

    function controllerContextForControlMode() { try {
        const target = document.activeElement instanceof Element ? document.activeElement : document.body;
        const bounds = target.getBoundingClientRect?.();
        const x = bounds && bounds.width > 0 ? Math.min(globalThis.innerWidth - 8, Math.max(8, bounds.left + bounds.width / 2)) : globalThis.innerWidth / 2;
        const y = bounds && bounds.height > 0 ? Math.min(globalThis.innerHeight - 8, Math.max(8, bounds.top + bounds.height / 2)) : globalThis.innerHeight / 2;
        return controllerContextAction(target, x, y);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerContextForControlMode', __javascriptError); throw __javascriptError; }}

    function controllerScroll(gamepad, elapsedSeconds) { try {
        const vertical = controllerAxis(gamepad?.axes?.[3]);
        const horizontal = controllerAxis(gamepad?.axes?.[2]);
        if (!vertical && !horizontal) return;
        const target = controllerTarget();
        const scrollable = target?.closest?.('[data-controller-scroll],.dxbl-scroll-view,.blazor-scroll-view,[style*="overflow"]');
        const amount = Math.max(1, 760 * elapsedSeconds);
        if (scrollable instanceof HTMLElement) scrollable.scrollBy({ left: horizontal * amount, top: vertical * amount, behavior: 'auto' });
        else globalThis.scrollBy({ left: horizontal * amount, top: vertical * amount, behavior: 'auto' });
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerScroll', __javascriptError); throw __javascriptError; }}

    let triggerStroke = null;
    function scratchPhase(phase) {
        try {
            const {x,y} = controllerState;
            document.dispatchEvent(new CustomEvent('localgpt:controller-scratch', { detail: { phase, x, y } }));
        } catch (error) { localGptDiagnostics.report('controller.scratch', error); }
    }
    function cancelStroke() {
        if (triggerStroke) scratchPhase('cancel');
        triggerStroke = null;
    }
    function triggerAction(pad) {
        try {
            const pressed = controllerButtonPressed(pad, 7);
            const first = controllerButtonEdge(pad, 7);
            const {x,y} = controllerState;
            if (first) {
                triggerStroke = {x, y, target:controllerTarget(), moved:false};
                scratchPhase('start');
            }
            if (!triggerStroke) return;
            if (Math.hypot(x - triggerStroke.x, y - triggerStroke.y) >= 16) triggerStroke.moved = true;
            if (triggerStroke.moved) scratchPhase('move');
            if (pressed) return;
            const click = !triggerStroke.moved && triggerStroke.target === controllerTarget();
            triggerStroke = null;
            scratchPhase('end');
            if (click) controllerPrimaryAction();
        } catch (error) { cancelStroke(); localGptDiagnostics.report('controller.trigger', error); }
    }
    window.addEventListener('blur', cancelStroke);
    window.addEventListener('gamepaddisconnected', cancelStroke);
    document.addEventListener('visibilitychange', cancelStroke);
    document.addEventListener('pointerdown', cancelStroke, true);

    function pollController(time) { try {
        controllerState.frame = 0;
        if (document.hidden) return;
        const gamepad = controllerGamepad();
        if (!gamepad) {
            cancelStroke();
            padCommands.hide();
            controllerState.buttons = [];
            controllerState.lastFrameTime = 0;
            updateControllerCursor();
            return;
        }
        if (document.activeElement?.closest(editableSelector + ',iframe,[role="slider"],[role="combobox"],.dxreRoot')) {
            cancelStroke();
            padCommands.consume(gamepad, time, true);
            actionWheel.dismiss();
            controllerState.buttons = gamepad.buttons.map(button => Boolean(button?.pressed || button?.value > .55));
            scheduleController();
            return;
        }
        const claimed = padCommands.consume(gamepad, time, false);
        if (actionWheel.tick(gamepad, time,
            () => setControllerMode(controllerState.mode === 'cursor' ? 'control' : 'cursor'), padCommands.contextual) || claimed) {
            cancelStroke();
            controllerState.buttons = gamepad.buttons.map(button => Boolean(button?.pressed || button?.value > .55));
            scheduleController();
            return;
        }
        const elapsedSeconds = controllerState.lastFrameTime ? Math.min(.05, Math.max(.001, (time - controllerState.lastFrameTime) / 1000)) : 1 / 60;
        controllerState.lastFrameTime = time;

        if (controllerButtonEdge(gamepad, 8)) setControllerMode(controllerState.mode === 'cursor' ? 'control' : 'cursor');

        if (controllerState.mode === 'cursor') {
            const stepping = [12, 13, 14, 15].some(index => controllerButtonPressed(gamepad, index));
            const x = stepping ? 0 : controllerAxis(gamepad.axes?.[0]);
            const y = stepping ? 0 : controllerAxis(gamepad.axes?.[1]);
            const speed = 980;
            controllerState.x = Math.min(globalThis.innerWidth - 8, Math.max(8, controllerState.x + x * speed * elapsedSeconds));
            controllerState.y = Math.min(globalThis.innerHeight - 8, Math.max(8, controllerState.y + y * speed * elapsedSeconds));
            updateControllerCursor();
            controllerScroll(gamepad, elapsedSeconds);
            triggerAction(gamepad);
            if (controllerButtonEdge(gamepad, 0) && !triggerStroke) controllerPrimaryAction();
            if (controllerButtonEdge(gamepad, 4)) controllerContextAction();
            if (controllerButtonEdge(gamepad, 1)) {
                close();
                document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true, cancelable: true }));
            }
        } else {
            // Keep button edge state current without intercepting native mouse/touchpad input.
            cancelStroke();
            for (const index of [0, 1, 4, 7, 12, 13, 14, 15]) controllerButtonEdge(gamepad, index);
            updateControllerCursor();
        }
        scheduleController();
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:pollController', __javascriptError); controllerState.frame = 0; scheduleController(); }}

    function scheduleController() { try {
        if (controllerState.frame || document.hidden || !controllerGamepad()) return;
        controllerState.frame = requestAnimationFrame(pollController);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:scheduleController', __javascriptError); throw __javascriptError; }}

    globalThis.localGptControllerInput = localGptDiagnostics.guardObject('localGptControllerInput', {
        getMode: () => controllerState.mode,
        setMode: mode => setControllerMode(mode),
        readGamepad: controllerGamepad,
        shouldConsumeGameInput: () => !actionWheel.busy() && controllerState.mode === 'control' && !document.activeElement?.closest(editableSelector),
        openContextAtCursor: () => controllerContextAction(),
        schedule: () => scheduleController()
    });

    function close() { try {
        const menu = document.getElementById(menuId);
        const restore = menu?.contains(document.activeElement) && controllerMenuOrigin?.isConnected;
        if (menu) menu.hidden = true;
        if (restore) controllerMenuOrigin.focus({ preventScroll: true });
        controllerMenuOrigin = null;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:close@12', __javascriptError); throw __javascriptError; }}


    function hasTextSelection() { try {
        const selection = globalThis.getSelection?.();
        return Boolean(selection && !selection.isCollapsed && selection.toString().trim().length > 0);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:hasTextSelection', __javascriptError); throw __javascriptError; }}

    function shouldUseNativeContextMenu(target, event) { try {
        if (event?.localGptControllerContext === true) return false;
        if (event?.shiftKey || event?.ctrlKey || event?.metaKey) return true;
        if (!(target instanceof Element)) return true;
        if (target.closest(editableSelector) || target.closest(copyableSelector) || hasTextSelection()) return true;
        const optedIn = localStorage.getItem('localgpt.customContextMenu') === 'true';
        const explicitlyEnabled = Boolean(target.closest('[data-localgpt-custom-context-menu="true"]'));
        return !(event?.altKey || optedIn || explicitlyEnabled);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:shouldUseNativeContextMenu', __javascriptError); throw __javascriptError; }}

    function addLink(menu, label, href) { try {
        const anchor = document.createElement('a');
        anchor.textContent = label;
        anchor.href = href;
        anchor.dataset.enhanceNav = "false";
        menu.appendChild(anchor);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:addLink@17', __javascriptError); throw __javascriptError; }}

    function addAction(menu, label, action, disabled = false) { try {
        const button = document.createElement('button');
        button.type = 'button';
        button.textContent = label;
        button.disabled = disabled;
        button.addEventListener('click', event => { try {
            event.stopPropagation();
            close();
            action();
         } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:button.addEventListener@30', __javascriptError); throw __javascriptError; }});
        menu.appendChild(button);
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:addAction@25', __javascriptError); throw __javascriptError; }}

    // Navigation only. The approval inbox owns every review, MFA prompt and decision.
    document.addEventListener('click', event => {
        try {
            if (event.target instanceof Element && event.target.closest('[data-print-reply]')) {
                const source = event.target.closest('p')?.querySelector('[data-reply-copy]');
                if (!source) return;
                const view = window.open('about:blank', '_blank');
                if (!view) return;
                view.opener = null;
                view.document.title = 'Council result';
                const article = view.document.createElement('article');
                article.style.cssText = 'white-space:pre-wrap;overflow-wrap:anywhere;font:12pt/1.5 serif;margin:2em';
                article.textContent = source.textContent;
                view.document.body.append(article);
                view.print();
                return;
            }
            if (event.target instanceof Element && event.target.closest('[data-delivery-approvals]'))
                click('[data-localgpt-command="open-approvals"]');
        } catch (error) {
            localGptDiagnostics.report('js/localgpt-context-menu.js:delivery-approvals', error);
            throw error;
        }
    });

    function click(selector) { try {
        const target = document.querySelector(selector);
        if (target instanceof HTMLElement) {
            target.click();
            return true;
        }
        return false;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:click@38', __javascriptError); throw __javascriptError; }}

    function clickByText(rootSelector, pattern) { try {
        const root = document.querySelector(rootSelector) || document;
        const candidates = root.querySelectorAll('button,[role="button"],a,[role="menuitem"]');
        for (const candidate of candidates) {
            const text = `${candidate.textContent || ''} ${candidate.getAttribute('title') || ''} ${candidate.getAttribute('aria-label') || ''}`.replace(/\s+/g, ' ').trim();
            if (pattern.test(text) && candidate instanceof HTMLElement && !candidate.hasAttribute('disabled')) {
                candidate.click();
                return true;
            }
        }
        return false;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:clickByText@47', __javascriptError); throw __javascriptError; }}

    function toggleDetails(selector) { try {
        const details = document.querySelector(selector);
        if (details instanceof HTMLDetailsElement) {
            details.open = !details.open;
            details.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
        }
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:toggleDetails@60', __javascriptError); throw __javascriptError; }}

    function buildMenu(target) { try {
        let menu = document.getElementById(menuId);
        if (!menu) {
            menu = document.createElement('nav');
            menu.id = menuId;
            menu.className = 'localgpt-context-menu';
            menu.setAttribute('aria-label', 'LocalGPT context menu');
            document.body.appendChild(menu);
        }
        menu.replaceChildren();

        const path = location.pathname.toLowerCase();
        if (path === '/chat') {
            addAction(menu, 'Focus message input', () => { try { return (document.dispatchEvent(new CustomEvent('localgpt:focus-chat'))); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@81', __javascriptError); throw __javascriptError; } });
            addAction(menu, 'Start new chat', () => { try { return (clickByText('[data-testid="chat-session-actions"]', /start new chat|new chat/i)); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@82', __javascriptError); throw __javascriptError; } });
            addAction(menu, 'Refresh local models', () => { try { return (clickByText('[data-testid="chat-page"]', /refresh (ollama|local models)/i)); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@83', __javascriptError); throw __javascriptError; } });
            addAction(menu, 'Show / hide Council controls', () => { try { return (toggleDetails('#localgpt-council-controls')); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@84', __javascriptError); throw __javascriptError; } });
            addAction(menu, 'Show / hide memory and projects', () => { try { return (toggleDetails('#localgpt-memory-controls')); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@85', __javascriptError); throw __javascriptError; } });
            addAction(menu, 'Open approvals & team', () => { try { return (click('[data-localgpt-command="open-approvals"], .human-inbox-launcher')); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@86', __javascriptError); throw __javascriptError; } });
            addAction(menu, 'Open Council spooler', () => { try { return (click('[data-localgpt-command="open-spooler"], .council-spooler-launcher')); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@87', __javascriptError); throw __javascriptError; } });
            menu.appendChild(document.createElement('hr'));
        } else if (path === '/database') {
            addAction(menu, 'Fit database workspace', () => { try { return (document.documentElement.classList.toggle('localgpt-database-compact')); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@90', __javascriptError); throw __javascriptError; } });
            addAction(menu, 'Wrap grid text', () => { try { return (document.documentElement.classList.toggle('localgpt-grid-wrap')); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@91', __javascriptError); throw __javascriptError; } });
            menu.appendChild(document.createElement('hr'));
        }

        addAction(menu, 'Use native browser context menu by default', () => { try {
            localStorage.setItem('localgpt.customContextMenu', 'false');
         } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:native-default', __javascriptError); throw __javascriptError; }});
        addAction(menu, 'Open browser developer tools', () => { try {
            if (globalThis.chrome?.webview?.postMessage) globalThis.chrome.webview.postMessage('localgpt-open-devtools');
            else console.info('Use the browser native context menu or F12 to open developer tools.');
         } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:open-devtools', __javascriptError); throw __javascriptError; }});
        addAction(menu, document.documentElement.classList.contains('localgpt-overlays-hidden') ? 'Show helper bars' : 'Hide helper bars', () => { try {
            document.documentElement.classList.toggle('localgpt-overlays-hidden');
         } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@95', __javascriptError); throw __javascriptError; }});
        addAction(menu, 'Review pending approvals', () => { try { return (click('[data-localgpt-command="open-approvals"], .human-inbox-launcher')); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@98', __javascriptError); throw __javascriptError; } });
        addAction(menu, 'Open Council spooler', () => { try { return (click('[data-localgpt-command="open-spooler"], .council-spooler-launcher')); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:addAction@99', __javascriptError); throw __javascriptError; } });
        for (const [label, href] of routeLinks) addLink(menu, label, href);
        return menu;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:buildMenu@68', __javascriptError); throw __javascriptError; }}

    document.addEventListener('contextmenu', event => { try {
        const target = event.target instanceof Element ? event.target : null;
        if (shouldUseNativeContextMenu(target, event)) { close(); return; }
        event.preventDefault();
        controllerMenuOrigin = event.localGptControllerContext ? document.activeElement : null;
        const menu = buildMenu(target);
        menu.hidden = false;
        if (event.localGptControllerContext) menu.querySelector('button,a')?.focus();
        const maxX = Math.max(8, window.innerWidth - menu.offsetWidth - 8);
        const maxY = Math.max(8, window.innerHeight - menu.offsetHeight - 8);
        menu.style.left = `${Math.min(event.clientX, maxX)}px`;
        menu.style.top = `${Math.min(event.clientY, maxY)}px`;
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:document.addEventListener@104', __javascriptError); throw __javascriptError; }});
    document.addEventListener('click', event => { try {
        if (!(event.target instanceof Element) || !event.target.closest(`#${menuId}`)) close();
     } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:document.addEventListener@115', __javascriptError); throw __javascriptError; }});
    document.addEventListener('keydown', event => { try { if (event.key === 'Escape') close();  } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:callback:document.addEventListener@118', __javascriptError); throw __javascriptError; }});
    window.addEventListener('blur', close);
    window.addEventListener('resize', () => { try {
        close();
        controllerState.x = Math.min(globalThis.innerWidth - 8, Math.max(8, controllerState.x));
        controllerState.y = Math.min(globalThis.innerHeight - 8, Math.max(8, controllerState.y));
        updateControllerCursor();
    } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:resize-controller', __javascriptError); throw __javascriptError; }});
    document.addEventListener('pointermove', event => { try {
        if (controllerState.mode !== 'cursor' || event.pointerType === 'touch') return;
        controllerState.x = Math.min(globalThis.innerWidth - 8, Math.max(8, Number(event.clientX) || controllerState.x));
        controllerState.y = Math.min(globalThis.innerHeight - 8, Math.max(8, Number(event.clientY) || controllerState.y));
        updateControllerCursor();
    } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:pointer-sync-controller', __javascriptError); throw __javascriptError; }}, { passive: true });
    window.addEventListener('gamepadconnected', scheduleController);
    window.addEventListener('gamepaddisconnected', () => { try { controllerState.buttons = []; updateControllerCursor(); } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:gamepadDisconnected', __javascriptError); throw __javascriptError; }});
    document.addEventListener('visibilitychange', () => { try {
        if (document.hidden && controllerState.frame) cancelAnimationFrame(controllerState.frame);
        controllerState.frame = 0;
        if (!document.hidden) scheduleController();
    } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:controllerVisibility', __javascriptError); throw __javascriptError; }});
    updateControllerCursor();
    scheduleController();
 } catch (__javascriptError) { localGptDiagnostics.report('js/localgpt-context-menu.js:ArrowFunction@2', __javascriptError); throw __javascriptError; }})();
