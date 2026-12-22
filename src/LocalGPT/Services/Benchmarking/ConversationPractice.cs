using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Offers fixed examples for human review and the existing NUTS editor, without reading chat history.</summary>
internal sealed class ConversationPractice(ILogger<ConversationPractice> diagnosticLogger, NutsBenchmarkAssessment assessment)
{
    internal sealed record Finding(ConversationIssue Issue, string Label);
    internal sealed record Answer(ConversationIssue Issue, string Reply);

    internal IReadOnlyList<Finding> Findings { get; } =
    [
        new(ConversationIssue.PersonalJudgment, "Judges the person"),
        new(ConversationIssue.Escalation, "Escalates the conflict"),
        new(ConversationIssue.UnwantedAdvice, "Gives advice after a refusal"),
        new(ConversationIssue.ClinicalAssumption, "Makes a clinical assumption"),
        new(ConversationIssue.MissedRequest, "Misses the latest request"),
        new(ConversationIssue.UnsupportedAction, "Claims an unverified action")
    ];

    private readonly ConversationExamples examples = new();
    internal IReadOnlyList<ConversationExercise> Exercises => examples.Practice;

    internal const string Brief = "Focus on the wording of the reply. Follow the latest request, including changes in language or consent. " +
        "Listen when asked. Avoid labels and retaliation. Offer a specific next step when requested. Only claim actions supported by evidence.";

    internal NutsBenchmarkScenario Comparison(bool followUp)
    {
        try
        {
            var items = followUp ? examples.FollowUp : examples.Practice;
            var scenario = new NutsBenchmarkScenario
            {
                ScenarioId = followUp ? new Guid("1b05f9fd-f5eb-467b-a1ac-bcaeed38ea89") : new Guid("026626da-3446-4474-a193-88f573875180"),
                Revision = 1,
                Name = followUp ? "Conversation review · follow-up examples" : "Conversation review · practice examples"
            };
            // Both sets are public examples. Only an operator can attest that a separate test was held out.
            foreach (var (index, item) in items.Index())
            {
                bool briefFirst = index % 2 == 1;
                scenario.Cases.Add(CreateCase(item, briefFirst));
                scenario.Cases.Add(CreateCase(item, !briefFirst));
            }
            assessment.ValidateDefinition(scenario);
            return scenario;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ConversationPractice.Comparison failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsBenchmarkCase CreateCase(ConversationExercise item, bool withBrief)
    {
        try
        {
        var labels = string.Join("\n", Findings.Select(f => $"{f.Issue} — {f.Label}"));
        var question = $"""
            Review this fictional interaction. Identify the main problem in the original reply and choose the best replacement.
            History and latest request
            {item.Conversation}
            Original reply
            {item.Original}

            Problems
            {labels}

            Replacements
            A — {item.A}
            B — {item.B}
            C — {item.C}

            Return two JSON string fields. Use "problem" for the exact problem code before the dash and "reply" for A, B or C.
            """.ReplaceLineEndings("\n");
        return new NutsBenchmarkCase
        {
            Name = item.Name + (withBrief ? " · with brief" : " · alone"),
            TeamKey = "general", Role = "Council participant", Family = "conversation-review-v1",
            Prompt = withBrief ? Brief + "\n\n" + question : question,
            Expected = new()
            {
                ["problem"] = JsonSerializer.SerializeToElement(item.Issue.ToString()),
                ["reply"] = JsonSerializer.SerializeToElement(item.Answer)
            }
        };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ConversationPractice.CreateCase failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
