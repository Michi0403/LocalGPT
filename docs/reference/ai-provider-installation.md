# AI provider installation profiles

This LocalGPT knowledge article contains **user-maintainable bootstrap profiles** for local AI runtimes. LocalGPT never runs an installation command automatically. Detection/listing is read-only; installation, starting a runtime, and downloading a model require fresh human confirmation through the normal DXFunction/action path.

The command profiles are data, not application policy. A user may update or replace them in the Knowledge Database when provider commands change. Profiles may define a separate `updateCommand`; older customized profiles remain compatible because LocalGPT falls back to their reviewed install command when no update command exists.

## Guided Ollama setup in `/install`

The interactive setup assistant keeps the individual Detect, Install, Update, Start/Stop/Restart, and Register actions, and also offers one explicit **Set up Ollama** action for the common first-run path. That click is the user's confirmation for the bounded sequence: install only when Ollama is missing, resolve the executable again, start it only when it is stopped, then register the maintained loopback endpoint in LocalGPT. Completed steps are not rolled back when a later step needs attention, so retrying is additive rather than destructive.

On macOS, LocalGPT checks the native application bundle, Homebrew locations, common local paths, and `PATH`. If the maintained installer completes but the executable is still not discoverable, the assistant stops instead of pretending setup succeeded. Open the Ollama application/provider source once when macOS requires that first launch, then run the guided action again; LocalGPT will continue from the detected state.

When an Ollama model pull explicitly reports that the installed runtime is too old for that model, LocalGPT does not silently reuse the model-install approval to mutate the runtime. The setup assistant exposes a separate **Update Ollama** action. If Ollama was running, LocalGPT stops it before the reviewed update command, re-detects the executable, and starts it again after a successful update; a runtime that was already stopped stays stopped. Older user-maintained profiles without `updateCommand` continue to use their reviewed install command as the update fallback.

The shared ASCII command console keeps provider progress useful without reproducing terminal control noise. ANSI/OSC cursor and spinner rewrites remain filtered, while bounded numeric percentage snapshots such as `42%` are retained and rendered at a coalesced rate so long model downloads remain visibly alive without flooding the InteractiveServer circuit.

Model downloads remain separate explicit actions. Hardware-fit recommendations that already have a conservative provider mapping can be installed directly. Unmapped CanIRun.ai recommendations can explicitly query the selected provider's official catalog; LocalGPT only enables installation after one unique conservative provider identity match and leaves ambiguous results review-only.

LocalGPT 4.3.2 treats the explicit Ollama catalog search as a live provider-owned lookup rather than a static alias browser. It parses both official `/library/<model>` results and Ollama community `owner/model` results, expands each returned family through its provider-owned `/tags` page, and retains a bounded set of concrete pull identifiers. The maintained offline aliases are still merged additively so long-lived databases receive newer built-in defaults such as Gemma 4 even before a web lookup, but the online Ollama catalog is authoritative for newly published and community models. When CanIRun.ai evidence has been loaded, exact provider-model matches in the live catalog are annotated with the attributed grade, score, compatibility status, quantization, and memory evidence; models absent from CanIRun.ai remain installable provider results but are not presented as hardware-proven.

The CanIRun.ai comparison path uses a separate compatibility-catalog bound from the compact recommendation-result bound. This prevents an older persisted `CanIRunMaximumRecommendations` value (for example five best picks) from silently truncating the explicit full-catalog hardware comparison in upgraded installations.

## Provider runtime, model storage, and cleanup workbench

LocalGPT 4.3.2 extends the selected local-provider setup card with a DevExpress runtime-management workbench. The workbench keeps provider-native lifecycle behavior explicit: **Unload** releases memory without deleting the download, while **Remove permanently** remains a separately confirmed destructive action. Ollama storage evidence is grouped by actual drive/mount and store path: each volume reports free/total capacity and physical blob bytes, while each model row reports a logical size that may overlap when blobs are shared. Direct symbolic-link store targets are resolved before volume attribution so a linked default store is not presented as a second physical copy.

For **Ollama**, LocalGPT can persist a model directory for LocalGPT-started CLI instances, including an external macOS volume selected through the host-path explorer. The saved directory is supplied through `OLLAMA_MODELS`; LocalGPT never silently moves existing blobs or manifests. Stop Ollama and deliberately relocate any existing store before deleting the old copy. The same workbench exposes `OLLAMA_HOST`, `OLLAMA_CONTEXT_LENGTH`, `OLLAMA_KEEP_ALIVE`, `OLLAMA_MAX_LOADED_MODELS`, `OLLAMA_NUM_PARALLEL`, `OLLAMA_MAX_QUEUE`, and local-only `OLLAMA_NO_CLOUD` behavior. Bind choices are intentionally limited to loopback (`127.0.0.1`) or all IPv4 interfaces (`0.0.0.0`) so arbitrary remote hosts remain separate provider profiles. Permanent removal first uses Ollama's documented delete API. If LocalGPT verifies that the configured Ollama port is offline, it can fall back to the explicitly saved local store: it removes only an exact matching manifest and deletes SHA blob files only when every retained manifest was read successfully and proves those blobs unreferenced. If that proof is incomplete, blob cleanup is skipped. Multiple detected stores are never treated as interchangeable backups.

