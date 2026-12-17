# Learning exchange

Use **Install → Learning exchange** to review individual adapters and training examples offline. The library stores each version independently. Importing never changes ordinary model requests, Council decisions or training jobs.

## Browser and host weights

Open **Install → Model catalogs**. The browser helper offers the pinned Hugging Face model and a LocalGPT mirror. Both downloads use the same SHA-256. A failed verification preserves the last verified copy. Use **Save GGUF to disk** to export a browser download. **Stop and unload** releases worker memory. Removing a stored copy leaves exported files alone.

Under **Local GGUF and training weights**, import a file to the displayed host folder or place a larger file directly there and refresh. To download one file, choose a catalog entry or supply the repository, exact top-level file name, 40-character source revision and expected SHA-256. Review and approve the transfer. Host transfers use the managed Python environment with `huggingface_hub`. This works without loading the file into a browser or adding it to Ollama.

For uploads, prepare a model card and check the base license, provenance and evaluation notes. Create an empty or private model repository on Hugging Face and configure the token environment variable in LocalGPT. Choose your local file and enter the destination repository. **Review upload of local file** shows the file name, checksum, repository and branch. Approval applies to that snapshot only. Upload creates one file on the destination's main branch and refuses to replace an existing file. Check the repository before retrying an interrupted upload. A standalone safetensors file may also require adapter configuration and a compatible base model. Use **Learning exchange** for versioned adapter packages.

## Small models in Council

For a browser-only second opinion, open **Chat → Running session tools → Ask browser advisers**. Choose saved or local models and supply a short note. Models run in sequence without MCP or native tools. Review the suggestions, append checked ones to the contribution draft and use the normal human participation controls to share. A failed adviser can be skipped without stopping the Council.

For a scheduled team member, serve a GGUF with a local OpenAI-compatible provider such as llama.cpp. Test the connection on Install, then open a custom workflow under **Council Teams → Roles → Add a local GGUF adviser**. Add one role per model and review the draft before saving. The preset requests one suggestion using the user prompt, disables tools and MCP, and leaves the final answer to the existing writer.

## Find training online

In a model card, open **Properties → Training downloads** and choose **Check online for training**. LocalGPT fetches the selected catalog on demand. It filters model names, revisions, scenarios, versions, formats and hardware locally. The source sees your network address and requested path. Loading an individual file also reveals which pack you chose. Opening a model card alone makes no catalog request.

1. In **Install → Local AI runtimes → LoRA training → Learning exchange**, choose **Prepare folders and refresh**. Choose a pinned checkpoint. A provider tag or Ollama digest can differ from the original checkpoint, so check that checkpoint here even if the model card had no exact match.
2. Select the LocalGPT project or use **Manage web sources** to save another trusted public HTTPS URL ending in `/catalog.json`. Credentials, redirects, query strings, local hosts and private addresses are excluded. You can remove a custom source without losing files you already reviewed.
3. Check the catalog, set filters and expand a version. General text examples are hardware independent. Adapters name their base revision and the hardware reported by the source. These labels do not measure free memory or prove that a particular runtime can load the adapter.
4. Choose **Download for local review**. LocalGPT checks length and SHA-256 for each file before moving the complete set into a fresh incoming folder. A matching digest from the same source cannot establish trust. Inspect the files and license independently. Check the prefilled details and use **Preview import**. Training, data consent and activation remain separate decisions.

