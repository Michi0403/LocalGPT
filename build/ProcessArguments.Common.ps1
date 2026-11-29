function ConvertTo-PortableFileUri {
    param([Parameter(Mandatory)][string]$Path)

    $fullPath = [IO.Path]::GetFullPath($Path)
    return ([Uri]::new($fullPath, [UriKind]::Absolute)).AbsoluteUri
}

function ConvertTo-PortableProcessArgument {
    param([AllowEmptyString()][string]$Argument)

    if ($null -eq $Argument -or $Argument.Length -eq 0) { return '""' }
    if ($Argument -notmatch '[\s"]') { return $Argument }

    # Windows PowerShell 5.1 runs on .NET Framework, where ProcessStartInfo.ArgumentList
    # does not exist. Quote arguments with the standard Windows command-line escaping
    # rules for that fallback. Modern pwsh uses ArgumentList through reflection below.
    $builder = New-Object Text.StringBuilder
    [void]$builder.Append([char]34)
    $backslashes = 0
    foreach ($character in $Argument.ToCharArray()) {
        if ($character -eq [char]92) {
            $backslashes++
            continue
        }
        if ($character -eq [char]34) {
            if ($backslashes -gt 0) { [void]$builder.Append([char]92, ($backslashes * 2)) }
            [void]$builder.Append([char]92)
            [void]$builder.Append([char]34)
            $backslashes = 0
            continue
        }
        if ($backslashes -gt 0) {
            [void]$builder.Append([char]92, $backslashes)
            $backslashes = 0
        }
        [void]$builder.Append($character)
    }
    if ($backslashes -gt 0) { [void]$builder.Append([char]92, ($backslashes * 2)) }
    [void]$builder.Append([char]34)
    return $builder.ToString()
}

function Set-PortableProcessArguments {
    param(
        [Parameter(Mandatory)][Diagnostics.ProcessStartInfo]$StartInfo,
        [Parameter(Mandatory)][object[]]$Arguments
    )

    $argumentListProperty = $StartInfo.GetType().GetProperty('ArgumentList')
    if ($null -ne $argumentListProperty) {
        $argumentList = $argumentListProperty.GetValue($StartInfo, $null)
        foreach ($argument in $Arguments) { [void]$argumentList.Add([string]$argument) }
        return
    }

    $quoted = @($Arguments | ForEach-Object { ConvertTo-PortableProcessArgument -Argument ([string]$_) })
    $StartInfo.Arguments = $quoted -join ' '
}
