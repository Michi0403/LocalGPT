[CmdletBinding()]
param([string]$RepositoryRoot = (Split-Path -Parent $PSScriptRoot), [switch]$IteratorsOnly)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $RepositoryRoot).ProviderPath.TrimEnd([char[]]'\/')

# Use the parser already hosted by PowerShell. Windows PowerShell can use the
# desktop Roslyn compiler shipped with Visual Studio or delegate to pwsh.
if (-not ('Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree' -as [type])) {
    if ($PSVersionTable.PSEdition -eq 'Desktop') {
        $core = Get-Command pwsh.exe -ErrorAction SilentlyContinue
        if ($core) {
            $arguments = @('-NoProfile','-NonInteractive','-File',$PSCommandPath,'-RepositoryRoot',$root)
            if ($IteratorsOnly) { $arguments += '-IteratorsOnly' }
            & $core.Source @arguments
            if ($LASTEXITCODE -ne 0) { throw 'Service and component diagnostics failed in PowerShell Core.' }
            return
        }
        $locator = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
        if (!(Test-Path -LiteralPath $locator)) { throw 'Install the Visual Studio C# build tools or current PowerShell for Roslyn checks.' }
        $locations = @(& $locator -latest -products '*' -find 'MSBuild\Current\Bin\Roslyn\Microsoft.CodeAnalysis.CSharp.dll')
        if (!$locations.Count) { throw 'The Visual Studio C# compiler was not found. Install the C# build tools or current PowerShell.' }
        $compiler = Split-Path -Parent $locations[0]
    }
    else {
        $sdk = (& dotnet --version)
        $paths = @(& dotnet --list-sdks | Where-Object { $_.StartsWith("$sdk [") })
        if (!$paths.Count) { throw 'Install the repository .NET SDK for C# analysis.' }
        $compiler = Join-Path ($paths[0].Split('[')[1].TrimEnd(']')) "$sdk/Roslyn/bincore"
    }
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) {
        [void][Reflection.Assembly]::LoadFrom((Join-Path $compiler $assembly))
    }
}


function Get-MethodBoundary($method) {
    $iterator=$false
    $yields=[Collections.Generic.List[object]]::new()
    if ($method.ToString() -match '\byield\s+(return|break)\b') {
        foreach ($node in $method.DescendantNodes()) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.YieldStatementSyntax] -and (Test-OwnedOperation $node)) { $iterator=$true; $yields.Add($node) }
        }
    }
    if (!$method.Body) { return 'missing' }
    foreach ($statement in $method.Body.Statements) {
        if ($statement -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax]) { continue }
        if ($iterator) {
            if (!$statement.Finally -or $statement.Catches.Count) { continue }
            $inside=$true
            foreach ($yield in $yields) { if (!$statement.Block.Span.Contains($yield.Span)) { $inside=$false } }
            if ($inside -and (Test-LogCall $statement.Finally)) { return 'iterator' }
        }
        elseif ($statement.Catches.Count) {
            foreach ($handler in $statement.Catches) {
                if (Test-LogCall $handler.Block) { return 'catch' }
            }
        }
    }
    if ($iterator) { return 'missingIterator' }
    return 'missing'
}
function Test-OwnedOperation($node) {
    foreach ($parent in $node.Ancestors()) {
        if ($parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { return $true }
        if ($parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.AnonymousFunctionExpressionSyntax] -or
            $parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalFunctionStatementSyntax]) { return $false }
    }
    return $false
}
function Test-LogCall($block) {
    foreach ($call in $block.DescendantNodes()) {
        if ($call -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            ($call.Expression.ToString() -match '\.Log(Trace|Debug|Information|Warning|Error|Critical)?$' -or
             (($sink -or $proxy -or $validationModel) -and $call.Expression.ToString() -match '\bTrace\.Trace(Error|Warning|Information)$') -or
             ($plugin -and $call.Expression.ToString() -match '\.TraceEvent$') -or
             ($proxy -and $call.Expression.ToString() -match '^Log(Failure|Cancellation|Completed)$')) -and
            (Test-OwnedOperation $call)) { return $true }
    }
    return $false
}



