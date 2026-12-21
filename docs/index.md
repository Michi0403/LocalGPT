# LocalGPT documentation

**Version 9.0.8**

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

[🐾 Download the Kawaii handbook](LocalGPT-9.0.8.pdf)
