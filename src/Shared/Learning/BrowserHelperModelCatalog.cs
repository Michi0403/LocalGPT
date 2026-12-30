namespace LocalGPT.Learning;

/// <summary>Lists the browser models and their verified download metadata.</summary>
internal sealed record BrowserHelperModel(string Name, string Use, string Repository, string Revision,
    string Quantization, long Bytes, string Sha256, bool BrowserCandidate = true,
    string? UpstreamFileName = null, string License = "Apache-2.0")
{
    public string FileName => UpstreamFileName ?? $"{Name.Replace(' ', '-')}-{Quantization}.gguf";
    public string SuggestedLocalTag => "localgpt-" + Sha256[..12];
    public string SourceUrl => $"https://huggingface.co/{Repository}/tree/{Revision}";
    public string DownloadUrl => $"https://huggingface.co/{Repository}/resolve/{Revision}/{FileName}";
    public string? MirrorPath => BrowserHelperModelCatalog.MayMirror(this) ? $"/models/{Sha256}/{FileName}" : null;
    public string Size => Bytes >= 1073741824
        ? FormattableString.Invariant($"{Bytes / 1073741824d:0.00} GiB")
        : FormattableString.Invariant($"{Bytes / 1048576d:0.#} MiB");
    // Planning guidance for short text on the client. The host may be a different device.
    private const long GiB = 1L << 30;
    public string DeviceFit => BrowserCandidate
        ? "Mobile or desktop · Browser · CPU (WebAssembly)"
        : Bytes switch
        {
            <= GiB => "Mobile or desktop · Native app",
            <= 3 * GiB => "High-memory mobile or desktop · Native app",
            _ => "Desktop recommended · Native app"
        };
    public string MemoryGuide => $"≈{(Bytes + GiB - 1) / GiB + (BrowserCandidate ? 1 : 2)} GiB free RAM";
    public string DownloadLabel => $"{Label} · {DeviceFit} · {MemoryGuide}";
    public string Label => $"{Name} · {Quantization} · {Size}";
}

internal static class BrowserHelperModelCatalog
{
    public const string MemoryNote = "For short text on CPU, allow the file size plus 1 GiB in the browser or 2 GiB in a native app, rounded up. Longer contexts and device limits can require more headroom.";
    public const string NativeAcceleration = "A compatible CPU build needs no GPU or NPU. Optional acceleration depends on the device and app build — NVIDIA CUDA, Apple Metal, AMD HIP (ROCm) or Vulkan.";
    public const string NpuNote = "NPU support is unverified. Even a small model needs an app that supports your exact NPU, model and quantization. It may require converted weights.";
    public const string BackendGuide = "https://github.com/ggml-org/llama.cpp/blob/master/docs/build.md";
    public const string ApertusModelCard = "https://huggingface.co/swiss-ai/Apertus-v1.5-8B";
    private const string Smol135 = "lmstudio-community/SmolLM2-135M-Instruct-GGUF";
    private const string Smol135Rev = "04f7f8a05a8e4bc208e88d11e8c9122be36c2f9b";
    private const string Compact135 = "bartowski/SmolLM2-135M-Instruct-GGUF";
    private const string Compact135Rev = "09816acd5d99df7be770d85ea30822623dab342c";
    private const string Smol360 = "bartowski/SmolLM2-360M-Instruct-GGUF";
    private const string Smol360Rev = "7be6f65f1db715fe5dc5a4634c0d459b4eed42ec";
    private const string Qwen25 = "bartowski/Qwen2.5-0.5B-Instruct-GGUF";
    private const string Qwen25Rev = "41ba88dbac95fed2528c92514c131d73eb5a174b";
    private const string QwenCoder = "bartowski/Qwen2.5-Coder-0.5B-Instruct-GGUF";
    private const string QwenCoderRev = "69a2c192eed24297fb09a34d8ba948b8624cc3e2";
    private const string Qwen3 = "second-state/Qwen3-0.6B-GGUF";
    private const string Qwen3Rev = "9c1e90ceb7ee4dfe02235b861aa08f0640f89459";
    private const string Phone = "Lightweight general help";
    private const string General = "General help";
    private const string Code = "Coding help";

