# Getting started

## Application shape

LocalGPT is one local application with several cooperating surfaces:

- **Chat** for ordinary provider-backed conversation.
- **AI Council** for role-based multi-model work.
- **Projects** and **Project Maintenance** for durable requirements, revisions, artifacts, workspaces, and toolchains.
- **SQLite Database** for inspected local data and persistent configuration.
- **DX Functions & 1-Wire** for bounded callable functions and peer/device operations.
- **Embedded workbench**, **Minecraft Mod Builder**, **Test Lab**, and other focused tools.
- **Help** for the generated DocFX site and API reference.

The desktop wrapper and web host expose the same backend application. The wrapper is a host, not a second architecture.

## Ask the LocalGPT logo

For your first local model, follow [First model and training](setup-controls.md). The same scratch help works on installation, hardware, benchmarking and training controls.

Open **Set up LocalGPT without a model** in Taco. The steps work before a provider is installed.

* **Providers** walks you through Ollama, LM Studio or llama.cpp. Test one chat model before assigning it to a role.
* **Teams** gives you two round prompts for software, research or writing. Adapt them to your goal, bind reachable models and review the result in Council Teams. **Knowledge** shows how to add a first fact with a source and scope.
* **Models & storage** lets you enter free space or check a drive on the local host. Adjust the 10 GiB reserve for updates and temporary files. The list fits the smallest catalog file for each model into the remaining space, smallest first. The separate file-size estimate uses the entire remaining budget. Neither estimate predicts which models will fit in memory. An internal SSD is preferable to a USB stick for frequent use. You still choose where to download.
* **MCP** counts saved pairings and tools on request without contacting a server. Select access in the team and chat settings and review proposed calls. **Training** explains the difference between adding knowledge and training weights.

For AI advice, load a compatible GGUF in **Optional local AI helper**. The picker folds away. Type a question and choose **Ask Taco**, or choose **Ask for a next step**. Taco shows your question and answers in the same bubble as the built-in tips. With **Voice on**, Taco alternates slow grumbles with quick comic outbursts as each word lights up. **Replay** repeats the sound and highlighting. To hear the actual words, choose **Read aloud** when the browser offers a local voice for the page language. **Voice off** stops both kinds of sound.

Choose **Explain simply**, **Give an example**, ask for the next step or type a follow-up. Longer answers pause every 96 tokens. **Continue reply** resumes the same answer up to 288 tokens in total. Taco uses the open setup guide’s written instructions or the current help tip, your question and a short excerpt of the last exchange. It cannot see your main chat, drive readings, pairing details or other editors. Questions and replies stay in this tab. Choose **New question** to clear that exchange. Changing the help topic, loading another model or unloading clears it too. Check generated advice before acting.

Click Weaponized Taco in the navigation drawer for a hint about the current page. Focus a landing card and press **F1** for its explanation. The first welcome is quiet. Choose **Replay** to hear the same voice as the release site, or switch the voice off and read the text. **Escape** dismisses the bubble. **Open guide** opens the relevant page on the public documentation site.

Select the **Scratch paw** beside the theme brush to turn scratch help on or off. Drag across a card to ask about it. On touchscreens, swipe sideways across the card so you can still scroll vertically. A normal click opens the card. The paw starts disabled and the browser remembers your choice.

The taco waves on the first visit to Home, nods when a local provider check succeeds and defends scratched cards with a pool noodle. Try pulling the noodle in the bubble and letting go, or focus the taco there and press **Enter**. The glass marks disappear after a few seconds. Reduced motion keeps the hints and skips the trick.

On the [Chat page](chat-controls.md), scratch a button or a setting label for a short tip. Press **F1** in an editor to keep your text selection intact. **Control details** opens the relevant section of the installed manual when available. **Help** opens LocalGPT’s documentation center.

The companion reads short explanations from the local database. No model download is needed. It looks up component names without reading your messages, selected text or form fields. In **SQLite Database** you can edit the title and message of a row in `CompanionExplanations` and reload the page. Keep the component and reaction keys intact. Startup fills missing defaults and preserves customized greetings.

## Switch browser models

Open **Install → Model catalogs** or Taco’s **Optional local AI helper**. Search by model or quantization, select a row and check the model name above the download buttons. Choose a download source. The progress bar reaches 100% after the catalog size and hash pass verification and the browser has saved the file.

Open **Saved in this browser** to switch between downloads. In Taco, select a small model and choose **Load selected model**. Loading replaces the running helper while keeping your other downloads. Select **Stop and unload** to release memory or **Remove selected download** to delete that file.

### Choose for the device running the model

