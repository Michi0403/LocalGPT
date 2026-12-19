// Cosmetics stay on this origin. Neither a badge nor a drag payload can select an executable action.
const avatarKey = (role, ids) => 'localgpt.advisers.avatar.v1.' + role + '.' + [...ids].sort().join('.');
const props = () => [...document.querySelectorAll('#taco-armory button[data-prop]')];
const icon = button => button?.querySelector('[data-prop-icon]')?.textContent.trim();
export function parseDesign(text, allowed) {
    const parts = text.trim().split('|').map(s => s.trim());
    const [name,color,crest,prop] = parts;
    if (parts.length !== 4 || !name || name.length > 32 || !/^#[0-9a-f]{6}$/i.test(color) ||
        !crest || crest.length > 8 || /[\p{Cc}\p{Bidi_Control}<>]/u.test(name+crest) || !allowed.includes(prop)) return null;
    return {name,color,crest,prop};
}
export function readAvatar(role, ids) {
    if (!ids?.length) return null;
    const value = localStorage.getItem(avatarKey(role,ids));
    return value && parseDesign(value,props().map(p=>p.dataset.prop));
}
export function showAvatar(box, avatar, evolve = false) {
    box.replaceChildren();
    if (!avatar) return;
    const face = document.createElement('span');
    face.className = 'tiny-avatar' + (evolve ? ' evolving' : '');
    face.style.setProperty('--aura',avatar.color);
    const art = document.createElement('img');
    art.src = 'images/taco-noodle.webp';
    art.alt = '';
    art.draggable = false;
    const crest = document.createElement('b');
    crest.textContent = avatar.crest;
    const prop = document.createElement('i');
    prop.textContent = icon(props().find(p=>p.dataset.prop === avatar.prop)) ?? '';
    face.append(art,crest,prop);
    box.append(face,document.createTextNode(avatar.name));
}

