const assert = require('node:assert/strict');

if (require.main === module) {
    Promise.all([import('../../src/LocalGPT/wwwroot/taco-model/team.mjs'),
        import('../../src/LocalGPT/wwwroot/taco-model/craft.mjs')]).then(([{parseTeam},{parseDesign}])=>{
        const id = 'a'.repeat(64);
        const recipe = {schema:1, roles:{install:[id]}};
        assert.deepEqual(parseTeam(JSON.stringify(recipe)),recipe);
        assert.throws(()=>parseTeam(JSON.stringify({...recipe,avatar:'injected'})));
        assert.throws(()=>parseTeam(JSON.stringify({schema:1,roles:{install:[id,id]}})));
        const props = ['Brush','Pencil'];
        assert.deepEqual(parseDesign('Mochi|#112233|✦|Pencil',props),
            {name:'Mochi',color:'#112233',crest:'✦',prop:'Pencil'});
        for (const invalid of ['X|#abcdef|✦|RunTool','X|red|✦|Brush','X|#abcdef|<img>|Brush','X|#abcdef|✦|Brush|extra'])
            assert.equal(parseDesign(invalid,props),null);
        console.log('Council recipe and avatar parser checks passed.');
    });
}

module.exports = async function browserTeam(page) {
    // Use only the temporary OPFS copies left by the two-model fixture.
    const chat = page.locator('.chat-session-tools-ribbon details.browser-advisers');
    const team = panel => panel.locator('[data-adviser-team]');
    const status = panel => panel.locator('[data-team-status]');
    const selected = panel => panel.locator('[data-choice] button[aria-pressed=true]');
    const open = async section => {
        if (!await section.evaluate(el => el.open)) await section.locator(':scope > summary').click();
    };
    await open(team(chat));
    const first = chat.locator('[data-choice][data-file="SmolLM2-135M-Instruct-Q4_K_M.gguf"] button');
    await first.click();
    await chat.locator('[data-team-save]').click();
    await status(chat).filter({hasText:'Saved Setup'}).waitFor();
    const [download] = await Promise.all([page.waitForEvent('download'),chat.locator('[data-team-export]').click()]);
    const bytes = await require('node:fs/promises').readFile(await download.path());
    const recipe = JSON.parse(bytes);
    assert.deepEqual(recipe, {schema:1, roles:{install:['bda484992f9655d22504b14e57985257fa6a86937c61f957cf99c10a3bcae169']}});
    await chat.locator('[data-team-forget]').click();
    const importRecipe = async value => {
        const [picker] = await Promise.all([page.waitForEvent('filechooser'),chat.locator('[data-team-import]').click()]);
        await picker.setFiles({name:'fixture.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(value))});
    };
    await importRecipe({...recipe, tool:'invalid'});
    await status(chat).filter({hasText:'Invalid Council'}).waitFor();
    assert.equal(await chat.locator('[data-team-summary] li').count(),0);
    await importRecipe({schema:1,roles:{install:['0'.repeat(64)]}});
    await chat.locator('[data-team-apply]').click();
    await chat.locator('[data-team-load]').click();
    await status(chat).filter({hasText:'unavailable'}).waitFor();
    assert.equal(await selected(chat).count(),1);
    await importRecipe(recipe);
    await status(chat).filter({hasText:'Replace the listed roles'}).waitFor();
    assert.match(await chat.locator('[data-team-summary]').textContent(), /unavailable/);
    await chat.locator('[data-team-apply]').click();
    assert.equal(await chat.locator('[data-adviser-results] li').count(),0);
    await page.goto(new URL('/install?training=true#training',page.url()).href);
    await page.locator('html.localgpt-interactive-ready').waitFor();
    await page.waitForLoadState('load');
    await page.waitForTimeout(1800);
    await page.getByText('Small councils · llama.cpp',{exact:true}).click();
    const workbench = page.locator('[data-small-council]');
    const advisers = workbench.locator('details.browser-advisers');
    await open(advisers);
    await open(team(advisers));
    await advisers.locator('[data-team-summary]').getByText(/SmolLM2/).waitFor();
    await advisers.locator('[data-team-load]').click();
    assert.equal(await selected(advisers).count(),1);
    const board = advisers.locator('[data-team-board]');
    const review = board.locator('[data-role-slot="check"]');
    await review.locator('[data-role-add]').click();
    await review.locator('[data-members]').getByText(/SmolLM2/).waitFor();
    await review.locator('[data-design]').click();
    await board.locator('[data-nickname] input').fill('Mochi');
    await board.locator('[data-prop-picker]').getByRole('button',{name:'Pencil'}).click();
    await board.locator('[data-save-avatar]').click();
    await review.locator('[data-badge]').filter({hasText:'Mochi'}).waitFor();
    await review.getByRole('button',{name:'Use team'}).click();
    await advisers.locator('[data-adviser-task="check"]').waitFor();
    await advisers.locator('[data-team-active]').filter({hasText:'Mochi'}).waitFor();
    assert.equal(await advisers.locator('[data-adviser-results] li').count(),0);
    await advisers.locator('textarea').fill('Open Install. Choose the saved model and verify its checksum.');
    await advisers.locator('[data-consult]').click();
    await advisers.locator('[data-adviser-results] input[type=checkbox]').waitFor({timeout:90000});
    assert.equal(await advisers.locator('[data-adviser-results] li').count(),1);
    await workbench.getByText('RX',{exact:true}).click();
    for (const id of ['qwen2.5:1.5b','qwen3:4b'])
        await workbench.getByText(id + ' · ',{exact:false}).first().click();
    const coverage = workbench.locator('[data-council-coverage]');
    await coverage.filter({hasText:'2 selected'}).waitFor();
    assert.match(await coverage.innerText(), /65\s*\/\s*71/);
    await workbench.locator('[data-expert-replay] tbody tr').filter({hasText:'qwen3:4b'}).filter({hasText:'61 / 66'}).waitFor();
    console.log('Verified hash-only team round trip, missing-model handling, Chat to Training studio, real advice and RX pair coverage.');
};
