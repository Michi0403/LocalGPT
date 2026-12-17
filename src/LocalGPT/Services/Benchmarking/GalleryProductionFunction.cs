using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Security.Cryptography;

namespace LocalGPT.Services.Benchmarking;

/// <summary>The registry binds approval to the complete plan, generator, optional deployment and settings.</summary>
public sealed class GalleryProductionFunction(ILocalAiRuntimeService media, GalleryPublicationService publications,
    GalleryProgress progress, IDxAiFunctionJsonService json, ILogger<GalleryProductionFunction> logger) : IDxAiFunctionHandler
{
    internal const string Name = "localai.gallery.create";
    public DxaichatFunctionInfo Descriptor { get; } = new(Name, "POST", "/api/dxai/functions/localai.gallery.create/invoke",
        "Render the entire reviewed gallery batch sequentially and assemble a native PublisherStudio publication.",
        "Provide the complete reviewed plan and installed image model. Optional GRAFT deployment must already be active.",
        "Generates new local media. Inspect all prompts and settings before approving. Does not publish or edit an open project.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true,
        Source: "DIHandler", ParameterSchemaJson: """{"type":"object","additionalProperties":false,"required":["modelInstallationId","plan"],"properties":{"modelInstallationId":{"type":"string","minLength":8,"maxLength":64},"width":{"type":"integer","minimum":256,"maximum":4096},"height":{"type":"integer","minimum":256,"maximum":4096},"steps":{"type":"integer","minimum":1,"maximum":200},"guidanceScale":{"type":"number","minimum":0,"maximum":30},"graftImageLoraDeploymentId":{"type":"string","format":"uuid"},"plan":{"type":"object","additionalProperties":false,"required":["title","introduction","background","text","accent","layout","navigation","entrance","frames"],"properties":{"title":{"type":"string","minLength":1,"maxLength":48},"introduction":{"type":"string","minLength":1,"maxLength":220},"background":{"type":"string","minLength":1,"maxLength":7},"text":{"type":"string","minLength":1,"maxLength":7},"accent":{"type":"string","minLength":1,"maxLength":7},"sectionAccents":{"type":"array","maxItems":6,"items":{"type":"string","maxLength":7}},"layout":{"type":"string","minLength":1,"maxLength":11},"navigation":{"type":"string","minLength":1,"maxLength":12},"entrance":{"type":"string","minLength":1,"maxLength":10},"frames":{"type":"array","minItems":1,"maxItems":12,"items":{"type":"object","required":["section","caption","prompt","seed"],"additionalProperties":false,"properties":{"section":{"type":"string","maxLength":18},"caption":{"type":"string","maxLength":100},"prompt":{"type":"string","maxLength":450},"seed":{"type":"integer","minimum":0,"maximum":2147483647}}}}}}}}""");

    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken)
    {
        var binding = json.Bind<GalleryBatch>(request.Parameters);
        if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
        var batch = binding.Value;
        var id = request.OperationId ?? Guid.NewGuid();
        var slides = new List<GalleryPublicationService.Slide>();
        try
        {
            publications.Validate(batch.Plan);
            var plan = batch.Plan!;
            if (batch.Steps is < 1 or > 200 || batch.Width is < 256 or > 4096 || batch.Height is < 256 or > 4096 ||
                !double.IsFinite(batch.GuidanceScale) || batch.GuidanceScale is < 0 or > 30 ||
                !media.GetInstalledModels().Any(m => m.InstallationId == batch.ModelInstallationId && m.Capabilities.Contains(LocalAiCapability.ImageGeneration)))
                return json.InvalidParameters("Check the installed model and batch settings.");
            await progress.StartAsync(id, plan.Frames.Length, cancellationToken);
            foreach (var frame in plan.Frames)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await media.GenerateImageAsync(new LocalAiImageGenerationRequest
                {
                    ModelInstallationId = batch.ModelInstallationId, GraftImageLoraDeploymentId = batch.GraftImageLoraDeploymentId,
                    Width = batch.Width, Height = batch.Height, Steps = batch.Steps, GuidanceScale = batch.GuidanceScale,
                    Prompt = frame.Prompt, Seed = frame.Seed
                }, cancellationToken);
                if (!result.Succeeded) throw new InvalidOperationException("Image generation failed.");
                await progress.AddAsync(id, slides.Count + 1, result, cancellationToken);
                slides.Add(new(result.ArtifactUrl, result.ArtifactSha256, frame.Section, frame.Caption));
            }
            var publication = await publications.CreateAsync(plan.Title, plan.Introduction, slides.ToArray(), cancellationToken, plan);
            await using var file = File.OpenRead(publication.FullPath);
            return json.FromMediaJob(new LocalAiRuntimeJobResult
            {
                JobId = id, Succeeded = true, Status = "Completed", ArtifactId = publication.ArtifactId,
                ArtifactFileName = publication.FileName, ArtifactUrl = publication.DownloadUrl,
                ArtifactSha256 = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken)),
                Message = $"Created {slides.Count} images and an editable PublisherStudio gallery."
            });
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("Gallery {Id} stopped after {Count} completed frames ({Reason}).", id, slides.Count, ex.GetType().Name);
            return new() { Status = "Failed", Error = $"Stopped after {slides.Count} frames. Review the saved results before repeating work." };
        }
    }
}
