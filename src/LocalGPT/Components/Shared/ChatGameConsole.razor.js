// javascript-diagnostics: guarded
const gameConsole = (() => {
    'use strict';
    const diagnostics = globalThis.localGptJavaScriptDiagnostics || {
        report(context, error) { console.error(`LocalGPT JavaScript error in ${context}.`, error); }
    };
    const states = new Map();

    function syncPageDisplays(state) {
        const output = state.element.querySelector('[data-localgpt-page-displays]');
        if (state.pageDisplayOutput === output) return;
        state.stopPageDisplays?.();
        state.stopPageDisplays = null;
        state.pageDisplayOutput = output;
        const route = document.getElementById('current-main-window');
        if (!output || !route) return;

        const selectors = [
            'pre[data-localgpt-ascii-display]',
            'pre.localgpt-ascii-frame',
            'pre:has(> code.language-ascii)'
        ];
        let frame = 0;
        let previous = '';
        const refresh = () => {
            frame = 0;
            try {
                const displays = Array.from(route.querySelectorAll(selectors.join(',')))
                    .filter(element => element.getClientRects().length && getComputedStyle(element).visibility === 'visible')
                    .map(element => ({
                        title: element.dataset.localgptAsciiDisplay || element.getAttribute('aria-label') || 'ASCII frame',
                        text: element.textContent
                    }))
                    .filter(display => display.text.trim());
                const signature = JSON.stringify(displays);
                if (previous === signature) return;
                previous = signature;
                if (!displays.length) {
                    const empty = document.createElement('p');
                    empty.textContent = 'No visible ASCII displays on this page.';
                    output.replaceChildren(empty);
                    return;
                }

                const content = document.createDocumentFragment();
                for (const display of displays) {
                    const section = document.createElement('section');
                    const title = document.createElement('h3');
                    const pre = document.createElement('pre');
                    title.textContent = display.title;
                    pre.textContent = display.text;
                    section.append(title, pre);
                    content.append(section);
                }
                output.replaceChildren(content);
            } catch (error) {
                diagnostics.report('localgpt-game-console.pageDisplays', error);
            }
        };
        const schedule = () => {
            if (!frame) frame = requestAnimationFrame(refresh);
        };
        const observer = new MutationObserver(schedule);
        observer.observe(route, {
            subtree: true, childList: true, characterData: true, attributes: true,
            attributeFilter: ['class', 'style', 'hidden', 'open', 'aria-label', 'data-localgpt-ascii-display']
        });
        window.addEventListener('resize', schedule);
        state.stopPageDisplays = () => {
            observer.disconnect();
            window.removeEventListener('resize', schedule);
            if (frame) cancelAnimationFrame(frame);
        };
        refresh();
    }

    const ansi16Palette = [
        '#000000', '#800000', '#008000', '#808000', '#000080', '#800080', '#008080', '#c0c0c0',
        '#808080', '#ff0000', '#00ff00', '#ffff00', '#0000ff', '#ff00ff', '#00ffff', '#ffffff'
    ];

    function indexedColor(index) {
        try {
            const value = Math.max(0, Math.min(255, Number(index) || 0));
            if (value < 16) return ansi16Palette[value];
            if (value >= 232) {
                const channel = 8 + (value - 232) * 10;
                return `rgb(${channel}, ${channel}, ${channel})`;
            }
            const cube = value - 16;
            const levels = [0, 95, 135, 175, 215, 255];
            const red = levels[Math.floor(cube / 36) % 6];
            const green = levels[Math.floor(cube / 6) % 6];
            const blue = levels[cube % 6];
            return `rgb(${red}, ${green}, ${blue})`;
        } catch (error) {
            diagnostics.report('localgpt-game-console.indexedColor', error);
            return null;
        }
    }

    function paletteColor(mode, index) {
        try {
            if (index === null || index === undefined) return null;
            const normalizedMode = String(mode || 'Indexed256').toLowerCase();
            if (normalizedMode === 'ansi16') return ansi16Palette[Math.max(0, Math.min(15, Number(index) || 0))];
            return indexedColor(index);
        } catch (error) {
            diagnostics.report('localgpt-game-console.paletteColor', error);
            return null;
        }
    }

    function normalizePresentation(mode, foreground, background, runs) {
        try {
            const name = String(mode || 'TerminalDefault');
            return {
                mode: name,
                foreground: Number.isFinite(Number(foreground)) ? Number(foreground) : (name === 'Ansi16' ? 10 : 46),
                background: Number.isFinite(Number(background)) ? Number(background) : 0,
                runs: Array.isArray(runs) ? runs.slice(0, 4096) : []
            };
        } catch (error) {
            diagnostics.report('localgpt-game-console.normalizePresentation', error);
            return { mode:'TerminalDefault', foreground:46, background:0, runs:[] };
        }
    }

    function applyTextStyle(element, style, presentation) {
        try {
            if (!(element instanceof HTMLElement) || !style) return;
            const mode = style.colorMode || (presentation.mode === 'TerminalDefault' ? 'Indexed256' : presentation.mode);
            let foreground = style.foregroundColor;
            let background = style.backgroundColor;
            if (style.invert) {
                const resolvedForeground = foreground ?? presentation.foreground;
                const resolvedBackground = background ?? presentation.background;
                foreground = resolvedBackground;
                background = resolvedForeground;
            }
            const foregroundCss = paletteColor(mode, foreground);
            const backgroundCss = paletteColor(mode, background);
            if (foregroundCss) element.style.color = foregroundCss;
            if (backgroundCss) element.style.backgroundColor = backgroundCss;
            if (style.bold) element.style.fontWeight = '700';
            if (style.dim) element.style.opacity = '0.68';
        } catch (error) {
            diagnostics.report('localgpt-game-console.applyTextStyle', error);
        }
    }

    function renderStyledAscii(screen, text, mode, foreground, background, runs) {
        try {
            if (!(screen instanceof HTMLElement)) return;
            const value = String(text || '').replace(/\r\n?/g, '\n');
            const presentation = normalizePresentation(mode, foreground, background, runs);
            screen.replaceChildren();
            screen.style.removeProperty('color');
            screen.style.removeProperty('background-color');
            if (presentation.mode !== 'TerminalDefault') {
                const foregroundCss = paletteColor(presentation.mode, presentation.foreground);
                const backgroundCss = paletteColor(presentation.mode, presentation.background);
                if (foregroundCss) screen.style.color = foregroundCss;
                if (backgroundCss) screen.style.backgroundColor = backgroundCss;
            }
            const lines = value.split('\n');
            const byLine = new Map();
            for (const run of presentation.runs) {
                const y = Number(run?.y);
                const x = Number(run?.x);
                const length = Number(run?.length);
                if (!Number.isInteger(y) || y < 0 || y >= lines.length || !Number.isFinite(x) || !Number.isFinite(length) || length <= 0 || !run?.style) continue;
                if (!byLine.has(y)) byLine.set(y, []);
                byLine.get(y).push({ x:Math.max(0, Math.trunc(x)), length:Math.max(1, Math.trunc(length)), style:run.style });
            }
            lines.forEach((line, y) => {
                const chars = Array.from(line);
                const styles = new Array(chars.length).fill(null);
                for (const run of byLine.get(y) || []) {
                    const end = Math.min(chars.length, run.x + run.length);
                    for (let x = run.x; x < end; x += 1) styles[x] = run.style;
                }
                let start = 0;
                while (start < chars.length) {
                    const style = styles[start];
                    let end = start + 1;
                    while (end < chars.length && styles[end] === style) end += 1;
                    const chunk = chars.slice(start, end).join('');
                    if (style) {
                        const span = document.createElement('span');
                        span.textContent = chunk;
                        applyTextStyle(span, style, presentation);
                        screen.appendChild(span);
                    } else {
                        screen.appendChild(document.createTextNode(chunk));
                    }
                    start = end;
                }
                if (y < lines.length - 1) screen.appendChild(document.createTextNode('\n'));
            });
        } catch (error) {
            diagnostics.report('localgpt-game-console.renderStyledAscii', error);
            if (screen instanceof HTMLElement) screen.textContent = String(text || '');
        }
    }

    function renderPixelFrame(state, text, mode, foreground, background, runs) {
        try {
            if (!state?.element) return;
            const canvas = state.element.querySelector('[data-game-pixel-screen]');
            if (!(canvas instanceof HTMLCanvasElement)) return;
            if (state.authoredScene && state.authoredClock && globalThis.localgptGameStudio?.draw) {
                globalThis.localgptGameStudio.draw(canvas.id, state.authoredScene, state.authoredClock);
                state.pixelCanvas = canvas;
                requestScale(state);
                return;
            }
            const value = String(text || '').replace(/\r\n?/g, '\n');
            const presentation = normalizePresentation(mode, foreground, background, runs);
            const lines = value.split('\n');
            const columns = Math.max(1, ...lines.map(line => Array.from(line).length));
            const rows = Math.max(1, lines.length);
            // Scenes that paint cell backgrounds (the ANSI battle view) are laid out for terminal cells of about 1:2,
            // so their pixels keep the same proportions as on the text screen. Plain frames keep the classic 6x8 grid.
            const paintsBackgrounds = presentation.runs.some(run => run?.style && run.style.backgroundColor !== null && run.style.backgroundColor !== undefined);
            const cellWidth = 6;
            const cellHeight = paintsBackgrounds ? 12 : 8;
            const glyphBaseline = paintsBackgrounds ? 9 : 7;
            canvas.width = Math.max(cellWidth, columns * cellWidth);
            canvas.height = Math.max(cellHeight, rows * cellHeight);
            canvas.dataset.columns = String(columns);
            canvas.dataset.rows = String(rows);
            const context = canvas.getContext('2d', { alpha: false });
            if (!context) return;
            context.imageSmoothingEnabled = false;
            const defaultBackground = presentation.mode === 'TerminalDefault'
                ? '#020704'
                : paletteColor(presentation.mode, presentation.background) || '#020704';
            const defaultForeground = presentation.mode === 'TerminalDefault'
                ? '#b9ffba'
                : paletteColor(presentation.mode, presentation.foreground) || '#b9ffba';
            context.fillStyle = defaultBackground;
            context.fillRect(0, 0, canvas.width, canvas.height);
            context.font = '7px "Cascadia Mono", "Consolas", monospace';
            context.textBaseline = 'alphabetic';

            const byLine = new Map();
            for (const run of presentation.runs) {
                const y = Number(run?.y);
                const x = Number(run?.x);
                const length = Number(run?.length);
                if (!Number.isInteger(y) || y < 0 || y >= rows || !Number.isFinite(x) || !Number.isFinite(length) || length <= 0 || !run?.style) continue;
                if (!byLine.has(y)) byLine.set(y, []);
                byLine.get(y).push({ x:Math.max(0, Math.trunc(x)), length:Math.max(1, Math.trunc(length)), style:run.style });
            }

            lines.forEach((line, y) => {
                const chars = Array.from(line);
                const styles = new Array(chars.length).fill(null);
                for (const run of byLine.get(y) || []) {
                    const end = Math.min(chars.length, run.x + run.length);
                    for (let x = run.x; x < end; x += 1) styles[x] = run.style;
                }
                chars.forEach((character, x) => {
                    if (!character) return;
                    const style = styles[x];
                    // A space still owns its cell background (sky, grass, panels); only unstyled spaces are skipped.
                    if (character === ' ' && !style) return;
                    let foregroundCss = defaultForeground;
                    let backgroundCss = null;
                    if (style) {
                        const styleMode = style.colorMode || (presentation.mode === 'TerminalDefault' ? 'Indexed256' : presentation.mode);
                        let foregroundIndex = style.foregroundColor;
                        let backgroundIndex = style.backgroundColor;
                        if (style.invert) {
                            const resolvedForeground = foregroundIndex ?? presentation.foreground;
                            const resolvedBackground = backgroundIndex ?? presentation.background;
                            foregroundIndex = resolvedBackground;
                            backgroundIndex = resolvedForeground;
                        }
                        foregroundCss = paletteColor(styleMode, foregroundIndex) || foregroundCss;
                        backgroundCss = paletteColor(styleMode, backgroundIndex);
                    }
                    const left = x * cellWidth;
                    const top = y * cellHeight;
                    if (backgroundCss) {
                        context.fillStyle = backgroundCss;
                        context.fillRect(left, top, cellWidth, cellHeight);
                    }
                    if (character === ' ') return;
                    context.fillStyle = foregroundCss;
                    if (character === '█') context.fillRect(left, top, cellWidth, cellHeight);
                    else if (character === '▓') context.fillRect(left, top + 1, cellWidth, Math.max(1, cellHeight - 2));
                    else if (character === '▒') context.fillRect(left + 1, top + 1, Math.max(1, cellWidth - 2), Math.max(1, cellHeight - 2));
                    else if (character === '░') context.fillRect(left + 2, top + 2, Math.max(1, cellWidth - 4), Math.max(1, cellHeight - 4));
                    else context.fillText(character, left, top + glyphBaseline);
                });
            });
            state.pixelCanvas = canvas;
        } catch (error) {
            diagnostics.report('localgpt-game-console.renderPixelFrame', error);
        }
    }

    function updateDisplayMode(state, mode) {
        try {
            if (!state?.element) return;
            const requested = String(mode || state.element.dataset.displayMode || 'ascii').toLowerCase();
            state.displayMode = requested === 'pixel' ? 'pixel' : 'ascii';
            state.element.dataset.displayMode = state.displayMode;
            const screen = state.element.querySelector('[data-game-animation-screen]');
            const canvas = state.element.querySelector('[data-game-pixel-screen]');
            if (screen instanceof HTMLElement) screen.hidden = state.displayMode === 'pixel';
            if (canvas instanceof HTMLCanvasElement) canvas.hidden = state.displayMode !== 'pixel';
            if (state.displayMode === 'pixel' && typeof state.currentFrameText === 'string') {
                renderPixelFrame(
                    state,
                    state.currentFrameText,
                    state.currentFrameColorMode,
                    state.currentFrameForeground,
                    state.currentFrameBackground,
                    state.currentFrameStyleRuns);
            }
            requestScale(state);
        } catch (error) {
            diagnostics.report('localgpt-game-console.updateDisplayMode', error);
        }
    }

    function applySubtitleStyle(state, subtitle) {
        try {
            if (!(subtitle instanceof HTMLElement)) return;
            subtitle.style.removeProperty('color');
            subtitle.style.removeProperty('background-color');
            subtitle.style.removeProperty('font-weight');
            subtitle.style.removeProperty('opacity');
            const presentation = normalizePresentation(state.sequenceColorMode, state.sequenceDefaultForeground, state.sequenceDefaultBackground, []);
            applyTextStyle(subtitle, state.sequenceSubtitleStyle, presentation);
        } catch (error) {
            diagnostics.report('localgpt-game-console.applySubtitleStyle', error);
        }
    }


    function measureFrame(screen, maximumColumns = Number.POSITIVE_INFINITY) {
        try {
            const text = String(screen.textContent || '').replace(/\r\n?/g, '\n');
            const lines = text.split('\n');
            const rawColumns = Math.max(1, ...lines.map(line => Array.from(line).length));
            const columns = Math.max(1, Math.min(rawColumns, maximumColumns));
            const rows = Math.max(1, lines.length);
            const computed = getComputedStyle(screen);
            const fontSize = Number.parseFloat(computed.fontSize) || 16;
            const lineHeight = Number.parseFloat(computed.lineHeight) || fontSize * 1.08;
            const canvas = document.createElement('canvas');
            const context = canvas.getContext('2d');
            if (context) context.font = computed.font;
            const glyphWidth = Math.max(1, context?.measureText('M').width || fontSize * .62);
            const paddingX = (Number.parseFloat(computed.paddingLeft) || 0) + (Number.parseFloat(computed.paddingRight) || 0);
            const paddingY = (Number.parseFloat(computed.paddingTop) || 0) + (Number.parseFloat(computed.paddingBottom) || 0);
            return {
                columns,
                rows,
                fontSize,
                glyphRatio: glyphWidth / Math.max(1, fontSize),
                lineHeightRatio: lineHeight / Math.max(1, fontSize),
                paddingX,
                paddingY
            };
        } catch (error) {
            diagnostics.report('localgpt-game-console.measureFrame', error);
            return { columns: 80, rows: 25, fontSize: 16, glyphRatio: .62, lineHeightRatio: 1.08, paddingX: 0, paddingY: 0 };
        }
    }

    function resolveScaleSurface(state) {
        try {
            if (!state?.element) return null;
            const gameViewport = state.element.querySelector('.chat-game-screen-viewport');
            const gameScreen = gameViewport?.querySelector('.chat-game-screen');
            if (gameViewport instanceof HTMLElement && gameScreen instanceof HTMLElement && !gameScreen.hidden)
                return { viewport: gameViewport, screen: gameScreen, scrollback: false };

            const conversationViewport = state.element.querySelector('.ascii-conversation-output');
            const conversationScreen = conversationViewport?.querySelector('.chat-game-screen');
            if (conversationViewport instanceof HTMLElement && conversationScreen instanceof HTMLElement)
                return { viewport: conversationViewport, screen: conversationScreen, scrollback: true };

            const operatorViewport = state.element.querySelector('.ascii-operator-output');
            const operatorScreen = operatorViewport?.querySelector('.chat-game-screen');
            if (operatorViewport instanceof HTMLElement && operatorScreen instanceof HTMLElement)
                return { viewport: operatorViewport, screen: operatorScreen, scrollback: true };

            return null;
        } catch (error) {
            diagnostics.report('localgpt-game-console.resolveScaleSurface', error);
            return null;
        }
    }

    function setFittedFontSize(state, fontSize) {
        try {
            if (!state?.element) return;
            const next = `${fontSize.toFixed(2)}px`;
            if (state.lastFitFontSize === next) return;
            state.lastFitFontSize = next;
            state.element.style.setProperty('--localgpt-game-fit-font-size', next);
        } catch (error) {
            diagnostics.report('localgpt-game-console.setFittedFontSize', error);
        }
    }

    function applyScale(state) {
        try {
            if (!state?.element) return;
            const surface = resolveScaleSurface(state);
            const scaleMode = state.element.dataset.scaleMode || 'fit';
            if (!surface) return;
            const { viewport, screen, scrollback } = surface;

            if (state.displayMode === 'pixel' && !scrollback) {
                state.element.style.removeProperty('--localgpt-game-fit-font-size');
                state.lastFitFontSize = '';
                const canvas = state.element.querySelector('[data-game-pixel-screen]');
                if (!(canvas instanceof HTMLCanvasElement) || canvas.hidden || canvas.width <= 0 || canvas.height <= 0) return;
                const availableWidth = Math.max(1, viewport.clientWidth - 12);
                const availableHeight = Math.max(1, viewport.clientHeight - 12);
                const widthScale = availableWidth / canvas.width;
                const heightScale = availableHeight / canvas.height;
                const scale = scaleMode === 'native' ? 1 : scaleMode === 'width' ? widthScale : Math.min(widthScale, heightScale);
                const boundedScale = Math.max(.15, Math.min(12, scale));
                const nextWidth = `${Math.max(1, Math.floor(canvas.width * boundedScale))}px`;
                const nextHeight = `${Math.max(1, Math.floor(canvas.height * boundedScale))}px`;
                if (canvas.style.width !== nextWidth) canvas.style.width = nextWidth;
                if (canvas.style.height !== nextHeight) canvas.style.height = nextHeight;
                return;
            }

            const scaledMode = scaleMode === 'fit' || scaleMode === 'width';
            if (!scaledMode) {
                state.element.style.removeProperty('--localgpt-game-fit-font-size');
                state.lastFitFontSize = '';
                return;
            }

            const availableWidth = Math.max(1, viewport.clientWidth - 12);
            const availableHeight = Math.max(1, viewport.clientHeight - 12);
            // Scrollback surfaces deliberately fit a readable terminal line and keep vertical scrolling.
            // A multi-megabyte Council transcript must never be shrunk to fit its complete history into one viewport.
            const metrics = measureFrame(screen, scrollback ? 168 : Number.POSITIVE_INFINITY);
            const widthFont = Math.max(1, (availableWidth - metrics.paddingX) / Math.max(.01, metrics.columns * metrics.glyphRatio));
            const heightFont = Math.max(1, (availableHeight - metrics.paddingY) / Math.max(.01, metrics.rows * metrics.lineHeightRatio));
            const requestedFont = scrollback || scaleMode === 'width' ? widthFont : Math.min(widthFont, heightFont);
            const minimumFont = scrollback ? 8 : 5.5;
            const fontSize = Math.max(minimumFont, Math.min(36, requestedFont));
            setFittedFontSize(state, fontSize);
        } catch (error) {
            diagnostics.report('localgpt-game-console.applyScale', error);
        }
    }

    function requestScale(state) {
        try {
            if (!state) return;
            if (state.scaleFrame) cancelAnimationFrame(state.scaleFrame);
            state.scaleFrame = requestAnimationFrame(() => applyScale(state));
        } catch (error) {
            diagnostics.report('localgpt-game-console.requestScale', error);
        }
    }

    function isNearBottom(region) {
        try {
            return region.scrollHeight - region.scrollTop - region.clientHeight <= 32;
        } catch (error) {
            diagnostics.report('localgpt-game-console.isNearBottom', error);
            return true;
        }
    }

    function scrollToTail(region) {
        try {
            region.scrollTop = Math.max(0, region.scrollHeight - region.clientHeight);
        } catch (error) {
            diagnostics.report('localgpt-game-console.scrollToTail', error);
        }
    }

    function attachFollowTail(state) {
        try {
            state.followTailRegions ||= new Map();
            for (const [region, entry] of state.followTailRegions) {
                if (!(region instanceof HTMLElement) || !region.isConnected) {
                    entry?.observer?.disconnect?.();
                    state.followTailRegions.delete(region);
                }
            }
            state.element.querySelectorAll('.ascii-conversation-output, .ascii-operator-output').forEach(region => {
                if (!(region instanceof HTMLElement) || state.followTailRegions.has(region)) return;
                const entry = { enabled: true, observer: null };
                region.addEventListener('scroll', () => { entry.enabled = isNearBottom(region); }, { signal: state.abort.signal, passive: true });
                state.followTailRegions.set(region, entry);
                requestAnimationFrame(() => scrollToTail(region));
            });
        } catch (error) {
            diagnostics.report('localgpt-game-console.attachFollowTail', error);
        }
    }

    function fullscreenHost(element) {
        try {
            if (!(element instanceof HTMLElement)) return null;
            const popupRoot = element.closest('dxbl-popup-root');
            return popupRoot instanceof HTMLElement ? popupRoot : element;
        } catch (error) {
            diagnostics.report('localgpt-game-console.fullscreenHost', error);
            return element instanceof HTMLElement ? element : null;
        }
    }

    function setFullscreenPopupPresentation(state, active) {
        try {
            if (!state?.element) return;
            const element = state.element;
            const host = fullscreenHost(element);
            const popupCell = element.closest('dxbl-popup-cell');
            const modalRoot = element.closest('dxbl-modal-root');
            const modalDialog = element.closest('dxbl-modal-dialog');
            if (host instanceof HTMLElement) host.classList.toggle('localgpt-game-fullscreen-host', active);
            if (popupCell instanceof HTMLElement) popupCell.classList.toggle('localgpt-game-fullscreen-cell', active);
            if (modalRoot instanceof HTMLElement) modalRoot.classList.toggle('localgpt-game-fullscreen-modal-root', active);
            if (modalDialog instanceof HTMLElement) modalDialog.classList.toggle('localgpt-game-fullscreen-dialog', active);
            element.classList.toggle('localgpt-game-fullscreen', active);
        } catch (error) {
            diagnostics.report('localgpt-game-console.setFullscreenPopupPresentation', error);
        }
    }

    function updateFullscreenPresentation(state) {
        try {
            if (!state?.element) return;
            const host = fullscreenHost(state.element);
            const active = host instanceof HTMLElement && document.fullscreenElement === host;
            setFullscreenPopupPresentation(state, active);
            requestScale(state);
        } catch (error) {
            diagnostics.report('localgpt-game-console.updateFullscreenPresentation', error);
        }
    }

    function isInteractiveTarget(target) {
        try {
            const element = target instanceof Element ? target : null;
            if (!element) return false;
            return Boolean(element.closest([
                'input', 'textarea', 'select', 'button', 'a[href]',
                '[contenteditable="true"]', '[role="combobox"]', '[role="listbox"]',
                '[role="option"]', '[role="button"]', '[role="textbox"]',
                '.dxbl-combobox', '.dxbl-dropdown', '.dxbl-popup'
            ].join(',')));
        } catch (error) {
            diagnostics.report('localgpt-game-console.isInteractiveTarget', error);
            return false;
        }
    }

    // Keyboard and gamepad inputs are game content: the server parses the running game's input bindings into
    // { action, keys, controls } mappings (setInputMap), so no game action is named in this module.
    function applyInputMap(state, mappings) {
        try {
            state.keyActions = new Map();
            state.padButtons = new Map();
            state.padAxes = [];
            for (const mapping of Array.isArray(mappings) ? mappings : []) {
                const action = typeof mapping?.action === 'string' ? mapping.action : '';
                if (!action) continue;
                for (const code of Array.isArray(mapping.keys) ? mapping.keys : []) {
                    if (typeof code === 'string' && code && !state.keyActions.has(code)) state.keyActions.set(code, action);
                }
                for (const control of Array.isArray(mapping.controls) ? mapping.controls : []) {
                    const parts = typeof control === 'string' ? control.split(':') : [];
                    const index = Number(parts[1]);
                    if (!Number.isInteger(index) || index < 0) continue;
                    if (parts[0] === 'button' && !state.padButtons.has(index)) state.padButtons.set(index, action);
                    else if (parts[0] === 'axis' && (parts[2] === '-' || parts[2] === '+')) state.padAxes.push({ index, sign: parts[2] === '-' ? -1 : 1, action });
                }
            }
        } catch (error) {
            diagnostics.report('localgpt-game-console.applyInputMap', error);
        }
    }


    function markPressed(state, actions) {
        try {
            const active = actions instanceof Set ? actions : new Set(actions || []);
            const signature = [...active].sort().join('|');
            if (state.pressedSignature === signature) return;
            state.pressedSignature = signature;
            state.element.querySelectorAll('[data-game-action], [data-semantic-action]').forEach(button => {
                const semantic = button.getAttribute('data-semantic-action');
                const action = semantic || button.getAttribute('data-game-action');
                const mapped = [semantic || action];
                button.classList.toggle('is-pressed', mapped.some(item => active.has(item)));
            });
        } catch (error) {
            diagnostics.report('localgpt-game-console.markPressed', error);
        }
    }

    async function submit(state, action) {
        try {
            if (!state?.enabled || state.busy || !action) return;
            state.busy = true;
            await state.reference.invokeMethodAsync('SubmitControlFromJs', action);
        } catch (error) {
            diagnostics.report('localgpt-game-console.submit', error);
        } finally {
            if (state) window.setTimeout(() => { state.busy = false; }, 120);
        }
    }

    function connectedGamepad() {
        try {
            if (!navigator.getGamepads) return null;
            return globalThis.localGptControllerInput?.readGamepad?.() ?? Array.from(navigator.getGamepads()).find(Boolean) ?? null;
        } catch (error) {
            diagnostics.report('localgpt-game-console.connectedGamepad', error);
            return null;
        }
    }

    function cancelGamepadFrame(state) {
        try {
            if (!state?.frame) return;
            cancelAnimationFrame(state.frame);
            state.frame = 0;
        } catch (error) {
            diagnostics.report('localgpt-game-console.cancelGamepadFrame', error);
        }
    }

    function scheduleGamepadFrame(state) {
        try {
            if (!state || state.frame || !states.has(state.id) || !state.enabled || document.hidden || !state.windowFocused || !connectedGamepad()) return;
            state.frame = requestAnimationFrame(() => pollGamepad(state));
        } catch (error) {
            diagnostics.report('localgpt-game-console.scheduleGamepadFrame', error);
        }
    }

    function normalizedGamepadAxis(value, deadzone = .2) {
        try {
            const numeric = Number(value) || 0;
            const magnitude = Math.abs(numeric);
            if (magnitude <= deadzone) return 0;
            const normalized = Math.min(1, (magnitude - deadzone) / Math.max(.01, 1 - deadzone));
            return Math.sign(numeric) * Math.pow(normalized, 1.45);
        } catch (error) {
            diagnostics.report('localgpt-game-console.normalizedGamepadAxis', error);
            return 0;
        }
    }

    function gamepadRepeatDelay(strength) {
        try {
            const normalized = Math.max(0, Math.min(1, Number(strength) || 0));
            return Math.round(210 - (normalized * 115));
        } catch (error) {
            diagnostics.report('localgpt-game-console.gamepadRepeatDelay', error);
            return 150;
        }
    }

    function pollGamepad(state) {
        try {
            if (!state || !states.has(state.id)) return;
            state.frame = 0;
            if (!state.enabled || document.hidden || !state.windowFocused) return;
            const pad = connectedGamepad();
            if (!pad) {
                state.previousButtons.clear();
                state.gamepadNextRepeat = 0;
                state.gamepadRepeatAction = '';
                markPressed(state, new Set());
                return;
            }
            if (globalThis.localGptControllerInput?.shouldConsumeGameInput?.() === false) {
                state.previousButtons.clear();
                state.gamepadNextRepeat = 0;
                state.gamepadRepeatAction = '';
                markPressed(state, new Set());
                scheduleGamepadFrame(state);
                return;
            }

            const pressed = new Set();
            const continuous = new Map();
            const setContinuous = (action, strength) => {
                if (!action || strength <= 0) return;
                pressed.add(action);
                continuous.set(action, Math.max(continuous.get(action) || 0, strength));
            };
            // Standard-gamepad policy: analog triggers (6, 7) repeat with their pressure, the D-pad (12-15) repeats at
            // full strength, every other button fires once per press, and stick axes repeat with their deflection.
            for (const [index, action] of state.padButtons || new Map()) {
                const button = pad.buttons[index];
                if (!button) continue;
                if (index === 6 || index === 7) {
                    if (button.pressed || Number(button.value || 0) > .22) setContinuous(action, Math.max(.45, Number(button.value || 0)));
                } else if (index >= 12 && index <= 15) {
                    if (button.pressed) setContinuous(action, 1);
                } else if (button.pressed) {
                    pressed.add(action);
                }
            }
            for (const axis of state.padAxes || []) {
                const value = normalizedGamepadAxis(pad.axes[axis.index]);
                if (axis.sign < 0 && value < 0) setContinuous(axis.action, -value);
                if (axis.sign > 0 && value > 0) setContinuous(axis.action, value);
            }

            markPressed(state, pressed);
            let submitted = false;
            for (const action of pressed) {
                if (!state.previousButtons.has(action)) {
                    submit(state, action);
                    submitted = true;
                    state.gamepadRepeatAction = action;
                    state.gamepadNextRepeat = performance.now() + gamepadRepeatDelay(continuous.get(action) || 1);
                    break;
                }
            }

            if (!submitted && continuous.size > 0 && performance.now() >= (state.gamepadNextRepeat || 0)) {
                const [action, strength] = [...continuous.entries()].sort((left, right) => right[1] - left[1])[0];
                submit(state, action);
                state.gamepadRepeatAction = action;
                state.gamepadNextRepeat = performance.now() + gamepadRepeatDelay(strength);
            } else if (continuous.size === 0) {
                state.gamepadRepeatAction = '';
                state.gamepadNextRepeat = 0;
            }

            state.previousButtons = pressed;
            scheduleGamepadFrame(state);
        } catch (error) {
            diagnostics.report('localgpt-game-console.pollGamepad', error);
        }
    }

    function cancelSequenceTimer(state) {
        try {
            if (!state?.sequenceTimer) return;
            clearTimeout(state.sequenceTimer);
            state.sequenceTimer = 0;
        } catch (error) {
            diagnostics.report('localgpt-game-console.cancelSequenceTimer', error);
        }
    }

    function cancelSequenceSubtitleTimer(state) {
        try {
            if (!state?.sequenceSubtitleTimer) return;
            clearTimeout(state.sequenceSubtitleTimer);
            state.sequenceSubtitleTimer = 0;
        } catch (error) {
            diagnostics.report('localgpt-game-console.cancelSequenceSubtitleTimer', error);
        }
    }

    function updateGameSequenceSubtitle(state, visible) {
        try {
            const subtitle = state?.element?.querySelector('[data-game-animation-subtitle]');
            if (!(subtitle instanceof HTMLElement)) return;
            const value = typeof state.sequenceSubtitle === 'string' ? state.sequenceSubtitle.trim() : '';
            subtitle.textContent = value;
            applySubtitleStyle(state, subtitle);
            subtitle.hidden = !visible || !value;
        } catch (error) {
            diagnostics.report('localgpt-game-console.updateGameSequenceSubtitle', error);
        }
    }

    function renderSequenceFrame(state) {
        try {
            // Animations pause only while the page is hidden (tab in background, minimized). A visible but unfocused window,
            // e.g. the game on a second monitor while another app has focus, keeps playing.
            if (!state || !states.has(state.id) || state.sequenceFrames.length < 2 || document.hidden) return;
            const screen = state.element.querySelector(state.sequenceSelector || '[data-ascii-sequence-screen]');
            if (!(screen instanceof HTMLElement)) return;
            const index = state.sequenceOneShot
                ? Math.min(state.sequenceIndex, state.sequenceFrames.length - 1)
                : state.sequenceIndex % state.sequenceFrames.length;
            const frame = state.sequenceFrames[index] || '';
            const frameRuns = Array.isArray(state.sequenceFrameStyleRuns?.[index]) ? state.sequenceFrameStyleRuns[index] : [];
            if (state.sequenceOneShot) renderStyledAscii(screen, frame, state.sequenceColorMode, state.sequenceDefaultForeground, state.sequenceDefaultBackground, frameRuns);
            else if (screen.textContent !== frame) screen.textContent = frame;
            if (state.sequenceSelector === '[data-game-animation-screen]') {
                state.currentFrameText = frame;
                state.currentFrameColorMode = state.sequenceColorMode;
                state.currentFrameForeground = state.sequenceDefaultForeground;
                state.currentFrameBackground = state.sequenceDefaultBackground;
                state.currentFrameStyleRuns = frameRuns;
                if (state.displayMode === 'pixel') renderPixelFrame(state, frame, state.sequenceColorMode, state.sequenceDefaultForeground, state.sequenceDefaultBackground, frameRuns);
                requestScale(state);
            }
            cancelSequenceTimer(state);
            if (state.sequenceOneShot && index >= state.sequenceFrames.length - 1) {
                state.sequenceIndex = state.sequenceFrames.length;
                cancelSequenceSubtitleTimer(state);
                state.sequenceSubtitleTimer = window.setTimeout(() => {
                    state.sequenceSubtitleTimer = 0;
                    updateGameSequenceSubtitle(state, false);
                }, state.sequenceSubtitleHold);
                return;
            }
            state.sequenceIndex = state.sequenceOneShot ? index + 1 : (index + 1) % state.sequenceFrames.length;
            state.sequenceTimer = window.setTimeout(() => renderSequenceFrame(state), state.sequenceDelay);
        } catch (error) {
            diagnostics.report('localgpt-game-console.renderSequenceFrame', error);
        }
    }

    function scheduleSequence(state) {
        try {
            if (!state || state.sequenceTimer || state.sequenceFrames.length < 2 || document.hidden || (state.sequenceOneShot && state.sequenceIndex >= state.sequenceFrames.length)) return;
            state.sequenceTimer = window.setTimeout(() => {
                state.sequenceTimer = 0;
                renderSequenceFrame(state);
            }, state.sequenceDelay);
        } catch (error) {
            diagnostics.report('localgpt-game-console.scheduleSequence', error);
        }
    }

    const componentConsole = {
        attach(id, reference) {
            try {
                const element = document.getElementById(id);
                if (!(element instanceof HTMLElement)) return;
                this.detach(id);
                const state = { id, element, reference, enabled:false, busy:false, previousButtons:new Set(), gamepadNextRepeat:0, gamepadRepeatAction:'', keyboardActions:new Set(), keyActions:new Map(), padButtons:new Map(), padAxes:[], pressedSignature:'', frame:0, scaleFrame:0, sequenceFrames:[], sequenceIndex:0, sequenceDelay:650, sequenceSelector:'[data-ascii-sequence-screen]', sequenceTimer:0, sequenceOneShot:false, sequenceSubtitle:'', sequenceSubtitleHold:1500, sequenceSubtitleTimer:0, sequenceColorMode:'TerminalDefault', sequenceDefaultForeground:46, sequenceDefaultBackground:0, sequenceFrameStyleRuns:[], sequenceSubtitleStyle:null, displayMode:String(element.dataset.displayMode || 'ascii').toLowerCase() === 'pixel' ? 'pixel' : 'ascii', currentFrameText:'', currentFrameColorMode:'TerminalDefault', currentFrameForeground:46, currentFrameBackground:0, currentFrameStyleRuns:[], authoredScene:null, authoredClock:null, pixelCanvas:null, windowFocused:document.hasFocus(), abort:new AbortController(), followTailRegions:new Map(), resizeObserver:null, lastFitFontSize:'' };
                states.set(id, state);
                attachFollowTail(state);
                updateDisplayMode(state, state.displayMode);
                requestScale(state);
                element.addEventListener('pointerdown', event => {
                    const target = event.target instanceof Element ? event.target.closest('[data-semantic-action]') : null;
                    const semanticAction = target?.getAttribute('data-semantic-action');
                    if (semanticAction) markPressed(state, new Set([semanticAction]));
                    if (isInteractiveTarget(event.target)) return;
                    element.focus({ preventScroll:true });
                }, { signal:state.abort.signal });
                const clearPointerPress = () => markPressed(state, state.keyboardActions);
                element.addEventListener('pointerup', clearPointerPress, { signal:state.abort.signal });
                element.addEventListener('pointercancel', clearPointerPress, { signal:state.abort.signal });
                document.addEventListener('fullscreenchange', () => updateFullscreenPresentation(state), { signal:state.abort.signal });
                window.addEventListener('resize', () => requestScale(state), { signal:state.abort.signal });
                if (typeof ResizeObserver === 'function') {
                    state.resizeObserver = new ResizeObserver(() => requestScale(state));
                    state.resizeObserver.observe(element);
                }
                element.addEventListener('keydown', event => {
                    if (isInteractiveTarget(event.target)) return;
                    if (event.code === 'KeyF' && !event.repeat) {
                        event.preventDefault();
                        componentConsole.fullscreen(id);
                        return;
                    }
                    const action = state.keyActions?.get(event.code);
                    if (!action || !state.enabled || event.repeat) return;
                    event.preventDefault();
                    state.keyboardActions.add(action);
                    markPressed(state, state.keyboardActions);
                    submit(state, action);
                }, { signal:state.abort.signal });
                element.addEventListener('keyup', event => {
                    if (isInteractiveTarget(event.target)) return;
                    const action = state.keyActions?.get(event.code);
                    if (!action) return;
                    state.keyboardActions.delete(action);
                    markPressed(state, state.keyboardActions);
                }, { signal:state.abort.signal });
                document.addEventListener('visibilitychange', () => {
                    if (document.hidden) { cancelGamepadFrame(state); cancelSequenceTimer(state); }
                    else { scheduleGamepadFrame(state); scheduleSequence(state); }
                }, { signal:state.abort.signal });
                window.addEventListener('blur', () => {
                    state.windowFocused = false;
                    // Input polling stops without focus; the visible animation keeps running.
                    cancelGamepadFrame(state);
                }, { signal:state.abort.signal });
                window.addEventListener('focus', () => {
                    state.windowFocused = true;
                    scheduleGamepadFrame(state);
                    scheduleSequence(state);
                }, { signal:state.abort.signal });
                window.addEventListener('gamepadconnected', () => scheduleGamepadFrame(state), { signal:state.abort.signal });
                window.addEventListener('gamepaddisconnected', () => {
                    if (!connectedGamepad()) {
                        cancelGamepadFrame(state);
                        state.previousButtons.clear();
                        markPressed(state, new Set());
                    }
                }, { signal:state.abort.signal });
            } catch (error) { diagnostics.report('localgpt-game-console.attach', error); }
        },
        detach(id) {
            try {
                const state = states.get(id);
                if (!state) return;
                state.abort.abort();
                state.stopPageDisplays?.();
                for (const entry of state.followTailRegions?.values() || []) entry.observer?.disconnect();
                state.followTailRegions?.clear();
                state.resizeObserver?.disconnect();
                state.resizeObserver = null;
                if (state.frame) cancelAnimationFrame(state.frame);
                if (state.scaleFrame) cancelAnimationFrame(state.scaleFrame);
                cancelSequenceTimer(state);
                cancelSequenceSubtitleTimer(state);
                state.element.style.removeProperty('--localgpt-game-fit-font-size');
                state.lastFitFontSize = '';
                delete state.element.dataset.padGame;
                states.delete(id);
            } catch (error) { diagnostics.report('localgpt-game-console.detach', error); }
        },
        refreshLayout(id) {
            try {
                const state = states.get(id);
                if (!state) return;
                syncPageDisplays(state);
                attachFollowTail(state);
                requestScale(state);
            } catch (error) { diagnostics.report('localgpt-game-console.refreshLayout', error); }
        },
        setEnabled(id, enabled) {
            try {
                const state = states.get(id);
                if (state) {
                    state.enabled = Boolean(enabled);
                    state.element.dataset.padGame = String(state.enabled);
                    if (!state.enabled) {
                        cancelGamepadFrame(state);
                        state.keyboardActions.clear();
                        state.previousButtons.clear();
                        markPressed(state, new Set());
                    } else {
                        scheduleGamepadFrame(state);
                    }
                }
            } catch (error) { diagnostics.report('localgpt-game-console.setEnabled', error); }
        },
        setInputMap(id, mappings) {
            try {
                const state = states.get(id);
                if (!state) return;
                applyInputMap(state, mappings);
                state.keyboardActions.clear();
                state.previousButtons.clear();
                markPressed(state, new Set());
            } catch (error) { diagnostics.report('localgpt-game-console.setInputMap', error); }
        },
        setAuthoredScene(id, scene, clock) {
            try {
                const state = states.get(id);
                if (!state) return;
                state.authoredScene = scene || null;
                state.authoredClock = clock || null;
                if (state.displayMode === 'pixel')
                    renderPixelFrame(state, state.currentFrameText, state.currentFrameColorMode,
                        state.currentFrameForeground, state.currentFrameBackground, state.currentFrameStyleRuns);
            } catch (error) { diagnostics.report('localgpt-game-console.setAuthoredScene', error); }
        },
        setFramePresentation(id, text, colorMode, defaultForegroundColor, defaultBackgroundColor, styleRuns) {
            try {
                const state = states.get(id);
                if (!state) return;
                const screen = state.element.querySelector('[data-game-animation-screen]');
                if (!(screen instanceof HTMLElement)) return;
                state.currentFrameText = String(text || '');
                state.currentFrameColorMode = String(colorMode || 'TerminalDefault');
                state.currentFrameForeground = Number.isFinite(Number(defaultForegroundColor)) ? Number(defaultForegroundColor) : 46;
                state.currentFrameBackground = Number.isFinite(Number(defaultBackgroundColor)) ? Number(defaultBackgroundColor) : 0;
                state.currentFrameStyleRuns = Array.isArray(styleRuns) ? styleRuns : [];
                renderStyledAscii(screen, state.currentFrameText, state.currentFrameColorMode, state.currentFrameForeground, state.currentFrameBackground, state.currentFrameStyleRuns);
                if (state.displayMode === 'pixel') renderPixelFrame(state, state.currentFrameText, state.currentFrameColorMode, state.currentFrameForeground, state.currentFrameBackground, state.currentFrameStyleRuns);
                requestScale(state);
            } catch (error) { diagnostics.report('localgpt-game-console.setFramePresentation', error); }
        },
        setSequence(id, frames, delayMilliseconds, target, subtitle, subtitleHoldMilliseconds, colorMode, defaultForegroundColor, defaultBackgroundColor, frameStyleRuns, subtitleStyle) {
            try {
                const state = states.get(id);
                if (!state) return;
                cancelSequenceTimer(state);
                cancelSequenceSubtitleTimer(state);
                state.sequenceFrames = Array.isArray(frames) ? frames.filter(frame => typeof frame === 'string' && frame.length > 0).slice(0, 12) : [];
                state.sequenceIndex = state.sequenceFrames.length > 0 ? 1 : 0;
                const requestedDelay = Number(delayMilliseconds);
                state.sequenceDelay = Number.isFinite(requestedDelay) ? Math.max(250, Math.min(5000, requestedDelay)) : 650;
                state.sequenceSelector = target === 'game' ? '[data-game-animation-screen]' : '[data-ascii-sequence-screen]';
                state.sequenceOneShot = target === 'game';
                state.sequenceSubtitle = state.sequenceOneShot && typeof subtitle === 'string' ? subtitle.trim() : '';
                state.sequenceColorMode = String(colorMode || 'TerminalDefault');
                state.sequenceDefaultForeground = Number.isFinite(Number(defaultForegroundColor)) ? Number(defaultForegroundColor) : (state.sequenceColorMode === 'Ansi16' ? 10 : 46);
                state.sequenceDefaultBackground = Number.isFinite(Number(defaultBackgroundColor)) ? Number(defaultBackgroundColor) : 0;
                state.sequenceFrameStyleRuns = Array.isArray(frameStyleRuns) ? frameStyleRuns.slice(0, 12) : [];
                state.sequenceSubtitleStyle = subtitleStyle || null;
                const requestedHold = Number(subtitleHoldMilliseconds);
                state.sequenceSubtitleHold = Number.isFinite(requestedHold) ? Math.max(500, Math.min(10000, requestedHold)) : 1500;
                updateGameSequenceSubtitle(state, state.sequenceOneShot && state.sequenceFrames.length > 1);
                const screen = state.element.querySelector(state.sequenceSelector);
                if (screen instanceof HTMLElement && state.sequenceFrames.length > 0) {
                    if (state.sequenceOneShot) {
                        const frameRuns = state.sequenceFrameStyleRuns[0] || [];
                        renderStyledAscii(screen, state.sequenceFrames[0], state.sequenceColorMode, state.sequenceDefaultForeground, state.sequenceDefaultBackground, frameRuns);
                        state.currentFrameText = state.sequenceFrames[0];
                        state.currentFrameColorMode = state.sequenceColorMode;
                        state.currentFrameForeground = state.sequenceDefaultForeground;
                        state.currentFrameBackground = state.sequenceDefaultBackground;
                        state.currentFrameStyleRuns = frameRuns;
                        if (state.displayMode === 'pixel') renderPixelFrame(state, state.currentFrameText, state.currentFrameColorMode, state.currentFrameForeground, state.currentFrameBackground, state.currentFrameStyleRuns);
                    }
                    else screen.textContent = state.sequenceFrames[0];
                }
                if (state.sequenceFrames.length > 1) scheduleSequence(state);
            } catch (error) { diagnostics.report('localgpt-game-console.setSequence', error); }
        },
        setDisplayMode(id, mode) {
            try {
                const state = states.get(id);
                const element = state?.element || document.getElementById(id);
                if (!(element instanceof HTMLElement)) return;
                if (state) updateDisplayMode(state, mode);
                else element.dataset.displayMode = String(mode || '').toLowerCase() === 'pixel' ? 'pixel' : 'ascii';
            } catch (error) { diagnostics.report('localgpt-game-console.setDisplayMode', error); }
        },
        setScaleMode(id, mode) {
            try {
                const state = states.get(id);
                const element = state?.element || document.getElementById(id);
                if (!(element instanceof HTMLElement)) return;
                const requested = String(mode || '').toLowerCase();
                element.dataset.scaleMode = requested === 'native' ? 'native' : requested === 'width' ? 'width' : 'fit';
                if (state) requestScale(state);
            } catch (error) { diagnostics.report('localgpt-game-console.setScaleMode', error); }
        },
        async fullscreen(id) {
            try {
                const element = document.getElementById(id);
                if (!(element instanceof HTMLElement)) return;
                const host = fullscreenHost(element);
                if (!(host instanceof HTMLElement)) return;
                if (document.fullscreenElement === host) await document.exitFullscreen();
                else await host.requestFullscreen({ navigationUI:'hide' });
                element.focus({ preventScroll:true });
                updateFullscreenPresentation(states.get(id));
            } catch (error) { diagnostics.report('localgpt-game-console.fullscreen', error); }
        },
        async exitFullscreen(id) {
            try {
                const element = document.getElementById(id);
                if (!(element instanceof HTMLElement)) return;
                const state = states.get(id) ?? { element };
                const host = fullscreenHost(element);
                if (host instanceof HTMLElement && document.fullscreenElement === host) await document.exitFullscreen();
                setFullscreenPopupPresentation(state, false);
                requestScale(state);
            } catch (error) { diagnostics.report('localgpt-game-console.exitFullscreen', error); }
        },
        followTail(id) {
            try {
                const state = states.get(id);
                if (!state) return;
                attachFollowTail(state);
                for (const [region, entry] of state.followTailRegions || []) {
                    if (region instanceof HTMLElement) {
                        if (entry.enabled) scrollToTail(region);
                    }
                }
            } catch (error) { diagnostics.report('localgpt-game-console.followTail', error); }
        }
    };
    return componentConsole;
})();

// Blazor imports this collocated module after its own interactive render.
export const attach = (...args) => gameConsole.attach(...args);
export const detach = (...args) => gameConsole.detach(...args);
export const setEnabled = (...args) => gameConsole.setEnabled(...args);
export const setInputMap = (...args) => gameConsole.setInputMap(...args);
export const setScaleMode = (...args) => gameConsole.setScaleMode(...args);
export const setDisplayMode = (...args) => gameConsole.setDisplayMode(...args);
export const setAuthoredScene = (...args) => gameConsole.setAuthoredScene(...args);
export const setFramePresentation = (...args) => gameConsole.setFramePresentation(...args);
export const setSequence = (...args) => gameConsole.setSequence(...args);
export const refreshLayout = (...args) => gameConsole.refreshLayout(...args);
export const followTail = (...args) => gameConsole.followTail(...args);
export const fullscreen = (...args) => gameConsole.fullscreen(...args);
export const exitFullscreen = (...args) => gameConsole.exitFullscreen(...args);
