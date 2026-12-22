using System.Globalization;
using System.Net;
using System.Text.Json;

namespace LocalGPT.Services;

internal enum BenchmarkAnswerCheck
{
    None,
    CSharpLoopBound,
    StructuredSettings
}

/// <summary>Deterministic checks for the built-in direct-provider smoke exercises.</summary>
internal sealed class ProviderBenchmarkAnswerChecks(ILogger diagnosticLogger)
{
    // Ollama emits safe display fragments. Other provider clients return raw text.
    // A second decode would change literal entity-like text inside an argument.
    internal string ToSemanticText(string answer, bool displayEncoded)
    {
        try
        {
            return displayEncoded ? WebUtility.HtmlDecode(answer) : answer;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ProviderBenchmarkAnswerChecks.ToSemanticText failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool? Check(BenchmarkAnswerCheck check, string answer)
    {
        try
        {
            return check switch
    {
        BenchmarkAnswerCheck.CSharpLoopBound => HasCorrectLoopBound(answer),
        BenchmarkAnswerCheck.StructuredSettings => HasStructuredSettings(answer),
        _ => null
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ProviderBenchmarkAnswerChecks.Check failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool HasCorrectLoopBound(string answer)
    {
        try
        {
            // Explanations can quote the bug. Evaluate the final proposed header using the exercise's fixed body.
            var header = FindFinalLoopHeader(answer);
            var clauses = header.Split(';', StringSplitOptions.TrimEntries);
            if (clauses.Length != 3)
                return false;

            var initializer = clauses[0].Split('=', StringSplitOptions.TrimEntries);
            if (initializer.Length != 2 || initializer[1] != "1")
                return false;
            var variable = initializer[0].AsSpan();
            var separator = variable.IndexOfAny(" \t\n\r");
            if (separator >= 0 && (variable[..separator].SequenceEqual("int") || variable[..separator].SequenceEqual("var")))
                variable = variable[separator..].Trim();
            if (variable.IsEmpty || (!char.IsLetter(variable[0]) && variable[0] != '_') ||
                variable.ToString().Any(character => !char.IsLetterOrDigit(character) && character != '_'))
                return false;

            var condition = clauses[1].AsSpan();
            var lessThan = condition.IndexOf('<');
            if (lessThan < 0 || !condition[..lessThan].TrimEnd().SequenceEqual(variable))
                return false;
            var boundText = condition[(lessThan + 1)..];
            var inclusive = boundText.StartsWith("=");
            if (inclusive)
                boundText = boundText[1..];
            if (!int.TryParse(boundText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bound))
                return false;

            var increment = clauses[2].AsSpan();
            if (increment.StartsWith("++"))
            {
                if (!increment[2..].TrimStart().SequenceEqual(variable))
                    return false;
            }
            else
            {
                if (!increment.StartsWith(variable))
                    return false;
                var operation = increment[variable.Length..].TrimStart();
                if (!operation.SequenceEqual("++") && !(operation.StartsWith("+=") && operation[2..].TrimStart().SequenceEqual("1")))
                    return false;
            }

            var lastIncluded = inclusive ? bound : bound - 1;
            return lastIncluded == 5;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ProviderBenchmarkAnswerChecks.HasCorrectLoopBound failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string FindFinalLoopHeader(string answer)
    {
        try
        {
            var remaining = answer.AsSpan();
            for (var index = remaining.LastIndexOf("for", StringComparison.Ordinal); index >= 0;
                 index = remaining.LastIndexOf("for", StringComparison.Ordinal))
            {
                var afterKeyword = remaining[(index + 3)..].TrimStart();
                if ((index == 0 || (!char.IsLetterOrDigit(remaining[index - 1]) && remaining[index - 1] != '_')) &&
                    afterKeyword.StartsWith("("))
                {
                    var closing = afterKeyword.IndexOf(')');
                    return closing >= 0 ? afterKeyword[1..closing].ToString() : string.Empty;
                }
                remaining = remaining[..index];
            }
            return string.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ProviderBenchmarkAnswerChecks.FindFinalLoopHeader failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool HasStructuredSettings(string answer)
    {
        try
        {
            var json = answer.Trim();
            if (json.StartsWith("```", StringComparison.Ordinal) && json.EndsWith("```", StringComparison.Ordinal))
            {
                var firstNewline = json.IndexOf('\n');
                if (firstNewline < 0 || firstNewline >= json.Length - 3)
                    return false;
                json = json[(firstNewline + 1)..^3].Trim();
            }

            try
            {
                using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
                var settings = document.RootElement;
                return settings.ValueKind == JsonValueKind.Object &&
                    IsPositiveInteger(settings, "contextTokens") && IsPositiveInteger(settings, "outputTokens") &&
                    IsPositiveInteger(settings, "parallelModels") && settings.GetProperty("outputTokens").GetInt32() <= settings.GetProperty("contextTokens").GetInt32() &&
                    settings.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(reason.GetString());
            }
            catch (JsonException)
            {
                return false;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ProviderBenchmarkAnswerChecks.HasStructuredSettings failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsPositiveInteger(JsonElement settings, string name)
    {
        try
        {
            return settings.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var count) && count > 0;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ProviderBenchmarkAnswerChecks.IsPositiveInteger failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

}