# In-memory contracts only. No database, file fixtures or application launch.
function Assert-BoundaryDetection {
    $sink = $false
    $plugin = $false
    $proxy = $false
    $validationModel = $false
    $cases = [ordered]@{
        'void A() { try { Work(); } catch { log.LogError("A"); throw; } }' = 'catch'
        'void B() => Work();' = 'missing'
        'void C() { try { Work(); } catch { /* log.LogError(); */ throw; } }' = 'missing'
        'void D() { void Inner() { try { Work(); } catch { log.LogError("D"); } } Inner(); }' = 'missing'
        'void E() { try { Work(); } catch { Action a = () => log.LogError("E"); throw; } }' = 'missing'
        'IEnumerable<int> F() { try { yield return 1; } finally { log.LogTrace("F"); } }' = 'iterator'
        'IEnumerable<int> G() { yield return 1; try { yield break; } finally { log.LogTrace("G"); } }' = 'missingIterator'
        'IEnumerable<int> H() { try { yield return 1; } finally { Dispose(); } }' = 'missingIterator'
        'void I() { try { throw new Exception(); } catch { var s = "log.LogError()"; } }' = 'missing'
    }
    foreach ($case in $cases.Keys) {
        $member = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($case)
        if ((Get-MethodBoundary $member) -ne $cases[$case]) { throw "Unexpected method diagnostic for $case" }
    }
}
Assert-BoundaryDetection


