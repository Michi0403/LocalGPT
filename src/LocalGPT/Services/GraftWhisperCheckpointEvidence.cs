namespace LocalGPT.Services;

internal sealed class GraftWhisperCheckpointEvidence(GraftImageLoraDeploymentStore files)
{
    internal async Task<IReadOnlyList<GraftImageLoraDeploymentStore.FileDigest>> InspectAsync(string root, string approvedWeights,
        CancellationToken cancellationToken)
    {
        files.EnsureRegular(root, root, expectDirectory: true);
        var names = new[] { "added_tokens.json", "config.json", "generation_config.json", "merges.txt", "model.safetensors",
            "normalizer.json", "preprocessor_config.json", "special_tokens_map.json", "tokenizer.json", "tokenizer_config.json", "vocab.json" };
        var receipts = new List<GraftImageLoraDeploymentStore.FileDigest>();
        foreach (var file in names)
        {
            var path = Path.Combine(root, file);
            files.EnsureRegular(root, path, expectDirectory: false);
            var isWeights = file == "model.safetensors";
            var length = new FileInfo(path).Length;
            if (length <= 0 || length > (isWeights ? 256L : 4L) * 1024 * 1024)
                throw new InvalidOperationException("A Whisper checkpoint file is outside the maintained size limits.");
            var hash = await files.HashAsync(path, cancellationToken).ConfigureAwait(false);
            if (isWeights && !string.Equals(hash, approvedWeights, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The installed Whisper safetensors do not match the approved checkpoint weights.");
            receipts.Add(new(file, hash));
        }
        return receipts;
    }
}
