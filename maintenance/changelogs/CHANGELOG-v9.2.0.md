# LocalGPT 9.2.0 · Diffident Dunnart

**In development.**

- **Partial** — Prepare per-user installation and guided Linux setup on SteamOS. Native acceptance is pending.

- Shared the Linux user folder resolver between setup and the application. New profile directories are private.
- Added a Menu wheel for focus, mode changes and per-controller button swaps. Run `pwsh -File build/Assert-ControllerWheel.ps1` for source checks. Physical input tests remain open.
- Inspect Linux developer tools from Setup, including commands outside the launcher PATH. Check the user Ollama model directory and discover service stores separately. A reachable API with a hidden owner provides inventory status only.
- Reuse ordered handbook pages for print batches and validate repeated Linux link targets once per pass.
- Added a Linux x64 CPU profile with an isolated PyTorch tensor probe, plus Python 3.12 setup instructions.