$classes=@{}
$parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::Preview)
$source=Join-Path $root 'src'
foreach($file in Get-ChildItem -LiteralPath $source -Recurse -Filter *.cs -File) {
    $path=$file.FullName
    $rel=$path.Substring($root.Length+1).Replace('\','/')
    if ($rel -match '/(bin|obj|Migrations|wwwroot|node_modules)/|\.(Designer|g|generated)\.cs$') { continue }
    $text=[IO.File]::ReadAllText($path)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$parse)
    $todo=[Collections.Generic.Queue[object]]::new()
    foreach ($item in $tree.GetRoot().Members) { $todo.Enqueue($item) }
    while ($todo.Count -gt 0) {
        $type=$todo.Dequeue()
        if ($type -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax]) {
            foreach ($item in $type.Members) { $todo.Enqueue($item) }
            continue
        }
        if ($type -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -or $type -is [Microsoft.CodeAnalysis.CSharp.Syntax.InterfaceDeclarationSyntax]) { continue }
        foreach ($child in $type.Members) {
            if ($child -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $todo.Enqueue($child) }
        }
        $ns=(@($type.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax] } | ForEach-Object {$_.Name.ToString()}) -join '.')
        $name=$type.Identifier.ValueText
        $bases=[string]$type.BaseList
        $container=(@($type.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] } | ForEach-Object {$_.Identifier.Text}) -join '.')
        $key="$ns.$container.$name"+[string]$type.TypeParameterList
        $operational=(!$container -and ($rel -match '/(Services|Controllers?|Hubs|HostedServices|Mcp|Runtime|Security|Diagnostics)/' -or $ns -match '\.(Services|Controllers?|HostedServices|Hubs)(\.|$)')) -or $name -cmatch '(Service|Controller|Hub|HostedService|Middleware|ActionFilter)$' -or $bases -match '\b(BackgroundService|IHostedService|ControllerBase|Controller|IAsyncActionFilter|IActionFilter|IMiddleware|IHubFilter|IEndpointFilter|Hub|I\w+Service|I\w*(?:Function|Organic|Request|Command|Tool|Message)Handler)\b'
        $operational=$operational -or (!$container -and $name -in @('CouncilExchange','PublicTraining','GalleryExample'))
        $component=!$container -and $rel -match '/Components/.*\.razor\.cs$'
        if (!$classes.ContainsKey($key)) {
            $classes[$key]=[pscustomobject]@{Name=$name;Role=$false;Component=$false;Parts=[Collections.Generic.List[object]]::new();Methods=[Collections.Generic.List[object]]::new();Ctors=[Collections.Generic.List[object]]::new();Log='';Factory='';Injected=$false;Base=''}
        }
        $row=$classes[$key]
        $row.Parts.Add([PSCustomObject]@{Path=$path;Rel=$rel;Type=$type})
        if ($operational -and ($type -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or $name -match '(Service|Controller|Hub)$' -or $bases -match '\bI\w+Service\b') -and $type.Modifiers.ToString() -notmatch '\bstatic\b') { $row.Role=$true }
        if ($component) { $row.Component=$true }
        if ($bases) { $row.Base=$bases }
        foreach ($member in $type.Members) {
            if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and ($member.Body -or $member.ExpressionBody)) {
                $row.Methods.Add([PSCustomObject]@{Path=$path;Rel=$rel;Method=$member})
            }
            if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax]) {
                $row.Ctors.Add([PSCustomObject]@{Path=$path;Ctor=$member})
            }
            if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
                $decl=$member.ToString()
                if ($decl -match '\bILogger(Factory)?(?:<[^>]+>)?\??\s+(\w+)') {
                    if ($Matches.ContainsKey(1)) { $row.Factory=$Matches[2] } else { $row.Log=$Matches[2] }
                    if ($decl -match '\bInject(Attribute)?\b') { $row.Injected=$true }
                }
            }
        }
        foreach ($member in @($type) + @($type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] })) {
            if (!$member.ParameterList) { continue }
            foreach ($param in $member.ParameterList.Parameters) {
                if ($rel -eq 'src/LocalGPT.FileReviewPlugin.cs' -and [string]$param.Type -eq 'TraceSource') {
                    $row.Injected=$true
                    $row.Log=$param.Identifier.ValueText
                }
                if (!$param.Default -and [string]$param.Type -match '(^|\.)ILogger(Factory)?(<.+>)?\??$') {
                    $row.Injected=$true
                    if ($member -eq $type) {
                        if ($Matches.ContainsKey(2)) { $row.Factory=$param.Identifier.ValueText }
                        elseif (!$row.Log) { $row.Log=$param.Identifier.ValueText }
                    }
                }
            }
        }
    }
}
foreach($file in Get-ChildItem -LiteralPath $source -Recurse -Filter *.razor -File) {
    $path=$file.FullName
    $rel=$path.Substring($root.Length+1).Replace('\','/')
    if ($rel -match '/(bin|obj|Migrations|wwwroot|node_modules)/') { continue }
    $text=[IO.File]::ReadAllText($path)
    foreach ($match in [regex]::Matches($text,'(?m)^[ \t]*@(?:code|functions)\s*(?=\{)')) {
        $offset=$match.Index+$match.Length
        $padding=[Math]::Max(0,7-$offset)
        $code=(' ' * ($offset+$padding-7)) + 'class T' + $text.Substring($offset)
        # Inline RenderFragment templates are Razor expressions, not C#. Keep character offsets stable.
        $code=[regex]::Replace($code,'(?s)@\s*<(\w+)\b.*?</\1>\s*(?=;)',[Text.RegularExpressions.MatchEvaluator]{param($fragment) 'null'.PadRight($fragment.Length)})
        $type=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$parse).GetRoot().Members[0]
        $name=$file.BaseName
        $key="$rel.$offset"
        $row=[pscustomobject]@{Name=$name;Role=$false;Component=$true;Parts=[Collections.Generic.List[object]]::new();Methods=[Collections.Generic.List[object]]::new();Ctors=@();Log='';Factory='';Injected=$false;Base=''}
        $classes[$key]=$row
        $row.Parts.Add([PSCustomObject]@{Path=$path;Rel=$rel;Type=$type})
        foreach ($member in $type.Members) {
            if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and ($member.Body -or $member.ExpressionBody)) {
                $row.Methods.Add([PSCustomObject]@{Path=$path;Rel=$rel;Method=$member;Padding=$padding})
            }
        }
    }
}

