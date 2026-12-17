namespace LocalGPT.Learning;

/// <summary>Published properties and suggested experiments are separate from local measurements.</summary>
internal sealed class TrainingModelGuidance
{
    internal sealed record Guide(string Model, string Listing, string Reference, string Observation, string Experiment, string Adapter);
    internal IReadOnlyList<Guide> Examples { get; } =
    [
        new("Gemma 3 · 1B and 4B", "https://ollama.com/library/gemma3", "https://huggingface.co/google/gemma-3-4b-it",
            "Ollama lists 1B as text only and 4B with image input. The maximum context listed for a tag can exceed the window configured on your device.",
            "Put one short EF Core passage next to the question. Ask for the filter name and a supporting phrase. Then add distractors to test passage selection.",
            "If the right fact is present but the output shape keeps failing, try examples of the required schema. Verify the exact text or multimodal checkpoint and supported layers first."),
        new("DeepSeek R1 · 7B and 8B", "https://ollama.com/library/deepseek-r1:8b", "https://github.com/deepseek-ai/DeepSeek-R1",
            "The listed 8B is the 0528 Qwen3 variant. The original R1 release also describes an 8B Llama distillation. Size alone cannot identify the base. The 7B distillation uses a Qwen2.5 Math base.",
            "Keep required system rules intact. Try putting the question and excerpt together in the user turn. Check whether reasoning consumed the answer budget before judging the result.",
            "If reasoning is sound but calls are malformed, try a separate tool writer. Train the exact writer on verified calls only after confirming the provider accepts the tool schema."),
        new("Qwen3 · 0.6B", "https://ollama.com/library/qwen3:0.6b", "https://huggingface.co/Qwen/Qwen3-0.6B",
            "The model supports thinking and non-thinking modes. Our two EF Core attempts used thinking off, a 1,024-token context and 32 tokens for the answer.",
            "Keep the question fixed. Check passage delivery, then change just the answer budget or thinking setting. The measured change from a wrong answer to uncertainty still missed the target.",
            "Try a narrow extraction role before asking for a complete project. Score new examples with and without a compatible adapter, including cases where evidence is missing.")
    ];
}
