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
        HOST = @{ lines = @('Provider-qualified', 'AI Host', 'control plane') }
        PROJECTS = @{ lines = @('Projects,', 'workspaces and', 'knowledge') }
        WIRE = @{ lines = @('Organic 1-Wire', 'boundary') }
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
            url = ConvertTo-PortableFileUri -Path $file.FullName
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
const finishedTitle = "Mermaid layout result";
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
    const type = svg.getAttribute("aria-roledescription");
    const bounds = svg.getBoundingClientRect();
    const scale = bounds.width / svg.viewBox.baseVal.width;
    const labels = [...svg.querySelectorAll("text")].filter(label => label.textContent.trim());
    if (!labels.length || svg.querySelector("foreignObject")) errors.push(type + " needs native SVG labels");
    if (type === "sequence" && !svg.querySelector("text.messageText")) errors.push("missing sequence messages");
    for (const label of labels) {
      const rows = labelLines(label);
      const value = label.textContent.trim().slice(0, 60);
      const size = parseFloat(frame.contentWindow.getComputedStyle(label).fontSize) * scale;
      if (!rows.length || !(size >= 11)) errors.push(type + " unreadable label " + value);
      const node = label.closest("g.node")?.querySelector(":scope > .label-container");
      const actor = label.matches("text.actor") ? label.parentElement.querySelector("rect.actor") : null;
      const box = (node || actor)?.getBoundingClientRect();
      if (rows.flatMap(row => row.words).some(word => !inside(word.rect, bounds) || (box && !inside(word.rect, box)))) {
        errors.push(type + " clips " + value);
      }
      const lines = label.querySelectorAll(":scope > tspan.text-outer-tspan").length;
      if (rows.length < lines || rows.some((row, i) => i && row.top - rows[i - 1].top < size * .85)) {
        errors.push(type + " collapses lines in " + value);
      }
    }
    if (diagram.scrollWidth > diagram.clientWidth + 1) {
      const button = diagram.previousElementSibling;
      if (!button?.matches("button.localgpt-diagram-size:not([hidden])") || diagram.tabIndex !== 0) {
        errors.push(type + " needs a visible fit control and keyboard scrolling");
      } else {
        button.click();
        if (diagram.scrollWidth > diagram.clientWidth + 1) errors.push(type + " overview still overflows");
        button.click();
        if (Math.abs(svg.getBoundingClientRect().width - bounds.width) > 1) errors.push(type + " cannot restore readable size");
      }
    }
    for (const node of svg.querySelectorAll("g.node")) {
      const id = node.id.match(/^flowchart-(.+)-\d+$/)?.[1];
      if (!id) continue;
      const shape = node.querySelector(":scope > .label-container, :scope > rect, :scope > path, :scope > polygon, :scope > ellipse");
      const label = node.querySelector(".label text");
      const expected = page.required[id];
      if (!shape || !label) {
        if (expected) errors.push(id + " is missing its box or label");
        continue;
      }
      const rows = labelLines(label);
      const outline = shape.getBoundingClientRect();
      for (const word of rows.flatMap(row => row.words)) {
        if (!inside(word.rect, outline)) {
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
    }
  }
  for (const id of Object.keys(page.required)) {
    if (!checked.has(id)) errors.push("missing required node " + id);
  }
  return errors.map(error => page.page + " @" + width + "px " + error);
}

const start = performance.now();
async function checkThemeSwitch(job) {
  const { frame, width } = job;
  const document = frame.contentDocument;
  const root = document.documentElement;
  const diagrams = [...document.querySelectorAll("[data-docs-mermaid-source]")];
  const [diagram] = diagrams;
  const palette = () => diagram.querySelector(":scope > svg > style")?.textContent.replace(/docs-diagram-\d+-r\d+/g, "diagram");
  const original = diagram.dataset.docsMermaidTheme;
  const before = palette();
  if (!before || !["light", "dark"].includes(original)) throw new Error("Missing initial Mermaid palette");
  const themes = [original === "dark" ? "light" : "dark", original];
  // The PDF has a light page regardless of the build machine's appearance.
  if (collectPrintDiagrams && width === 1200 && original === "dark") themes.push("light");
  for (const theme of themes) {
    const previousSvg = diagram.querySelector(":scope > svg");
    root.dataset.bsTheme = theme;
    const deadline = performance.now() + 10000;
    while (diagrams.some(item => item.dataset.docsMermaidTheme !== theme) && performance.now() < deadline) {
      await new Promise(resolve => setTimeout(resolve, 50));
    }
    const after = palette();
    if (frame.contentDocument !== document || diagrams.some(item => item.dataset.docsMermaidTheme !== theme)
        || diagram.querySelector(":scope > svg") === previousSvg || !after || (after === before) !== (theme === original)) {
      throw new Error("Mermaid did not update its SVG palette in place for " + theme);
    }
    const issues = check(job);
    if (issues.length) throw new Error(theme + " " + issues.join("\n"));
  }
}

