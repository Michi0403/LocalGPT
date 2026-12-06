using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Components.Shared;
using LocalGPT.Services.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

internal static class NativeToolReceipts
{
    internal static async Task VerifyAsync(IDbContextFactory<LocalGptMemoryDbContext> factory,
        CouncilLearningCandidateService learning, TestPolicy settings, MultiModelCouncilResult run, ProviderModelReference route)
    {
        var audit = new DxAiFunctionInvocationAuditService(new Initialized(), factory, null!, learning,
            NullLogger<DxAiFunctionInvocationAuditService>.Instance);
        var binding = (CouncilExecutionIdentity)run.GetType().GetMethod("ExecutionIdentity", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(run, [])!;
        var context = new AmbientLocalGptContextSnapshot("fixture", "Council", "Codex testing", CouncilRunId: run.RunId,
            CouncilRound: 2, Phase: "Native schema repair") { ExecutionIdentity = binding };
        var request = new DxAiFunctionInvocationRequest { AutomaticInvocation = true,
            Parameters = JsonSerializer.SerializeToElement(new { text = "PRIVATE_PAYLOAD_SENTINEL" }) };
        var property = request.GetType().GetProperty("NativeCouncilParticipant", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var participant = Activator.CreateInstance(property.PropertyType, [run.RunId, "Translator", route.SelectionKey, route.RevisionDigest]);
        var target = "localgpt.text.json.translate";
        var failure = new DxAiFunctionInvocationResult { FunctionName = target, Status = "InvalidParameters",
            DescriptorReadOnly = true, HandlerDispatched = false, SchemaHash = new string('A', 64) };
        var success = new DxAiFunctionInvocationResult { FunctionName = target, Status = "Translated", Succeeded = true,
            DescriptorReadOnly = true, HandlerDispatched = true, SchemaHash = failure.SchemaHash };
        await audit.RecordAsync(failure, request, context);
        property.SetValue(request, participant);
        await audit.RecordAsync(failure, request, context with { ExecutionIdentity = new(binding.ChatRunId, binding.ProjectId, binding.ProjectRevisionId) });
        settings.Enabled = false;
        await audit.RecordAsync(failure, request, context);
        settings.Enabled = true;
        await audit.RecordAsync(failure, request, context with { CouncilRunId = Guid.NewGuid() });
        await audit.RecordAsync(failure, request, context with { ExecutionIdentity = context.ExecutionIdentity! with { ProjectId = Guid.NewGuid() } });
        failure.Status = "DisabledByUserPolicy";
        await audit.RecordAsync(failure, request, context);
        failure.Status = "InvalidParameters";
        failure.DescriptorReadOnly = false;
        await audit.RecordAsync(failure, request, context);
        failure.DescriptorReadOnly = true;
        if ((await learning.GetEvidenceAsync()).Any(row => row.EvidenceKind == "NativeParameterValidation"))
            throw new InvalidOperationException("An unsigned, opted-out, misattributed, consequential or policy-blocked call became a native schema observation.");

        await audit.RecordAsync(failure, request, context);
        await audit.RecordAsync(success, request, context);
        await audit.RecordAsync(success, request, context);
        var candidate = (await learning.GetCandidatesAsync()).Single(c => c.Evidence.Any(r => r.Evaluator == "dx.native.parameters/" + target));
        if (candidate.Evidence.Count != 2 || !candidate.Evidence.Select(r => r.Passed).Order().SequenceEqual(new bool?[] { false, true }) ||
            candidate.Evidence.Any(r => r.RunId != run.RunId || r.ChatRunId != run.ChatRunId || r.Role != "Translator" ||
                r.ProjectId != run.ProjectId || r.ProjectRevisionId != run.ProjectRevisionId || r.RouteKey != route.SelectionKey ||
                r.ModelRevision != route.RevisionDigest || r.RelatedSourceSha256 != failure.SchemaHash || r.Round != 2 || r.Phase != context.Phase) ||
            JsonSerializer.Serialize(candidate).Contains("PRIVATE_PAYLOAD_SENTINEL"))
            throw new InvalidOperationException("Persisted native failure and corrected call lost scope, privacy, deduplication or candidate grouping.");
        if ((await audit.GetOperationAsync(failure.OperationId))?.Status != "InvalidParameters" ||
            (await audit.GetOperationAsync(success.OperationId))?.Status != "Translated")
            throw new InvalidOperationException("SQLite no longer contains both native registry operation receipts.");
        await VerifyDigestLabelsAsync(candidate.Evidence[0]);
    }

    private static async Task VerifyDigestLabelsAsync(CouncilLearningEvidence native)
    {
        var view = new CouncilLearningCandidates();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var localization = DispatchProxy.Create<ILocalGptLocalizationService, TestPolicy>();
        view.GetType().GetProperty("Localization", flags)!.SetValue(view, localization);
        var fragment = view.GetType().GetMethod("ReceiptDigests", flags)!;
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        async Task<string> Render(CouncilLearningEvidence receipt, bool related) =>
            await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<DigestMarkup>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(DigestMarkup.Content)] = fragment.Invoke(view, [receipt, related])
                }))).ToHtmlString());

        foreach (var related in new[] { false, true })
        {
            var html = await Render(native, related);
            if (!html.Contains($"Operation ID SHA-256 <code>{native.SourceSha256}</code>") ||
                !html.Contains($"Parameter schema SHA-256 <code>{native.RelatedSourceSha256}</code>") ||
                html.Contains("Response SHA-256"))
                throw new InvalidOperationException("The native operation or schema digest was mislabeled.");
        }
        var response = new CouncilLearningEvidence { EvidenceKind = "StructuredResponse", SourceSha256 = "response-digest",
            RelatedSourceSha256 = "related-digest" };
        var primary = await Render(response, false);
        var observation = await Render(response, true);
        if (!primary.Contains("Response SHA-256 <code>response-digest</code>") || primary.Contains("Operation ID SHA-256") ||
            !observation.Contains("Source SHA-256 <code>response-digest</code>") ||
            !observation.Contains("Related source SHA-256 <code>related-digest</code>"))
            throw new InvalidOperationException("A structured response or related observation lost its digest label.");
    }

    private sealed class DigestMarkup : ComponentBase
    {
        [Parameter] public RenderFragment? Content { get; set; }
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Content);
    }

    private sealed class Initialized : IDatabaseInitializationService
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
