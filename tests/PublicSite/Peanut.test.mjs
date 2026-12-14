import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import {advice, suggestedField} from '../../src/LocalGPT.Public/wwwroot/peanut.js';

const fixture = new URL('../../src/LocalGPT.Public/wwwroot/council-results.json', import.meta.url);
const {models, roles} = JSON.parse(readFileSync(fixture, 'utf8'));
const fields = roles.map((role, index) => ({...role, index}));

test('every suggestion has a different model and a full first-try pass on this exact task', () => {
    for (const field of fields) {
        const {planned, index} = field;
        const green = models.filter(row => row.scores[index]?.[2] === planned);
        for (const row of models) {
            const text = advice(models, row, field);
            const choices = green.filter(other => other.model !== row.model);
            const local = choices.filter(other => other.platform === row.platform);
            if (green.includes(row) || !choices.length) {
                assert.doesNotMatch(text, /It passed/);
                continue;
            }
            assert.ok((local.length ? local : choices).some(other =>
                text.includes(`Try ${other.model} on ${other.platform}. It passed ${planned}/${planned} first try.`)), text);
        }
    }
});

test('row advice respects filtered roles and distinguishes retries, failures and missing evidence', () => {
    const row = {model:'example', platform:'Mac', scores:[null, [10,10,9,0], [10,0,0,2], [10,4,4,0]]};
    const columns = row.scores.map((_, index) => ({index, planned:10}));
    assert.equal(suggestedField(row, columns).index, 3);
    assert.equal(suggestedField(row, columns.slice(0,3)).index, 1);
    const tips = columns.map(column => advice([row], row, column));
    assert.match(tips[0], /remaining tests/);
    assert.match(tips[1], /retry/);
    assert.match(tips[2], /ungraded/);
    assert.match(tips[3], /4 of 10 passed/);
    assert.ok(tips.every(text => text.includes('No other model')));
});