    // Redistribution is a separate review from eligibility for local inference.
    // Keep these revisions independent of the catalog constants so an upgrade fails closed.
    public static bool MayMirror(BrowserHelperModel model) =>
        model.BrowserCandidate && model.License == "Apache-2.0" &&
        model.Bytes is > 16 and <= 384 * 1024 * 1024 && Models.Contains(model) &&
        (model.Repository, model.Revision) is
            ("lmstudio-community/SmolLM2-135M-Instruct-GGUF", "04f7f8a05a8e4bc208e88d11e8c9122be36c2f9b") or
            ("bartowski/SmolLM2-135M-Instruct-GGUF", "09816acd5d99df7be770d85ea30822623dab342c") or
            ("bartowski/SmolLM2-360M-Instruct-GGUF", "7be6f65f1db715fe5dc5a4634c0d459b4eed42ec") or
            ("bartowski/Qwen2.5-0.5B-Instruct-GGUF", "41ba88dbac95fed2528c92514c131d73eb5a174b") or
            ("bartowski/Qwen2.5-Coder-0.5B-Instruct-GGUF", "69a2c192eed24297fb09a34d8ba948b8624cc3e2");

    public static IReadOnlyList<BrowserHelperModel> Models { get; } =
    [
        new("SmolLM2 135M Instruct", Phone, Smol135, Smol135Rev, "Q4_K_M", 105454144, "bda484992f9655d22504b14e57985257fa6a86937c61f957cf99c10a3bcae169"),
        new("SmolLM2 135M Instruct", Phone, Compact135, Compact135Rev, "Q2_K", 88202080, "741ad12b64088fedc17c33aacb22e48be1972ef36a39f03666dd68bd15614fb9"),
        new("SmolLM2 135M Instruct", Phone, Compact135, Compact135Rev, "Q3_K_M", 93510496, "0b431be309b25c9496463b3362d89a7156c44cdd899ee64f1390f11a059188ef"),
        new("SmolLM2 135M Instruct", Phone, Compact135, Compact135Rev, "Q5_K_M", 112103776, "731d0c9cf598dada9712242ceddcca88aa0502fc8f9b8f773917df9f9113463a"),
        new("SmolLM2 135M Instruct", Phone, Smol135, Smol135Rev, "Q8_0", 144811072, "40f7094960b6ede829145d102ca79451b364b27d9d8694d4406e002024cff357"),
        new("SmolLM2 360M Instruct", General, Smol360, Smol360Rev, "Q4_K_M", 270590880, "2fa3f013dcdd7b99f9b237717fa0b12d75bbb89984cc1274be1471a465bac9c2"),
        new("SmolLM2 360M Instruct", General, Smol360, Smol360Rev, "Q2_K", 218674080, "72a422519a359d679c987246d42c65009a3d4dbf9546fdea4120e758b427af02"),
        new("SmolLM2 360M Instruct", General, Smol360, Smol360Rev, "Q3_K_M", 234686880, "39683fe57014873905cf7fa25a5beecf36d355b900a0270eb049fd560c85cf63"),
        new("SmolLM2 360M Instruct", General, Smol360, Smol360Rev, "Q5_K_M", 289944480, "5fa72b081370dbfc015f0be3fe71aa2ae78b620fd5c1d1f484fb976bab7dae73"),
        new("Qwen2.5 0.5B Instruct", General, Qwen25, Qwen25Rev, "Q2_K", 338607520, "c929ba8be98f584d0872923e373bda0da8a261eae05dd362590c9792adfc76d2"),
        new("Qwen2.5 0.5B Instruct", General, Qwen25, Qwen25Rev, "Q3_K_M", 355466656, "e14591771b0a3070c50ff11ee6055ffbb25f0bf50b6f9474ec4a16ff4ace8df6"),
        new("Qwen2.5 0.5B Instruct", General, Qwen25, Qwen25Rev, "Q4_K_M", 397808192, "6eb923e7d26e9cea28811e1a8e852009b21242fb157b26149d3b188f3a8c8653"),
        new("Qwen2.5 Coder 0.5B Instruct", Code, QwenCoder, QwenCoderRev, "IQ3_M", 342752672, "f5338791b0ee4f8b3bbc2a6b67f2022d4d2f32ba62aba5d79502ed6b9ab7d546"),
        new("Qwen2.5 Coder 0.5B Instruct", Code, QwenCoder, QwenCoderRev, "IQ4_XS", 349402784, "170ec602b570205ce6e8ffc9dcdfec59ac813b93a7459bd74f34c45f6a46d5c8"),
        new("Qwen2.5 Coder 0.5B Instruct", Code, QwenCoder, QwenCoderRev, "Q4_K_M", 397808288, "0128e77564e43d40682f82d7ebe8a9abdf0c24c8f55fa85629f8cc156b1b6560"),
        new("Qwen3 0.6B", General, Qwen3, Qwen3Rev, "Q4_K_M", 484219552, "dd6df9d5627007fa6e29cf2fff3464b1ab01a789fa8220c61ff5f3cf4989ce0e", BrowserCandidate: false),
        new("TinyLlama 1.1B Chat v1.0", "Chat", "TheBloke/TinyLlama-1.1B-Chat-v1.0-GGUF", "52e7645ba7c309695bec7ac98f4f005b139cf465",
            "Q4_K_M", 668788096, "9fecc3b3cd76bba89d504f29b616eedf7da85b96540e490ca5824d3f7d2776a0", BrowserCandidate: false,
            UpstreamFileName: "tinyllama-1.1b-chat-v1.0.Q4_K_M.gguf"),
        new("Qwen3 1.7B", General, "Qwen/Qwen3-1.7B-GGUF", "90862c4b9d2787eaed51d12237eafdfe7c5f6077",
            "Q8_0", 1834426016, "061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a", BrowserCandidate: false,
            UpstreamFileName: "Qwen3-1.7B-Q8_0.gguf"),
        new("SmolLM3 3B", General, "bartowski/HuggingFaceTB_SmolLM3-3B-GGUF", "86b3536ed1ca0dcb4716745642db4e6804bf3d32",
            "Q4_K_M", 1915305792, "519732558d5fa7420ab058e1b776dcfe73da78013c2fe59c7ca43c325ef89132", BrowserCandidate: false,
            UpstreamFileName: "HuggingFaceTB_SmolLM3-3B-Q4_K_M.gguf"),
        new("Granite 4.2 3B", "Multilingual help", "ibm-granite/granite-4.2-3b-GGUF", "c40945d71cd90f249a56985e8155551a9188dc30",
            "Q4_K_M", 2244011552, "e0406663965846ae22a403456eb826ccce5f450840491f71952f18a7cb78e7d5", BrowserCandidate: false,
            UpstreamFileName: "granite-4.2-3b-Q4_K_M.gguf"),
        new("Phi-4-mini-instruct 3.8B", "Reasoning", "bartowski/microsoft_Phi-4-mini-instruct-GGUF", "7ff82c2aaa4dde30121698a973765f39be5288c0",
            "Q4_K_M", 2491874688, "01999f17c39cc3074afae5e9c539bc82d45f2dd7faa3917c66cbef76fce8c0c2", BrowserCandidate: false,
            UpstreamFileName: "microsoft_Phi-4-mini-instruct-Q4_K_M.gguf", License: "MIT"),
        new("Qwen3 4B", General, "Qwen/Qwen3-4B-GGUF", "bc640142c66e1fdd12af0bd68f40445458f3869b",
            "Q4_K_M", 2497280256, "7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5", BrowserCandidate: false,
            UpstreamFileName: "Qwen3-4B-Q4_K_M.gguf"),
        new("Gemma 4 E2B Instruct", "Text download · see upstream files for the multimodal projector", "ggml-org/gemma-4-E2B-it-GGUF", "2a8538c2e2d4687953a86c422c7c623cfd022880",
            "Q4_0", 2841481184, "8e30dff3ac4c8434c49a7036fa15564bdbb6044e42bf04550bf1a096ad7e6a52", BrowserCandidate: false,
            UpstreamFileName: "gemma-4-E2B-it-Q4_0.gguf"),
        new("Gemma 4 E4B Instruct", "Text download · see upstream files for the multimodal projector", "ggml-org/gemma-4-E4B-it-GGUF", "8903cb408c7df39cde2ed15fac397e6d7be92951",
            "Q4_0", 4590807392, "a555b900214b477d8880e7832e0b8925e139b0159640036b09fe472b6f2097f2", BrowserCandidate: false,
            UpstreamFileName: "gemma-4-E4B-it-Q4_0.gguf"),
        new("Qwen3 8B", General, "Qwen/Qwen3-8B-GGUF", "7c41481f57cb95916b40956ab2f0b139b296d974",
            "Q4_K_M", 5027783488, "d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785", BrowserCandidate: false,
            UpstreamFileName: "Qwen3-8B-Q4_K_M.gguf"),
        new("Granite 4.2 8B", "Multilingual help", "ibm-granite/granite-4.2-8b-GGUF", "40810e10af3567962da08f06a982d795f4238bd5",
            "Q4_K_M", 5347917952, "16a9369d0805f80b7377d25d87f937a90c05dc04ad79173a52001e42c9aab311", BrowserCandidate: false,
            UpstreamFileName: "granite-4.2-8b-Q4_K_M.gguf")
    ];
}
