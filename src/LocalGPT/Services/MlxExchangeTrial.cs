using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Preserves the original Apple silicon comparison entry points for MLX callers.</summary>
public sealed class MlxExchangeTrial(ILogger<MlxExchangeTrial> logger, LearningExchange library, ILocalAiRuntimeService runtime,
    PythonTaskOrchestrationService jobs, IWebHostEnvironment environment, IPlatformRuntimeService platform)
    : TextExchangeTrial(logger, library, runtime, jobs, environment, platform);
