using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Use the actual Council workflow and isolate the planning phase from generation permissions.</summary>
public sealed class GalleryCouncil(IMultiModelCouncilService councils, IProviderModelRuntimeService providers,
    IDxAiFunctionRegistry functions, ILocalAiRuntimeService runtime, GalleryPublicationService publications, ILogger<GalleryCouncil> logger)
{
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web) { MaxDepth = 12, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    internal async Task<MultiModelCouncilModelCandidate[]> ModelsAsync(CancellationToken token)
    {
        try
        {
            return (await providers.GetCandidatesAsync(token)).Where(m => m.IsInstalled && m.IsLocal && m.ToReference().CanParticipateInChat)
            .OrderBy(x => x.DisplayName).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryCouncil.ModelsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<(Guid Id, GalleryPlan? Plan)> PlanAsync(string brief, MultiModelCouncilModelCandidate author,
        MultiModelCouncilModelCandidate? reviewer, int count, CancellationToken token)
    {
        try
        {
        if (count is < 1 or > 12 || string.IsNullOrWhiteSpace(brief) || brief.Length > 2500) throw new ArgumentException();
        var current = await ModelsAsync(token);
        var selected = new[] { author, reviewer }.OfType<MultiModelCouncilModelCandidate>().DistinctBy(m => m.SelectionKey)
            .Select(m => current.Single(c => c.SelectionKey == m.SelectionKey && c.RevisionDigest == m.RevisionDigest).ToReference()).ToList();
        var id = Guid.NewGuid();
        var specification = $$"""
            Design an editable PublisherStudio gallery website. User brief:
            {{brief}}
            Final delivery contract: a single flat JSON object, no prose. Required keys:
            title (1-48 chars), introduction (1-220 chars), background and text (one #RRGGBB string each), accent (one contrasting #RRGGBB string or one per section in first appearance order),
            navigation (choose "tabs" or "underline"), layout (choose "image-left" or "image-right"), entrance (choose "Fade", "Float", "Zoom" or "Fly"),
            frames (array of exactly {{count}} objects). Every frame has section (a short menu label up to 18 chars, identical within each gallery),
            caption (specific descriptive alt text up to 100 chars), prompt (one self-contained visual prompt, up to 450 chars), seed (positive integer).
            Use at most six sections. Use single-line values only. Design every field yourself. No code, URLs, credentials or tools.
            """;
        var result = await councils.RunAsync(new MultiModelCouncilRequest
        {
            RunId = id, ChatRunId = id, Title = "PublisherStudio gallery design", Prompt = specification,
            GoalText = brief, UseOrganicCouncilWorkflow = true, CouncilTeamKey = "publisher-gallery", PreserveSelectedTeam = true,
            ModelSelections = selected, ModelNames = selected.Select(m => m.ModelName).ToList(),
            BaseUri = selected[0].Endpoint, MaxRounds = 1, MaxParallelModels = 1, MaxOutputTokens = 2600,
            MaxContextTokens = 8192, ModelTimeoutSeconds = 600, IncludeMemory = false, SaveToMemory = true,
            GenerateImplementationArtifact = false, KeyaccountReviewEnabled = false
        }, token);
        return (id, ReadProposal(result.FinalAnswer ?? "", count, id));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryCouncil.PlanAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal GalleryPlan? ReadProposal(string answer, int count, Guid? id = null)
    {
        try
        {
            var first = answer.IndexOf('{');
            var last = answer.LastIndexOf('}');
            if (first < 0 || last <= first || last - first > 32768) return null;
            if (JsonNode.Parse(answer[first..(last + 1)], documentOptions: new() { MaxDepth = 12, AllowDuplicateProperties = false }) is not JsonObject node)
                return null;
            if (node["accent"] is JsonArray colors)
            {
                if (colors.Count is < 1 or > 6 || node.ContainsKey("sectionAccents")) return null;
                node["accent"] = colors[0]?.DeepClone();
                if (colors.Count > 1) node["sectionAccents"] = colors.DeepClone();
            }
            var proposed = node.Deserialize<GalleryPlan>(json);
            if (proposed?.Frames?.Length != count) return null;
            publications.Validate(proposed);
            return proposed;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            logger.LogWarning("Gallery Council {RunId} produced a proposal that needs review ({Reason}).", id, ex.GetType().Name);
            return null;
        }
    }

    internal async Task<string> QueueAsync(GalleryBatch batch, Guid? conversation, CancellationToken token)
    {
        try
        {
            publications.Validate(batch.Plan);
            var probe = await runtime.ProbeAsync(token);
            if (!probe.ProbeSucceeded || probe.RestartRequired) return "RuntimeUnavailable";
            var receipt = await functions.InvokeAsync(GalleryProductionFunction.Name, new DxAiFunctionInvocationRequest
            {
                RequestedBy = "Gallery Council", ConversationId = conversation,
                Parameters = JsonSerializer.SerializeToElement(batch, json)
            }, token);
            return receipt.Status;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryCouncil.QueueAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
