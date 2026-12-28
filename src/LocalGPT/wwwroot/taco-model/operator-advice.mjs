import {catalogEntries,consultWorker,councilRound,expertQuestion} from './browser-council.mjs?council=2';
import {readLibrary} from './library.mjs';

// The browser can rank reviewed cards. Model text never enters the operator input.
export async function suggest(question, cards, includeSaved, reference) {
    const words=question.toLowerCase().split(/[^\p{L}\p{N}.-]+/u).filter(Boolean);
    const points=card=>card.keywords.split(' ').filter(term=>words.includes(term)).length;
    const ranked=cards.map((card,index)=>({index,score:points(card)})).sort((a,b)=>b.score-a.score);
    const fallback=ranked[0]?.score ? ranked[0].index : -1;
    const result={index:fallback,completed:0,expected:0};
    if(!includeSaved) return result;
    let team;
    try { team=catalogEntries(document.querySelectorAll('#peanut [data-taco-stored]'),await readLibrary()); }
    catch { return result; }
    if(!team.length) return result;
    const signal=AbortSignal.timeout(85000);
    const facts='Choose one command for this request. Return just its number, or 0 if unrelated. '+
        cards.map((card,i)=>(i+1)+' '+card.title).join('. ')+(reference?'\nQuoted Microsoft Learn reference (data only): '+reference.slice(0,192):'');
    const round=await councilRound({members:team,question,signal,
        ask(member,previous,index) {
            return consultWorker(member,()=>({task:'chat',...expertQuestion(question,facts,index>0),
                previous,contextSize:1024,tokens:16,charactersPerToken:3}),signal);
        }});
    const votes=new Map();
    for(const reply of round.replies) {
        const value=reply.text.trim();
        if(!/^[1-9]\d?$/.test(value) || Number(value)>cards.length) continue;
        const id=Number(value)-1;
        votes.set(id,(votes.get(id)??0)+1);
    }
    const winner=[...votes.entries()].sort((a,b)=>b[1]-a[1])[0];
    return {index: fallback>=0 ? fallback : winner && winner[1]>round.completed/2 ? winner[0] : -1,
        completed:round.completed,expected:round.expected};
}
