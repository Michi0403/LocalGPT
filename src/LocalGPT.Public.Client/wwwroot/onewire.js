// Browser adapter for the existing 1-Wire 2.1 ticket, Invoke and WorkResult contracts.
// The HTTPS bootstrap carries only public keys and a one-time MFA invitation. Keys live in this tab.
const version='2.1', encoder=new TextEncoder(), decoder=new TextDecoder();
const bytes=text=>encoder.encode(text);
const unbase=value=>Uint8Array.from(atob(value),c=>c.charCodeAt(0));
function base(value) {
    const data=new Uint8Array(value);
    if(data.toBase64)return data.toBase64();
    let result='';
    for(let i=0;i<data.length;i+=24576)result+=btoa(String.fromCharCode(...data.subarray(i,i+24576)));
    return result;
}
const digest=async data=>new Uint8Array(await crypto.subtle.digest('SHA-256',data));
const hex=data=>Array.from(data,x=>x.toString(16).padStart(2,'0')).join('').toUpperCase();
const signParams={name:'ECDSA',hash:'SHA-256'};
const signing={name:'ECDSA',namedCurve:'P-256'}, agreement={name:'ECDH',namedCurve:'P-256'};
const uid=()=>crypto.randomUUID().replaceAll('-','');
const stamp=ms=>new Date(ms).toISOString().replace(/(\.\d*?)0*Z$/,(_,fraction)=>(fraction==='.'?'':fraction)+'+00:00');
// System.Text.Json writes date offsets literally and escapes '+' in ordinary strings.
// Restrict the header to protocol-generated ASCII fields; all user input is inside the ciphertext.
function canonical(header) {
    return bytes(JSON.stringify(header).replace(/\+(?!00:00")/g,'\\u002B'));
}
const ticketFields='Scheme PeerId DisplayName Application ProtocolVersion KeyId Fingerprint KeyAgreementPublicKey SigningPublicKey CreatedUtc ExpiresUtc Nonce';
const signedFields='ProtocolVersion MessageId CorrelationId ReplyToMessageId MessageType SourcePeerId TargetPeerId CreatedUtc ExpiresUtc Sequence ExecutionMode Controller Method Route CapabilityKey Organs Skills EncryptedPayload SecurityMode SecurityKeyId EncryptionNonce AuthenticationTag UserConfirmed ApprovalMode WorkOrderKey NotBeforeUtc RequiresHumanInteractionOnTargetSystem RequiresAutomatedInteractionOnTargetSystem InteractionKind';
function signed(data,fields) {
    return canonical(Object.fromEntries(fields.split(' ').map(k=>[k,data[k]])));
}
const fingerprint=async (a,b)=>hex(await digest(new Uint8Array([...a,...b])));
export async function begin(invite,review=false) {
    const sign=await crypto.subtle.generateKey(signing,false,['sign','verify']);
    const agree=await crypto.subtle.generateKey(agreement,false,['deriveBits']);
    const spki=async pair=>new Uint8Array(await crypto.subtle.exportKey('spki',pair.publicKey));
    const a=await spki(agree), b=await spki(sign), key=uid(), now=Date.now();
    const ticket={
        Scheme:'onewire-pair-v1',PeerId:'browser-'+key,DisplayName:review?'WebAssembly review':'WebAssembly',Application:'LocalGPT Companion',
        ProtocolVersion:version,KeyId:key,Fingerprint:await fingerprint(a,b),KeyAgreementPublicKey:base(a),SigningPublicKey:base(b),
        CreatedUtc:stamp(now),ExpiresUtc:stamp(now+300000),Nonce:hex(await digest(bytes(invite)))
    };
    ticket.Signature=base(await crypto.subtle.sign(signParams,sign.privateKey,signed(ticket,ticketFields)));
    return {ticket,sign:sign.privateKey,agree:agree.privateKey};
}
// Every check is short-lived and proves possession of the exact keys the user compared.
export async function reviewTicket(local,id,action) {
    if (!/^[a-f0-9]{32}$/.test(id) || !['review','withdraw'].includes(action)) throw Error('Invalid review');
    const now=Date.now();
    const ticket={...local.ticket, DisplayName:action+':'+id, CreatedUtc:stamp(now), ExpiresUtc:stamp(now+300000),
        Nonce:hex(crypto.getRandomValues(new Uint8Array(32)))};
    ticket.Signature=base(await crypto.subtle.sign(signParams,local.sign,signed(ticket,ticketFields)));
    return ticket;
}
export async function finish(local,{host,id}) {
    if(!/^[a-f0-9]{32}$/.test(id)||host.Scheme!=='onewire-pair-v1'||host.PeerId!=='localgpt'||
        host.ProtocolVersion!==version||!(Date.parse(host.ExpiresUtc)>Date.now()))throw Error('Host ticket expired');
    const a=unbase(host.KeyAgreementPublicKey), b=unbase(host.SigningPublicKey);
    const verifier=await crypto.subtle.importKey('spki',b,signing,false,['verify']);
    if(host.Fingerprint!==await fingerprint(a,b)||
        !await crypto.subtle.verify(signParams,verifier,unbase(host.Signature),signed(host,ticketFields)))throw Error('Invalid 1-Wire ticket');
    const peer=await crypto.subtle.importKey('spki',a,agreement,false,[]);
    const secret=await crypto.subtle.deriveBits({name:'ECDH',public:peer},local.agree,256);
    // ECDiffieHellman.DeriveKeyMaterial applies SHA-256 before the protocol's HKDF.
    const input=await crypto.subtle.importKey('raw',await digest(secret),'HKDF',false,['deriveKey']);
    const fingerprints=[local.ticket.Fingerprint,host.Fingerprint].sort().join('|');
    const salt=await digest(bytes('LocalGPT-Organic-OneWire-HKDF-SHA256-v1|'+fingerprints));
    const info=bytes('LocalGPT-Organic-OneWire-v2.1|'+local.ticket.PeerId+'|localgpt|'+fingerprints);
    const key=await crypto.subtle.deriveKey({name:'HKDF',hash:'SHA-256',salt,info},input,{name:'AES-GCM',length:256},false,['encrypt','decrypt']);
    return {id,key,verifier,hostKey:host.KeyId,peer:local.ticket.PeerId,keyId:local.ticket.KeyId,sign:local.sign,sequence:0};
}
function cipher(frame,type) {
    const additionalData=bytes([version,frame.MessageId.replaceAll('-',''),frame.CorrelationId.replaceAll('-',''),
        frame.SourcePeerId,frame.TargetPeerId,type,frame.CapabilityKey].join('|'));
    return {name:'AES-GCM',iv:unbase(frame.EncryptionNonce),additionalData,tagLength:128};
}
export async function command(session,action,request,file) {
    const properties={};
    if(request)properties.request=request;
    if(file)properties.file={contentType:file.type,bytes:base(await file.arrayBuffer())};
    const message=crypto.randomUUID(),now=Date.now();
    const frame={
        ProtocolVersion:version,MessageId:message,CorrelationId:message,ReplyToMessageId:null,MessageType:7,
        SourcePeerId:session.peer,TargetPeerId:'localgpt',CreatedUtc:stamp(now),ExpiresUtc:stamp(now+120000),
        Sequence:++session.sequence,ExecutionMode:0,Controller:'',Method:'',Route:'',CapabilityKey:'companion.'+action,
        Organs:[],Skills:[],SecurityMode:2,SecurityKeyId:session.keyId,EncryptionNonce:base(crypto.getRandomValues(new Uint8Array(12))),
        UserConfirmed:false,ApprovalMode:0,WorkOrderKey:'',NotBeforeUtc:null,RequiresHumanInteractionOnTargetSystem:false,
        RequiresAutomatedInteractionOnTargetSystem:false,InteractionKind:0
    };
    const sealed=new Uint8Array(await crypto.subtle.encrypt(cipher(frame,'Invoke'),session.key,bytes(JSON.stringify({Properties:properties,WorkflowJson:''}))));
    frame.EncryptedPayload=base(sealed.subarray(0,-16));
    frame.AuthenticationTag=base(sealed.subarray(-16));
    frame.Signature=base(await crypto.subtle.sign(signParams,session.sign,signed(frame,signedFields)));
    return frame;
}
export async function openReply(session,request,reply) {
    if(reply.ProtocolVersion!==version||reply.SecurityMode!==2||reply.SourcePeerId!=='localgpt'||reply.TargetPeerId!==session.peer||
        reply.SecurityKeyId!==session.hostKey||reply.ReplyToMessageId!==request.MessageId||reply.CorrelationId!==request.CorrelationId||
        reply.Sequence!==request.Sequence||reply.CapabilityKey!==request.CapabilityKey||reply.MessageType!==11||
        !(Date.parse(reply.ExpiresUtc)>Date.now())||
        !await crypto.subtle.verify(signParams,session.verifier,unbase(reply.Signature),signed(reply,signedFields)))throw Error('Invalid reply');
    const content=unbase(reply.EncryptedPayload),combined=new Uint8Array(content.length+16);
    combined.set(content);combined.set(unbase(reply.AuthenticationTag),content.length);
    const opened=await crypto.subtle.decrypt(cipher(reply,'WorkResult'),session.key,combined);
    return JSON.parse(decoder.decode(opened)).Properties.result;
}
