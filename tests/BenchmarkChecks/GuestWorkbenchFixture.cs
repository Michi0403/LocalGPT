using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using LocalGPT.Components.Shared;
using LocalGPT.BusinessObjects;
using LocalGPT.Hyperlight;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Keep the compiled workbench's control flow and expose DevExpress button labels without a browser circuit.
internal sealed class GuestWorkbenchFixture : IComponentActivator
{
    public static async Task<string> RenderAsync(ISessionSandboxExecutionService backend, Guid session, Guid? project)
    {
        using var services = new ServiceCollection().AddLogging().AddHttpClient()
            .AddSingleton(backend)
            .AddSingleton<IComponentActivator, GuestWorkbenchFixture>()
            .AddSingleton(new HyperlightRuntimeBundle(AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "test-packages"),
                OperatingSystem.IsWindows() ? "hluk.exe" : "hluk"))
            .AddSingleton(FaultProxy.For<ICodeDomSourceService>((_, _) => null))
            .AddSingleton(FaultProxy.For<ISupervisedTaskRunner>((_, _) => null))
            .AddSingleton(FaultProxy.For<INotificationService>((_, _) => null))
            .AddSingleton(FaultProxy.For<IComponentActivityService>((_, _) => null))
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(IsolatedCompilerWorkbench.ConversationId)] = session,
            [nameof(IsolatedCompilerWorkbench.ProjectId)] = project,
            [nameof(IsolatedCompilerWorkbench.GuestAuthors)] = new MultiModelCouncilModelCandidate[]
            {
                new("Fixture", "Local QA", "http://localhost:33333", true, true, false, null)
                    { RevisionDigest = "test-revision" }
            }
        });
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<IsolatedCompilerWorkbench>(parameters)).ToHtmlString());
    }

    public IComponent CreateInstance(Type componentType) => componentType == typeof(IsolatedCompilerWorkbench)
        ? new IsolatedCompilerWorkbench() : new Control();

    private sealed class Control : ComponentBase
    {
        [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Attributes { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (Attributes?.GetValueOrDefault("Text") is string text) builder.AddContent(0, text);
        }
    }
}
