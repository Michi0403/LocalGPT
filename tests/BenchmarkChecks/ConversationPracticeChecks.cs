using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using LocalGPT.Services.Benchmarking;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;

namespace LocalGPT.Validation;

internal sealed class ConversationPracticeChecks
{
    internal void Run()
    {
        var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        var practice = new ConversationPractice(assessment);
        var texts = new HashSet<string>();
        var ids = new HashSet<Guid>();
        var keys = new[] { "BACABC", "CBABCA" };
        var examples = new ConversationExamples();
        foreach (var followUp in new[] { false, true })
        {
            var set = followUp ? examples.FollowUp : examples.Practice;
            var scenario = practice.Comparison(followUp);
            var report = new ProviderModelBenchmarkReport();
            var frozen = assessment.Freeze(assessment.Parse(assessment.Serialize(scenario)), report);
            var tasks = assessment.CreateTasks(frozen);
            if (frozen.HeldOut || frozen.ScenarioId is not { } id || !ids.Add(id) || frozen.Revision != 1 ||
                tasks.Count != 12 || set.Count != 6 || !string.IsNullOrEmpty(report.NutsHeldOutScenarioSha256))
                throw new InvalidDataException("Invalid conversation practice identity or count.");
            var issues = new HashSet<ConversationIssue>();
            foreach (var (index, item) in set.Index())
            {
                if (!issues.Add(item.Issue) || !texts.Add(item.Conversation) ||
                    item.Answer != keys[followUp ? 1 : 0][index].ToString())
                    throw new InvalidDataException("Duplicated example or changed review key.");
                var alone = tasks[2 * index + index % 2];
                var guided = tasks[2 * index + 1 - index % 2];
                if (guided.Prompt != ConversationPractice.Brief + "\n\n" + alone.Prompt ||
                    !alone.Prompt.Contains(item.Conversation) || !alone.Prompt.Contains(item.Original) ||
                    !alone.Prompt.Contains(item.Replacement) || alone.Prompt.Contains(item.Review))
                    throw new InvalidDataException("The paired exercise changed or exposed its review.");
                foreach (var task in new[] { alone, guided })
                {
                    var expected = task.ExpectedJson ?? throw new InvalidDataException("Missing answer key.");
                    foreach (var finding in practice.Findings)
                    foreach (var reply in new[] { "A", "B", "C" })
                    {
                        var answer = JsonSerializer.Serialize(new { problem = finding.Issue.ToString(), reply });
                        bool matches = finding.Issue == item.Issue && reply == item.Answer;
                        if (assessment.AssessAnswer(answer, expected) != (true, matches))
                            throw new InvalidDataException("Unexpected conversation review score.");
                    }
                    if (assessment.AssessAnswer("I decline", expected).Correct ||
                        assessment.AssessAnswer("{}", expected).Correct)
                        throw new InvalidDataException("Missing or refused answers must not pass.");
                }
            }
        }
        Console.WriteLine("PASS 12 fictional conversations, 24 paired NUTS cases, 432 choices and 48 incomplete or refused answers.");
    }
}
