[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SiteRoot,
    [Parameter(Mandatory)][string]$BrowserPath,
    [string]$ScratchRoot = [IO.Path]::GetTempPath(),
    [switch]$CollectPrintDiagrams
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ProcessArguments.Common.ps1')
$site = (Resolve-Path -LiteralPath $SiteRoot).ProviderPath
$base = [IO.Path]::GetFullPath($ScratchRoot).TrimEnd([char[]] '\/')
$work = [IO.Path]::GetFullPath((Join-Path $base ('mermaid-' + [Guid]::NewGuid().ToString('N'))))
if (-not [string]::Equals([IO.Path]::GetDirectoryName($work), $base, [StringComparison]::Ordinal)) {
    throw "Mermaid gate scratch path is outside $base."
}
$required = [ordered]@{
    'index.html' = @{
        COUNCIL = @{ lines = @('Chat and', 'Council runtime') }
        PROVIDERS = @{ lines = @('Ollama / OpenAI-compatible', '/ cloud providers') }
        PEERS = @{ text = 'Approved peers, trusted publishers and connected local devices' }
    }
    'architecture/index.html' = @{
        CONTRACTS = @{ lines = @('Interfaces and', 'business contracts') }
    }
}

$pages = @(
    foreach ($file in Get-ChildItem -LiteralPath $site -Filter '*.html' -File -Recurse) {
        $html = [IO.File]::ReadAllText($file.FullName)
        $relative = $file.FullName.Substring($site.Length).TrimStart([char[]] '\/').Replace('\', '/')
        foreach ($classAttribute in [regex]::Matches($html, '(?i)<(?:code|div|pre)\b[^>]*\sclass\s*=\s*(?<quote>["''])(?<classes>.*?)\k<quote>')) {
            if (($classAttribute.Groups['classes'].Value -split '\s+') -match '^(?:mermaid|(?:lang|language)-mermaid)$') {
                throw "Mermaid diagram in $relative bypassed the documentation renderer. Use a fenced mermaid code block."
            }
        }
        $diagramCount = [regex]::Matches($html, '<div\b[^>]*\bdata-docs-mermaid-source(?:[\s>])').Count
        if ($diagramCount -eq 0) { continue }
        $labels = if ($required.Contains($relative)) { $required[$relative] } else { @{} }
        [pscustomobject]@{
            page = $relative
            url = ([uri] $file.FullName).AbsoluteUri
            count = $diagramCount
            required = $labels
        }
    }
)
foreach ($page in $required.Keys) {
    if ($page -notin $pages.page) { throw "Mermaid gate did not find the maintained diagrams in $page." }
}

$probe = @'
<!doctype html>
<meta charset="utf-8">
<output id="result" data-status="pending"></output>
<pre id="print-diagrams" hidden></pre>
<script>
const pages = __PAGES__;
const collectPrintDiagrams = __COLLECT_PRINT_DIAGRAMS__;
const result = document.querySelector("#result");
const jobs = [];
for (const page of pages) {
  for (const width of [1200, 420]) {
    const frame = document.createElement("iframe");
    frame.width = width;
    frame.height = 800;
    frame.src = page.url;
    document.body.append(frame);
    jobs.push({ page, width, frame });
  }
}

function inside(inner, outer) {
  const tolerance = 1;
  return inner.left >= outer.left - tolerance && inner.right <= outer.right + tolerance
      && inner.top >= outer.top - tolerance && inner.bottom <= outer.bottom + tolerance;
}

function labelLines(label) {
  const walker = label.ownerDocument.createTreeWalker(label, NodeFilter.SHOW_TEXT);
  const rows = [];
  for (let text = walker.nextNode(); text; text = walker.nextNode()) {
    for (const word of text.data.matchAll(/\S+/g)) {
      const range = label.ownerDocument.createRange();
      range.setStart(text, word.index);
      range.setEnd(text, word.index + word[0].length);
      const rect = range.getBoundingClientRect();
      if (rect.width === 0 || rect.height === 0) continue;
      let row = rows.find(row => Math.abs(row.top - rect.top) < 2);
      if (!row) {
        row = { top: rect.top, words: [] };
        rows.push(row);
      }
      row.words.push({ text: word[0], rect });
    }
  }
  return rows.sort((first, second) => first.top - second.top);
}

function check({ page, width, frame }) {
  const diagrams = [...frame.contentDocument.querySelectorAll("[data-docs-mermaid-source]")];
  const errors = [];
  const checked = new Set();
  for (const diagram of diagrams) {
    const svg = diagram.querySelector(":scope > svg");
    if (!svg || diagram.dataset.docsMermaidRendered !== "true") {
      errors.push("missing rendered SVG");
      continue;
    }
    if (diagram.scrollWidth > diagram.clientWidth && frame.contentWindow.getComputedStyle(diagram).overflowX !== "auto") {
      errors.push("a wide diagram cannot be scrolled");
    }
    for (const node of svg.querySelectorAll("g.node")) {
      const id = node.id.match(/^flowchart-(.+)-\d+$/)?.[1];
      if (!id) continue;
      const shape = node.querySelector(":scope > .label-container, :scope > rect, :scope > path, :scope > polygon, :scope > ellipse");
      const label = node.querySelector("foreignObject .nodeLabel, foreignObject .label, .label text");
      const expected = page.required[id];
      if (!shape || !label) {
        if (expected) errors.push(id + " is missing its box or label");
        continue;
      }
      const rows = labelLines(label);
      const outline = shape.getBoundingClientRect();
      const labelViewport = label.closest("foreignObject")?.getBoundingClientRect();
      for (const word of rows.flatMap(row => row.words)) {
        if (!inside(word.rect, outline) || (labelViewport && !inside(word.rect, labelViewport))) {
          errors.push(id + " clips the word " + word.text);
          break;
        }
      }
      if (!expected) continue;
      checked.add(id);
      const actual = rows.map(row => row.words.map(word => word.text).join(" "));
      const textMatches = expected.lines
        ? JSON.stringify(actual) === JSON.stringify(expected.lines)
        : actual.join(" ") === expected.text;
      if (rows.length < 2 || !textMatches) {
        errors.push(id + " has unexpected lines [" + actual.join(" | ") + "]");
      }
      const viewBox = svg.viewBox.baseVal;
      const scale = viewBox.width ? svg.getBoundingClientRect().width / viewBox.width : 1;
      const fontSize = Number.parseFloat(frame.contentWindow.getComputedStyle(label).fontSize);
      if (!(scale * fontSize >= 11)) errors.push(id + " renders below 11 CSS px");
    }
  }
  for (const id of Object.keys(page.required)) {
    if (!checked.has(id)) errors.push("missing required node " + id);
  }
  return errors.map(error => page.page + " @" + width + "px " + error);
}

const start = performance.now();
function verifyWhenReady() {
  const pending = jobs.filter(({ page, frame }) =>
    frame.contentDocument?.querySelectorAll('[data-docs-mermaid-rendered="true"]').length !== page.count);
  if (pending.length && performance.now() - start < 25000) {
    setTimeout(verifyWhenReady, 100);
    return;
  }

  try {
    const errors = pending.map(({ page, width }) => page.page + " @" + width + "px did not render all " + page.count + " diagrams");
    for (const job of jobs) {
      if (!pending.includes(job)) errors.push(...check(job));
    }
    if (!errors.length && collectPrintDiagrams) {
      const printDiagrams = jobs.filter(job => job.width === 1200).map(({ page, frame }, pageIndex) => ({
        page: page.page,
        diagrams: Array.from(frame.contentDocument.querySelectorAll("[data-docs-mermaid-source] > svg"),
          svg => svg.outerHTML.replace(/\bdocs-diagram-(\d+)/g, (_, index) => `print-diagram-${pageIndex}-${index}`))
      }));
      document.querySelector("#print-diagrams").textContent = JSON.stringify(printDiagrams);
    }
    result.dataset.status = errors.length ? "fail" : "pass";
    result.textContent = errors.length ? errors.join("\n") : jobs.length + " desktop and narrow page layouts passed.";
  } catch (error) {
    result.dataset.status = "fail";
    result.textContent = error.stack;
  }
}
setTimeout(verifyWhenReady, 100);
</script>
'@
$probe = $probe.Replace('__PAGES__', (ConvertTo-Json -InputObject @($pages) -Depth 8 -Compress).Replace('<', '\u003c'))
$probe = $probe.Replace('__COLLECT_PRINT_DIAGRAMS__', $CollectPrintDiagrams.IsPresent.ToString().ToLowerInvariant())

[IO.Directory]::CreateDirectory($work) | Out-Null
$process = [Diagnostics.Process]::new()
try {
    $probePath = Join-Path $work 'probe.html'
    [IO.File]::WriteAllText($probePath, $probe, [Text.UTF8Encoding]::new($false))
    $info = $process.StartInfo
    $info.FileName = $BrowserPath
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $browserArguments = @(
        '--headless=new', '--disable-gpu', '--disable-dev-shm-usage', '--disable-background-networking',
        '--disable-extensions', '--no-first-run', '--no-default-browser-check', '--allow-file-access-from-files',
        '--host-resolver-rules=MAP * ~NOTFOUND', '--run-all-compositor-stages-before-draw',
        '--window-size=1440,1000', '--virtual-time-budget=30000', '--dump-dom',
        ('--user-data-dir=' + (Join-Path $work 'browser')), ([uri] $probePath).AbsoluteUri
    )
    Set-PortableProcessArguments -StartInfo $info -Arguments $browserArguments
    [void] $process.Start()
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(60000)) {
        $killTree = $process.GetType().GetMethod('Kill', [Type[]] @([bool]))
        if ($null -eq $killTree) { $process.Kill() } else { [void] $killTree.Invoke($process, @($true)) }
        throw 'Mermaid layout gate timed out waiting for Chromium.'
    }
    $dom = $stdout.GetAwaiter().GetResult()
    $match = [regex]::Match($dom, '(?s)<output id="result" data-status="(?<status>[^"]+)">(?<message>.*?)</output>')
    if ($process.ExitCode -ne 0 -or -not $match.Success -or $match.Groups['status'].Value -eq 'pending') {
        $browserDiagnostic = $stderr.GetAwaiter().GetResult() -split '\r?\n' | Select-Object -Last 8
        throw "Mermaid layout gate did not produce a result (Chromium exit $($process.ExitCode)). $($browserDiagnostic -join ' ')"
    }
    $message = [Net.WebUtility]::HtmlDecode($match.Groups['message'].Value)
    if ($match.Groups['status'].Value -ne 'pass') { throw "Mermaid layout regression:$([Environment]::NewLine)$message" }
    if ($CollectPrintDiagrams) {
        $rendered = [regex]::Match($dom, '(?s)<pre id="print-diagrams" hidden="">(?<json>.*?)</pre>')
        if (-not $rendered.Success) { throw 'Chromium did not return the validated Mermaid SVGs.' }
        $printDiagrams = @{}
        foreach ($entry in (ConvertFrom-Json -InputObject ([Net.WebUtility]::HtmlDecode($rendered.Groups['json'].Value)))) {
            $printDiagrams[$entry.page] = @($entry.diagrams)
        }
        foreach ($page in $pages) {
            if (@($printDiagrams[$page.page]).Count -ne $page.count -or -not $printDiagrams.ContainsKey($page.page)) {
                throw "Missing validated Mermaid SVGs for $($page.page)."
            }
        }
        Write-Output $printDiagrams
    }
    Write-Host "Mermaid layout gate passed. $message" -ForegroundColor Green
}
finally {
    $process.Dispose()
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
