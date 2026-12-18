# LocalGPT 9.0.4 · Unreleased

## Browser helper

- Choose a context window and reply length per model. The settings stay in the current tab. The browser uses the Council estimate and output ceiling. Short replies still takes precedence in personal chat.
- Continue an answer manually without the old three-section cutoff. The helper keeps the same model state until a new request, reset or model change. A larger window takes effect on a new question.
- See estimated prompt size, generated tokens and why a reply ended. TacoLogs retains these measurements with saved turns. Browser advisers flag partial answers for review.
- Use the in-tab provider with an Ollama-style context and output size or an OpenAI-style output size. Requests still use the existing permission and review paths.

## Verification

Edge on Apple Silicon ran Qwen2.5 0.5B Instruct and Coder Q4_K_M against one .NET word-count request. Both hit the 128-token section boundary. Continuing each to 512 tokens produced exactly the same text as asking its model for 512 tokens in a 2,048-token window. Both also reached that limit. The comparison tests continuation integrity. It does not rate code quality or establish an ideal context size.
