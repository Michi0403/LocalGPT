Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Fail([string]$Message) { throw "InteractiveServer render-mode validation failed: $Message" }

$root = Split-Path -Parent $PSScriptRoot
$appRoot = Join-Path $root 'src/LocalGPT'
$expected = [ordered]@{
    'Components/InteractiveStartupMarker.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Layout/CouncilSpoolerPanel.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Layout/CouncilSourceProgressPanel.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Layout/HumanCollaborationInbox.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Layout/MenuIsland.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Layout/NavMenu.razor' = '@rendermode InteractiveServer'
    'Components/Layout/ToastWrapper.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Pages/Chat.razor' = '@rendermode InteractiveServer'
    'Components/Pages/CouncilTeams.razor' = '@rendermode InteractiveServer'
    'Components/Pages/CouncilSchedule.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Layout/ScheduledActivitiesPanel.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Pages/DataManagement.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Pages/Database.razor' = '@rendermode InteractiveServer'
    'Components/Pages/DxFunctionCatalog.razor' = '@rendermode InteractiveServer'
    'Components/Pages/GameStudio.razor' = '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    'Components/Pages/Help.razor' = '@rendermode InteractiveServer'
    'Components/Pages/Index.razor' = '@rendermode InteractiveServer'
    'Components/Pages/Install.razor' = '@rendermode InteractiveServer'
    'Components/Pages/MinecraftModBuilder.razor' = '@rendermode InteractiveServer'
    'Components/Pages/OneWireSecurity.razor' = '@rendermode InteractiveServer'
    'Components/Pages/ProjectMaintenance.razor' = '@rendermode InteractiveServer'
    'Components/Pages/Projects.razor' = '@rendermode InteractiveServer'
    'Components/Pages/RemoteControl.razor' = '@rendermode InteractiveServer'
    'Components/Pages/TestLab.razor' = '@rendermode InteractiveServer'
}

$utf8 = [System.Text.Encoding]::UTF8
foreach ($entry in $expected.GetEnumerator()) {
    $relative = [string]$entry.Key
    $path = Join-Path $appRoot ($relative.Replace([char]'/', [System.IO.Path]::DirectorySeparatorChar))
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { Fail "Required component is missing: $relative" }
    $text = [System.IO.File]::ReadAllText($path, $utf8)
    $first = @($text -split '\r?\n' | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })[0].Trim()
    if ($first -cne [string]$entry.Value) {
        Fail "Render mode changed in $relative. Expected first directive '$($entry.Value)' but found '$first'."
    }
}

$inheritedThemeChildren = @(
    'Components/Layout/ThemeSwitcher.razor',
    'Components/Layout/ThemeSwitcherContainer.razor',
    'Components/Layout/ThemeSwitcherItem.razor'
)
foreach ($relative in $inheritedThemeChildren) {
    $path = Join-Path $appRoot ($relative.Replace([char]'/', [System.IO.Path]::DirectorySeparatorChar))
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { Fail "Required component is missing: $relative" }
    $text = [System.IO.File]::ReadAllText($path, $utf8)
    if ($text.IndexOf('@rendermode', [StringComparison]::Ordinal) -ge 0) {
        Fail "$relative must inherit MenuIsland's InteractiveServer circuit instead of creating a competing nested circuit."
    }
}

