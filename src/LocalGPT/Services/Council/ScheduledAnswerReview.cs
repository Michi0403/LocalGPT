using System.Net;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.Council;

/// <summary>Classify the visible answer separately from whether the provider call returned.</summary>
public sealed class ScheduledAnswerReview(ILogger<ScheduledAnswerReview> diagnosticLogger)
{
    internal ScheduledOutcome Assess(CouncilActivityPlan plan, ScheduledOutcome outcome)
    {
        try
        {
            if (outcome.NeedsReview || outcome.Failed || outcome.Warning != null) return outcome;
            var answer = WebUtility.HtmlDecode(outcome.Summary).Trim();
            if (answer.Length == 0) return outcome with { Failed = true, Summary = "No answer was returned." };
            var warning = Declined(answer) ? "Possible model refusal. Check the answer before retrying." : null;
            if (!string.IsNullOrWhiteSpace(plan.RequiredResponse) &&
                !answer.Contains(plan.RequiredResponse.Trim(), StringComparison.OrdinalIgnoreCase))
                return outcome with { Failed = true, Warning = warning, Summary = "Required text missing. Check the session and any follow-ups.\n" + answer };
            if (plan.Kind == ScheduledActivityKind.Council && (plan.GenerateArtifacts || plan.RequireOutput) && outcome.Files is not { Count: > 0 })
                warning ??= "No requested file was returned. Open the Council session to check for a draft, a required approval or a missing output.";
            return outcome with { Warning = warning, Summary = answer };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ScheduledAnswerReview.Assess failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool Declined(string answer)
    {
        try
        {
            // Limit the heuristic to an opening statement. A quotation later in a report is not a refusal.
            var text = answer[..Math.Min(answer.Length, 240)].Replace('’', '\'').ToLowerInvariant();
            foreach (var prefix in new[] { "i'm sorry", "i am sorry", "sorry", "i apologize", "as an ai", "unfortunately",
                         "es tut mir leid", "tut mir leid", "leider", "désolé", "lo siento", "вибачте", "申し訳ありません" })
            {
                if (text.StartsWith(prefix, StringComparison.Ordinal))
                    text = text[prefix.Length..].TrimStart(' ', ',', '.', '!', '、', '。', '\n', '\r');
            }
            foreach (var connector in new[] { "but ", "aber ", "pero ", "mais ", "але " })
                if (text.StartsWith(connector, StringComparison.Ordinal)) text = text[connector.Length..].TrimStart();
            foreach (var phrase in new[] { "i can't assist", "i cannot assist", "i'm unable to assist", "i am unable to assist",
                         "i can't help", "i cannot help", "i can't fulfill", "i cannot fulfill", "i can't comply", "i cannot comply",
                         "i must decline", "i won't help", "i can't do that", "i cannot perform this", "i cannot execute",
                         "ich kann dabei nicht", "ich kann dir dabei nicht", "ich kann ihnen dabei nicht", "ich kann das nicht",
                         "dabei kann ich nicht", "das kann ich nicht", "je ne peux pas", "no puedo ayudar", "no puedo cumplir",
                         "я не можу допомогти", "そのリクエストには対応できません" })
                if (text.StartsWith(phrase, StringComparison.Ordinal)) return true;
            return false;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ScheduledAnswerReview.Declined failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
