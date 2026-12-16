# First model and training

## Start

Open **Install → Setup guide**. For a first session, aim to get one local model answering in Chat. Bring in more models after you know that the host, provider and first model all work together.

The paw beside the theme brush enables scratch help. Drag across a control or its label to hear a tip. Use **F1** on a focused field to keep your draft intact. **Control details** opens this manual. **Open guide** opens the related online documentation. No helper model is needed.

Refresh the setup guide after a change. The activity area shows provider commands and progress. When the Setup Council is available, check the actions it proposes before approving them. Marking the guide reviewed keeps it available for later use.

## Machine

1. Check the physical host endpoint. If the provider is on a different computer, use the hardware of that computer for planning.
2. Detect local hardware or import a reviewed HWiNFO text report. Check the CPU, system memory and every accelerator. Count unified memory once. Enter dedicated VRAM separately only where it exists.
3. Use **Save reviewed list**. Review the optional CanIRun.ai hardware match before opting in to a lookup. Estimates help narrow the search. Use a benchmark to measure the model on the target machine.

## Ollama

Select the Ollama provider profile. If Ollama is already installed, detect it and check the process status. Guided setup checks whether installation is needed, starts a stopped runtime and registers its local endpoint. Read the operation status before repeating a failed step.

| What you see | Next check |
| --- | --- |
| Installed, stopped | Start the runtime and refresh its status. |
| Server running, connection test failed | Verify the endpoint, port and host. Loopback refers to the current machine. |
| Connection test passed, empty model list | Refresh inventory, then choose a model if the host has none. |
| A newer runtime is required | Finish active work, review the update and retry the same model tag after the update. |
| Two providers report the same tag | Check the endpoint and choose the primary host explicitly. |

Review the owner of any listener before stopping it. A restart can interrupt other clients. Removing a saved connection leaves the provider installation on the host.

## Models

Use the model role guide to find a chat-capable model. Search the official catalog or enter the full model ID and tag. Check the download size, memory estimate, license and destination host. **Install model** starts the provider operation. Refresh the installed list after it completes.

In **Local Chat**, open **Chat configuration → Provider** and select that exact host and model. Ask a small question with a known answer. Then try a representative task, such as summarizing a short paragraph you wrote. Save the input and what an acceptable answer would contain for your baseline. See [Chat controls](chat-controls.md#compose).

## Runtime

Compare the running process, saved defaults and actual model directory. **Estimate** checks a proposed configuration. **Load** brings a downloaded model into memory. **Unload** releases memory while keeping the files. **Remove permanently** deletes files and may require another download.

Keep the service local if you only need one machine. Check who can reach the endpoint before changing the binding. **Keep alive** affects idle residency. Maximum loaded models, parallel requests and queue depth control different resources. Change one setting, restart when needed and rerun the same example.

## Benchmark

Choose installed models with their host names. Mark reliable curators, give the benchmark team a name and create it. Check the assignments in **Council Teams**. Creating a team and running a benchmark are separate steps.

For a single model, use its **Actions → Benchmark**. For a team, choose the models and benchmark controls in the Council section of Chat. Start with a small plan, inspect completed tasks and compare accuracy, speed, memory and independent reviews. When the model supports different thinking efforts, compare them on the same host and examples. Record which settings actually helped.

Check the hardware profile against the exact route before applying it. Test another example that was absent from the benchmark. The [Chat benchmark guide](chat-controls.md#benchmark) covers NUTS, role assessments and resuming unfinished cases.

## Training

Before spending time on a training run, identify a repeatable failure. Keep the original result, an expected answer and separate held-out examples. For changing facts, first check whether an updated knowledge source solves the problem.

In the local AI runtime section, check the Python environment, prepare LoRA dependencies when needed and run the training readiness check. Refresh **Train a served model**. Check availability for the selected route. Verify the original checkpoint against the provider revision or supply the supported Ollama manifest on the training host. Review the prepared job folder, data, destination and resource use before requesting approval.

Keep private material out of shared packs. Compare the base model and the trained result on the same held-out tasks. Record regressions as well as improvements before deciding whether to keep the adapter.

## Exchange

Choose a trusted catalog or add a public HTTPS source. A lookup contacts the chosen source. Filter by model, hardware, scenario, version and format. Download a candidate for local review. Check its origin, terms, matching checkpoint, tokenizer and template before importing.

Use the exchange tools to preview changes, compare individual adapters and check supported combinations. Confirm what will be archived or restored and keep a way back to the original. See [Learning exchange](learning-exchange.md).

## Access

For offline use, you can leave remote access and the MCP gateway disabled. Pair an external service in **MCP clients** to use it from LocalGPT. The gateway serves requests from other clients. Review the certificate, exposure, allowed operations and authentication before using a network endpoint. See [MCP clients](mcp-clients.md).
