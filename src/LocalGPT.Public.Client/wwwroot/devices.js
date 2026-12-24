import * as wire from './onewire.js';
import * as microphone from './microphone.js';

const storage='localgpt.companion.hosts.v1';
const sessions=new Map(), operations=new Map(), media=new Map();
let recording, owner;
export function normalize(value) {
    try {
        const input=value.trim();
        if(!/^https?:\/\/[^/\\?#@\s]+\/?$/i.test(input))return '';
        const url=new URL(input);
        if(url.protocol!=='https:' && !['127.0.0.1','localhost','[::1]'].includes(url.hostname))return '';
        if(url.origin===location.origin || url.username || url.password)return '';
        return url.origin;
    } catch {return '';}
}
// A tab drag can contain a private chat path, query or invitation fragment. Only pass the origin to Blazor.
function originFromLink(text) {
    try {
        const value=text.trim();
        if(!/^https?:\/\/[^/\\?#\s@]+(?:[/?#]|$)/i.test(value)||/[\r\n\\]/.test(value))return '';
        const url=new URL(value);
        return url.username||url.password?'':normalize(url.origin);
    } catch {return '';}
}
function acceptHostLink(event) {
    const zone=event.target?.closest?.('[data-host-drop="available"]');
    if(!zone)return;
    event.preventDefault();
    if(event.type==='dragover') {
        event.dataTransfer.dropEffect='copy';
        zone.classList.add('receiving');
        return;
    }
    zone.classList.remove('receiving');
    if(event.type==='dragleave')return;
    const data=event.clipboardData||event.dataTransfer;
    const uri=data?.getData('text/uri-list')?.split(/\r?\n/).filter(s=>s&&!s.startsWith('#')).join('\n');
    const origin=originFromLink(uri||data?.getData('text/plain')||'');
    owner?.invokeMethodAsync('OfferAddress',origin).catch(()=>console.warn('Could not review the host address.'));
}
const linkEvents=['dragover','dragleave','drop','paste'];

// Permissions API support varies. An unknown state must never prevent an explicit request.
async function browserPermission(address) {
    if(!navigator.permissions?.query)return null;
    const local=['127.0.0.1','localhost','[::1]'].includes(new URL(address).hostname);
    for(const name of [local?'loopback-network':'local-network','local-network-access']) {
        try {return await navigator.permissions.query({name});}
        catch { /* Older browsers use one permission or no query at all. */ }
    }
    return null;
}
export function init(dotnet) {
    owner=dotnet;
    let hosts=[];
    try {
        const list=JSON.parse(localStorage.getItem(storage)||'[]');
        if(Array.isArray(list))for(const item of list) {
            if(typeof item?.name==='string' && item.name.length<=60 && normalize(item.address) && !hosts.some(h=>h.address===normalize(item.address)))
                hosts.push({name:item.name,address:normalize(item.address)});
        }
    } catch { /* Storage is optional. */ }
    const qr=window.takeInvitation?.()||{};
    document.addEventListener('companion-draft',suggest);
    for(const type of linkEvents)document.addEventListener(type,acceptHostLink,true);
    return {hosts,address:normalize(qr.address),invitation:/^[A-F0-9]{32}$/.test(qr.invitation)?qr.invitation:''};
}
function suggest(event) {
    if(typeof event.detail==='string') owner?.invokeMethodAsync('OfferDraft',event.detail.slice(0,16000)).catch(()=>{});
}
export function save(hosts) {
    try {
        localStorage.setItem(storage,JSON.stringify(hosts.map(({name,address})=>({name,address}))));
        return true;
    } catch {return false;}
}
export async function exchange(address,action,request,invitation) {
    if(!address || normalize(address)!==address || !['request','pair','catalog','chat','activities','plan','leave'].includes(action))
        return {error:'Check the host address.'};
    const initiating=action==='request',pairing=initiating||action==='pair', session=sessions.get(address);
    const credential=initiating?crypto.randomUUID().replaceAll('-','').toUpperCase():pairing?invitation?.trim().toUpperCase():session?.id;
    if(pairing?!/^[A-F0-9]{32}$/.test(credential):!credential)
        return {error:'Use the five-minute invitation from 1-Wire Security.',expired:true};
    if(operations.has(address))return {error:'A request is still in progress.'};
    const controller=new AbortController();
    operations.set(address,controller);
    const deadline=setTimeout(()=>controller.abort(),initiating?305000:action==='chat'?240000:60000);
    let permission,reportAccess;
    try {
        const local=pairing?await wire.begin(credential):null;
        const frame=pairing?local.ticket:await wire.command(session,action,request,action==='chat'?media.get(address)?.file:null);
        const body=JSON.stringify(frame);
        const headers={'Content-Type':'application/json'};
        if(!initiating)headers.Authorization=(pairing?'Bearer ':'OneWire ')+credential;
        if(initiating) {
            permission=await browserPermission(address);
            reportAccess=()=>{
                if(operations.get(address)!==controller||controller.signal.aborted)return;
                return owner?.invokeMethodAsync('CompareBrowser',address,local.ticket.Fingerprint.slice(0,12),
                    permission?.state||'unknown').catch(()=>console.warn('Could not show browser permission status.'));
            };
            permission?.addEventListener('change',reportAccess);
            await reportAccess();
        }
        const response=await fetch(address+'/api/companion/v1/'+action,{
            method:'POST',credentials:'omit',cache:'no-store',redirect:'error',referrerPolicy:'no-referrer',
            headers,signal:controller.signal,body
        });
        if(response.status===401){
            sessions.delete(address);
            return {expired:true,error:'The invitation expired or the session was revoked. Pair again on the host.'};
        }
        if(!(response.headers.get('Content-Type')||'').includes('application/json'))
            return {error:'Check the host address, device permissions and LocalGPT version.'};
        const data=await response.json();
        if(!response.ok)return {error:typeof data.error==='string'?data.error:'Host rejected the request. Review it in LocalGPT.'};
        if(pairing) {
            sessions.set(address,await wire.finish(local,data));
            return {};
        }
        const result=await wire.openReply(session,frame,data);
        if(action==='chat' && result.answer) clearMedia(address);
        if(action==='leave') forget(address);
        return result;
    } catch {
        if(initiating && permission?.state==='denied')return {error:'Browser access blocked. Open “Missing or blocked prompt?” and check site permissions.'};
        if(initiating)return {showNetworkHelp:!controller.signal.aborted,error:controller.signal.aborted?'Pairing stopped or expired. Check browser access and request a new code.':
            'No pairing response. Check the host address and browser network permission. On another device, check HTTPS below before trying again.'};
        return {error:'No confirmed reply. Check the host, HTTPS certificate and local network access. Check LocalGPT before repeating work.'};
    } finally {
        permission?.removeEventListener('change',reportAccess);
        clearTimeout(deadline);operations.delete(address);
    }
}
export function showReply(surface) {
    const thread=surface?.querySelector('.thread');
    if(thread) thread.scrollTop=thread.scrollHeight;
}
export function interrupt(address){operations.get(address)?.abort();}
export function forget(address){interrupt(address);sessions.delete(address);clearMedia(address);}
export function clearMedia(address) {
    const part=media.get(address);
    if(part) URL.revokeObjectURL(part.url);
    media.delete(address);
}
function attach(address,file,max) {
    if(!file || !file.size || file.size>max || !/^(?:image\/(?:png|jpeg)|video\/(?:mp4|quicktime|webm)|audio\/(?:wav|x-wav))$/.test(file.type))
        throw Error('Unsupported media');
    clearMedia(address);
    const url=URL.createObjectURL(file);
    media.set(address,{file,url});
    return file.name;
}
// Inspect the chosen public file in this tab only. No host session, storage or network operation.
export async function certificateFingerprint(input, maximumBytes) {
    try {
        const file = input.files?.[0];
        if (!file || !/\.cer$/i.test(file.name) || file.size < 1 || file.size > maximumBytes) return "";
        const digest = await crypto.subtle.digest("SHA-256", await file.arrayBuffer());
        if (input.files?.[0] !== file) return "";
        return Array.from(new Uint8Array(digest), b => b.toString(16).padStart(2, "0")).join("").toUpperCase();
    } catch {
        throw new Error("Local certificate fingerprint unavailable.");
    }
}

export function choose(address,input,max) {
    try {return attach(address,input.files[0],max);}
    finally {input.value='';}
}
export function preview(address,box) {
    const part=media.get(address);
    box.replaceChildren();
    if(!part)return;
    const element=document.createElement(part.file.type.startsWith('image/')?'img':part.file.type.startsWith('audio/')?'audio':'video');
    element.src=part.url;
    element.controls=true;
    element.playsInline=true;
    element.alt='Selected attachment';
    box.append(element);
}
export async function record(address,element,max) {
    if(recording)throw Error('Already recording');
    const capture=microphone.create(null,element,bytes=>{
        const file=new File([bytes],'voice.wav',{type:'audio/wav'});
        try {
            attach(address,file,max);
            return owner.invokeMethodAsync('VoiceReady',address,true);
        } catch {return owner.invokeMethodAsync('VoiceReady',address,false);}
        finally {recording=null; void microphone.dispose(capture);}
    });
    recording={capture,address};
    try {await microphone.start(capture,Math.max(1,Math.min(120,Math.floor((max-44)/192000))));}
    catch {recording=null;await microphone.dispose(capture);throw Error('Microphone unavailable');}
}
export async function stop(address) {
    if(!recording || recording.address!==address)return;
    const {capture}=recording;
    try {await microphone.stop(capture);}
    finally {recording=null;await microphone.dispose(capture);}
}
export function focusHelper(){
    const guide=document.querySelector('.nut-guide');
    if(guide){guide.open=true;guide.scrollIntoView();guide.querySelector('.nut-ask input')?.focus();}
}
export async function closeAll() {
    document.removeEventListener('companion-draft',suggest);
    for(const type of linkEvents)document.removeEventListener(type,acceptHostLink,true);
    for(const device of [...operations.keys(),...sessions.keys(),...media.keys()])forget(device);
    if(recording)await microphone.dispose(recording.capture);
    recording=null;owner=null;
}
