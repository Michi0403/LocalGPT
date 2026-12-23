// Only immutable assets and the local shell. Never cache host traffic or intercept other product pages.
self.importScripts('./service-worker-assets.js');
const prefix='localgpt-companion-';
const cacheName=prefix + self.assetsManifest.version;
const base=new URL(self.registration.scope);
const files=new Map(self.assetsManifest.assets
    .filter(a=>!a.url.endsWith('.br') && !a.url.endsWith('.gz') && !a.url.endsWith('.pdb') && !a.url.startsWith('service-worker'))
    .map(a=>[new URL(a.url,base).href,a.hash]));
const shared=['site.css','sky.css','docfx-stars.css','paw-cursor.svg','docfx-sky.js','site.js','peanut.js',
    'council-results.json','ollama-downloads.json','taco-model/peanut-panel.css',
    ...['peanut-panel','peanut-plan','setup-tools','model-budget','library','browser-council','expert-mixture',
        'model-worker','meowreal-llama'].map(n=>'taco-model/'+n+'.js'),
    'taco-model/meowreal-llama.wasm','js/vendor/noble-hashes/sha2.js','js/vendor/noble-hashes/utils.js','js/vendor/noble-hashes/_md.js','js/vendor/noble-hashes/_u64.js'];
for(const name of shared) files.set(new URL('/'+name,base).href,'');
self.addEventListener('install', event=>event.waitUntil((async()=>{
    const cache=await caches.open(cacheName);
    const entries=[...files];
    for(let i=0;i<entries.length;i+=12)
        await cache.addAll(entries.slice(i,i+12).map(([url,integrity])=>new Request(url,{integrity,cache:'reload',credentials:'omit',redirect:'error'})));
    // Older tabs can remain open for days. Only promote a complete cache. Existing pages
    // keep their running WASM instance and their tab-scoped 1-Wire credentials.
    await self.skipWaiting();
})()));
self.addEventListener('activate',event=>event.waitUntil((async()=>{
    for(const key of await caches.keys()) if(key.startsWith(prefix) && key!==cacheName) await caches.delete(key);
    await self.clients.claim();
})()));
self.addEventListener('fetch',event=>{
    const request=event.request, url=new URL(request.url);
    if(request.method!=='GET'||url.origin!==base.origin||request.headers.has('Authorization')||request.headers.has('Range'))return;
    if(url.pathname===base.pathname)url.pathname+='index.html';
    url.search='';
    if(!files.has(url.href))return;
    event.respondWith(caches.open(cacheName).then(async cache=>(await cache.match(url.href)) || fetch(request)));
});
