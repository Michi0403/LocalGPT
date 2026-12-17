param(
    [string]$RepositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
)

$ErrorActionPreference = 'Stop'

$componentsRoot = Join-Path $RepositoryRoot 'src/LocalGPT/Components'
if (-not (Test-Path -LiteralPath $componentsRoot)) {
    throw "DevExpress Razor control guard could not find $componentsRoot"
}

# Reconnect controls must work while the InteractiveServer circuit is disconnected.
# Taco's DxButton opens a local file picker without transferring the weights to the server.
# Its worker-only prompt must also work offline without sending the question to InteractiveServer.
$allowed = @{
    'src/LocalGPT/Components/App.razor' = @(
        'data-localgpt-reconnect',
        'data-localgpt-reload'
    )
    'src/LocalGPT/Components/Shared/TacoCompanion.razor' = @(
        'data-taco-weights'
    )
    'src/LocalGPT/Components/Shared/TacoGent.razor' = @(
        'data-taco-prompt'
    )
}

$nativePatterns = @(
    @{ Regex = '<\s*button\b'; Replacement = 'DxButton' },
    @{ Regex = '<\s*textarea\b'; Replacement = 'DxMemo' },
    @{ Regex = '<\s*select\b'; Replacement = 'DxComboBox/DxListBox/DxTreeView' },
    @{ Regex = '<\s*datalist\b'; Replacement = 'DxComboBox/DxListBox' },
    @{ Regex = '<\s*option\b'; Replacement = 'DevExpress Data source item' },
    @{ Regex = '<\s*input\b'; Replacement = 'DxTextBox/DxCheckBox/DxSpinEdit/DxDateEdit/DxRangeSelector' },
    @{ Regex = '<\s*InputText\b'; Replacement = 'DxTextBox' },
    @{ Regex = '<\s*InputTextArea\b'; Replacement = 'DxMemo' },
    @{ Regex = '<\s*InputCheckbox\b'; Replacement = 'DxCheckBox' },
    @{ Regex = '<\s*InputNumber\b'; Replacement = 'DxSpinEdit' },
    @{ Regex = '<\s*InputDate\b'; Replacement = 'DxDateEdit' },
    @{ Regex = '<\s*InputSelect\b'; Replacement = 'DxComboBox/DxListBox' }
)

$violations = New-Object System.Collections.Generic.List[object]
$files = Get-ChildItem -LiteralPath $componentsRoot -Recurse -File -Filter '*.razor' | Sort-Object FullName
foreach ($file in $files) {
    $relative = ($file.FullName.Substring($RepositoryRoot.Length).TrimStart([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) -replace '\\', '/')
    $lineNumber = 0
    foreach ($line in [IO.File]::ReadLines($file.FullName)) {
        $lineNumber++
        foreach ($pattern in $nativePatterns) {
            $match = [regex]::Match($line, $pattern.Regex, [Text.RegularExpressions.RegexOptions]::IgnoreCase)
            if (-not $match.Success) { continue }

            $isAllowed = $false
            if ($allowed.ContainsKey($relative)) {
                foreach ($marker in $allowed[$relative]) {
                    if ($line.Contains($marker)) { $isAllowed = $true; break }
                }
            }
            if ($isAllowed) { continue }

            $violations.Add([pscustomobject]@{
                File = $relative
                Line = $lineNumber
                Column = $match.Index + 1
                Replacement = $pattern.Replacement
                Source = $line.Trim()
            })
        }
    }
}

if ($violations.Count -gt 0) {
    foreach ($violation in $violations) {
        # MSBuild/Visual Studio recognizes file(line,column): error CODE: message.
        Write-Output ("{0}({1},{2}): error LGDX0001: Native/legacy Razor interactive control is forbidden. Use {3}. Source: {4}" -f $violation.File, $violation.Line, $violation.Column, $violation.Replacement, $violation.Source)
        Write-Output "  Architectural choices: keep the DevExpress-first control model; bind a DevExpress component to typed state/handlers, or add a narrowly documented circuit-independent exception only when the control must operate while no InteractiveServer circuit exists. Do not replace maintained DevExpress controls with HTML as a parser/lifecycle workaround."
    }
    throw "DevExpress Blazor control validation failed with $($violations.Count) violation(s). Ordinary interactive Razor controls must use DevExpress Blazor components first."
}

$templateViolations = New-Object System.Collections.Generic.List[object]
foreach ($file in $files) {
    $relative = ($file.FullName.Substring($RepositoryRoot.Length).TrimStart([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) -replace '\\', '/')
    $content = [IO.File]::ReadAllText($file.FullName)
    foreach ($match in [regex]::Matches($content, '(?is)<DxGridLayoutItem\b[^>]*>(.*?)</DxGridLayoutItem\s*>')) {
        $body = $match.Groups[1].Value
        if ([regex]::IsMatch($body, '^\s*<Template(?:\s|>)', [Text.RegularExpressions.RegexOptions]::IgnoreCase)) { continue }

        $prefix = $content.Substring(0, $match.Index)
        $line = ([regex]::Matches($prefix, "`n").Count + 1)
        $source = ($match.Value -replace '\s+', ' ').Trim()
        if ($source.Length -gt 220) { $source = $source.Substring(0, 220) + '...' }
        $templateViolations.Add([pscustomobject]@{
            File = $relative
            Line = $line
            Source = $source
        })
    }
}

if ($templateViolations.Count -gt 0) {
    foreach ($violation in $templateViolations) {
        Write-Output ("{0}({1},1): error LGDX0002: DxGridLayoutItem content must be wrapped in its DevExpress <Template> child; implicit ChildContent fails at render time. Source: {2}" -f $violation.File, $violation.Line, $violation.Source)
        Write-Output "  Architectural choices: keep DxGridLayoutItem and place the existing content inside its explicit <Template>; if layout semantics differ, choose the matching DevExpress layout component. Do not flatten the layout to raw HTML to bypass the component contract."
    }
    throw "DevExpress Blazor template validation failed with $($templateViolations.Count) invalid DxGridLayoutItem template(s)."
}

Write-Output "DevExpress Blazor control validation passed: ordinary Razor controls use DevExpress components, DxGridLayoutItem content uses explicit Template children, and native controls are limited to documented circuit-independent actions."
