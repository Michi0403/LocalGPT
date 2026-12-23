import {adviser,topics} from './peanut-plan.mjs?council=2';

// Fixed comparisons stay separate from the training lessons and the optional GGUF.
export const questions={
    source:["Can I switch to Hugging Face?", "Is there a mirror for my model?"],
    verify:["The checksum does not match", "How can I verify this file?"],
    storage:["Why did I hit a quota?", "How do I remove a saved model?"],
    offline:["My provider is offline", "Ollama connection refused"],
    pair:["Where can I pair the two apps?", "PublisherStudio is asking for MFA"],
    "version": [
        "Help me install LocalGPT on Windows",
        "Which release is for an Apple silicon Mac?"
    ],
    "ollama": [
        "Is there a download for Ollama?",
        "How can I get Ollama running?"
    ],
    "browser": [
        "Can this browser open GGUF files?",
        "I want to enable WASM locally"
    ],
    "general": [
        "What model would you suggest for a general conversation?",
        "Help me set up a chat team"
    ],
    "code": [
        "Recommend a model for programming in C#",
        "What should I pick for software development?"
    ],
    "web": [
        "I need to design a website with pages",
        "Select a PublisherStudio model for page layout"
    ],
    "sheet": [
        "Which model is good at Excel?",
        "I want a team to edit my workbook"
    ],
    "size": [
        "How large a model will fit in my RAM?",
        "Does model size impact memory?"
    ],
    "bundle": [
        "Can I download a JSON plan?",
        "I want to copy the model pull commands"
    ],
    "after": [
        "How do I connect to installed models?",
        "Which step comes next after setup?"
    ]
};
export function measure(classify,solo=false) {
    const rows=[];
    for(const [goal,examples] of Object.entries(questions)) for(const phrase of examples)
        rows.push({goal,phrase,actual:classify(phrase,solo)});
    return {
        correct:rows.filter(r=>r.goal===r.actual).length,
        unsure:rows.filter(r=>r.actual==='uncertain').length,
        wrong:rows.filter(r=>r.actual!=='uncertain' && r.goal!==r.actual).length,rows
    };
}
export function practice(panel,signal,activate) {
    const select=panel.querySelector('[data-topic]'), phrase=panel.querySelector('[data-example]');
    const status=panel.querySelector('[data-report]'), details=panel.querySelector('[data-misses]');
    const add=panel.querySelector('[data-teach]');
    select.replaceChildren(...Object.entries(topics).map(([id,title])=>new Option(title,id)));
    let examples=[];
    const key=text=>text.normalize('NFKC').trim().toLowerCase().replace(/[^\p{L}\p{N}]+/gu,' ');
    const reserved=new Set(Object.values(questions).flat().map(key));
    function compare(next) {
        const judge=adviser({examples:next});
        const solo=measure(judge,true), pair=measure(judge);
        status.textContent='Single voter '+solo.correct+'/'+solo.rows.length+' · Council '+pair.correct+'/'+pair.rows.length+' · '+
            pair.unsure+' uncertain · '+pair.wrong+' wrong · '+judge.parameters.reduce((a,b)=>a+b,0)+
            ' learned weights · '+next.length+' personal examples';
        details.textContent=pair.rows.filter(r=>r.goal!==r.actual).map(r=>r.phrase+' → '+r.actual+' (expected '+r.goal+')').join('\n');
        examples=next;
        activate(judge);
        phrase.value='';
        add.disabled=examples.length>=32;
    }
    add.addEventListener('click',()=>{
        const example=phrase.value.trim(), id=key(example);
        if(!id.trim() || reserved.has(id) || examples.some(e=>key(e.example)===id)) {
            status.textContent='Use a new phrase outside the fixed comparison questions.';
            return;
        }
        compare([...examples,{tool:select.value,example}]);
    },{signal});
    panel.querySelector('[data-retrain]').addEventListener('click',()=>compare([]),{signal});
    compare([]);
    signal.addEventListener('abort',()=>{ phrase.value=''; examples=[]; status.textContent=details.textContent=''; },{once:true});
}