async function verifyWhenReady() {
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
    if (!errors.length) await Promise.all(jobs.map(checkThemeSwitch));
    if (!errors.length && collectPrintDiagrams) {
      const printDiagrams = jobs.filter(job => job.width === 1200).map(({ page, frame }, pageIndex) => ({
        page: page.page,
        diagrams: Array.from(frame.contentDocument.querySelectorAll("[data-docs-mermaid-source] > svg"),
          svg => svg.outerHTML.replace(/\bdocs-diagram-(\d+)/g, (_, index) => `print-diagram-${pageIndex}-${index}`))
      }));
      document.querySelector("#print-diagrams").textContent = JSON.stringify(printDiagrams);
    }
    result.dataset.status = errors.length ? "fail" : "pass";
    result.textContent = errors.length ? errors.join("\n") : jobs.length + " desktop and narrow layouts passed in both themes, including label bounds and fit controls.";
  } catch (error) {
    result.dataset.status = "fail";
    result.textContent = error.stack;
  } finally {
    document.title = finishedTitle;
  }
}
setTimeout(verifyWhenReady, 100);
</script>
'@
$probe = $probe.Replace('__PAGES__', (ConvertTo-Json -InputObject @($pages) -Depth 8 -Compress).Replace('<', '\u003c'))
$probe = $probe.Replace('__COLLECT_PRINT_DIAGRAMS__', $CollectPrintDiagrams.IsPresent.ToString().ToLowerInvariant())

