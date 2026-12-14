using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Preserves the original Apple silicon comparison entry points for MLX callers.</summary>
public sealed class MlxExchangeTrial(LearningExchange library, ILocalAiRuntimeService runtime,
    PythonTaskOrchestrationService jobs, IWebHostEnvironment environment, IPlatformRuntimeService platform)
    : TextExchangeTrial(library, runtime, jobs, environment, platform);
