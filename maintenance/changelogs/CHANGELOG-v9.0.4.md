# LocalGPT 9.0.4 · Clumsy Capybara

## macOS installer correction

We withdrew 9.0.3 because the Mac installer could leave the application readable only by the system administrator. Installation could finish successfully even though the app would not open from Applications. Codex used a restrictive file creation mask during packaging and missed this in verification. This replacement uses the normal release environment and the same release scripts.

If you installed 9.0.3, quit LocalGPT and use the 9.0.4 installer for your Mac. Open LocalGPT from Applications. Keep your existing application data.

## Browser helper

- Choose a context window and reply length per model. The settings stay in the current tab. The browser uses the Council estimate and output ceiling. Short replies still take precedence in personal chat.
- Continue an answer manually without the old three-section cutoff. The helper keeps the same model state until a new request, reset or model change. A larger window takes effect on a new question.
- See estimated prompt size, generated tokens and why a reply ended. TacoLogs retains these measurements with saved turns. Browser advisers flag partial answers for review.
- Use the in-tab provider with an Ollama-style context and output size or an OpenAI-style output size. Requests still use the existing permission and review paths.

## Small councils in Training studio

- In Install → Training studio → Small councils, choose saved GGUFs for setup, a connected app, checking a step or summarizing a note. Load the same task team under Ask browser advisers in Chat. Review each result before adding it to a Council draft.
- Exchange assignments as a JSON recipe containing roles and model hashes. Review changes before applying them. A missing model leaves the current selection unchanged. Import does not run the team.
- Compare native combinations on a single host. Each covered task must have one model that passed on the first attempt at every requested setting. Coverage measures potential routing. Several experts can share the same success or fail the same task.
- Compare a related model family's NUTS results in Taco. The short-task preset uses complete per-task data where available. After a cutoff, review the suggested reply size and context headroom before applying a change. The app does not automatically retry a prompt or train a model.
- Save a supported GGUF to disk for [Ollama](https://docs.ollama.com/import) or [LM Studio](https://lmstudio.ai/docs/cli/local-models/import). Keep each model separate. A model-level Council can use dense or native mixture-of-experts members through compatible runtimes. The recipe contains no neural weights.

## Verification

Edge on Apple Silicon ran Qwen2.5 0.5B Instruct and Coder Q4_K_M against one .NET word-count request. Both hit the 128-token section boundary. Continuing each to 512 tokens produced exactly the same text as asking its model for 512 tokens in a 2,048-token window. Both also reached that limit. The comparison tests continuation integrity. It does not rate code quality or establish an ideal context size.
