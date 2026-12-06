[CmdletBinding()]
param(
    [Parameter(Mandatory)][uri]$WorkbenchUrl,
    [Parameter(Mandatory)][string]$PlaywrightModule,
    [Parameter(Mandatory)][string]$BrowserExecutable,
    [string]$CandidateSourcePath
)
$ErrorActionPreference = 'Stop'
if (!$WorkbenchUrl.IsLoopback) { throw 'Use the provisioned local browser workbench.' }
$testModule = Join-Path ([IO.Path]::GetTempPath()) ('nuts-browser-' + [Guid]::NewGuid().ToString('N') + '.mjs')
try {
    @'
import {readFile} from 'node:fs/promises';
import {createHash} from 'node:crypto';
import {pathToFileURL} from 'node:url';
const [workbenchUrl, playwrightPath, executablePath, candidatePath] = process.argv.slice(2);
const {chromium} = await import(pathToFileURL(playwrightPath).href);
const browser = await chromium.launch({executablePath, headless: true, chromiumSandbox: true});
try {
    const page = await browser.newPage();
    await page.goto(workbenchUrl);
    await page.locator('#compile:enabled').waitFor();
    await page.locator('#language').selectOption('cpp');
    let savedModule;
    for (const [upperBound, expectedPass] of [[5, true], [4, false]]) {
        const source = expectedPass && candidatePath ? await readFile(candidatePath, 'utf8') :
            `#include <cstdio>\nint main() { int sum = 0; for (int i = 1; i <= ${upperBound}; ++i) sum += i; std::printf("%d\\n", sum); }\n`;
        await page.locator('#source').fill(source);
        await page.locator('#compile').click();
        await page.locator('#run:enabled').waitFor({timeout: 120000});
        if (expectedPass) {
            const downloading = page.waitForEvent('download');
            await page.locator('#moduleDownload').click();
            savedModule = await readFile(await (await downloading).path());
        }
        await page.locator('#checkOutput').check();
        await page.locator('#expectedOutput').fill('15');
        const receipt = await execute();
        if (!receipt.ok || receipt.outputMatchesExpected !== expectedPass || receipt.verifiedByServer !== false ||
            receipt.outputEvaluatorRevision !== 'stdout-sha256-v1' || receipt.compilation?.compileExitCode !== 0 ||
            receipt.compilation?.linkExitCode !== 0 || receipt.compilation?.artifactSha256 !== receipt.artifactSha256)
            throw new Error('Unexpected browser compile, link or stdout verdict.');
        const observed = receipt.stdout.trim();
        if (observed !== (expectedPass ? '15' : '10')) throw new Error('Unexpected arithmetic fixture output.');
        console.log(`C++ compile 0, link 0, execute ${receipt.exitCode}, stdout ${observed}, expected 15, match ${receipt.outputMatchesExpected}, artifact ${receipt.artifactSha256}.`);
    }
    await page.reload();
    await page.locator('#moduleFile:enabled').waitFor();
    await page.locator('#moduleFile').setInputFiles({name: 'reviewed.wasm', mimeType: 'application/wasm', buffer: savedModule});
    await page.locator('#checkOutput').check();
    await page.locator('#expectedOutput').fill('15');
    const imported = await execute();
    if (imported.outputMatchesExpected !== true || imported.compilation || imported.verifiedByServer !== false ||
        imported.artifactSha256?.toLowerCase() !== createHash('sha256').update(savedModule).digest('hex'))
        throw new Error('Reopened WASM did not preserve its observed output or acquired an unrelated compilation receipt.');
    console.log('Reopened downloaded WASM executed and passed its independent stdout check.');

    async function execute() {
        await page.locator('#run').click();
        await page.waitForFunction(() => document.getElementById('status').textContent.includes('Expected stdout check'), undefined, {timeout: 120000});
        const downloading = page.waitForEvent('download');
        await page.locator('#receiptDownload').click();
        return JSON.parse(await readFile(await (await downloading).path(), 'utf8'));
    }
} finally {
    await browser.close();
}
'@ | Set-Content -LiteralPath $testModule -Encoding UTF8
    $arguments = @($testModule, $WorkbenchUrl.AbsoluteUri, (Resolve-Path -LiteralPath $PlaywrightModule).Path, (Resolve-Path -LiteralPath $BrowserExecutable).Path)
    if ($CandidateSourcePath) { $arguments += (Resolve-Path -LiteralPath $CandidateSourcePath).Path }
    & node @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Browser output verification failed.' }
}
finally {
    if (Test-Path -LiteralPath $testModule) { Remove-Item -LiteralPath $testModule -Force }
}
