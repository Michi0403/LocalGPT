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
    page.setDefaultTimeout(9500);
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
      await change('Fluent Dark','fluent-dark');
      await checkSky(['fluent-dark','office-white','#60cdff',true,'on']);
      await submit('invalid');
      await sky.getByText('Enter #',{exact:false}).waitFor();
      await checkSky(['fluent-dark','office-white','#60cdff',true,'on']);
      await submit('#a898ff');
      await page.waitForFunction(()=>document.documentElement.style.getPropertyValue('--localgpt-sky-accent')==='#a898ff');
      await change('Blazing Dark','blazing-dark',1);
      await checkSky(['fluent-dark','blazing-dark','#a898ff',true,'on']);
      await sky.getByText('Starry sky',{exact:true}).click();
      await visible(false);
      await page.reload({waitUntil:'domcontentloaded'});
      await show();
      await checkSky(['fluent-dark','blazing-dark','#a898ff',false,'off']);
      await sky.getByText('Starry sky',{exact:true}).click();
      await visible(true);
      await sky.getByRole('button',{name:'Use base color'}).click();
      await page.waitForFunction(()=>!document.documentElement.style.getPropertyValue('--localgpt-sky-accent'));
      await checkSky(['fluent-dark','blazing-dark','#60cdff',true,'on']);
      await page.emulateMedia({forcedColors:'active'});
      await checkSky(['fluent-dark','blazing-dark','#60cdff',false,'on']);
      assert.deepEqual(errors,[]);
      console.log('Passed independent theme changes, sky tint, invalid input, opt-out, reload, reset and forced colors.');
    }
  }finally{await browser.close()}
}
check(Number(process.argv[2])).catch(e=>{console.error(e);process.exitCode=1;});
'@
$driver | & node --input-type=commonjs - $FixturePort
if ($LASTEXITCODE -ne 0) { throw 'Theme Fusion sky regression.' }
