using System.Security.Cryptography;
using System.Text;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

public sealed partial class RemoteKnowledgeImportService
{
    /// <summary>Read simple documentation front matter without executing directives, YAML tags or Markdown.</summary>
    internal MarkdownArticle? DescribeMarkdown(byte[] bytes)
    {
        try
        {
            if (bytes.Length is 0 or > 256000) return null;
            using var lines = new StringReader(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
            if (lines.ReadLine() != "---") return null;
            string title = "", description = "";
            var closed = false;
            for (var index = 0; index < 64 && lines.ReadLine() is { } line; index++)
            {
                if (line == "---") { closed = true; break; }
                if (line.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
                    title = PlainField(line[6..], 150);
                if (line.StartsWith("description:", StringComparison.OrdinalIgnoreCase))
                    description = PlainField(line[12..], 380);
            }
            if (!closed || title.Length == 0) return null;

            var sections = new List<string>();
            string? fence = null;
            while (sections.Count < 12 && lines.ReadLine() is { } line)
            {
                if (fence is not null)
                {
                    if (line.TrimStart().StartsWith(fence, StringComparison.Ordinal)) fence = null;
                    continue;
                }
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || line.TrimStart().StartsWith("~~~", StringComparison.Ordinal))
                {
                    fence = line.TrimStart()[..3];
                    continue;
                }
                if (!line.StartsWith("## ", StringComparison.Ordinal)) continue;
                var section = PlainField(line[3..], 100);
                if (section.Length > 0 && !sections.Contains(section)) sections.Add(section);
            }
            return new(title, description, sections.ToArray(), Convert.ToHexString(SHA256.HashData(bytes)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RemoteKnowledgeImportService.DescribeMarkdown failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string PlainField(string text, int limit)
    {
        try
        {
            var value = text.Trim().Trim('"', '\'');
            return value.Length > limit || value.Length < 2 || value.IndexOfAny(['<', '>', '[', ']', '`']) >= 0 ||
                value.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format)
                ? string.Empty : value;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RemoteKnowledgeImportService.PlainField failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
