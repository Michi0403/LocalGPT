// Only focus and explicit activation. Pairing, approvals and requests stay in Blazor.
const trigger=document.querySelector('#pad-actions');
const menu=document.querySelector('#pad-menu');
const help=document.querySelector('#pad-help');
const hint=document.querySelector('#pad-hint');
const swap=document.querySelector('#pad-swap');
const selector='a[href],button,summary,input,textarea,select,[tabindex="0"],[contenteditable="true"]';
let origin, device, editing, swapButtons=false, frameId, ready=false;
const keys=new Set();
let repeatAt=0, repeatKey='';
const interactive=element=>element?.matches('input:not([type=checkbox],[type=radio],[type=button]),textarea,select,[contenteditable="true"]');
function choices() {
    const scope=document.querySelector('dialog[open]') ?? document;
    return Array.from(scope.querySelectorAll(selector)).filter(e=>!e.matches(':disabled,[disabled],[aria-disabled=true],[type=hidden]') &&
        !e.closest('[inert],[hidden],[aria-hidden=true]') && e.getClientRects().length && getComputedStyle(e).visibility==='visible');
}
function focus(item) {
    if(!item) return;
    editing=null;
    item.focus({preventScroll:true});
    item.scrollIntoView({block:'nearest',inline:'nearest'});
}
function move(key) {
    const all=choices(), here=document.activeElement;
    if(!all.includes(here)) return focus(all.find(e=>e.closest('.device-panel')) ?? all[0]);
    const vertical=key==='up'||key==='down', sign=key==='up'||key==='left'?-1:1;
    const rect=here.getBoundingClientRect();
    let next, score=Infinity;
    for(const item of all) {
        if(item===here)continue;
        const to=item.getBoundingClientRect();
        const dx=(to.left+to.right-rect.left-rect.right)/2, dy=(to.top+to.bottom-rect.top-rect.bottom)/2;
        const forward=sign*(vertical?dy:dx);
        if(forward<4)continue;
        const side=vertical?Math.max(0,rect.left-to.right,to.left-rect.right):Math.max(0,rect.top-to.bottom,to.top-rect.bottom);
        const cost=forward+side*3+Math.abs(vertical?dx:dy)*.25;
        if(cost<score){score=cost;next=item;}
    }
    focus(next);
}
function paw(target) {
    if(!target?.isConnected || !target.getClientRects().length) return;
    const r=target.getBoundingClientRect(), dot=document.createElement('img');
    dot.className='pad-paw';dot.src='/paw-cursor.svg';dot.alt='';
    dot.style.left=Math.max(0,Math.min(innerWidth-36,r.right-22))+'px';
    dot.style.top=Math.max(0,Math.min(innerHeight-36,r.top-8))+'px';
    (target.closest('dialog[open]')??document.body).append(dot);
    setTimeout(()=>dot.remove(),320);
}
function showMenu() {
    if(menu.open){ menu.close();return; }
    if(document.querySelector('dialog[open]'))return;
    origin=document.activeElement;
    for(const action of menu.querySelectorAll('[data-jump]'))
        action.disabled=!document.querySelector(action.dataset.jump);
    menu.showModal();
    focus(menu.querySelector('button:enabled'));
}
function labels() {
    if(device?.raw) {
        help.textContent='D-pad or stick moves focus. Use touch or Enter to select. F9 opens actions.';
        hint.textContent='D-pad · Move   Enter · Select   F9 · Actions';
        swap.disabled=true;
        return;
    }
    swap.disabled=false;
    const primary=swapButtons?'B':'A', back=swapButtons?'A':'B';
    swap.setAttribute('aria-pressed',String(swapButtons));
    help.textContent='D-pad or stick moves focus. '+primary+' or RT selects, '+back+' goes back. Y, Menu or F9 opens actions. LB and RB move between controls.';
    hint.textContent=editing?back+' · Finish editing':primary+' / RT · '+(interactive(document.activeElement)?'Edit':'Select')+'   '+back+' · Back   Y · Actions';
}
function press(key) {
    document.body.classList.add('pad-input');
    const active=document.activeElement;
    if(key==='back') {
        if(editing) { editing.blur();editing=null; }
        else if(menu.open)menu.close();
        else if(active?.closest('details[open]')) {
            const details=active.closest('details');details.open=false;focus(details.querySelector('summary'));
        } else focus(trigger);
    } else if(key==='actions')showMenu();
    else if(!editing) {
        if(key==='activate') {
            if(!choices().includes(active)) move('down');
            else if(active.matches('select')) { editing=active; try{active.showPicker();}catch{active.click();} }
            else if(interactive(active)) {editing=active;active.click();}
            else active.click();
        } else if(key==='prev'||key==='next') {
            const all=choices(), at=all.indexOf(active);
            focus(all[(at+(key==='next'?1:-1)+all.length)%all.length]);
        } else move(key);
    }
    labels();
    paw(document.activeElement);
}
function release() {
    keys.clear(); ready=false; repeatKey='';editing=null;
    document.body.classList.remove('pad-input');
}
// Linux can expose a digital hat on axes 6 and 7. A raw layout is safe for focus
// movements only. Never infer an approval, activation or trigger from an unmapped button.
function hasHat(pad) {
    return !pad.mapping && pad.axes.length===8 && [pad.axes[6],pad.axes[7]].every(a=>a===0||Math.abs(a)===1);
}
function poll(now) {
    frameId=0;
    if(document.hidden||!document.hasFocus())return;
    let pads;
    try {pads=Array.from(navigator.getGamepads?.()??[]).filter(p=>p?.connected && (p.mapping==='standard'||hasHat(p)));}
    catch {release();return;}
    const pad=pads.find(p=>p.index===device?.index && p.id===device?.id)??pads[0];
    if(!pad){release();device=null;swapButtons=false;labels();return;}
    if(device?.index!==pad.index||device?.id!==pad.id){
        release();device={index:pad.index,id:pad.id,raw:hasHat(pad)};
        swapButtons=false;
        try{swapButtons=localStorage.getItem('companion.pad.'+pad.id)==='1';}catch{}
        labels();
    }
    const raw=hasHat(pad);
    const down=i=>!raw && (pad.buttons[i]?.pressed||pad.buttons[i]?.value>.6);
    const x=pad.axes[0]??0, y=pad.axes[1]??0;
    const direction=down(12)||(raw&&pad.axes[7]<0)?'up':down(13)||(raw&&pad.axes[7]>0)?'down':
        down(14)||(raw&&pad.axes[6]<0)?'left':down(15)||(raw&&pad.axes[6]>0)?'right':
        Math.max(Math.abs(x),Math.abs(y))<.6?'':Math.abs(x)>Math.abs(y)?(x<0?'left':'right'):(y<0?'up':'down');
    const pressed=[(down(3)||down(9))&&'actions',down(swapButtons?0:1)&&'back',
        (down(swapButtons?1:0)||down(7))&&'activate',down(4)&&'prev',down(5)&&'next',direction].filter(Boolean);
    if(!pressed.length) ready=true;
    const key=pressed[0];
    if(ready&&key&&(!keys.has(key)||(key===direction&&repeatKey===key&&now>=repeatAt))){
        repeatAt=now+(keys.has(key)?140:390);
        repeatKey=direction;
        press(key);
    }
    keys.clear(); for(const value of pressed) keys.add(value);
    frameId=requestAnimationFrame(poll);
}
function start(){if(!frameId && navigator.getGamepads)frameId=requestAnimationFrame(poll);}
window.addEventListener('gamepadconnected',start);
window.addEventListener('gamepaddisconnected',release);
window.addEventListener('focus',start);
window.addEventListener('blur',release);
document.addEventListener('visibilitychange',()=>document.hidden?release():start());
document.addEventListener('pointerdown',e=>{release();if(e.target.closest(selector))paw(e.target.closest(selector));},true);
document.addEventListener('keydown',e=>{
    if(e.defaultPrevented||e.altKey||e.ctrlKey||e.metaKey||e.isComposing||e.shiftKey||interactive(e.target)
        ||e.target.closest?.('[role="grid"],[role="menu"],[role="listbox"],[role="slider"],[role="tablist"],video,audio'))return;
    if(['ArrowUp','ArrowDown','ArrowRight','ArrowLeft'].includes(e.key)) {
        e.preventDefault();
        document.body.classList.add('pad-input');
        move(e.key.slice(5).toLowerCase());
    } else if(['F2','F9','ContextMenu'].includes(e.key)) {
        e.preventDefault();
        if(!e.repeat)showMenu();
    }
});
document.addEventListener('focusin',()=>{if(editing!==document.activeElement)editing=null;labels();});
trigger.addEventListener('click',showMenu);
menu.addEventListener('close',()=>{if(origin?.isConnected)focus(origin);});
menu.querySelector('[data-close]').addEventListener('click',()=>menu.close());
menu.addEventListener('click',e=>{
    const jump=e.target.closest('[data-jump]');
    if(!jump)return;
    origin=document.querySelector(jump.dataset.jump);
    menu.close();
});
swap.addEventListener('click',()=>{
    swapButtons=!swapButtons;ready=false;
    try{if(device)localStorage.setItem('companion.pad.'+device.id,swapButtons?'1':'0');}catch{}
    labels();
});
labels();start();