export function bindCraft(panel,{current,write,list,digest,rows,signal,disk,design,tasks}) {
    const board = panel.querySelector('[data-team-board]');
    const get = key => board.querySelector('[data-'+key+']');
    const slots = [...board.querySelectorAll('[data-role-slot]')];
    const say = text => {
        get('team-feedback').textContent = text;
        if (!get('designer').hidden) get('design-status').textContent = text;
    };
    const options = {signal};
    const picked = () => rows().filter(r=>r.querySelector('button').getAttribute('aria-pressed')==='true');
    const selected = () => [...new Set(picked().map(digest))];
    const disabled = () => panel.querySelector('[data-adviser-inputs]').disabled;
    let drag, target, editing;
    function render(team) {
        const choices = list();
        for (const row of rows()) row.draggable = !!digest(row);
        for (const slot of slots) {
            const role = slot.dataset.roleSlot;
            const ids = team.roles[role] ?? [];
            const members = slot.querySelector('[data-members]');
            members.replaceChildren();
            if (!ids.length) members.textContent = 'Drop models here';
            for (const id of ids) {
                const tag = document.createElement('button');
                tag.type = 'button';
                tag.dataset.removeId = id;
                const name = choices.get(id)?.textContent.trim() || 'Unavailable ' + id.slice(0,8);
                tag.textContent = name + ' ×';
                tag.setAttribute('aria-label','Remove '+name+' from '+tasks.get(role));
                members.append(tag);
            }
            const avatar = readAvatar(role,ids);
            showAvatar(slot.querySelector('[data-badge]'),avatar);
            const contender = slot.querySelector('[data-contender]');
            contender.hidden = !avatar || ids.some(id=>!choices.has(id));
            const check = contender.querySelector('input');
            const key = avatarKey(role,ids);
            if (contender.hidden || check.dataset.combo !== key) check.checked = false;
            check.dataset.combo = key;
            if (editing?.role === role && editing.key !== avatarKey(role,ids)) close();
        }
    }
    function evolve(slot,role,ids) {
        const saved = readAvatar(role,ids);
        const temporary = {name:'Inferior digitation!',color:'#9570ff',crest:'✦',prop:props()[0]?.dataset.prop};
        showAvatar(slot.querySelector('[data-badge]'), saved || temporary, true);
    }
    function add(slot,ids) {
        if (disabled()) return;
        const choices = list();
        if (!ids.length || disk.files.length || ids.some(id=>!id || !choices.has(id)))
            return say('Pick saved browser models only. Clear disk files before assigning a role.');
        const role = slot.dataset.roleSlot;
        const team = current();
        const prior = team.roles[role] ?? [];
        const next = [...new Set([...prior,...ids])];
        if (next.length === prior.length) return say('Already on this team.');
        team.roles[role] = next;
        write(team);
        say(tasks.get(role)+' saved · '+next.length+' advisers. Choose Avatar to design their look.');
        evolve(slot,role,next);
    }
    const dropZone = e => e.target.closest('[data-role-slot], [data-choice]');
    function resetDrag() {
        target?.classList.remove('craft-aim');
        target = drag = null;
    }
    panel.addEventListener('dragstart',e=>{
        const row = e.target.closest('[data-choice]');
        if (!row || !digest(row) || disabled()) return;
        drag = picked().includes(row) ? selected() : [digest(row)];
        e.dataTransfer.effectAllowed = 'copy';
        e.dataTransfer.setData('text/plain','LocalGPT model');
    },options);
    panel.addEventListener('dragover',e=>{
        if (!drag) return;
        target?.classList.remove('craft-aim');
        target = dropZone(e);
        if (!target) return;
        e.preventDefault();
        target.classList.add('craft-aim');
    },options);
    panel.addEventListener('drop',e=>{
        if (!drag) return;
        e.preventDefault();
        const zone = dropZone(e);
        try {
            if (!zone || disabled()) return;
            if (zone.dataset.roleSlot) return add(zone,drag);
            const ids = [...new Set([...drag,digest(zone)])];
            const choices = list();
            if (ids.some(id=>!id || !choices.has(id))) return say('Combine saved models only.');
            for (const id of ids) choices.get(id).setAttribute('aria-pressed','true');
            say('Models selected. Pick a role to finish the combination.');
        } catch { say('Could not save this combination. Check browser storage.'); }
        finally { resetDrag(); }
    },options);
    panel.addEventListener('dragend',resetDrag,options);
    window.addEventListener('blur',resetDrag,options);
    function close() { editing = null; get('designer').hidden = true; }
    function fill(a) {
        get('nickname').value=a.name;
        get('crest').value=a.crest;
        get('hue').value=a.color;
        get('prop-picker').value=a.prop;
        showAvatar(get('preview'),a,true);
    }
    function draft() {
        return parseDesign(['nickname','hue','crest','prop-picker'].map(k=>get(k).value).join('|'),props().map(p=>p.dataset.prop));
    }
    function open(role) {
        const ids = current().roles[role];
        if (!ids?.length) return say('Assign models before designing an avatar.');
        const choices = list();
        if (!props().length) return say('Open Taco to make the Armory available.');
        editing = {role,key:avatarKey(role,ids)};
        get('design-title').textContent = tasks.get(role)+' · '+ids.length+' advisers';
        get('artist').replaceChildren(...ids.filter(id=>choices.has(id)).map(id=>new Option(choices.get(id).textContent.trim(),id)));
        get('prop-picker').replaceChildren(...props().map(b=>new Option(icon(b)+' '+b.dataset.prop,b.dataset.prop)));
        get('designer').hidden=false;
        get('design-status').textContent='';
        get('brief').value='';
        fill(readAvatar(role,ids) || {name:'',color:'#8564ff',crest:'✦',prop:props()[0].dataset.prop});
        get('brief').focus();
    }
    get('designer').addEventListener('input',()=>showAvatar(get('preview'),draft()),options);
    board.addEventListener('click',async e=>{
        const button=e.target.closest('button');
        if (!button || disabled()) return;
        const slot=button.closest('[data-role-slot]');
        const role=slot?.dataset.roleSlot;
        try {
            if (button.hasAttribute('data-role-add')) return add(slot,selected());
            if (button.dataset.removeId) {
                const team=current();
                const remaining=(team.roles[role]||[]).filter(id=>id!==button.dataset.removeId);
                if (remaining.length) team.roles[role]=remaining;
                else delete team.roles[role];
                write(team);
                return say('Removed from '+tasks.get(role)+'. Files are unchanged.');
            }
            if (button.hasAttribute('data-design')) return open(role);
            if (!editing) return;
            if (button.hasAttribute('data-close-avatar')) return close();
            if (button.hasAttribute('data-generate')) {
                const original=editing;
                const artist=list().get(get('artist').value);
                if (!artist) return say('Choose an available saved designer.');
                const allowed=props().map(p=>p.dataset.prop);
                say('Designing with '+artist.textContent.trim()+'…');
                const text=await design(artist,'Role: '+tasks.get(original.role)+'. Props: '+allowed.join(', ')+'. Brief: '+get('brief').value.slice(0,240));
                if (signal.aborted || original!==editing) return;
                const proposal=parseDesign(text,allowed);
                if (!proposal) return say('No usable design returned. Try a simpler brief or fill in the fields.');
                fill(proposal);
                say('Preview ready. Review before saving.');
            }
            if (button.hasAttribute('data-save-avatar')) {
                const a=draft();
                if (!a) return say('Choose a short name, crest, color and prop. Avoid angle brackets and pipes.');
                const team=current();
                const ids=team.roles[editing.role] ?? [];
                if (editing.key!==avatarKey(editing.role,ids)) return say('The team changed. Reopen Avatar.');
                localStorage.setItem(editing.key,[a.name,a.color,a.crest,a.prop].join('|'));
                render(team);
                evolve(slots.find(s=>s.dataset.roleSlot===editing.role),editing.role,ids);
                say(a.name+' saved for this combination.');
                close();
            }
        } catch { say('Could not complete the change. Check the local model and browser storage.'); }
    },options);
    let lineup = [];
    function entrants() {
        const team = current();
        const choices = list();
        lineup = slots.filter(slot=>slot.querySelector('[data-contender]:not([hidden]) input:checked')).map(slot=>{
            const role = slot.dataset.roleSlot;
            const ids = team.roles[role];
            const avatar = readAvatar(role,ids);
            if (!avatar || ids.some(id=>!choices.has(id)) ||
                slot.querySelector('[data-contender] input').dataset.combo !== avatarKey(role,ids)) throw new Error('Roster changed');
            return {role,ids,avatar};
        });
        return lineup.map(({role,avatar})=>({role,name:avatar.name,color:avatar.color,crest:avatar.crest,
            icon:icon(props().find(p=>p.dataset.prop===avatar.prop))}));
    }
    async function moves(turn) {
        if (lineup.length !== 2 || !Number.isSafeInteger(turn) || turn < 0) throw new Error('Choose a pair');
        const results=[];
        for (const {role,ids} of lineup) {
            const votes = new Map();
            for (const id of ids) {
                const button=list().get(id);
                if (!button || signal.aborted) throw new Error('Model unavailable');
                const reply=await design(button,'Kernel Creature Tournament. Role: '+tasks.get(role)+'. Round '+turn+'. Choose one legal move.','creature');
                const vote=reply.trim().toUpperCase().match(/^(?:MOVE:\s*)?(ATTACK|GUARD|RECOVER|WAIT)[.!]?$/)?.[1];
                if (vote) votes.set(vote,(votes.get(vote)||0)+1);
            }
            results.push([...votes].sort((a,b)=>b[1]-a[1])[0]?.[0] ?? '');
        }
        return results;
    }
    return {render,say,entrants,moves,activate(role,ids) {
        const a=readAvatar(role,ids);
        say((a?.name || tasks.get(role))+' selected. Review the note before asking.');
    }};
}
