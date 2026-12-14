# LocalGPT Installer Console

Argument-driven C# console variant of the original PowerShell workflow.

## Windows release source

For builds that list `--release-source` in `--help`, use one of these commands to choose where setup gets the application and setup ZIPs.

```powershell
.\LocalGPTInstallerConsole.exe --install-localgpt --release-source auto
.\LocalGPTInstallerConsole.exe --install-localgpt --release-source website
.\LocalGPTInstallerConsole.exe --install-localgpt --release-source github
```

- **auto** is the default. Try the normal GitHub release and API paths first. If GitHub is unreachable or times out, obtain both remote ZIPs from the [official LocalGPT website](https://localgptbymichi0403.legendarymichi.eu/#downloads).
- **website** goes straight to the verified Windows mirror. **github** keeps downloads on GitHub. Ollama, model pulls, Hyperlight repair and LearnBase sources keep their own settings.
- A source flag alone runs the normal one-click actions with that source. It adds no keypress or source prompt. Explicit local ZIP paths retain priority. To install without network access, supply both matching ZIPs and skip any optional network-dependent steps.

The mirror serves x64, x86 and ARM64 pairs. If only one half is ready, setup stops before changing the installed application. A cancelled download, a bad archive or a local disk error does not select another source. Setup checks the website byte counts and SHA-256 values, compares the embedded release and source markers, and rejects a release older than the installed version.

Run `dotnet run --project tests/InstallerReleaseSource -c Release` from the repository root for the offline tests. Append `-- --release-folder <directory>` to verify all three Windows pairs in a local release bundle with its `SHA256SUMS.txt`. Neither check runs the downloaded programs.

## Ollama install behavior

The default Windows setup installs/detects Ollama and LocalGPT without downloading any AI models. The first-run guide directs users to `/install`, where they choose models and install them through Ollama or LM Studio. The explicit `--pull-models` command and separate `Pull-Models-*.cmd` utilities remain available for intentional manual use. `--all` also does not download models.

This version uses the official Windows EXE installer directly:

```powershell
localgpt-setup --install-ollama
```

It downloads:

```text
https://ollama.com/download/OllamaSetup.exe
```

After install it resolves `ollama.exe` from:

1. `--ollama-exe <path>`
2. `PATH`
3. `%LOCALAPPDATA%\Programs\Ollama\ollama.exe`
4. `%ProgramFiles%\Ollama\ollama.exe`
5. `%ProgramFiles(x86)%\Ollama\ollama.exe`

The Windows EXE installer normally installs to `%LOCALAPPDATA%\Programs\Ollama` and adds that folder to the user `PATH`.

## Examples

```powershell
localgpt-setup --install-ollama
localgpt-setup --pull-models --range Slim
localgpt-setup --pull-models --range RTX3060 --ollama-exe "$env:LOCALAPPDATA\Programs\Ollama\ollama.exe"
localgpt-setup --install-localgpt --force
localgpt-setup --import-recommended --force
```

## Build

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```