# Every routed application page except the static fatal-error fallback must retain its own
# reviewed InteractiveServer boundary. Data Management is deliberately non-prerendered because
# its scoped data-domain services belong to one interactive circuit, not a duplicated SSR pass.
# The exact non-prerendered route remains explicitly owned here, without a general opt-out.
$reviewedNonPrerenderedPages = @('Components/Pages/CouncilSchedule.razor', 'Components/Pages/DataManagement.razor', 'Components/Pages/GameStudio.razor')
$pagesRoot = Join-Path $appRoot 'Components/Pages'
if (@(Get-ChildItem -LiteralPath $pagesRoot -Recurse -File -Filter 'ModelCouncil.razor*').Count -gt 0) {
    Fail 'The standalone ModelCouncil component was removed. Use Chat and Chat Configuration for Council.'
}
foreach ($file in @(Get-ChildItem -LiteralPath $pagesRoot -Recurse -File -Filter '*.razor')) {
    $text = [System.IO.File]::ReadAllText($file.FullName, $utf8)
    if ($text.IndexOf('@page ', [StringComparison]::Ordinal) -lt 0) { continue }
    $relative = $file.FullName.Substring($appRoot.Length + 1).Replace('\','/')
    if ($text -match '(?im)^\s*@page\s+"/model-council(?:/|")') {
        Fail "$relative restores the retired standalone Council route. Use Chat and Chat Configuration for Council."
    }
    if ($relative -eq 'Components/Pages/Error.razor') {
        if ($text.IndexOf('@rendermode', [StringComparison]::Ordinal) -ge 0) { Fail 'Error.razor is the static fatal-error fallback and must not open a circuit.' }
        continue
    }
    $requiredMode = if ($reviewedNonPrerenderedPages -contains $relative) {
        '@rendermode @(new InteractiveServerRenderMode(prerender: false))'
    } else {
        '@rendermode InteractiveServer'
    }
    if (-not $expected.Contains($relative) -or $expected[$relative] -cne $requiredMode) {
        Fail "$relative is a routed application page but is not registered with its reviewed InteractiveServer mode."
    }
}

$appPath = Join-Path $appRoot 'Components/App.razor'
$programPaths = @(Get-ChildItem -LiteralPath $appRoot -File -Filter 'Program*.cs' | Sort-Object Name | Select-Object -ExpandProperty FullName)
$importsPath = Join-Path $appRoot 'Components/_Imports.razor'
foreach ($path in @($appPath, $importsPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { Fail "Required source file is missing: $path" }
}
$app = [System.IO.File]::ReadAllText($appPath, $utf8)
if ($programPaths.Count -eq 0) { Fail 'No Program*.cs source files were found.' }
$program = ($programPaths | ForEach-Object { [System.IO.File]::ReadAllText($_, $utf8) }) -join [Environment]::NewLine
$imports = [System.IO.File]::ReadAllText($importsPath, $utf8)

foreach ($required in @(
    '<HeadOutlet />',
    '<ToastWrapper Name="ComponentSafetyToasts" />',
    '<Routes></Routes>',
    '<InteractiveStartupMarker />',
    '<body data-enhance-nav="false">',
    'ssr: { disableDomPreservation: false }',
    '.then(() => window.localGptReady.markInteractive())'
)) {
    if (-not $app.Contains($required)) { Fail "App.razor is missing the reviewed render contract: $required" }
}
if ($app -match '<Routes\s+@rendermode' -or $app -match '<HeadOutlet\s+@rendermode') {
    Fail 'App.razor must not replace the reviewed page/island render modes with a single root render boundary.'
}
if (-not $program.Contains('AddInteractiveServerComponents()')) { Fail 'Program partials no longer register interactive server components.' }
if (-not $program.Contains('AddInteractiveServerRenderMode()')) { Fail 'Program partials no longer map the InteractiveServer render mode.' }
if (-not $program.Contains('AddSingleton<CircuitHandler, LocalGptCircuitDiagnosticsHandler>()')) { Fail 'Program partials no longer register circuit diagnostics.' }
if (-not $imports.Contains('@using static Microsoft.AspNetCore.Components.Web.RenderMode')) { Fail 'Components/_Imports.razor no longer imports RenderMode.' }

# Lifecycle/process separation: prerender and interactive renders use independent Chat
# component instances. Event subscriptions and preparation persistence must be owned
# by the attached interactive instance. Keep this check inside the existing PowerShell
# render-mode guard rather than creating a competing maintenance subsystem.
$chatSource = [System.IO.File]::ReadAllText((Join-Path $appRoot 'Components/Pages/Chat.razor.cs'), $utf8)
$chatLifecycle = [System.IO.File]::ReadAllText((Join-Path $appRoot 'Components/Pages/Chat.Lifecycle.razor.cs'), $utf8)
$chatDisposal = [System.IO.File]::ReadAllText((Join-Path $appRoot 'Components/Pages/Chat.LiveCouncil.razor.cs'), $utf8)
$notifications = @(
    'HumanCollaboration.Changed += OnHumanCollaborationChanged;',
    'CouncilLiveSessions.Changed += OnCouncilLiveSessionChanged;',
    'CouncilRunConfigurations.Changed += OnCouncilRunConfigurationChanged;'
)
foreach ($notification in $notifications) {
    if ($chatSource.Contains($notification)) { Fail "Chat.OnInitializedAsync must not subscribe to $notification during prerender." }
    if (-not $chatLifecycle.Contains($notification)) { Fail "Chat lacks its interactive notification attachment: $notification" }
}
foreach ($required in @(
    'if (firstRender)',
    'interactiveAttached = true;',
    'AttachInteractiveCouncilSubscriptions();',
    'private void AttachInteractiveCouncilSubscriptions()',
    'if (interactiveCouncilSubscriptionsAttached || isDisposed || !interactiveAttached)',
    'interactiveCouncilSubscriptionsAttached = true;'
)) {
    if (-not $chatLifecycle.Contains($required)) { Fail "Chat interactive lifecycle is missing: $required" }
}
foreach ($required in @(
    'if (interactiveAttached)',
    'if (initialStateReady)',
    'SavePreparationConfiguration();',
    'UpdateAsciiExperienceState();',
    'if (interactiveCouncilSubscriptionsAttached)',
    'HumanCollaboration.Changed -= OnHumanCollaborationChanged;',
    'CouncilLiveSessions.Changed -= OnCouncilLiveSessionChanged;',
    'CouncilRunConfigurations.Changed -= OnCouncilRunConfigurationChanged;'
)) {
    if (-not $chatDisposal.Contains($required)) { Fail "Chat interactive disposal contract is missing: $required" }
}
$umlDocPath = Join-Path $root 'docs/architecture/reactive-lifecycle-and-process-equivalence.md'
$architectureTocPath = Join-Path $root 'docs/architecture/toc.yml'
if (-not (Test-Path -LiteralPath $umlDocPath -PathType Leaf)) { Fail 'UML lifecycle architecture chapter is missing.' }
$umlDoc = [System.IO.File]::ReadAllText($umlDocPath, $utf8)
if (([regex]::Matches($umlDoc, '```mermaid')).Count -lt 4) { Fail 'UML lifecycle architecture chapter must retain its four Mermaid diagrams.' }
if (-not ([System.IO.File]::ReadAllText($architectureTocPath, $utf8)).Contains('reactive-lifecycle-and-process-equivalence.md')) {
    Fail 'DocFX architecture TOC must include the UML lifecycle chapter.'
}
Write-Host 'InteractiveServer Chat lifecycle/process ownership and UML documentation validated.'

Write-Host "InteractiveServer render-mode validation passed for $($expected.Count) explicit islands/pages and $($inheritedThemeChildren.Count) inherited theme children."
