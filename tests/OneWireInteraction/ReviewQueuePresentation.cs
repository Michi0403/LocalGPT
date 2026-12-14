using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Components.Shared;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal static class ReviewQueuePresentation
{
    internal const string Waiting = "Action queued.";
    internal const string Missing = "No action queued yet.";
    private const string Inconsistent = "Check the action before approving.";

    // Render the compiled card against the fixture services. Let DevExpress form templates pass through.
    private sealed class CardRenderer : IComponentActivator
    {
        public IComponent CreateInstance(Type type) => type == typeof(HumanCollaborationRequestCard)
            ? new HumanCollaborationRequestCard() : new Layout();

        private sealed class Layout : ComponentBase
        {
            [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Attributes { get; set; }
            protected override void BuildRenderTree(RenderTreeBuilder builder)
            {
                if (Attributes?.GetValueOrDefault("ChildContent") is RenderFragment content) builder.AddContent(0, content);
                if (Attributes?.GetValueOrDefault("Template") is Delegate template)
                    builder.AddContent(1, (RenderFragment?)template.DynamicInvoke([null]));
                if (Attributes?.GetValueOrDefault("Text") is string text) builder.AddContent(2, text);
            }
        }
    }

    private static async Task CheckNoteAsync(IServiceProvider source, HumanCollaborationRequest request, string? expected)
    {
        var dependencies = new ServiceCollection().AddLogging().AddSingleton<IComponentActivator, CardRenderer>();
        foreach (var property in typeof(HumanCollaborationRequestCard).GetProperties(
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Where(p => p.IsDefined(typeof(InjectAttribute))))
            dependencies.AddSingleton(property.PropertyType, source.GetRequiredService(property.PropertyType));
        await using var services = dependencies.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(HumanCollaborationRequestCard.Request)] = request
        });
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<HumanCollaborationRequestCard>(parameters)).ToHtmlString());
        var hasNote = html.Contains("data-testid=\"deferred-review-status\"", StringComparison.Ordinal);
        if (!html.Contains(request.Id.ToString(), StringComparison.Ordinal) || hasNote != (expected is not null) ||
            expected is not null && (!html.Contains(expected, StringComparison.Ordinal) ||
                !html.Contains("Decline and save", StringComparison.Ordinal)))
            throw new InvalidDataException($"Review card did not show the expected queue state ({expected ?? "unrelated"}).");
    }

    internal static async Task VerifyAsync(IServiceProvider source, HumanCollaborationRequest original, string? expected,
        CancellationToken token = default)
    {
        var collaboration = source.GetRequiredService<IHumanCollaborationService>();
        var all = await collaboration.GetSnapshotAsync(true, 200, token);
        var request = all.Requests.Single(row => row.Id == original.Id);
        if (!JsonSerializer.SerializeToUtf8Bytes(request).SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(original)))
            throw new InvalidDataException("Local display state changed a public request or its decision.");
        await CheckNoteAsync(source, request, expected);
        var pending = await collaboration.GetSnapshotAsync(false, 200, token);
        if (expected is not null)
            await CheckNoteAsync(source, pending.Requests.Single(row => row.Id == request.Id), expected);
        else if (pending.Requests.Any(row => row.Id == request.Id))
            throw new InvalidDataException("A resolved decision returned to the pending queue.");
        foreach (var feedback in pending.Requests.Where(row => row.OperationKey == "human.decline.feedback"))
            await CheckNoteAsync(source, feedback, null);
    }

    // Only the disposable 1-Wire host gets these unrelated, unapproved queue rows.
    internal static async Task VerifyControlsAsync(IServiceProvider services)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = limit.Token;
        await using var scope = services.CreateAsyncScope();
        var source = scope.ServiceProvider;
        var collaboration = source.GetRequiredService<IHumanCollaborationService>();
        var words = source.GetRequiredService<ILocalGptVocabularyService>().Get();
        var factory = source.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = await factory.CreateDbContextAsync(token);
        var expectations = new Dictionary<Guid, string?>();
        var now = DateTime.UtcNow;
        void Add(string? expected, Action<HumanCollaborationRequest, DeferredDxAiInvocation>? change = null)
        {
            var card = new HumanCollaborationRequest
            {
                Source = "DxAiFunctionRegistry", CouncilRunId = Guid.NewGuid(), UpdatedAtUtc = now,
                RequestKind = words.HumanRequestApproval, Status = words.HumanStatusPending,
                OperationKey = "dxai.function.organic.plugin.invoke", CorrelationId = Guid.NewGuid().ToString("N")
            };
            var action = new DeferredDxAiInvocation
            {
                ApprovalRequestId = card.Id, CouncilRunId = card.CouncilRunId, FunctionName = "organic.plugin.invoke",
                CorrelationId = card.CorrelationId, Status = words.DeferredPendingApproval
            };
            change?.Invoke(card, action);
            expectations.Add(card.Id, expected);
            db.HumanCollaborationRequests.Add(card);
            if (expected != Missing) db.DeferredDxAiInvocations.Add(action);
        }
        Add(Waiting);
        Add(Missing);
        Add(Inconsistent, (_, action) => action.CouncilRunId = Guid.NewGuid());
        Add(Inconsistent, (_, action) => action.CorrelationId = Guid.NewGuid().ToString("N"));
        Add(Inconsistent, (_, action) => action.FunctionName = "codegen.review.execute");
        Add(Inconsistent, (_, action) => action.Status = words.DeferredDeclined);
        Add(Inconsistent, (_, action) => action.AttemptCount = 1);
        Add(null, (card, _) => card.RequestKind = words.HumanRequestGuidance);
        Add(null, (card, _) => card.Source = "other");
        Add(null, (card, _) => card.CouncilRunId = null);
        Add(null, (card, _) => card.OperationKey = "council.model.exclude-next-run.fixture");
        await db.SaveChangesAsync(token);
        var snapshot = await collaboration.GetSnapshotAsync(false, 200, token);
        var controls = snapshot.Requests.Where(row => expectations.ContainsKey(row.Id)).ToList();
        if (!controls.Select(row => row.Id).SequenceEqual(expectations.Keys.Order()))
            throw new InvalidDataException("Inbox ordering or cardinality changed for equal timestamps.");
        foreach (var card in controls) await CheckNoteAsync(source, card, expectations[card.Id]);
        var page = await collaboration.GetSnapshotAsync(false, 3, token);
        if (!page.Requests.Select(row => row.Id).SequenceEqual(snapshot.Requests.Take(3).Select(row => row.Id)))
            throw new InvalidDataException("The queue join changed the first page of the inbox.");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            await collaboration.GetSnapshotAsync(false, 3, cancelled.Token);
            throw new InvalidDataException("Cancelled snapshot completed.");
        }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
        Console.WriteLine("Passed queue visibility, scope mismatches, stable inbox paging and cancellation.");
    }
}