For **LM Studio**, LocalGPT uses the documented `lms` CLI in direct-process mode: `lms ls --json --detailed`, `lms ps --json`, `lms load`, `lms unload`, and `lms server`. The workbench exposes context length, GPU offload, idle TTL, bind address, port, CORS, and memory estimation before loading. LM Studio's current documented CLI reflects the models directory selected in **LM Studio → My Models** but does not expose a supported downloaded-model delete command or model-directory setter, so LocalGPT does not reverse-engineer those files. Permanent LM Studio cleanup and storage relocation remain in **My Models**; LocalGPT provides inventory, estimate, load/unload, and server controls around that supported boundary. Authentication remains in the existing OpenAI-compatible provider API-key field and LM Studio Developer settings rather than being duplicated into the runtime panel.

Changing a LocalGPT-managed Ollama or LM Studio port synchronizes the corresponding local provider endpoint so chat does not continue targeting the old loopback port. LAN exposure is opt-in and accompanied by a warning; use provider authentication and host firewall/network controls before exposing a local model server outside a trusted machine/network.

**Install** displays each Ollama listener's address and process ID, the saved model folder, and the folder LocalGPT could verify on the running server. If there are conflicting listeners, choose **Review stop** for the process you want to stop and confirm its identity. If a desktop wrapper or operating-system service respawns the listener, quit the wrapper or stop it through its service manager before retrying. To apply a newly selected folder, connect its volume and choose **Save & restart Ollama**. Guided downloads require a verified local store and check that the model appears in that store after the pull.

For LM Studio, use the **My Models** link in Install to find its model folder control. Refresh in LocalGPT after changing the folder. The workbench displays the server port reported by LM Studio and flags a mismatch with the selected provider endpoint.

## Ollama — Windows

