import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { grade } from '../../src/LocalGPT.Public/wwwroot/results.js';

test('partial, unavailable and retried cases cannot earn first-attempt checks', () => {
    for (const [cases, expected] of [[null,'—'],[[1,1,1,0],'…'],[[2,1,1,1],'!'],[[2,0,0,0],'×'],
        [[2,1,1,0],'◐'],[[2,2,1,0],'↻'],[[2,2,2,0],'✓']]) {
        assert.equal(grade(cases,2)[0],expected);
    }
});

test('public rows contain only known platform, model and aggregate fields', () => {
    const source = JSON.parse(readFileSync(new URL('../../src/LocalGPT.Public/wwwroot/council-results.json',import.meta.url)));
    assert.deepEqual(Object.keys(source),['schema','through','roles','models']);
    assert.equal(source.schema,1);
    assert.ok(Number.isFinite(Date.parse(source.through)));
    const {roles,models} = source;
    assert.equal(new Set(roles.map(r => r.key)).size,35);
    assert.equal(roles.at(-1).planned,2);
    assert.match(roles.at(-1).key,/^workbook\//);
    assert.equal(roles.slice(0,-1).reduce((sum,r) => sum + r.planned,0) * models.length,56800);
    assert.equal(new Set(models.map(r => r.model)).size,120);
    assert.equal(new Set(models.map(r => r.platform + '/' + r.model)).size,160);
    for (const row of models) {
        assert.deepEqual(Object.keys(row),['model','platform','scores']);
        assert.match(row.model,/^[a-zA-Z0-9._:/-]+$/);
        assert.ok(['Mac','RTX'].includes(row.platform));
        assert.equal(row.scores.length,roles.length);
        assert.equal(row.scores.at(-1)[0],2);
        row.scores.forEach((s,i) => {
            if (s === null) return;
            assert.equal(s.length,4);
            assert.ok(s.every(v => Number.isSafeInteger(v) && v >= 0));
            const [done,correct,first,ungraded] = s;
            assert.ok(first <= correct && correct + ungraded <= done && done <= roles[i].planned);
        });
    }
});