On a phone, start with **SmolLM2 135M**. **Taco CPU** uses WebAssembly and accepts files up to 384 MiB. It uses neither GPU nor NPU acceleration. For a larger **Native app** entry, choose **Save GGUF to disk** and open the file in a compatible mobile or desktop app.

**4B** and **8B** describe parameter counts. The file size tells you how much to download. The free RAM estimate for short text on CPU rounds the file size up to whole GiB and adds 1 GiB for Taco or 2 GiB for a native app. For example, plan for about 5 GiB free for Qwen3 4B Q4_K_M or 7 GiB for Qwen3 8B Q4_K_M. Allow extra room for longer contexts. Mobile apps and browsers can have lower limits than the device. On unified memory systems, CPU and GPU share one pool.

A compatible native CPU build can run without a GPU. Check the [llama.cpp build guide](https://github.com/ggml-org/llama.cpp/blob/master/docs/build.md) for optional NVIDIA CUDA, Apple Metal, AMD HIP (ROCm) and Vulkan support. Before relying on a small NPU, check your exact device, app, model and quantization. These GGUFs have no verified NPU path.

For your own GGUF, choose **Keep a copy in this browser** before loading the file. Use **Previous model** and **Next model** under **Imported file storage** to choose a copy, then **Load saved**. Two imports with the same filename can be distinguished by their size and short hash. An older copy appears as **Saved Taco model · legacy**.

If a model seems to be missing, check the address next to **Browser storage for**. Reopen the original browser profile at the same protocol, hostname and port, then choose **Refresh**. A different port, another browser or a private window has separate storage. To move a catalog model, choose **Save GGUF to disk** at the original address and import it at the new one. Clearing site data or running short of browser storage can remove copies. Keep your originals on disk.

## Personalize the sky and cards

Open **Themes** and find **Starry sky** in **Fusion Route**. Choose **Pick color** or enter a six-digit hex value and select **Apply color**. **Use base color** follows the current base theme again. Change **Glass effect** to adjust landing cards and panels. Zero gives solid surfaces. System settings for reduced transparency and forced colors take priority.

## Configure a model provider

Provider identity is more than a model name. LocalGPT addresses a model using:

```
provider kind + provider name + endpoint + provider-native model name
```

This prevents an Ollama model and an LM Studio/OpenAI-compatible model with the same visible name from being merged accidentally.

A practical first setup is:

1. Configure or discover one local provider.
2. Test its endpoint.
3. Select one discovered model for Chat.
4. Send a harmless request before enabling Council or tool workflows.
5. Add credentials only to the exact endpoint that requires them.

Credentials are not copied to fallback endpoints and are not displayed in documentation or diagnostics.

## Understand local data

LocalGPT stores durable application state in SQLite through EF Core. Depending on the enabled features, this includes projects, revisions, requirements, Council configuration, reviewed knowledge, runtime policies, presets, collaboration requests, and bounded operational records.

The database is not an authority source by itself. A stored row can describe a prior approval or preference, but it cannot manufacture a new approval for a consequential action.

## Read-only work versus execution

LocalGPT separates four stages:

1. **Inspect** — read bounded files, metadata, provider catalogs, logs, or project state.
2. **Plan** — create a reviewable proposal, command plan, firmware plan, or change set.
3. **Approve** — collect the required user decision for the exact target and scope.
4. **Execute** — perform the bounded operation and record a sanitized result.

A failure at any stage remains visible. The application should report the missing dependency, source, permission, compiler, provider, or capability rather than claiming success.

## Theme and documentation preference

In LocalGPT, open **Themes** and find **Starry sky** under **Fusion Route**. The sky follows the base theme and leaves the DevExpress style layer independent. Turn it off for a plain background, or enter a six-digit color such as `#A898FF` and choose **Apply color**. **Use base color** restores automatic matching. The setting stays in this browser. Printing and forced colors hide the stars.

Use **Glass effect** in the same panel to adjust the frosted background on the home cards, workbench headers, section menus and Approvals panel. Enter a percentage and press Tab. The default is **25%**. Choose **0%** for solid panels or **100%** for the strongest blur. The text, controls and approval details stay opaque. This browser remembers the setting even when the stars are off. Printing, forced colors and supported reduced-transparency preferences use solid backgrounds.

The documentation theme selector supports **Light**, **Dark**, and **Auto**. The selection is stored in both browser storage and a first-party cookie named `localgpt-docs-theme`, so it persists when revisiting the GitHub Pages site or the documentation hosted by the local application. The two hosts keep their own preference because browsers isolate storage by origin.

## Next step

Continue with [Chat and AI Council](chat-and-council.md), or jump to [Projects and workspaces](projects-and-workspaces.md) when your goal is code, documents, firmware, or another maintained artifact.