Source/credit: [Ollama download documentation](https://ollama.com/download/windows).

On Windows, the guided Ollama install/update path intentionally downloads the official `OllamaSetup.exe` directly with a streaming `HttpClient` transfer, a 4 MiB buffer, and bounded integer percentage output before launching the vendor installer with `/SILENT`. This mirrors the fast HTTP pattern already used by `LocalGPTInstallerConsole` and avoids delegating the large-file transfer to the vendor PowerShell script path that was slow in the reported runtime test. The public vendor URL remains `https://ollama.com/download/OllamaSetup.exe`; redirects stay vendor-controlled. Manual users can still use Ollama's documented `irm https://ollama.com/install.ps1 | iex` command.

```localgpt-provider-profile
{
  "key": "ollama-windows",
  "displayName": "Ollama",
  "providerKind": "Ollama",
  "platform": "windows",
  "shell": "PowerShell",
  "endpoint": "http://127.0.0.1:11434",
  "sourceUrl": "https://ollama.com/download/windows",
  "modelCatalogUrl": "https://ollama.com/search",
  "detectCommand": "ollama --version",
  "installCommand": "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; $url='https://ollama.com/download/OllamaSetup.exe'; $target=Join-Path ([IO.Path]::GetTempPath()) ('OllamaSetup-'+[Guid]::NewGuid().ToString('N')+'.exe'); $handler=$null; $client=$null; $request=$null; $response=$null; $input=$null; $output=$null; try { Write-Output '>>> Downloading Ollama for Windows with LocalGPT fast HTTP...'; $handler=[Net.Http.HttpClientHandler]::new(); $handler.AllowAutoRedirect=$true; $client=[Net.Http.HttpClient]::new($handler); $client.Timeout=[TimeSpan]::FromMinutes(30); $client.DefaultRequestHeaders.UserAgent.ParseAdd('LocalGPT/4.6.1'); $request=[Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Get,$url); $response=$client.SendAsync($request,[Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult(); $response.EnsureSuccessStatusCode(); [long]$total=0; if ($null -ne $response.Content.Headers.ContentLength) { $total=[long]$response.Content.Headers.ContentLength }; $input=$response.Content.ReadAsStreamAsync().GetAwaiter().GetResult(); $output=[IO.FileStream]::new($target,[IO.FileMode]::Create,[IO.FileAccess]::Write,[IO.FileShare]::None,4194304,[IO.FileOptions]::SequentialScan); $buffer=[byte[]]::new(4194304); [long]$downloaded=0; [int]$lastPercent=-1; while (($read=$input.Read($buffer,0,$buffer.Length)) -gt 0) { $output.Write($buffer,0,$read); $downloaded += $read; if ($total -gt 0) { $percent=[Math]::Min(100,[int][Math]::Floor(($downloaded*100.0)/$total)); if ($percent -ne $lastPercent) { Write-Output ('>>> Ollama download {0}%' -f $percent); $lastPercent=$percent } } }; $output.Flush(); if ($total -gt 0 -and $downloaded -ne $total) { throw ('Incomplete Ollama download: {0} of {1} bytes.' -f $downloaded,$total) }; Write-Output ('>>> Ollama download complete: {0:N0} bytes' -f $downloaded); $output.Dispose(); $output=$null; $input.Dispose(); $input=$null; $response.Dispose(); $response=$null; $request.Dispose(); $request=$null; $client.Dispose(); $client=$null; $handler.Dispose(); $handler=$null; Write-Output '>>> Installing Ollama...'; $installer=Start-Process -FilePath $target -ArgumentList '/SILENT' -Wait -PassThru; if ($installer.ExitCode -ne 0) { throw ('Ollama installer exited with code {0}.' -f $installer.ExitCode) }; Write-Output '>>> Ollama installation/update completed.' } finally { if ($output) { $output.Dispose() }; if ($input) { $input.Dispose() }; if ($response) { $response.Dispose() }; if ($request) { $request.Dispose() }; if ($client) { $client.Dispose() }; if ($handler) { $handler.Dispose() }; if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue } }",
  "updateCommand": "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; $url='https://ollama.com/download/OllamaSetup.exe'; $target=Join-Path ([IO.Path]::GetTempPath()) ('OllamaSetup-'+[Guid]::NewGuid().ToString('N')+'.exe'); $handler=$null; $client=$null; $request=$null; $response=$null; $input=$null; $output=$null; try { Write-Output '>>> Downloading Ollama for Windows with LocalGPT fast HTTP...'; $handler=[Net.Http.HttpClientHandler]::new(); $handler.AllowAutoRedirect=$true; $client=[Net.Http.HttpClient]::new($handler); $client.Timeout=[TimeSpan]::FromMinutes(30); $client.DefaultRequestHeaders.UserAgent.ParseAdd('LocalGPT/4.6.1'); $request=[Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Get,$url); $response=$client.SendAsync($request,[Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult(); $response.EnsureSuccessStatusCode(); [long]$total=0; if ($null -ne $response.Content.Headers.ContentLength) { $total=[long]$response.Content.Headers.ContentLength }; $input=$response.Content.ReadAsStreamAsync().GetAwaiter().GetResult(); $output=[IO.FileStream]::new($target,[IO.FileMode]::Create,[IO.FileAccess]::Write,[IO.FileShare]::None,4194304,[IO.FileOptions]::SequentialScan); $buffer=[byte[]]::new(4194304); [long]$downloaded=0; [int]$lastPercent=-1; while (($read=$input.Read($buffer,0,$buffer.Length)) -gt 0) { $output.Write($buffer,0,$read); $downloaded += $read; if ($total -gt 0) { $percent=[Math]::Min(100,[int][Math]::Floor(($downloaded*100.0)/$total)); if ($percent -ne $lastPercent) { Write-Output ('>>> Ollama download {0}%' -f $percent); $lastPercent=$percent } } }; $output.Flush(); if ($total -gt 0 -and $downloaded -ne $total) { throw ('Incomplete Ollama download: {0} of {1} bytes.' -f $downloaded,$total) }; Write-Output ('>>> Ollama download complete: {0:N0} bytes' -f $downloaded); $output.Dispose(); $output=$null; $input.Dispose(); $input=$null; $response.Dispose(); $response=$null; $request.Dispose(); $request=$null; $client.Dispose(); $client=$null; $handler.Dispose(); $handler=$null; Write-Output '>>> Installing Ollama...'; $installer=Start-Process -FilePath $target -ArgumentList '/SILENT' -Wait -PassThru; if ($installer.ExitCode -ne 0) { throw ('Ollama installer exited with code {0}.' -f $installer.ExitCode) }; Write-Output '>>> Ollama installation/update completed.' } finally { if ($output) { $output.Dispose() }; if ($input) { $input.Dispose() }; if ($response) { $response.Dispose() }; if ($request) { $request.Dispose() }; if ($client) { $client.Dispose() }; if ($handler) { $handler.Dispose() }; if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue } }",
  "startCommand": "ollama serve",
  "listModelsCommand": "ollama list",
  "installModelCommandTemplate": "ollama pull {{model}}",
  "modelAliases": {
    "gemma3-270m": "gemma3:270m",
    "qwen2.5-coder-0.5b": "qwen2.5-coder:0.5b",
    "qwen2.5-0.5b": "qwen2.5:0.5b",
    "qwen3-0.6b": "qwen3:0.6b",
    "qwen3.5-0.8b": "qwen3.5:0.8b",
    "gemma3-1b": "gemma3:1b",
    "llama3.2-1b": "llama3.2:1b",
    "llama-guard3-1b": "llama-guard3:1b",
    "tinyllama-1.1b": "tinyllama:1.1b",
    "deepseek-r1-1.5b": "deepseek-r1:1.5b",
    "qwen2.5-1.5b": "qwen2.5:1.5b",
    "qwen2.5-coder-1.5b": "qwen2.5-coder:1.5b",
    "qwen3-1.7b": "qwen3:1.7b",
    "codegemma-2b": "codegemma:2b",
    "gemma2-2b": "gemma2:2b",
    "gemma3n-e2b": "gemma3n:e2b",
    "gemma4-e2b": "gemma4:e2b",
    "qwen3-vl-2b": "qwen3-vl:2b",
    "qwen3.5-2b": "qwen3.5:2b",
    "llama3.2-3b": "llama3.2:3b",
    "qwen2.5-3b": "qwen2.5:3b",
    "qwen2.5-coder-3b": "qwen2.5-coder:3b",
    "phi3-3.8b": "phi3:3.8b",
    "gemma3-4b": "gemma3:4b",
    "gemma3n-e4b": "gemma3n:e4b",
    "gemma4-e4b": "gemma4:e4b",
    "qwen3-4b": "qwen3:4b",
    "qwen3-vl-4b": "qwen3-vl:4b",
    "qwen3.5-4b": "qwen3.5:4b",
    "deepseek-coder-6.7b": "deepseek-coder:6.7b",
    "codegemma-7b": "codegemma:7b",
    "deepseek-r1-7b": "deepseek-r1:7b",
    "llama2-7b": "llama2:7b",
    "llama2-uncensored-7b": "llama2-uncensored:7b",
    "mistral-7b": "mistral:7b",
    "qwen2.5-7b": "qwen2.5:7b",
    "qwen2.5-coder-7b": "qwen2.5-coder:7b",
    "deepseek-r1-8b": "deepseek-r1:8b",
    "llama3-8b": "llama3:8b",
    "llama3.1-8b": "llama3.1:8b",
    "llama-guard3-8b": "llama-guard3:8b",
    "qwen3-8b": "qwen3:8b",
    "qwen3-vl-8b": "qwen3-vl:8b",
    "gemma2-9b": "gemma2:9b",
    "qwen3.5-9b": "qwen3.5:9b",
    "gemma3-12b": "gemma3:12b",
    "gemma4-12b": "gemma4:12b",
    "mistral-nemo-12b": "mistral-nemo:12b",
    "llama2-13b": "llama2:13b",
    "phi3-14b": "phi3:14b",
    "phi-4-14b": "phi4:14b",
    "qwen2.5-14b": "qwen2.5:14b",
    "qwen2.5-coder-14b": "qwen2.5-coder:14b",
    "qwen3-14b": "qwen3:14b",
    "deepseek-r1-14b": "deepseek-r1:14b",
    "deepseek-coder-v2-16b": "deepseek-coder-v2:16b",
    "deepseek-v2-16b": "deepseek-v2:16b",
    "gpt-oss-20b": "gpt-oss:20b",
    "mistral-small-22b": "mistral-small:22b",
    "mistral-small-24b": "mistral-small:24b",
    "gemma4-26b": "gemma4:26b",
    "gemma2-27b": "gemma2:27b",
    "gemma3-27b": "gemma3:27b",
    "qwen3.5-27b": "qwen3.5:27b",
    "qwen3.6-27b": "qwen3.6:27b",
    "qwen3-30b": "qwen3:30b",
    "qwen3-vl-30b": "qwen3-vl:30b",
    "qwen3-coder-30b": "qwen3-coder:30b",
    "gemma4-31b": "gemma4:31b",
    "deepseek-r1-32b": "deepseek-r1:32b",
    "qwen2.5-32b": "qwen2.5:32b",
    "qwen2.5-coder-32b": "qwen2.5-coder:32b",
    "qwen3-32b": "qwen3:32b",
    "qwen3-vl-32b": "qwen3-vl:32b",
    "deepseek-coder-33b": "deepseek-coder:33b",
    "command-r-35b": "command-r:35b",
    "qwen3.5-35b": "qwen3.5:35b",
    "qwen3.6-35b": "qwen3.6:35b",
    "llama3.3-70b": "llama3.3:70b",
    "deepseek-r1-70b": "deepseek-r1:70b",
    "llama2-uncensored-70b": "llama2-uncensored:70b",
    "qwen2.5-72b": "qwen2.5:72b",
    "gpt-oss-120b": "gpt-oss:120b",
    "qwen3.5-122b": "qwen3.5:122b",
    "qwen3-vl-235b": "qwen3-vl:235b",
    "qwen3-235b": "qwen3:235b",
    "llama3.1-405b": "llama3.1:405b",
    "llama3.2-11b-vision": "llama3.2-vision:11b",
    "llama4-scout": "llama4:scout",
    "llama4-maverick": "llama4:maverick",
    "mixtral-8x7b": "mixtral:8x7b",
    "mixtral-8x22b": "mixtral:8x22b"
  }
}
```

## Ollama — Linux

Source/credit: [Ollama Linux installation documentation](https://ollama.com/download/linux).

```localgpt-provider-profile
{
  "key": "ollama-linux",
  "displayName": "Ollama",
  "providerKind": "Ollama",
  "platform": "linux",
  "shell": "Bash",
  "endpoint": "http://127.0.0.1:11434",
  "sourceUrl": "https://ollama.com/download/linux",
  "modelCatalogUrl": "https://ollama.com/search",
  "detectCommand": "ollama --version",
  "installCommand": "curl -fsSL https://ollama.com/install.sh | sh",
  "updateCommand": "curl -fsSL https://ollama.com/install.sh | sh",
  "startCommand": "ollama serve",
  "listModelsCommand": "ollama list",
  "installModelCommandTemplate": "ollama pull {{model}}",
  "modelAliases": {
    "gemma3-270m": "gemma3:270m",
    "qwen2.5-coder-0.5b": "qwen2.5-coder:0.5b",
    "qwen2.5-0.5b": "qwen2.5:0.5b",
    "qwen3-0.6b": "qwen3:0.6b",
    "qwen3.5-0.8b": "qwen3.5:0.8b",
    "gemma3-1b": "gemma3:1b",
    "llama3.2-1b": "llama3.2:1b",
    "llama-guard3-1b": "llama-guard3:1b",
    "tinyllama-1.1b": "tinyllama:1.1b",
    "deepseek-r1-1.5b": "deepseek-r1:1.5b",
    "qwen2.5-1.5b": "qwen2.5:1.5b",
    "qwen2.5-coder-1.5b": "qwen2.5-coder:1.5b",
    "qwen3-1.7b": "qwen3:1.7b",
    "codegemma-2b": "codegemma:2b",
    "gemma2-2b": "gemma2:2b",
    "gemma3n-e2b": "gemma3n:e2b",
    "gemma4-e2b": "gemma4:e2b",
    "qwen3-vl-2b": "qwen3-vl:2b",
    "qwen3.5-2b": "qwen3.5:2b",
    "llama3.2-3b": "llama3.2:3b",
    "qwen2.5-3b": "qwen2.5:3b",
    "qwen2.5-coder-3b": "qwen2.5-coder:3b",
    "phi3-3.8b": "phi3:3.8b",
    "gemma3-4b": "gemma3:4b",
    "gemma3n-e4b": "gemma3n:e4b",
    "gemma4-e4b": "gemma4:e4b",
    "qwen3-4b": "qwen3:4b",
    "qwen3-vl-4b": "qwen3-vl:4b",
    "qwen3.5-4b": "qwen3.5:4b",
    "deepseek-coder-6.7b": "deepseek-coder:6.7b",
    "codegemma-7b": "codegemma:7b",
    "deepseek-r1-7b": "deepseek-r1:7b",
    "llama2-7b": "llama2:7b",
    "llama2-uncensored-7b": "llama2-uncensored:7b",
    "mistral-7b": "mistral:7b",
    "qwen2.5-7b": "qwen2.5:7b",
    "qwen2.5-coder-7b": "qwen2.5-coder:7b",
    "deepseek-r1-8b": "deepseek-r1:8b",
    "llama3-8b": "llama3:8b",
    "llama3.1-8b": "llama3.1:8b",
    "llama-guard3-8b": "llama-guard3:8b",
    "qwen3-8b": "qwen3:8b",
    "qwen3-vl-8b": "qwen3-vl:8b",
    "gemma2-9b": "gemma2:9b",
    "qwen3.5-9b": "qwen3.5:9b",
    "gemma3-12b": "gemma3:12b",
    "gemma4-12b": "gemma4:12b",
    "mistral-nemo-12b": "mistral-nemo:12b",
    "llama2-13b": "llama2:13b",
    "phi3-14b": "phi3:14b",
    "phi-4-14b": "phi4:14b",
    "qwen2.5-14b": "qwen2.5:14b",
    "qwen2.5-coder-14b": "qwen2.5-coder:14b",
    "qwen3-14b": "qwen3:14b",
    "deepseek-r1-14b": "deepseek-r1:14b",
    "deepseek-coder-v2-16b": "deepseek-coder-v2:16b",
    "deepseek-v2-16b": "deepseek-v2:16b",
    "gpt-oss-20b": "gpt-oss:20b",
    "mistral-small-22b": "mistral-small:22b",
    "mistral-small-24b": "mistral-small:24b",
    "gemma4-26b": "gemma4:26b",
    "gemma2-27b": "gemma2:27b",
    "gemma3-27b": "gemma3:27b",
    "qwen3.5-27b": "qwen3.5:27b",
    "qwen3.6-27b": "qwen3.6:27b",
    "qwen3-30b": "qwen3:30b",
    "qwen3-vl-30b": "qwen3-vl:30b",
    "qwen3-coder-30b": "qwen3-coder:30b",
    "gemma4-31b": "gemma4:31b",
    "deepseek-r1-32b": "deepseek-r1:32b",
    "qwen2.5-32b": "qwen2.5:32b",
    "qwen2.5-coder-32b": "qwen2.5-coder:32b",
    "qwen3-32b": "qwen3:32b",
    "qwen3-vl-32b": "qwen3-vl:32b",
    "deepseek-coder-33b": "deepseek-coder:33b",
    "command-r-35b": "command-r:35b",
    "qwen3.5-35b": "qwen3.5:35b",
    "qwen3.6-35b": "qwen3.6:35b",
    "llama3.3-70b": "llama3.3:70b",
    "deepseek-r1-70b": "deepseek-r1:70b",
    "llama2-uncensored-70b": "llama2-uncensored:70b",
    "qwen2.5-72b": "qwen2.5:72b",
    "gpt-oss-120b": "gpt-oss:120b",
    "qwen3.5-122b": "qwen3.5:122b",
    "qwen3-vl-235b": "qwen3-vl:235b",
    "qwen3-235b": "qwen3:235b",
    "llama3.1-405b": "llama3.1:405b",
    "llama3.2-11b-vision": "llama3.2-vision:11b",
    "llama4-scout": "llama4:scout",
    "llama4-maverick": "llama4:maverick",
    "mixtral-8x7b": "mixtral:8x7b",
    "mixtral-8x22b": "mixtral:8x22b"
  }
}
```

## Ollama — macOS

Source/credit: [Ollama download documentation](https://ollama.com/download).

```localgpt-provider-profile
{
  "key": "ollama-macos",
  "displayName": "Ollama",
  "providerKind": "Ollama",
  "platform": "macos",
  "shell": "Bash",
  "endpoint": "http://127.0.0.1:11434",
  "sourceUrl": "https://ollama.com/download",
  "modelCatalogUrl": "https://ollama.com/search",
  "detectCommand": "ollama --version",
  "installCommand": "curl -fsSL https://ollama.com/install.sh | sh",
  "updateCommand": "curl -fsSL https://ollama.com/install.sh | sh",
  "startCommand": "ollama serve",
  "listModelsCommand": "ollama list",
  "installModelCommandTemplate": "ollama pull {{model}}",
  "modelAliases": {
    "gemma3-270m": "gemma3:270m",
    "qwen2.5-coder-0.5b": "qwen2.5-coder:0.5b",
    "qwen2.5-0.5b": "qwen2.5:0.5b",
    "qwen3-0.6b": "qwen3:0.6b",
    "qwen3.5-0.8b": "qwen3.5:0.8b",
    "gemma3-1b": "gemma3:1b",
    "llama3.2-1b": "llama3.2:1b",
    "llama-guard3-1b": "llama-guard3:1b",
    "tinyllama-1.1b": "tinyllama:1.1b",
    "deepseek-r1-1.5b": "deepseek-r1:1.5b",
    "qwen2.5-1.5b": "qwen2.5:1.5b",
    "qwen2.5-coder-1.5b": "qwen2.5-coder:1.5b",
    "qwen3-1.7b": "qwen3:1.7b",
    "codegemma-2b": "codegemma:2b",
    "gemma2-2b": "gemma2:2b",
    "gemma3n-e2b": "gemma3n:e2b",
    "gemma4-e2b": "gemma4:e2b",
    "qwen3-vl-2b": "qwen3-vl:2b",
    "qwen3.5-2b": "qwen3.5:2b",
    "llama3.2-3b": "llama3.2:3b",
    "qwen2.5-3b": "qwen2.5:3b",
    "qwen2.5-coder-3b": "qwen2.5-coder:3b",
    "phi3-3.8b": "phi3:3.8b",
    "gemma3-4b": "gemma3:4b",
    "gemma3n-e4b": "gemma3n:e4b",
    "gemma4-e4b": "gemma4:e4b",
    "qwen3-4b": "qwen3:4b",
    "qwen3-vl-4b": "qwen3-vl:4b",
    "qwen3.5-4b": "qwen3.5:4b",
    "deepseek-coder-6.7b": "deepseek-coder:6.7b",
    "codegemma-7b": "codegemma:7b",
    "deepseek-r1-7b": "deepseek-r1:7b",
    "llama2-7b": "llama2:7b",
    "llama2-uncensored-7b": "llama2-uncensored:7b",
    "mistral-7b": "mistral:7b",
    "qwen2.5-7b": "qwen2.5:7b",
    "qwen2.5-coder-7b": "qwen2.5-coder:7b",
    "deepseek-r1-8b": "deepseek-r1:8b",
    "llama3-8b": "llama3:8b",
    "llama3.1-8b": "llama3.1:8b",
    "llama-guard3-8b": "llama-guard3:8b",
    "qwen3-8b": "qwen3:8b",
    "qwen3-vl-8b": "qwen3-vl:8b",
    "gemma2-9b": "gemma2:9b",
    "qwen3.5-9b": "qwen3.5:9b",
    "gemma3-12b": "gemma3:12b",
    "gemma4-12b": "gemma4:12b",
    "mistral-nemo-12b": "mistral-nemo:12b",
    "llama2-13b": "llama2:13b",
    "phi3-14b": "phi3:14b",
    "phi-4-14b": "phi4:14b",
    "qwen2.5-14b": "qwen2.5:14b",
    "qwen2.5-coder-14b": "qwen2.5-coder:14b",
    "qwen3-14b": "qwen3:14b",
    "deepseek-r1-14b": "deepseek-r1:14b",
    "deepseek-coder-v2-16b": "deepseek-coder-v2:16b",
    "deepseek-v2-16b": "deepseek-v2:16b",
    "gpt-oss-20b": "gpt-oss:20b",
    "mistral-small-22b": "mistral-small:22b",
    "mistral-small-24b": "mistral-small:24b",
    "gemma4-26b": "gemma4:26b",
    "gemma2-27b": "gemma2:27b",
    "gemma3-27b": "gemma3:27b",
    "qwen3.5-27b": "qwen3.5:27b",
    "qwen3.6-27b": "qwen3.6:27b",
    "qwen3-30b": "qwen3:30b",
    "qwen3-vl-30b": "qwen3-vl:30b",
    "qwen3-coder-30b": "qwen3-coder:30b",
    "gemma4-31b": "gemma4:31b",
    "deepseek-r1-32b": "deepseek-r1:32b",
    "qwen2.5-32b": "qwen2.5:32b",
    "qwen2.5-coder-32b": "qwen2.5-coder:32b",
    "qwen3-32b": "qwen3:32b",
    "qwen3-vl-32b": "qwen3-vl:32b",
    "deepseek-coder-33b": "deepseek-coder:33b",
    "command-r-35b": "command-r:35b",
    "qwen3.5-35b": "qwen3.5:35b",
    "qwen3.6-35b": "qwen3.6:35b",
    "llama3.3-70b": "llama3.3:70b",
    "deepseek-r1-70b": "deepseek-r1:70b",
    "llama2-uncensored-70b": "llama2-uncensored:70b",
    "qwen2.5-72b": "qwen2.5:72b",
    "gpt-oss-120b": "gpt-oss:120b",
    "qwen3.5-122b": "qwen3.5:122b",
    "qwen3-vl-235b": "qwen3-vl:235b",
    "qwen3-235b": "qwen3:235b",
    "llama3.1-405b": "llama3.1:405b",
    "llama3.2-11b-vision": "llama3.2-vision:11b",
    "llama4-scout": "llama4:scout",
    "llama4-maverick": "llama4:maverick",
    "mixtral-8x7b": "mixtral:8x7b",
    "mixtral-8x22b": "mixtral:8x22b"
  }
}
```

## LM Studio / llmster — Windows

Source/credit: [LM Studio documentation](https://lmstudio.ai/docs/developer/core/headless).

```localgpt-provider-profile
{
  "key": "lmstudio-windows",
  "displayName": "LM Studio / llmster",
  "providerKind": "openai-compatible",
  "platform": "windows",
  "shell": "PowerShell",
  "endpoint": "http://127.0.0.1:1234/v1",
  "sourceUrl": "https://lmstudio.ai/docs/developer/core/headless",
  "modelCatalogUrl": "https://lmstudio.ai/models",
  "detectCommand": "lms --help",
  "installCommand": "irm https://lmstudio.ai/install.ps1 | iex",
  "startCommand": "lms daemon up; lms server start",
  "listModelsCommand": "lms ls",
  "installModelCommandTemplate": "lms get {{model}}; if ($LASTEXITCODE -eq 0) { lms load {{model}} }",
  "modelAliases": {
    "gpt-oss-20b": "openai/gpt-oss-20b",
    "gpt-oss-120b": "openai/gpt-oss-120b",
    "qwen3.5-2b": "qwen/qwen3.5-2b",
    "qwen3.5-4b": "qwen/qwen3.5-4b",
    "qwen3.5-9b": "qwen/qwen3.5-9b",
    "qwen3.5-27b": "qwen/qwen3.5-27b",
    "qwen3.5-35b": "qwen/qwen3.5-35b-a3b",
    "qwen3-4b": "qwen/qwen3-4b-2507",
    "qwen3-30b": "qwen/qwen3-30b-a3b-2507",
    "deepseek-r1-7b": "deepseek/deepseek-r1-distill-qwen-7b",
    "deepseek-r1-8b": "deepseek/deepseek-r1-distill-llama-8b",
    "deepseek-r1-14b": "deepseek/deepseek-r1-distill-qwen-14b",
    "deepseek-r1-32b": "deepseek/deepseek-r1-distill-qwen-32b"
  }
}
```

## LM Studio / llmster — Linux

Source/credit: [LM Studio documentation](https://lmstudio.ai/docs/developer/core/headless).

```localgpt-provider-profile
{
  "key": "lmstudio-linux",
  "displayName": "LM Studio / llmster",
  "providerKind": "openai-compatible",
  "platform": "linux",
  "shell": "Bash",
  "endpoint": "http://127.0.0.1:1234/v1",
  "sourceUrl": "https://lmstudio.ai/docs/developer/core/headless",
  "modelCatalogUrl": "https://lmstudio.ai/models",
  "detectCommand": "lms --help",
  "installCommand": "curl -fsSL https://lmstudio.ai/install.sh | bash",
  "startCommand": "lms daemon up && lms server start",
  "listModelsCommand": "lms ls",
  "installModelCommandTemplate": "lms get {{model}} && lms load {{model}}",
  "modelAliases": {
    "gpt-oss-20b": "openai/gpt-oss-20b",
    "gpt-oss-120b": "openai/gpt-oss-120b",
    "qwen3.5-2b": "qwen/qwen3.5-2b",
    "qwen3.5-4b": "qwen/qwen3.5-4b",
    "qwen3.5-9b": "qwen/qwen3.5-9b",
    "qwen3.5-27b": "qwen/qwen3.5-27b",
    "qwen3.5-35b": "qwen/qwen3.5-35b-a3b",
    "qwen3-4b": "qwen/qwen3-4b-2507",
    "qwen3-30b": "qwen/qwen3-30b-a3b-2507",
    "deepseek-r1-7b": "deepseek/deepseek-r1-distill-qwen-7b",
    "deepseek-r1-8b": "deepseek/deepseek-r1-distill-llama-8b",
    "deepseek-r1-14b": "deepseek/deepseek-r1-distill-qwen-14b",
    "deepseek-r1-32b": "deepseek/deepseek-r1-distill-qwen-32b"
  }
}
```

## LM Studio / llmster — macOS

Source/credit: [LM Studio documentation](https://lmstudio.ai/docs/developer/core/headless).

```localgpt-provider-profile
{
  "key": "lmstudio-macos",
  "displayName": "LM Studio / llmster",
  "providerKind": "openai-compatible",
  "platform": "macos",
  "shell": "Bash",
  "endpoint": "http://127.0.0.1:1234/v1",
  "sourceUrl": "https://lmstudio.ai/docs/developer/core/headless",
  "modelCatalogUrl": "https://lmstudio.ai/models",
  "detectCommand": "lms --help",
  "installCommand": "curl -fsSL https://lmstudio.ai/install.sh | bash",
  "startCommand": "lms daemon up && lms server start",
  "listModelsCommand": "lms ls",
  "installModelCommandTemplate": "lms get {{model}} && lms load {{model}}",
  "modelAliases": {
    "gpt-oss-20b": "openai/gpt-oss-20b",
    "gpt-oss-120b": "openai/gpt-oss-120b",
    "qwen3.5-2b": "qwen/qwen3.5-2b",
    "qwen3.5-4b": "qwen/qwen3.5-4b",
    "qwen3.5-9b": "qwen/qwen3.5-9b",
    "qwen3.5-27b": "qwen/qwen3.5-27b",
    "qwen3.5-35b": "qwen/qwen3.5-35b-a3b",
    "qwen3-4b": "qwen/qwen3-4b-2507",
    "qwen3-30b": "qwen/qwen3-30b-a3b-2507",
    "deepseek-r1-7b": "deepseek/deepseek-r1-distill-qwen-7b",
    "deepseek-r1-8b": "deepseek/deepseek-r1-distill-llama-8b",
    "deepseek-r1-14b": "deepseek/deepseek-r1-distill-qwen-14b",
    "deepseek-r1-32b": "deepseek/deepseek-r1-distill-qwen-32b"
  }
}
```