The [project downloads](https://localgptbymichi0403.legendarymichi.eu/training) include two synthetic EF Core 10 exercises with six examples each. Their answers run against an isolated SQLite database. This checks the teaching material. Measure model improvements separately with unseen questions.

### Host a catalog

Serve a UTF-8 [schema 1 catalog](https://github.com/Michi0403/LocalGPT/blob/main/src/LocalGPT.Public/Training/catalog.json) and each payload as a sibling path `<id>/<version>/<file>` beneath the catalog directory. Use a short ASCII ID made of letters, digits, hyphens or underscores, starting with a letter or digit. Give each new version a distinct numeric version such as `1.1.0`. Keep old paths intact. List every file with its exact byte count and SHA-256. Use the format names and file sets below. Supply author, license, scenario, title and verification scope. Only distribute files you have permission to publish.

For examples, specify 2–255 unique rows and use `*` for any general model, revision or hardware field. Hardware is an array. For adapters, set rows to zero, give the exact model and pinned checkpoint commit, and list the hardware targets you actually checked. Catalogs are limited to 512 KiB and 256 versions. No archive extraction, upload or executable hooks are part of this format.

## Share a folder

1. Choose **Prepare folders and refresh**. This creates `LearningExchange/incoming`, `library`, `archive`, `outgoing`, `reviews` and `locks` in your private application data folder.
2. Place one reviewed package in its own folder under `incoming`. Choose a name of at most 80 ASCII letters, digits, hyphens or underscores. Use ordinary files without links or subfolders. Leave archives, logs, source images, held-out samples and job records outside.
3. Refresh and select the installed model. It must have a pinned 40-character commit, local safetensors weights and remote code disabled. Select **manifest** for a package from another operator. For a new package choose the matching format and supply the author, license and origin. These declarations will be shared. Exclude credentials and private paths.
4. Preview the package. Verify the SHA-256 through a trusted channel, confirm the origin and license, and check what each file contains. A digest identifies bytes. It cannot certify who made them or whether the output is appropriate.
5. Confirm the import. To send a copy, select its ID under **Library package**, review again and confirm the copy to `outgoing`. Transfer only that one outgoing folder through a channel you trust. No transfer or upload occurs automatically.

### Browse one model

Selecting a checkpoint filters the library by model ID, pinned revision and the hash of the installed model files. Reading large checkpoints can take time. Each matching entry shows the format, author, first 12 characters of the package ID and any declared parent. Use the review panel to check the full IDs. Changing models clears the selected adapters and the pending review.

The list uses manifests. An unreadable manifest is counted and skipped. A damaged weight file can still appear in the list, but review and use verify the contents again. If a folder is missing, check that its name matches its manifest hash and that the local checkpoint matches the original. Keep a separate backup before repairing a damaged copy.

### Archive or restore a package

1. Select the pinned checkpoint and a library package. Choose **Review for archiving**. Verify the full package ID and source. For examples, review each row and confirm the separate data choice.
2. Choose **Confirm move to archive**. The private archive keeps the original package folder, manifest, file hashes and parent ID. The panel removes that layer from the current selection and leaves the other layers in order. Other open panels may need a refresh. A request using an archived ID will fail before rendering.
3. To bring it back, choose **Show archived packages** for the same checkpoint, select the package and choose **Review for restore**. Check the ID and choose **Confirm restore to library**. Select the restored layer again if you want to use it.

An archive is a local move. It does not free storage, revoke outgoing copies, start training or change deployed adapters. The service rechecks the checkpoint and package bytes before moving and refuses to replace an existing directory. Restore an archived package before trying to import the same ID again. If a render holds the selected layer, let it finish and repeat the review. The empty files in `locks` coordinate use across local processes. Leave them in place.

### Accepted files

| Format | Required payload | Use in this panel |
| --- | --- | --- |
| `sd-unet` | `pytorch_lora_weights.safetensors` | Review, copy and render with the original Stable Diffusion pipeline |
| `instruct-pix2pix`, `cogvideo` | `pytorch_lora_weights.safetensors` | Store and exchange on a matching pipeline |
| `peft` | `adapter_config.json`, `adapter_model.safetensors` | Export standard causal language model LoRAs and compare one or two compatible Qwen2 adapters on CPU |
| `mlx` | `adapter_config.json`, `adapters.safetensors` | Exchange MLX LoRAs and compare one or two Qwen2 adapters locally on Apple silicon |
| `examples` | `examples.jsonl` | Review counts, save a new version and confirm each operation separately |

Each examples row must contain only nonempty `prompt` and `completion` strings. Inspect each row outside LocalGPT before confirming. The limits are 16 MiB, 10,000 rows and 65,536 characters per row. The library never exports chat history, Knowledge records or training evidence on its own. Review adapter metadata and configurations for private content too. Exchanged data does not become verified Knowledge or bypass an existing training or evaluation approval.

## Sharing a portable MLX adapter

Use a separate incoming folder containing only the final `adapter_config.json` and `adapters.safetensors`. Leave numbered checkpoints, datasets, private reviews and attempt receipts in their original folders. Review the author, license, origin and model identity before importing. Importing an adapter leaves chat and Council routing unchanged.

In **Review for use or export**, check the outgoing package ID and configuration hash. The copy keeps the layer count, LoRA type, rank, scale, dropout and optional layer keys. MLX-LM can record local file paths and reporting settings in its training configuration. These stay in the private original. When the configuration changes, the outgoing manifest records the original ID as its parent. Already portable packages keep their identity.

The export requires matching `lora_a` and `lora_b` weights with the configured rank. Custom tensor metadata, unsupported adapter types and unknown LoRA options block copying. Review layer names and the manifest yourself. A model can still memorize training data. Only distribute files you have permission to share. Review any older outgoing copies separately because this change leaves them untouched.

## Compare an MLX adapter on Apple silicon

In **Install → Learning exchange**, you can test the same prompt on a Qwen2 base and with either one MLX LoRA or two compatible MLX LoRAs together. Use an Apple silicon Mac with enough memory for the base and your selection. Inference runs locally on CPU. The managed Python environment needs MLX, MLX-LM, Transformers and tokenizer support. A pair also needs Safetensors.

1. Select the pinned text checkpoint and a library adapter. For older packages, [review the templates](#reviewing-older-text-packages) and select the new copy.
2. Choose **Review for use or export**. Check the author, model, revision, package ID and file hashes. You can leave the export controls alone.
3. For a pair, choose **Second adapter (optional)**. The list shows other template-bound MLX packages for this checkpoint. Compatibility is checked during review. Clear this field to return to the first adapter alone.
4. Enter a local prompt of at most 1,024 characters. Choose **Review prompt tokens**. The limit is 512 input tokens, with room for another 32 tokens in the model's context. Check the listed authors, licenses, package and weight identities, ranks and scales. The token signature covers the installation, ordered selection, inference settings, checkpoint, token IDs, end markers and runtime versions.
5. Approve the comparison and choose **Compare once**. A single selection shows the base and adapted answers. A pair shows four answers for the same prompt, one from the base, one from each adapter alone and one from both together. Each answer uses a fresh generation cache and greedy decoding up to 32 tokens. The model unloads when the worker exits. Chat and Council defaults stay unchanged.
6. Choose **Stop text test** to cancel queued or active work. Editing the prompt or changing the selection clears the approval and previous answers. **Cancel review** or a model change clears the local prompt as well. A new comparison requires another review.

### Pair compatibility in 8.7.3

Use two distinct weight files for the same unquantized Qwen2 checkpoint and template. Both adapters need matching layer counts, projection names, matrix dimensions outside the rank axes and corresponding data types. The ranks may differ and must add up to at most 1,024. LocalGPT combines their updates in memory at the scale recorded for each adapter. The base and package files remain separate. A pair has its own review even if you have already tried both packages individually.

If either package is archived while waiting or a file changes, restore or reselect the files and review again. During a comparison both packages are protected against archiving. Match the short package IDs above the individual answers to the reviewed files. Check each answer against an independent expected result. Different wording alone provides no measure of correctness.

## Compare PEFT adapters on CPU

In **Install → Learning exchange**, choose a registered Qwen2 text checkpoint with a chat template and a **peft** library package for that exact revision. The comparison uses the local managed Python environment with CPU Torch, PEFT, Transformers, Safetensors and tokenizer support. It runs in a separate process and leaves chat and Council defaults unchanged. The application must be 64-bit.

1. Choose **Review for use or export**. For a legacy package, [review the templates](#reviewing-older-text-packages) first. A local comparison requires no outgoing copy.
2. Enter a short prompt and select **Review prompt tokens**. This checks the selected template, token count, checkpoint and adapter files without generating a response. Use at most 1,024 characters and 512 prompt tokens, leaving room for 32 more tokens in the model's context.
3. Check the author, license, origin, rank, scale, package identifiers and hashes. The scale is the adapter's alpha divided by its rank. Approve one comparison and select **Compare once**. Compare the base answer with the adapted answer against an independent expected result.
4. To check a pair, choose **Second adapter (optional)** before reviewing the prompt. Confirm the four answers for the base, each adapter alone and both together. For example, if the first adapter returns the correct total and the pair drops a line item, keep the first adapter for that task. Test more held-out examples before drawing a general conclusion. Clear the second selection to return to the first adapter. Changing the selection or prompt clears the approval.
5. Use **Stop text test** to cancel. The model unloads when the process exits. Both packages remain protected against archiving while the worker is reading them. If a package is archived in the queue, restore it and review again.

Use a single unquantized `model.safetensors` file with up to one billion stored model weights. The worker loads the model on CPU in 32-bit floating point. Allow memory for the model, adapters and temporary tensors. Both adapters need distinct weights, the same target modules and matching input and output dimensions on the same base. Different ranks and scales are supported. Combined rank is limited to 1,024 and combined adapter weights to 100 million elements. Each adapter must use standard causal LoRA with explicit targets and no bias. MLX packages use the [separate Apple silicon comparison](#compare-an-mlx-adapter-on-apple-silicon).

When the review fails, check the installed model files, tokenizer, template and package version. An unsupported adapter can stay in your library. Keep the original unchanged and select a compatible version for comparison.

## Sharing a portable PEFT adapter

PEFT can save the local path of your base model inside `adapter_config.json`. Check any older outgoing copies before sharing them. With LocalGPT 8.7.0, place just `adapter_config.json` and `adapter_model.safetensors` in a new incoming folder. Leave trainer checkpoints, tokenizers, model cards and logs outside. Choose **peft** for an original and **manifest** for an exchange package.

Review the model, license, author, source and target names. Use **Review for use or export** to check the outgoing configuration hash and package ID. Confirm to make a local copy. The copy keeps the original weights. Its configuration contains the adapter and task types, rank, alpha, dropout, bias mode, inference flag and target modules. The recipient needs the matching base checkpoint. The original model path and trainer revision stay out of the copy. A changed configuration creates a new package ID with the original ID as its parent.

This export supports ordinary `CAUSAL_LM` LoRA inference adapters with explicit module names, one rank and no bias. It requires a corresponding A/B pair for each target. Unsupported model options, unexpected metadata and inconsistent matrices block the copy. Keep the original in the private library if the adapter uses a different variant. Changing a variant flag by hand could alter the output. Check the manifest, module names and permission to share the weights yourself. This workflow does not select a model for text generation.

## Review training examples

1. Inspect each example privately in the source file. In **Learning exchange**, select the pinned checkpoint and an active **examples** package. Choose **Review for use or export**. The panel shows counts without displaying the training text.
2. Check **Exact repeats**. Two rows match only when their decoded prompt and answer strings are both identical. JSON key order and escape sequences can differ. The separate warning about different answers groups prompts using Unicode compatibility normalization, collapsed whitespace and invariant uppercase. Review these groups yourself. A different answer can be intentional.
3. If there are repeats, choose **Review duplicate removal**. Check the new row count, package ID and file hash. This clears any previous consent. To keep the result, check the data confirmation and choose **Confirm new library version**.
4. The panel selects the new version and shows the previous ID as its parent. Select the original again to go back. Both copies are independent. If the new version is already archived, restore it instead of creating it again.

The new file keeps the first line for each exact pair, in input order, with LF line endings. Case, whitespace inside strings and alternate answers are preserved. The original file stays untouched. Saving a version does not copy it to outgoing, qualify it for training or establish that your evaluation tasks are independent. Export requires a separate review and confirmation.

## Prepare a private text dataset

1. Choose an active **examples** package for a registered text checkpoint with local safetensors weights and a model configuration. Select **Review for use or export** and **Review for text training**. The package supplies all training rows. Use 2–255 distinct rows. Remove exact repeats first.
2. Choose **Create blank review file**. If you already have one, edit it in place. The file lives in `LearningExchange/reviews/<package ID>.json` under your private application data folder. Keep the generated schema and package ID. Review the package contents and permission to use them before continuing.
3. Fill in one entry in `trainingFamilies` per training row, in file order. Give equivalent tasks the same family. Add one or more fresh tasks to `evaluation`. Include a family, prompt and completion for each. Keep the evaluation text and the review file private. The following example illustrates the format for two training rows. Keep your own full package ID.

```json
{
  "schema": 1,
  "packageId": "<keep the generated package ID>",
  "trainingFamilies": ["currency conversion", "unit conversion"],
  "evaluation": [
    { "family": "calendar", "prompt": "Which month follows June?", "completion": "July" }
  ]
}
```

4. Choose **Check private split**. Each normalized prompt must be unique. Training and evaluation must use separate families. Review any shared answers and check for paraphrases by hand. The combined limit is 256 rows. The private file can contain at most 16 MiB. Family labels allow 120 characters, prompts 8,000 and answers 32,000.
5. Check the counts and file hash. Confirm the private copy and choose **Confirm private dataset**. The job folder contains training and evaluation files, their task families and a receipt. Repeating preparation with identical inputs rechecks the same folder and leaves its attempts intact.
6. To start training separately, use **DX Functions** and `localgpt.training.run`. Enter the displayed `jobFolder` and `checkpointInstallationId`. Review the request and its resource use before granting approval. Keep the package active, the model registered and the review file unchanged while the request waits. An archived package, changed review or incompatible checkpoint prevents launch.

The exchange copies only the portable package to outgoing. Never share the private job folder or review file. Back up the review file before editing it. To reuse an earlier job, restore its exact package, review bytes and checkpoint. A changed review produces a different job identity. A successful preparation does not establish model quality or deploy an adapter.

## Render, improve and roll back

Choose **Review for use or export** for an installed Stable Diffusion UNet package. Select up to four different adapters for the same base. Each is applied at strength 1.0 in the displayed order. **Confirm and render once** loads a dedicated pipeline for the image. Remove individual selections or clear them all. The ordinary base model and previously approved GRAFT deployments remain separate. This panel supports Diffusers UNet attention pairs in the maintained `.lora.down.weight` and `.lora.up.weight` format. A different architecture, a malformed tensor or incompatible dimensions can prevent loading.

To keep an improvement, package its new weights separately and supply the previous package ID as the declared parent. Parentage is descriptive and never grants authority or establishes quality. Retain earlier packages and reselect them to roll back. Further training requires its own compatible training workflow. This version does not train directly on imported examples, apply imported text, video, edit or speech adapters, or permanently enable adapters for a model.

## Before training on reviewed sources

Keep equivalent tasks in the same family. Reserve separate families for evaluation and use a unique prompt for every example. For a DX function, changing only the wording or the order of its argument fields still repeats the same call.

When you start an approved Knowledge or DX job with a family manifest, LocalGPT reads both files again. It checks each prompt, answer, row position within its split and source revision. Knowledge answers must still match current approved content. DX calls must match the current parameter schema fingerprint and the held-out answer key must agree with the evaluation rows. This review invokes no DX handler.

If the check fails, go back to the original reviewed sources, correct the split and prepare a fresh job. Keep the old folder for comparison. Updating a checksum cannot repair inconsistent records. A successful check alone cannot establish that two differently worded tasks are independent. Historical jobs without family records remain unverified. Importing examples never assigns reviewed families or grants permission to train. Use the private split workflow above to prepare an exchange dataset.

## Reviewing older text packages

A matching model revision can still render the same prompt differently if a local chat template has changed. LocalGPT 8.6.9 creates schema 2 packages for examples, MLX adapters and PEFT adapters. It checks the current tokenizer and template files when matching and copying packages and when validating private training inputs.

For a schema 1 text package, import it into the library if necessary. Select the entry marked **review templates** and choose **Review tokenizer and templates**. Compare your tokenizer and chat templates with the model used by the author. The old manifest cannot establish this match for you. If the files are suitable, confirm the new local copy. Example packages require their own data consent. The new package records the old package as its parent. The original remains available to archive or restore.

The new version starts without a private task split or training approval. Review those separately. A job that still references the older version cannot start with the new one. Keep its original evidence and prepare a new job after review. Recipients need a build that supports schema 2. Image and video package identities still use schema 1.

## File contract v1 and v2

The outgoing folder name is the uppercase SHA-256 of the exact UTF-8 `manifest.json` generated by the service. Keep its bytes intact. The manifest contains the schema, model ID, pinned revision, checkpoint hash, source and file receipts. Each file receipt includes its portable name, byte length and SHA-256. The checkpoint hash covers an ordinally sorted list of relative paths, lengths and hashes for supported local model and tokenizer files. Schema 1 covers lowercase `.json`, `.safetensors`, `.txt`, `.model`, `.vocab` and `.tiktoken` extensions. Schema 2 also covers `.jinja`, `.jinja2`, `.bpe` and `.spm`, including nested files, and matches all these extensions regardless of case. The identity covers files. Verify runtime tokenization separately before relying on equivalent behavior. Paths and operator installation IDs are never included in the exported manifest. Renaming a model, changing its registered revision or changing a covered component prevents reuse.

The exchange accepts a bounded subset of [safetensors](https://github.com/huggingface/safetensors), up to 512 MiB per adapter with floating-point LoRA matrices. Only the documented package members are admitted. The service revalidates after staging and publishes a new folder without replacing an earlier version. Keep the application data directory private. Packages from unknown sources should remain outside the library.
