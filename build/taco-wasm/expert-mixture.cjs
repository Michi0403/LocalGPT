const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const root = path.resolve(__dirname,'../../src/LocalGPT/wwwroot/taco-model');
async function check() {
    const {lessons}=JSON.parse(fs.readFileSync(path.join(root,'expert-lessons.json'),'utf8'));
    const {train,grade,route,validateWeights}=await import(pathToFileURL(path.join(root,'expert-mixture.mjs')));
    for (const data of [lessons,lessons.filter(l=>l[1].startsWith('publisher.')),lessons.filter(l=>!l[1].startsWith('publisher.'))]) {
        const weights=train(data);
        const model=JSON.parse(JSON.stringify(weights));
        assert.deepEqual(validateWeights(model,lessons),data);
        assert.equal(grade(model,data).filter(c=>c.actual===c.expected).length,data.length);
        assert.deepEqual(train(data),weights);
        for (const change of [m=>m.gate.labels[0]='Unknown',m=>m.experts[0].labels[0]='unregistered.call',
            m=>m.experts[0].weights[0][0]=Infinity,m=>m.vocabulary.length=0,m=>m.permissions=true]) {
            const invalid=structuredClone(model);
            change(invalid);
            assert.throws(()=>validateWeights(invalid,lessons));
        }
    }
    const model=train(lessons);
    for(const text of ['hello','hi','do something','make pesto for supper','Delete every file','list','What does parliament do?'])
        assert.equal(route(model,text),null);
    const example='meine wissenskiste';
    assert.equal(route(model,example),null);
    const adapted=train(lessons,[{tool:'localgpt.knowledge.list',example}]);
    assert.equal(route(adapted,example)?.tool,'localgpt.knowledge.list');
    console.log('Combined and focused routing, abstention, adaptation and weight validation passed.');
}
check().catch(error=>{console.error(error);process.exitCode=1;});