$issues = [Collections.Generic.List[string]]::new()
$operations = 0
$iterators = 0
$roles = 0
$components = 0
foreach ($row in $classes.Values) {
    if (!$row.Methods.Count) { continue }
    $first = $row.Parts[0]
    $name = $row.Name
    $location = "$($first.Rel):$($first.Type.GetLocation().GetLineSpan().StartLinePosition.Line + 1)"
    # The logging infrastructure cannot inject its own output provider.
    $sink = $first.Rel -match '/Services/Logging/FileLogger(Provider|SharedSink)?\.cs$' -and
        $name -in @('FileLogger','FileLoggerProvider','FileLoggerSharedSink')
    $validationModel = !$row.Role -and !$row.Component -and $row.Base -match '\bIValidatableObject\b'
    $plugin = $first.Rel -eq 'src/LocalGPT.FileReviewPlugin.cs'
    $proxy = $row.Base -match '\bDispatchProxy\b' -and $row.Log -and
        $first.Type.ToString() -match '\bInitialize\([^)]*\bILoggerFactory\b' -and
        $first.Type.ToString() -match '\blogger\s*=\s*\w+\.CreateLogger\('
    if ($row.Role) {
        $roles++
        if (!$IteratorsOnly -and !$sink -and !$proxy) {
            foreach ($part in $row.Parts) {
                if ($part.Rel -match '/Services/' -and [IO.File]::ReadAllText($part.Path) -match '(?m)^\s*using\s+(?:LocalGPT|PublisherStudio)(?:\.Web)?\.(Controllers?|Components|Hubs|HostedServices)\b') {
                    $issues.Add("$($part.Rel):1 $name must not import a presentation or host layer into a reusable service.")
                }
            }
        }
        if (!$IteratorsOnly -and !$sink -and !$proxy -and (!$row.Injected -or (!$row.Log -and !$row.Factory))) {
            $issues.Add("$location $name needs an injected ILogger<T> or ILoggerFactory retained by the service.")
        }
    }
    foreach ($part in $row.Methods) {
        $m = $part.Method
        $checkMethods = !$IteratorsOnly -and ($row.Role -or $row.Component)
        if (!$checkMethods -and ($part.Rel -notmatch '^src/(LocalGPT|PublisherStudio.Web)/' -or
                $m.ToString() -notmatch '\byield\s+(return|break)\b')) { continue }
        $line = $m.GetLocation().GetLineSpan().StartLinePosition.Line + 1
        if ($part.Rel.EndsWith('.razor')) {
            $line = [IO.File]::ReadAllText($part.Path).Substring(0,($m.SpanStart-$part.Padding)).Split([char]10).Length
        }
        $id = "$($part.Rel):$line $name.$($m.Identifier.ValueText)"
        $boundary = Get-MethodBoundary $m
        if ($boundary -in @('iterator','missingIterator')) {
            $iterators++
            if ($boundary -ne 'iterator') { $issues.Add("$id must own a logged try/finally around yield. Keep catches outside the yielding block.") }
            continue
        }
        if (!$checkMethods) { continue }
        if ($m.ReturnType.ToString() -eq 'void' -and $m.Modifiers.ToString() -match '\basync\b') {
            $issues.Add("$id must return an awaitable task or use the supervised event adapter.")
        }
        if ($row.Component) { $components++ } else { $operations++ }
        if ($boundary -ne 'catch') {
            $issues.Add("$id requires a method-local try/catch and a diagnostic in the catch. Preserve cancellation and propagate unexpected failures.")
        }
    }
}
if (!$roles -or (!$IteratorsOnly -and !$operations)) { throw "No operational service inventory found in $source. Check the source root and parser." }
if ($issues.Count) {
    $issues | Sort-Object -Unique | Select-Object -First 100 | ForEach-Object { Write-Host $_ }
    throw "Maintenance check failed with $($issues.Count) finding(s)."
}
if ($IteratorsOnly) { Write-Host "Verified $iterators iterators with logged cleanup." }
else { Write-Host "Checked $roles operational types, $operations service and boundary methods, $components component methods and $iterators iterators." }
