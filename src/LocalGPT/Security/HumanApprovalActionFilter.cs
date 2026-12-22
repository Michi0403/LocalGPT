using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Reflection;

namespace LocalGPT.Security;

/// <summary>
/// Represents a human approval action application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="operationKey">Operation key value supplied to the human approval action operation and used when producing its result.</param>
/// <param name="title">Title value supplied to the human approval action operation and used when producing its result.</param>
/// <param name="description">Description value supplied to the human approval action operation and used when producing its result.</param>
/// <param name="riskLevel">Risk level value supplied to the human approval action operation and used when producing its result.</param>
/// <param name="requestedRole">Requested role value supplied to the human approval action operation and used when producing its result.</param>
/// <param name="requiredBeforeCompletion">Value indicating whether required before completion should apply to this operation.</param>
/// <param name="collaboration">Human collaboration service dependency used by the human approval action workflow to provide the corresponding application capability.</param>
/// <param name="ambientContext">Ambient local gpt context dependency used by the human approval action workflow to provide the corresponding application capability.</param>
/// <param name="approvalExecutionContext">Human approval execution context dependency used by the human approval action workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
/// <param name="jsonText">Json text service dependency used by the human approval action workflow to provide the corresponding application capability.</param>
public sealed class HumanApprovalActionFilter(
    string operationKey,
    string title,
    string description,
    string riskLevel,
    string requestedRole,
    bool requiredBeforeCompletion,
    IHumanCollaborationService collaboration,
    IAmbientLocalGptContext ambientContext,
    IHumanApprovalExecutionContext approvalExecutionContext,
    IJsonTextService jsonText,
    ILogger<HumanApprovalActionFilter> logger) : IAsyncActionFilter
{
    /// <summary>
    /// Stores the internal fingerprint JSON options state used by <see cref="HumanApprovalActionFilter"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions FingerprintJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true
    };
    /// <summary>
    /// Stores the in-memory confirmation member names collection maintained internally by <see cref="HumanApprovalActionFilter"/> for its current workflow state.
    /// </summary>
    private readonly HashSet<string> ConfirmationMemberNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "userConfirmed",
        "UserConfirmedBuild"
    };

    /// <summary>
    /// Handles the action execution async lifecycle or event notification for <see cref="HumanApprovalActionFilter"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the human approval action operation and used when producing its result.</param>
    /// <param name="next">Next value supplied to the human approval action operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        try
        {
            var fingerprint = BuildFingerprint(context);
            var correlationId = $"controller:{operationKey}:{fingerprint}";
            var ambient = ambientContext.Current;
            var gate = await collaboration.AuthorizeOrEnqueueAsync(
                new HumanApprovalRequestSpec(
                    correlationId,
                    operationKey,
                    title,
                    description,
                    riskLevel,
                    $"{context.Controller.GetType().Name}.{context.ActionDescriptor.DisplayName}",
                    ambient.ActorDisplayName,
                    requestedRole,
                    ambient.CouncilRunId,
                    ambient.CouncilRound + 1,
                    requiredBeforeCompletion,
                    IsSensitive: true,
                    ParameterFingerprint: fingerprint),
                directHumanConfirmation: false,
                context.HttpContext.RequestAborted).ConfigureAwait(false);

            if (gate.IsDeclined)
            {
                context.Result = new ObjectResult(new
                {
                    Status = gate.Status,
                    gate.RequestId,
                    gate.Message,
                    gate.DecisionReason,
                    CorrelationId = gate.CorrelationId
                })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }

            if (!gate.IsAuthorized || gate.RequestId is not Guid requestId)
            {
                context.Result = new ObjectResult(new
                {
                    Status = gate.Status,
                    gate.RequestId,
                    gate.Message,
                    CorrelationId = gate.CorrelationId,
                    RetryAfterApproval = true
                })
                {
                    StatusCode = StatusCodes.Status202Accepted
                };
                return;
            }

            var profile = await collaboration.GetProfileAsync(context.HttpContext.RequestAborted).ConfigureAwait(false);
            ApplyLegacyConfirmationFlags(context);

            using var approvalScope = approvalExecutionContext.PushHumanApproval(
                profile.Id,
                profile.DisplayName,
                requestId,
                $"Controller approval: {operationKey}",
                gate.CorrelationId,
                ambient.CouncilRunId,
                ambient.CouncilRound,
                ambient.Phase);
            logger.LogInformation(
                "Executing approved controller operation {OperationKey} under approval request {RequestId}; arguments were omitted from logs.",
                operationKey,
                requestId);
            await next().ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HumanApprovalActionFilter.OnActionExecutionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Builds fingerprint for <see cref="HumanApprovalActionFilter"/>, keeping the operation consistent with the state and invariants of the surrounding human approval action workflow.
    /// </summary>
    /// <param name="context">Context value supplied to the human approval action operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildFingerprint(ActionExecutingContext context)
    {
        try
        {
            var builder = new StringBuilder()
                .Append(context.HttpContext.Request.Method)
                .Append('|')
                .Append(context.HttpContext.Request.Path.Value);

            foreach (var route in context.RouteData.Values.OrderBy(item => item.Key, StringComparer.Ordinal))
                builder.Append('|').Append(route.Key).Append('=').Append(route.Value);

            var serviceArgumentNames = context.ActionDescriptor.Parameters
                .Where(parameter => parameter.BindingInfo?.BindingSource == BindingSource.Services)
                .Select(parameter => parameter.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var argument in context.ActionArguments
                         .Where(item => item.Value is not CancellationToken &&
                             !string.Equals(item.Key, "userConfirmed", StringComparison.OrdinalIgnoreCase) &&
                             !serviceArgumentNames.Contains(item.Key))
                         .OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                builder.Append('|').Append(argument.Key).Append('=');
                AppendFingerprintValue(builder, argument.Value);
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HumanApprovalActionFilter.BuildFingerprint failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs append fingerprint value for <see cref="HumanApprovalActionFilter"/>, keeping the operation consistent with the state and invariants of the surrounding human approval action workflow.
    /// </summary>
    /// <param name="builder">Builder value supplied to the human approval action operation and used when producing its result.</param>
    /// <param name="value">Value value supplied to the human approval action operation and used when producing its result.</param>
    private void AppendFingerprintValue(StringBuilder builder, object? value)
    {
        try
        {
            var node = value is null
                ? null
                : JsonSerializer.SerializeToNode(value, value.GetType(), FingerprintJsonOptions);
            RemoveConfirmationMembers(node);
            builder.Append(jsonText.SerializeNode(node, FingerprintJsonOptions));
        }
        catch
        {
            logger.LogDebug("HumanApprovalActionFilter.AppendFingerprintValue handled an exception.");

            builder.Append(value?.GetType().FullName ?? "null");
        }
    }

    /// <summary>
    /// Removes confirmation members for <see cref="HumanApprovalActionFilter"/>, keeping the operation consistent with the state and invariants of the surrounding human approval action workflow.
    /// </summary>
    /// <param name="node">Node value supplied to the human approval action operation and used when producing its result.</param>
    private void RemoveConfirmationMembers(JsonNode? node)
    {
        try
        {
            if (node is JsonObject jsonObject)
            {
                foreach (var propertyName in jsonObject.Select(item => item.Key).ToList())
                {
                    if (ConfirmationMemberNames.Contains(propertyName))
                    {
                        jsonObject.Remove(propertyName);
                        continue;
                    }
                    RemoveConfirmationMembers(jsonObject[propertyName]);
                }
                return;
            }

            if (node is JsonArray jsonArray)
            {
                foreach (var child in jsonArray)
                    RemoveConfirmationMembers(child);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HumanApprovalActionFilter.RemoveConfirmationMembers failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Applies legacy confirmation flags for <see cref="HumanApprovalActionFilter"/>, keeping the operation consistent with the state and invariants of the surrounding human approval action workflow.
    /// </summary>
    /// <param name="context">The action being dispatched under the consumed grant.</param>
    private void ApplyLegacyConfirmationFlags(ActionExecutingContext context)
    {
        try
        {
            var actionArguments = context.ActionArguments;
            // MVC can omit an unbound query argument and apply its default only when invoking the action.
            var confirmationParameter = context.ActionDescriptor.Parameters.FirstOrDefault(parameter =>
                parameter.ParameterType == typeof(bool) &&
                string.Equals(parameter.Name, "userConfirmed", StringComparison.OrdinalIgnoreCase));
            if (confirmationParameter is not null)
                actionArguments[confirmationParameter.Name] = true;

            foreach (var argumentName in actionArguments.Keys.ToList())
            {
                var argument = actionArguments[argumentName];
                if (argument is null)
                    continue;

                SetBooleanProperty(argument, "UserConfirmed", true);
                if (GetBooleanProperty(argument, "BuildAfterGeneration"))
                    SetBooleanProperty(argument, "UserConfirmedBuild", true);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HumanApprovalActionFilter.ApplyLegacyConfirmationFlags failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Retrieves boolean property for <see cref="HumanApprovalActionFilter"/>, keeping the operation consistent with the state and invariants of the surrounding human approval action workflow.
    /// </summary>
    /// <param name="instance">Instance value supplied to the human approval action operation and used when producing its result.</param>
    /// <param name="propertyName">Property name value supplied to the human approval action operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool GetBooleanProperty(object instance, string propertyName)
    {
        try
        {
            var property = instance.GetType().GetProperty(
                propertyName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
            return property?.PropertyType == typeof(bool) && property.GetValue(instance) is true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HumanApprovalActionFilter.GetBooleanProperty failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Sets boolean property for <see cref="HumanApprovalActionFilter"/>, keeping the operation consistent with the state and invariants of the surrounding human approval action workflow.
    /// </summary>
    /// <param name="instance">Instance value supplied to the human approval action operation and used when producing its result.</param>
    /// <param name="propertyName">Property name value supplied to the human approval action operation and used when producing its result.</param>
    /// <param name="value">Value indicating whether value should apply to this operation.</param>
    private void SetBooleanProperty(object instance, string propertyName, bool value)
    {
        try
        {
            var property = instance.GetType().GetProperty(
                propertyName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);
            if (property?.CanWrite == true && property.PropertyType == typeof(bool))
                property.SetValue(instance, value);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HumanApprovalActionFilter.SetBooleanProperty failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
