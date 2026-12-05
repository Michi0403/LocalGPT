[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Python,
    [Parameter(Mandatory)][string] $Trainer,
    [Parameter(Mandatory)][string] $Configuration,
    [Parameter(Mandatory)][string] $OutputRoot,
    [ValidateSet('before-training', 'during-training')][string] $Mode = 'during-training'
)
$ErrorActionPreference = 'Stop'
$trainerPath = (Resolve-Path -LiteralPath $Trainer).Path
$settings = Get-Content -Raw -LiteralPath $Configuration | ConvertFrom-Json -AsHashtable
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null
$root = (Resolve-Path -LiteralPath $OutputRoot).Path
$stage = Join-Path $root ($Mode + '-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
$settings['output_dir'] = Join-Path $stage 'training'
$settings['cancel_file'] = Join-Path $stage 'cancel.flag'
$settings['save_steps'] = $settings['max_steps']
$settings['logging_steps'] = 1
$settings['isolated_worker_exit'] = $true
$settings['async_weight_loading'] = $false
$configPath = Join-Path $stage 'config.json'
$stdout = Join-Path $stage 'events.jsonl'
$stderr = Join-Path $stage 'stderr.log'
$settings | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $configPath -Encoding utf8
$env:HF_HUB_OFFLINE = '1'
$env:TRANSFORMERS_OFFLINE = '1'
$startedTraining = $false
if ($Mode -eq 'before-training') { New-Item -ItemType File -Path $settings['cancel_file'] | Out-Null }
$runner = Start-Process -FilePath $Python -ArgumentList @('-X', 'faulthandler', ('"{0}"' -f $trainerPath), 'train', ('"{0}"' -f $configPath)) `
    -RedirectStandardOutput $stdout -RedirectStandardError $stderr -WindowStyle Hidden -PassThru
try {
    if ($Mode -eq 'during-training') {
        $wait = [Diagnostics.Stopwatch]::StartNew()
        while (!$runner.HasExited -and $wait.Elapsed.TotalSeconds -lt 180) {
            if (Select-String -LiteralPath $stdout -SimpleMatch '"event": "progress"' -Quiet) {
                $startedTraining = $true
                New-Item -ItemType File -Path $settings['cancel_file'] | Out-Null
                break
            }
            Start-Sleep -Milliseconds 250
        }
        if (!$startedTraining) { throw "The trainer did not reach an optimizer step. See $stderr" }
    }
    if (!$runner.WaitForExit(60000)) { throw "The trainer did not exit after cancellation. See $stderr" }
    $events = Get-Content -LiteralPath $stdout | ForEach-Object { $_ | ConvertFrom-Json }
    $receipt = [ordered]@{
        mode = $Mode
        exit = $runner.ExitCode
        reachedOptimizerStep = $startedTraining
        cancelledEvents = @($events | Where-Object event -eq 'cancelled').Count
        resultEvents = @($events | Where-Object event -eq 'result').Count
        adapterWritten = Test-Path -LiteralPath (Join-Path $settings['output_dir'] 'adapter')
    }
    $receipt | ConvertTo-Json | Tee-Object -FilePath (Join-Path $stage 'receipt.json')
    if ($receipt.exit -ne 3 -or $receipt.cancelledEvents -ne 1 -or $receipt.resultEvents -or $receipt.adapterWritten) {
        throw "The trainer violated its cancellation contract. See $stage"
    }
}
finally {
    if (!$runner.HasExited) { Stop-Process -InputObject $runner }
}