[IO.Directory]::CreateDirectory($work) | Out-Null
$process = [Diagnostics.Process]::new()
$client = [Net.WebClient]::new()
$client.Proxy = $null
$socket = [Net.WebSockets.ClientWebSocket]::new()
$deadline = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(55))
$started = $false
try {
    $probePath = Join-Path $work 'probe.html'
    [IO.File]::WriteAllText($probePath, $probe, [Text.UTF8Encoding]::new($false))
    $probeUrl = ConvertTo-PortableFileUri -Path $probePath
    $profile = Join-Path $work 'browser'
    $info = $process.StartInfo
    $info.FileName = $BrowserPath
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $browserArguments = @(
        '--headless=new', '--disable-gpu', '--disable-dev-shm-usage', '--disable-background-networking',
        '--disable-extensions', '--no-first-run', '--no-default-browser-check', '--allow-file-access-from-files',
        '--host-resolver-rules=MAP * ~NOTFOUND', '--window-size=1440,1000',
        '--remote-debugging-port=0', ('--user-data-dir=' + $profile), $probeUrl
    )
    Set-PortableProcessArguments -StartInfo $info -Arguments $browserArguments
    [void] $process.Start()
    $started = $true
    $process.StandardOutput.ReadToEndAsync() | Out-Null
    $stderr = $process.StandardError.ReadToEndAsync()

    # Chromium's virtual clock can expire before asynchronous file modules finish loading.
    # Wait on the actual probe document with a real deadline in an isolated browser profile.
    $ready = Join-Path $profile 'DevToolsActivePort'
    $target = $null
    while (-not $deadline.IsCancellationRequested -and -not $process.HasExited) {
        if ([IO.File]::Exists($ready)) {
            try {
                $portText = [IO.File]::ReadAllText($ready).Split([char]10)[0].Trim()
                $port = 0
                if ([int]::TryParse($portText, [ref]$port) -and $port -gt 0 -and $port -le 65535) {
                    $targets = ConvertFrom-Json -InputObject ($client.DownloadString("http://127.0.0.1:$port/json/list"))
                    $target = $targets | Where-Object { $_.type -eq 'page' -and $_.url -eq $probeUrl -and $_.title -eq 'Mermaid layout result' } | Select-Object -First 1
                    if ($null -ne $target) { break }
                }
            }
            catch [Net.WebException], [IO.IOException] {
                # Chromium writes its port file just before the loopback endpoint starts responding.
            }
        }
        Start-Sleep -Milliseconds 125
    }
    if ($null -eq $target) {
        $browserDiagnostic = if ($stderr.IsCompleted) { $stderr.GetAwaiter().GetResult() -split '\r?\n' | Select-Object -Last 8 }
        throw "Mermaid layout gate did not receive a result from Chromium. $($browserDiagnostic -join ' ')"
    }
    $endpoint = [uri] $target.webSocketDebuggerUrl
    if ($endpoint.Scheme -ne 'ws' -or $endpoint.Host -ne '127.0.0.1' -or $endpoint.Port -ne $port) {
        throw 'Chromium returned an unexpected DevTools endpoint for the Mermaid probe.'
    }
    [void] $socket.ConnectAsync($endpoint, $deadline.Token).GetAwaiter().GetResult()
    $request = '{"id":1,"method":"Runtime.evaluate","params":{"expression":"document.documentElement.outerHTML","returnByValue":true}}'
    $commandBytes = [Text.Encoding]::UTF8.GetBytes($request)
    [void] $socket.SendAsync([ArraySegment[byte]]::new($commandBytes), [Net.WebSockets.WebSocketMessageType]::Text, $true, $deadline.Token).GetAwaiter().GetResult()
    $messageBytes = [byte[]]::new(65536)
    $messageStream = [IO.MemoryStream]::new()
    try {
        do {
            $part = $socket.ReceiveAsync([ArraySegment[byte]]::new($messageBytes), $deadline.Token).GetAwaiter().GetResult()
            if ($part.MessageType -ne [Net.WebSockets.WebSocketMessageType]::Text) { throw 'Chromium did not return a Mermaid probe document.' }
            $messageStream.Write($messageBytes, 0, $part.Count)
        } until ($part.EndOfMessage)
        $response = ConvertFrom-Json -InputObject ([Text.Encoding]::UTF8.GetString($messageStream.ToArray()))
        $dom = [string] $response.result.result.value
    }
    finally {
        $messageStream.Dispose()
    }
    $match = [regex]::Match($dom, '(?s)<output id="result" data-status="(?<status>[^"]+)">(?<message>.*?)</output>')
    if (-not $match.Success -or $match.Groups['status'].Value -eq 'pending') {
        throw 'Chromium returned a document without a completed Mermaid layout result.'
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
    $macBrowser = $PSVersionTable.PSVersion.Major -ge 6 -and $IsMacOS
    if ($macBrowser -and $started -and -not $process.HasExited -and $socket.State -eq [Net.WebSockets.WebSocketState]::Open) {
        # Tree termination can freeze hosted macOS runners (actions/runner-images#14833).
        # Ask the browser in our isolated profile to close its own helpers first.
        $closeDeadline = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(2))
        try {
            $closeBytes = [Text.Encoding]::UTF8.GetBytes('{"id":2,"method":"Browser.close"}')
            [void] $socket.SendAsync([ArraySegment[byte]]::new($closeBytes), [Net.WebSockets.WebSocketMessageType]::Text, $true, $closeDeadline.Token).GetAwaiter().GetResult()
            [void] $process.WaitForExit(3000)
        }
        catch [Net.WebSockets.WebSocketException], [OperationCanceledException], [InvalidOperationException] {
            Write-Verbose 'The isolated browser did not complete its close request.'
        }
        finally { $closeDeadline.Dispose() }
    }
    $socket.Dispose()
    $client.Dispose()
    $deadline.Dispose()
    if ($started -and -not $process.HasExited) {
        $killTree = $process.GetType().GetMethod('Kill', [Type[]] @([bool]))
        if ($macBrowser -or $null -eq $killTree) { $process.Kill() } else { [void] $killTree.Invoke($process, @($true)) }
        [void] $process.WaitForExit(5000)
    }
    $process.Dispose()
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
