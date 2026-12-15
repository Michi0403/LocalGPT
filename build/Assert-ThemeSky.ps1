[CmdletBinding()]
param([Parameter(Mandatory)][ValidateRange(1,65535)][int]$FixturePort)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Requires a disposable LocalGPT profile, playwright-core and Microsoft Edge.
$driver = @'
const {chromium}=require('playwright-core'),assert=require('node:assert/strict');
async function check(port) {
  assert(Number.isInteger(port)&&port>0&&port<65536);
  const host='http://127.0.0.1:'+port, errors=[];
  const browser=await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking']});
  try {
    const page=await browser.newPage({viewport:{width:1450,height:940},deviceScaleFactor:1});
    await page.route('**/*',r=>new URL(r.request().url()).origin===host?r.continue():r.abort());
    page.on('pageerror',e=>errors.push(e.message.slice(0,100)));
    page.setDefaultTimeout(20000);
    const pageShell=page.locator('.page[data-testid="main-layout"]');
    const sky=page.locator('.theme-sky-options');
    const read=()=>pageShell.evaluate(shell=>{
      const css=getComputedStyle(shell),body=document.documentElement;
      return [body.dataset.localgptShellTheme,body.dataset.localgptComponentTheme,
        css.getPropertyValue('--localgpt-sky-tint').trim(),css.backgroundImage.includes('radial-gradient'),body.dataset.localgptSky];
    });
    const checkSky=async expected=>{
      const data=await read();
      console.log('Shell, controls, tint, stars, preference',data);
      assert.deepEqual(data, expected);
    }
    const show=async()=>{
      await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
      await page.locator('[aria-label="Themes"]').first().click();
      await sky.waitFor();
    };
    const tint=sky.locator('input:not([type=checkbox])');
    const apply=sky.getByRole('button',{name:'Apply color'});
    const submit=async s=>{await tint.fill(s);await apply.click()};
    const visible=async on=>await page.waitForFunction(value=>document.documentElement.dataset.localgptSky===value,on?'on':'off');
    const glass=page.locator('.theme-glass-amount input:visible').first();
    const setGlass=async value=>{
      await glass.fill(String(value));
      await glass.press('Tab');
      await page.waitForFunction(n=>JSON.parse(localStorage.getItem('LocalGPT.ShellSky'))?.glassPercent===n,value);
    };
    const checkGlass=async (value,opaque=value===0)=>{
      assert.equal(Number(await glass.inputValue()),value);
      const sample=await page.locator('.theme-glass-sample span').evaluate(el=>{
        const style=getComputedStyle(el);
        return [Number(style.getPropertyValue('--localgpt-glass-strength')),style.backdropFilter];
      });
      assert.equal(sample[0],value/100);
      assert.equal(sample[1]==='none',opaque);
    };
    const change=async(name,value,slot=0)=>{
      await page.locator('.theme-layer-section').nth(slot).locator('a.themeswitcher-item').getByText(name,{exact:true}).click();
      await page.waitForFunction(([key,value])=>document.documentElement.dataset[key]===value,[slot?'localgptComponentTheme':'localgptShellTheme',value]);
      await page.waitForFunction(()=>!!document.querySelector('.theme-sky-options'));
    };
    {
      await page.goto(host+'/?toggledSidebar=true',{waitUntil:'domcontentloaded'});
      await pageShell.waitFor();
      await show();
      await checkSky(['office-white','office-white','#fe7109',true,'on']);
      await checkGlass(25);
      for (const [width,height] of [[320,640],[390,844],[768,1024],[1450,940]]) {
        await page.setViewportSize({width,height});
        await page.waitForFunction(()=>{
          const box=document.querySelector('.themeswitcher-container');
          const dialog=box?.closest('[role=dialog]')?.getBoundingClientRect();
          const glass=box?.querySelector('.theme-glass-amount input')?.getBoundingClientRect();
          const list=box?.querySelector('.blazor-themes');
          if(!dialog||!glass||!list) return false;
          const frame=list.getBoundingClientRect();
          return dialog.x>=0&&dialog.right<=innerWidth+1&&dialog.y>=0&&dialog.bottom<=innerHeight+1
            &&dialog.bottom-frame.bottom<32&&list.scrollWidth<=list.clientWidth+1
            &&glass.top>=frame.top&&glass.bottom<=frame.bottom&&glass.right<=frame.right;
        });
      }
      await setGlass(0);
      await checkGlass(0);
      await change('Fluent Dark','fluent-dark');
      await checkSky(['fluent-dark','office-white','#60cdff',true,'on']);
      await submit('invalid');
      await sky.getByText('Enter #',{exact:false}).waitFor();
      await checkSky(['fluent-dark','office-white','#60cdff',true,'on']);
      await submit('#a898ff');
      await page.waitForFunction(()=>document.documentElement.style.getPropertyValue('--localgpt-sky-accent')==='#a898ff');
      await checkGlass(0);
      await setGlass(100);
      await checkGlass(100);
      await change('Blazing Dark','blazing-dark',1);
      await checkSky(['fluent-dark','blazing-dark','#a898ff',true,'on']);
      await sky.getByText('Starry sky',{exact:true}).click();
      await visible(false);
      await setGlass(43);
      await page.reload({waitUntil:'domcontentloaded'});
      await show();
      await checkSky(['fluent-dark','blazing-dark','#a898ff',false,'off']);
      await checkGlass(43);
      await sky.getByText('Starry sky',{exact:true}).click();
      await visible(true);
      await sky.getByRole('button',{name:'Use base color'}).click();
      await page.waitForFunction(()=>!document.documentElement.style.getPropertyValue('--localgpt-sky-accent'));
      await checkSky(['fluent-dark','blazing-dark','#60cdff',true,'on']);
      await page.emulateMedia({forcedColors:'active'});
      await checkSky(['fluent-dark','blazing-dark','#60cdff',false,'on']);
      await checkGlass(43,true);
      await page.emulateMedia({forcedColors:'none'});
      await checkGlass(43);
      for (const settings of [{enabled:false,accent:'#3820ff'},{enabled:false,accent:'#3820ff',glassPercent:175}]) {
        await page.evaluate(v=>localStorage.setItem('LocalGPT.ShellSky',JSON.stringify(v)),settings);
        await page.reload({waitUntil:'domcontentloaded'});
        await show();
        await checkSky(['fluent-dark','blazing-dark','#3820ff',false,'off']);
        await checkGlass(25);
      }
      await page.getByRole('button',{name:'Done',exact:true}).first().click();
      await sky.waitFor({state:'hidden'});
      await page.locator('.human-inbox-launcher').first().click();
      const panel=page.locator('.human-inbox-panel');
      await panel.waitFor();
      for (const [width,height] of [[1450,940],[390,844],[320,640]]) {
        await page.setViewportSize({width,height});
        await page.waitForFunction(()=>document.querySelector('.human-inbox-panel')?.clientWidth>0);
        const b=await panel.boundingBox();
        assert(b.x>0&&b.y>0&&b.x+b.width<width&&b.y+b.height<height,JSON.stringify(b));
        assert(await panel.evaluate(el=>el.scrollWidth<=el.clientWidth+1),'Approval panel overflows at '+width);
        assert(await panel.locator('.human-primary').first().evaluate(el=>parseFloat(getComputedStyle(el).borderRadius)>10));
      }
      await panel.locator('.human-inbox-close').click();
      await panel.waitFor({state:'hidden'});
      assert.deepEqual(errors,[]);
      console.log('Passed independent themes, sky, glass, legacy settings, forced colors and desktop and mobile approval panels.');
    }
  }finally{await browser.close()}
}
check(Number(process.argv[2])).catch(e=>{console.error(e);process.exitCode=1;});
'@
$driver | & node --input-type=commonjs - $FixturePort
if ($LASTEXITCODE -ne 0) { throw 'Theme Fusion sky regression.' }
