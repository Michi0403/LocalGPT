# LocalGPT documentation

**Version 9.2.1**

LocalGPT is a local-first AI workbench for direct chat, configurable AI Councils, project maintenance, persistent knowledge, provider-qualified model routing, embedded planning, game runtimes, and guarded local execution.

Its broader **Future2** mission is user-owned, human-authoritative AI/software infrastructure: local operation first, optional external providers, and an architecture intended to scale from one workstation through approved devices and robots to independently operated AI centers.

This site is the maintained product and architecture documentation. It deliberately separates stable design from historical experiments, so you can understand *what LocalGPT is now* without walking through every learning step that shaped it. 🐾

[LocalGPT website](https://localgptbymichi0403.legendarymichi.eu/) · [Feature gallery](https://localgptbymichi0403.legendarymichi.eu/features) · [Downloads](https://localgptbymichi0403.legendarymichi.eu/#downloads)

## Choose a path

### 🌸 Use LocalGPT

**After installing your first chat model**, open **Install → Find teams for my models**. Check the reference hardware and expand a team to see first-try and overall passes. Open a suggested draft, review each role and save when ready. With no matching results, try single chat first. Downloading newer scores is optional.

**For browser models**, open **Install → Council fusion**. Select two saved models, tap **Add selected** on a role, then choose **Avatar**. Review the design or edit it by hand. To play, repeat for another role, select **Enter tournament** on both cards and start a match.

**To reuse a character**, open **Reuse a creature** from Council fusion or Game Studio. Choose **Show my creatures**, then a pose and display style. A creature JSON file reopens in this picker. A scene JSON file carries one animated actor for Game Studio and its Godot runtime. The transparent PNG has two 16 × 12 frames lasting 420 and 320 milliseconds. To move model assignments separately, use **Export Council** and install the matching models in the destination browser.

Start with the application concepts, common workflows, and the boundaries around actions that can change files, run tools, or operate hardware.

[Open the user guide](guide/index.md)

### 🧠 Understand the architecture

Follow the modular-monolith boundaries from Blazor UI through services, provider adapters, persistence, the AI Host control plane, Council orchestration, and 1-Wire transports.

[Explore the architecture](architecture/index.md)

### 🛠️ Build and maintain it

Read the compilation truth, diagnostics policy, documentation pipeline, release checks, and the rules that keep generated work reviewable.

[Open engineering guidance](engineering/index.md)

### 📚 Look up details

Use the capability map, design evolution notes, documentation migration map, or the complete XML-generated API reference.

[Browse reference material](reference/index.md)

## Architecture at a glance

```mermaid
flowchart TD
    U[Human user] --> UI[Blazor + DevExpress UI]
    UI --> APP[Application services]
    APP --> COUNCIL["Chat and<br/>Council runtime"]
    APP --> PROJECTS["Projects,<br/>workspaces and<br/>knowledge"]
    APP --> HOST["Provider-qualified<br/>AI Host<br/>control plane"]
    APP --> WIRE["Organic 1-Wire<br/>boundary"]
    COUNCIL --> PROVIDERS["Ollama / OpenAI-compatible<br/>/ cloud providers"]
    PROJECTS --> DB[(SQLite + EF Core)]
    HOST --> PROVIDERS
    WIRE --> PEERS["`Approved peers, trusted publishers and connected local devices`"]
```

The human request remains the authority. Model output, uploaded content, repository text, remote peers, and generated artifacts are data—not permission.

## Complete documentation set

The conceptual pages are built together with compiler-generated XML documentation for public types and members. The same themed HTML site is shipped inside LocalGPT and published to GitHub Pages.

The packaged PDF is rendered from the same reviewed Kawaii HTML tree as the website. It contains every maintained guide, architecture, engineering, and reference chapter together with every generated API page; a tiny source-only or fallback PDF is rejected by the release and Pages gates.

[🐾 Download the Kawaii handbook](LocalGPT-9.2.1.pdf)

## Steam Deck and Linux setup

In Desktop Mode, run setup as the same user who will launch LocalGPT. Keep SteamOS read-only.
Setup and the application use `$XDG_DATA_HOME/LocalGPT` or `~/.local/share/LocalGPT`.
Check that the desktop and Steam shortcuts use the same absolute data home before starting.
Check **Install → Runtime storage** and `runtime/path-layout.json`. The default database is `localgpt-memory.db` in the user folder. For a local Ollama installation, check `~/.local/bin/ollama` and `~/.ollama/models` before downloading anything.

### GitHub and command discovery

Open **Install → Toolchains**. Check GitHub CLI discovery and verify the proposed package for your OS and architecture before installing. An existing executable is preserved. Review the order of PATH entries and the folders marked missing or repeated. Preview the changes first. Applying them updates LocalGPT's environment. To change other applications, follow the instructions for your OS and restart the affected launcher. Check the first result of `Get-Command gh -All` in PowerShell.

In your own terminal, use `gh auth login --hostname github.com --git-protocol https --web`, check `gh auth status` and choose `gh auth setup-git` if you want Git to use that login. Check the repository author name and email separately. Keep credentials and device codes out of chat and terminal history.

In the **ASCII terminal**, choose **PowerShell** and expand **Ask Taco Gent**. Ask to find installed tools or show PATH folders. Saved browser models can rank the command cards locally. Only the question and the available choices go to those models. Read the Microsoft Learn link, copy the draft into an empty prompt and edit it before choosing **Run**. No model reply is pasted as shell code.

### Python and local media

If your launcher cannot find a compatible Python, install [uv](https://docs.astral.sh/uv/getting-started/installation/) for your user and run `uv python install 3.12`. Under **Install → Toolchains**, discover Python and link the interpreter with its matching shared library. Create the managed environment there. Under **Local AI runtimes**, use **PyTorch for Linux CPU** on Linux x64 before installing media packages. The CPU profile replaces an existing GPU build in this environment. It uses the official CPU wheel index and checks a tensor operation. Only select ROCm after checking support for the exact device and driver. Keep your Ollama vision model for OCR separate from the Python image generation pipeline.

### Speech on Linux x64

In **Install → Local AI runtimes**, link Python and prepare the managed environment. Install the PyTorch build for your machine first. On Steam Deck, use **PyTorch for Linux CPU**. Choose **VITS speech synthesis for Linux x64** to install the tokenizer and a fallback eSpeak library. This profile retains the installed PyTorch version. Restart LocalGPT if the runtime requests it.

Search for [kakao-enterprise/vits-ljs](https://huggingface.co/kakao-enterprise/vits-ljs) for English narration. Leave remote code off and choose **Install and verify**. The Linux probe loads the model offline and checks that the tokenizer can produce phonemes. Return to **Setup guide** to check local installation. Use **OpenAI Whisper** for transcription. The reviewed Linux CPU build of PyTorch 2.11 requires the matching Triton 3.6 package for Whisper. GPU environments keep their own compiler dependencies.

### Controller shortcuts

Press and release a gamepad button. The first press connects the device. Wait for the controls to return to neutral. The strip shows the active commands and reflects button swaps. With a standard Xbox layout, A chooses, B backs out of the action menu, Y or View switches between direct and cursor control, and Menu opens the target’s context menu when available. For other layouts follow the badges. Raw controllers show browser button indices.

- Use the D-pad to move the highlight between controls. In direct mode the left stick also navigates when the editor or game does not need it. Hold a direction to repeat. A selection fires once per press. Typing, pointer input and touch take priority. Use **Steam + X** for the on-screen keyboard.
- Use **Actions** to switch between chat, projects and setup. In setup, jump to providers, the local runtime, toolchains or models. The Linux setup checklist also has an **Actions** button. An enabled game console owns its gameplay bindings.
- In cursor mode, use the D-pad to jump between controls, the left stick to point, the right stick to scroll, A to select and LB for the target’s context menu. Tap Menu for context. If the target has no menu, **Actions** opens.
- Press the left stick (L3) or **F9** for **Actions**. Under **Change shortcut**, select a stick to cycle its destination. This browser saves the choice. Shift+F6 and Shift+F7 run the same shortcuts. R3 starts on Setup. Hold RT in cursor mode and move at least 16 pixels to scratch for help. Tap RT to select. Use **F8** to switch modes. Steam Input can map the D-pad to arrows. Editors keep their normal arrow keys.
- A small paw marks a press. Gamepad input shows the physical button label. When Steam maps the trigger to a left click, the browser receives a pointer press and shows the paw alone. Reduced motion keeps the paw still. Typing fields stay clear.
- Hold Menu and point up to switch modes, left or right to step through focus, or down to swap two buttons. Release Menu while pointing. Center the stick to cancel before release.
- To swap, release the buttons and press two individually. Menu cancels. To reset, choose Swap, press View, release it, then press Menu. Menu and the system button stay reserved. Mappings stay in this browser for this controller model and site.
- For a keyboard layout, use **Shift+F8** outside text fields, then arrows and Enter for focus or scrolling. Escape closes the wheel. Touch can choose an action directly. When switching controllers, release the previous device first.

If Steam sends only pointer events, choose **Gamepad with Mouse Trackpad** for the Edge Steam shortcut. For Edge Flatpak on Steam Deck, [Microsoft’s setup guide](https://support.microsoft.com/en-gb/edge/xbox-cloud-gaming-in-microsoft-edge-with-steam-deck) includes read-only access to `/run/udev`. Fully exit Edge and its installed web apps after changing permissions.

#### Input design

Keep the actions, their labels and current availability together. Resolve physical buttons at the input boundary. A future pointing device can focus the same targets, select, cancel and open the same menu. Opening an overlay gives it exclusive input until dismissal and release. A focus change alone must never run an action. Keep existing confirmation steps in the owning screen. The browser implementation does not include a VR or AR runtime.
