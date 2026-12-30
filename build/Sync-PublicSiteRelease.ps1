[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateSet('LocalGPT','PublisherStudio')][string]$Product,
    [switch]$Update,
    [string]$Codename,
    [string]$Announcement,
    [string]$Change,
    [switch]$VerifyLive
)

# Public metadata only. A draft can never replace a download already in use.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($Update -and (!$Product -or !$Codename.Trim() -or !$Announcement.Trim() -or !$Change.Trim() -or $VerifyLive)) {
    throw 'Update one product at a time with reviewed release copy. Verify the live site after deployment.'
}
$root = Join-Path $PSScriptRoot '../src/LocalGPT.Public'
$hostUrl = 'https://localgptbymichi0403.legendarymichi.eu'
if ($VerifyLive) {
    $project = [xml](Get-Content -LiteralPath (Join-Path $root 'LocalGPT.Public.csproj') -Raw)
    $client = [xml](Get-Content -LiteralPath (Join-Path $root '../LocalGPT.Public.Client/LocalGPT.Public.Client.csproj') -Raw)
    $siteVersion = [string]$project.Project.PropertyGroup.Version
    if ($siteVersion -cnotmatch '^\d+\.\d+\.\d+$' -or $siteVersion -cne [string]$client.Project.PropertyGroup.Version) {
        throw 'Review the website and Companion versions before deployment.'
    }
    $manifest = (Invoke-WebRequest -UseBasicParsing -Uri "$hostUrl/companion/service-worker-assets.js" -MaximumRedirection 0 -TimeoutSec 40).Content
    $worker = (Invoke-WebRequest -UseBasicParsing -Uri "$hostUrl/companion/service-worker.js" -MaximumRedirection 0 -TimeoutSec 40).Content
    $assets = ($manifest -replace '^\s*self\.assetsManifest\s*=\s*','' -replace ';\s*$','') | ConvertFrom-Json
    if (!$assets.version -or !$worker.Contains($assets.version)) { throw 'Companion worker and offline manifest differ.' }
    foreach ($pattern in @('^index\.html$', '^launch\.js$', '^_framework/LocalGPT\.Public\.Client\.[a-z0-9]+\.wasm$')) {
        $items = @($assets.assets | Where-Object { $_.url -cmatch $pattern })
        if ($items.Count -ne 1) { throw "Expected one Companion asset for $pattern, found $($items.Count)." }
        $file = $items[0]
        $payload = Invoke-WebRequest -UseBasicParsing -Uri "$hostUrl/companion/$($file.url)" -MaximumRedirection 0 -TimeoutSec 40
        $algorithm = [Security.Cryptography.SHA256]::Create()
        try {
            $bytes = $payload.RawContentStream.ToArray()
            $hash = 'sha256-' + [Convert]::ToBase64String($algorithm.ComputeHash($bytes))
            if ($hash -cne $file.hash) { throw "Stale Companion file $($file.url)." }
        } finally { $algorithm.Dispose() }
    }
    Write-Output "Companion manifest $($assets.version) and live startup files agree."
}
foreach ($name in @('LocalGPT','PublisherStudio')) {
    if ($Product -and $Product -ne $name) { continue }
    $publisher = $name -eq 'PublisherStudio'
    $repo = if ($publisher) { 'BlazorPublisher' } else { 'LocalGPT' }
    $file = if ($publisher) { 'publisherstudio.json' } else { 'catalog.json' }
    $path = Join-Path $root $file
    $catalog = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/Michi0403/$repo/releases/latest" -TimeoutSec 40
    $tag = $release.tag_name
    $format = if ($publisher) { '^v([0-9]+)([0-9])([0-9])$' } else { '^v([0-9]+)\.([0-9])\.([0-9])$' }
    if ($release.draft -or $release.prerelease -or $tag -cnotmatch $format) { throw "No stable release for $repo." }
    $version = "$($Matches[1]).$($Matches[2]).$($Matches[3])"
    $old = $catalog.changes[0].version
    if ([version]$version -lt [version]$old) { throw "Review possible rollback of $repo." }
    if ($old -ne $version -and !$Update) { throw "$repo catalog advertises $old while GitHub offers $version." }
    if (!$catalog.downloads.Count) { throw "Empty download list for $repo." }
    if (!$publisher -and [version]$version -ge [version]'9.1.2') {
        foreach ($rid in 'win-x64','win-x86','win-arm64','linux-x64','linux-arm64','osx-x64','osx-arm64') {
            $previous = "LocalGPT-WebServer-$old-$rid.zip"
            if ($previous -cnotin @($catalog.downloads.name)) {
                if ($old -eq $version) { throw "Missing $previous in the public catalog." }
                $catalog.downloads += [pscustomobject]@{
                    name = $previous; label = "Optional WebServer $old · $rid"; bytes = 0; sha256 = ''; mirror = ''
                }
            }
        }
    }
    if (!$publisher -and [version]$version -ge [version]'9.2.1') {
        if (@($release.assets | Where-Object { $_.name -like 'LocalGPT.Hyperlight.*.nupkg' }).Count -gt 0) {
            throw 'Unexpected Hyperlight guest packages in the application release.'
        }
        if ($Update -and [version]$old -lt [version]'9.2.1') {
            # Retire the separate guest archives only on the first guest-free catalog promotion.
            $catalog.downloads = @($catalog.downloads | Where-Object { $_.name -notlike 'LocalGPT.Hyperlight.*.nupkg' })
        }
    }
    foreach ($entry in $catalog.downloads) {
        $assetName = $entry.name.Replace("-$old-", "-$version-")
        $asset = @($release.assets | Where-Object name -CEQ $assetName)
        $url = "https://github.com/Michi0403/$repo/releases/download/$tag/$assetName"
        if ($asset.Count -ne 1 -or $asset[0].state -cne 'uploaded' -or $asset[0].size -le 0 -or
            $asset[0].browser_download_url -cne $url -or $asset[0].digest -cnotmatch '^sha256:([a-f0-9]{64})$') {
            throw "Check the GitHub asset $assetName before updating $file."
        }
        $digest = $Matches[1]
        if ($old -eq $version) {
            if ($entry.sha256 -cne $digest -or $entry.bytes -ne $asset[0].size -or $entry.mirror -cne $url -or
                !$entry.label.Contains($version)) { throw "Review the changed or mismatched asset $assetName." }
        } else {
            $entry.name = $assetName
            $entry.label = $entry.label.Replace($old,$version)
            $entry.sha256 = $digest
            $entry.bytes = $asset[0].size
            $entry.mirror = $url
        }
    }
    if ($Update -and $old -ne $version -and $PSCmdlet.ShouldProcess($path, "Promote $tag from the public GitHub release")) {
        $date = ([datetimeoffset]$release.published_at).UtcDateTime.ToString('yyyy-MM-dd')
        $catalog.news = @([ordered]@{date=$date;title="$name $version · $Codename";text=$Announcement}) + $catalog.news
        $catalog.changes = @([ordered]@{version=$version;codename=$Codename;text=$Change}) + $catalog.changes
        if ($catalog.news.Count -gt 100 -or $catalog.changes.Count -gt 100 -or $Codename.Length -gt 64) {
            throw 'Review catalog history and release copy before updating.'
        }
        $json = $catalog | ConvertTo-Json -Depth 10
        [IO.File]::WriteAllText($path,$json+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))
    }
    if ($VerifyLive) {
        $route = if ($publisher) { '/publisherstudio' } else { '/' }
        $html = (Invoke-WebRequest -UseBasicParsing -Uri ($hostUrl+$route) -MaximumRedirection 0 -TimeoutSec 40).Content
        if (!$html.Contains("$name $version")) { throw "Live $name page is behind $tag." }
        if (!$publisher -and !([System.Net.WebUtility]::HtmlDecode($html).Contains("Browser $([char]183) CPU (WebAssembly)"))) {
            throw 'Check the hardware label in the live browser model catalog.'
        }
        $gallery = (Invoke-WebRequest -UseBasicParsing -Uri ($hostUrl+$route.TrimEnd('/')+'/features') -MaximumRedirection 0 -TimeoutSec 40).Content
        if (!$html.Contains("Website $siteVersion") -or !$gallery.Contains("$name $version") -or !$gallery.Contains("My LocalGPTs $siteVersion")) {
            throw "Check versions on the $name homepage and feature gallery."
        }
        foreach ($item in $catalog.downloads) {
            if (!$html.Contains($item.sha256)) { throw "Missing live digest for $($item.name)." }
        }
        if (!$html.Contains('data-members') -or !$html.Contains('Set up FFmpeg') -or !$html.Contains('data-catalog') -or !$html.Contains('data-source') -or !$html.Contains('id="peanut-setup"') -or !$html.Contains('/taco-model/peanut-panel.js?')) { throw 'Peanut setup panel is missing.' }
        foreach ($module in 'peanut-panel.js','peanut-plan.js','setup-tools.js','model-budget.js','browser-council.js','library.js','expert-mixture.js','model-worker.js','meowreal-llama.js') {
            $response = Invoke-WebRequest -UseBasicParsing -Uri "$hostUrl/taco-model/$module" -MaximumRedirection 0 -TimeoutSec 40
            if ($response.Headers['Content-Type'] -notmatch 'javascript' -or !$response.RawContentLength) {
                throw "Peanut module unavailable or served incorrectly: $module"
            }
        }
    }
    Write-Output "$name $tag · $($catalog.downloads.Count) GitHub asset identities verified."
}
