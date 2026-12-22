using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Markdig;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace LocalGPT.Services.Formatting;

/// <summary>
/// Renders the complete response snapshot supplied by DXAIChat on every stream
/// update. Human quote/apostrophe entities are normalized for readable chat and
/// history output, while markup-significant entities stay encoded so model text
/// cannot turn into active HTML merely by passing through the display boundary.
/// </summary>
/// <param name="runtimePolicy">Local gpt runtime policy data service dependency used by the chat content workflow to provide the corresponding application capability.</param>
/// <param name="structuredText">Structured text translation service dependency used by the chat content workflow to provide the corresponding application capability.</param>
/// <param name="artifacts">Provides the directory backing Council download URLs.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class ChatContentRenderer(
    ILocalGptRuntimePolicyDataService runtimePolicy,
    IStructuredTextTranslationService structuredText,
    ICouncilArtifactService artifacts,
    ILogger<ChatContentRenderer> logger) : IChatContentRenderer
{
    /// <summary>Matches the opening href emitted by the Markdown renderer for links.</summary>
    private readonly Regex RenderedLinkTarget = runtimePolicy.GetPattern("runtime.render.link-target");

    private const string CouncilArtifactPathPrefix = "/__artifacts/council/";

    /// <summary>
    /// Stores the internal harmony marker regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex HarmonyMarkerRegex = runtimePolicy.GetPattern("runtime.chat.harmony-marker");
    /// <summary>
    /// Stores the internal thinking details start regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex ThinkingDetailsStartRegex = runtimePolicy.GetPattern("runtime.render.thinking-details-start");
    /// <summary>
    /// Stores the internal council completion marker regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex CouncilCompletionMarkerRegex = runtimePolicy.GetPattern("runtime.render.council-completion-marker");
    /// <summary>
    /// Stores the internal list after HTML regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex ListAfterHtmlRegex = runtimePolicy.GetPattern("runtime.render.list-after-html");
    /// <summary>
    /// Stores the internal controlled details start regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex ControlledDetailsStartRegex = runtimePolicy.GetPattern("runtime.render.controlled-details-start");
    /// <summary>
    /// Stores the internal details end regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex DetailsEndRegex = runtimePolicy.GetPattern("runtime.render.details-end");
    /// <summary>
    /// Stores the internal stable panel start regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex StablePanelStartRegex = runtimePolicy.GetPattern("runtime.render.stable-panel-start");
    /// <summary>
    /// Stores the internal stream identifier attribute regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex StreamIdAttributeRegex = runtimePolicy.GetPattern("runtime.render.stream-id-attribute");
    /// <summary>
    /// Stores the internal pre start regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex PreStartRegex = runtimePolicy.GetPattern("runtime.render.pre-start");
    /// <summary>
    /// Stores the internal pre end regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex PreEndRegex = runtimePolicy.GetPattern("runtime.render.pre-end");
    /// <summary>
    /// Stores the internal ascii frame regex state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Regex AsciiFrameRegex = runtimePolicy.GetPattern("runtime.chat.ascii-frame");
    /// <summary>
    /// Recognizes authoritative Council stream boundaries, not model-generated function-call panels.
    /// Each completed stream is an independent Markdown document: an unfinished provider fence must
    /// never absorb the next Council member, phase, or the final consensus into a collapsed panel.
    /// </summary>
    private readonly Regex CouncilPanelBoundaryRegex = new(
        @"^<details\s+class=""council-step(?:\s+council-live)?""[^>\r\n]*data-localgpt-stream-id=""[a-f0-9]{32}""[^>\r\n]*>|<!--localgpt-council-stream-complete:[a-f0-9]{32}-->",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(3));
    /// <summary>Counts the actual HTML disclosure elements after Markdown rendering, never pseudo-tags in fenced code.</summary>
    private readonly Regex RenderedDetailsTagRegex = new(
        @"</?details\b[^>]*>",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(3));
    /// <summary>
    /// Decodes only human-facing quote and apostrophe entities before structured-text recognition.
    /// Markup-significant entities such as &amp;lt;, &amp;gt;, and &amp;amp; deliberately remain encoded.
    /// </summary>
    /// <param name="text">Text snapshot that may contain HTML-encoded punctuation.</param>
    /// <returns>The text with quote/apostrophe entities normalized exactly once.</returns>
    private string DecodeHumanTextEntities(string text)
    {
        try
        {
            if (string.IsNullOrEmpty(text))
                return text;

            return text
                .Replace("&quot;", "\"", StringComparison.OrdinalIgnoreCase)
                .Replace("&#34;", "\"", StringComparison.OrdinalIgnoreCase)
                .Replace("&#x22;", "\"", StringComparison.OrdinalIgnoreCase)
                .Replace("&apos;", "'", StringComparison.OrdinalIgnoreCase)
                .Replace("&#39;", "'", StringComparison.OrdinalIgnoreCase)
                .Replace("&#x27;", "'", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Human-facing quote/apostrophe entity normalization failed.");
            throw;
        }
    }

    /// <summary>
    /// Decodes nested HTML entities only inside Markdown fenced-code bodies. Markdig owns the subsequent code-block
    /// encoding boundary, so source/code text such as <c>&amp;amp;lt;</c> becomes readable without decoding prose or
    /// allowing model-supplied HTML outside a fence to become active markup.
    /// </summary>
    /// <param name="text">Chat snapshot that may contain encoded fenced-code content.</param>
    /// <returns>The snapshot with fenced-code entities decoded up to three stable passes.</returns>
    private string DecodeFencedCodeEntities(string text)
    {
        try
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            var builder = new StringBuilder(text.Length);
            string? activeFence = null;
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                var trimmed = line.TrimStart();
                if (activeFence is null)
                {
                    if (trimmed.StartsWith("```", StringComparison.Ordinal))
                        activeFence = "```";
                    else if (trimmed.StartsWith("~~~", StringComparison.Ordinal))
                        activeFence = "~~~";
                }
                else if (trimmed.StartsWith(activeFence, StringComparison.Ordinal))
                {
                    activeFence = null;
                }
                else
                {
                    for (var pass = 0; pass < 3; pass++)
                    {
                        var decoded = WebUtility.HtmlDecode(line);
                        if (decoded.Equals(line, StringComparison.Ordinal))
                            break;
                        line = decoded;
                    }
                }

                if (index > 0)
                    builder.Append('\n');
                builder.Append(line);
            }

            return builder.ToString();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Fenced-code entity normalization failed; LocalGPT will retain the original encoded code text.");
            return text;
        }
    }

    /// <summary>
    /// Repairs a small set of known prose label/number boundaries emitted without whitespace by some local models.
    /// </summary>
    private readonly Regex ProseLabelBoundaryRegex = runtimePolicy.GetPattern("runtime.chat.prose-label-boundary");
    /// <summary>
    /// Repairs a missing boundary between a numeric value and common prose units without touching identifiers.
    /// </summary>
    private readonly Regex ProseUnitBoundaryRegex = runtimePolicy.GetPattern("runtime.chat.prose-unit-boundary");

    /// <summary>
    /// Stores the internal markdown pipeline state used by <see cref="ChatContentRenderer"/> while executing its surrounding workflow.
    /// </summary>
    private readonly MarkdownPipeline markdownPipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    /// <summary>
    /// Performs render for <see cref="ChatContentRenderer"/>, keeping the operation consistent with the state and invariants of the surrounding chat content workflow.
    /// </summary>
    /// <param name="content">Content value supplied to the chat content operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    public string Render(string? content)
    {
        try
        {
            logger.LogTrace("Rendering a LocalGPT chat-content snapshot; content was omitted.");
            var normalized = NormalizeForRender(content);
            if (string.IsNullOrWhiteSpace(normalized))
                return string.Empty;

            return RenderedLinkTarget.Replace(RenderCouncilTranscriptPanels(normalized), RemoveMissingCouncilArtifactTarget);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Chat content rendering failed. LocalGPT will show a safely encoded plain-text fallback; message content was omitted from logs.");
            return BuildSafeFallback(content);
        }
    }

    /// <summary>Leaves speculative artifact names readable without presenting them as downloads.</summary>
    private string RemoveMissingCouncilArtifactTarget(Match link)
    {
        try
        {
            var path = WebUtility.HtmlDecode(link.Groups[1].Value);
            if (Uri.TryCreate(path, UriKind.Absolute, out var url) && url.IsLoopback &&
                (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
                path = url.AbsolutePath;

            if (!path.StartsWith(CouncilArtifactPathPrefix, StringComparison.OrdinalIgnoreCase))
                return link.Value;

            var fileName = Uri.UnescapeDataString(path[CouncilArtifactPathPrefix.Length..]);
            if (fileName.Length == 0 || fileName.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !File.Exists(Path.Combine(artifacts.ArtifactRoot, fileName)))
                return "<a";

            return link.Value;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ChatContentRenderer.RemoveMissingCouncilArtifactTarget failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Renders each independently identified Council stream in isolation. A provider may stop
    /// halfway through a Markdown code fence or disclosure; that provider's incomplete markup
    /// must not turn all later Council rounds into descendants of its disclosure element.
    /// Stream-completion comments are rendering delimiters, not visible content or tool events.
    /// Ordinary chat messages still use the original single-document Markdown pipeline.
    /// </summary>
    private string RenderCouncilTranscriptPanels(string text)
    {
        try
        {
            var boundaries = CouncilPanelBoundaryRegex.Matches(text);
            if (boundaries.Count == 0)
                return Markdown.ToHtml(text, markdownPipeline).Trim();

            var rendered = new StringBuilder(text.Length);
            var start = 0;
            var insideCouncilPanel = false;
            foreach (Match boundary in boundaries)
            {
                if (boundary.Index > start)
                    AppendRenderedCouncilFragment(rendered, text[start..boundary.Index], insideCouncilPanel);

                if (boundary.Value.StartsWith("<!--", StringComparison.Ordinal))
                {
                    // The matching participant's final </details> belongs to the preceding fragment.
                    // Close any reasoning/tool panel left unfinished before rendering later steps.
                    insideCouncilPanel = false;
                    start = boundary.Index + boundary.Length;
                }
                else
                {
                    // Another stream can arrive after cancellation/recovery without an earlier
                    // completion marker. The previous fragment was closed before starting this one.
                    insideCouncilPanel = true;
                    start = boundary.Index;
                }
            }

            if (start < text.Length)
                AppendRenderedCouncilFragment(rendered, text[start..], insideCouncilPanel);

            return rendered.ToString().Trim();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ChatContentRenderer.RenderCouncilTranscriptPanels failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Appends an independently rendered fragment and finishes only disclosure tags that are
    /// visibly unclosed in the resulting HTML. Fenced-code strings are already escaped by
    /// Markdig, so they cannot influence this count or the next Council member's panel.
    /// </summary>
    private void AppendRenderedCouncilFragment(StringBuilder target, string fragment, bool isCouncilPanel)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fragment))
                return;

            var html = Markdown.ToHtml(fragment, markdownPipeline).Trim();
            if (html.Length == 0)
                return;

            target.AppendLine(html);
            if (!isCouncilPanel)
                return;

            var openElements = 0;
            foreach (Match tag in RenderedDetailsTagRegex.Matches(html))
            {
                if (tag.Value.StartsWith("</", StringComparison.Ordinal))
                    openElements = Math.Max(0, openElements - 1);
                else
                    openElements++;
            }

            for (var index = 0; index < openElements; index++)
                target.AppendLine("</details>");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ChatContentRenderer.AppendRenderedCouncilFragment failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Normalizes for render.
    /// </summary>
    /// <param name="content">Content value supplied to the chat content operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    public string NormalizeForRender(string? content)
    {
        try
        {
            logger.LogTrace("Normalizing a LocalGPT chat-content snapshot; content was omitted.");
            if (string.IsNullOrWhiteSpace(content))
                return string.Empty;

            // Local model streams can occasionally contain an isolated UTF-16
            // surrogate. Markdig's automatic heading identifiers normalize text
            // and reject such strings. Repair only malformed code units while
            // preserving valid surrogate pairs and every other character.
            var text = SanitizeInvalidUnicode(content);
            text = DecodeHumanTextEntities(text);
            text = DecodeFencedCodeEntities(text);
            text = CloseFenceBeforeLocalPanels(text);
            text = StripModelControlMarkup(text);
            // Self-assessment envelopes are tiny machine-readable islands even inside very large Council
            // transcripts. Normalize them before generic Markdown so URLs cannot corrupt JSON and encoded
            // tags/entities do not leak into the visible chat as \uXXXX or &amp; artifacts.
            text = structuredText.TranslateSelfAssessmentBlocksToMarkdown(text);
            text = HarmonyMarkerRegex.Replace(text, string.Empty);
            text = RepairCommonProseSpacing(text);
            text = RenderAsciiFrames(text);
            // The renderer is called for every streaming snapshot. Re-scanning a large, still-live
            // Council transcript for balanced JSON on every token can monopolize the Blazor circuit
            // and make Stop appear unresponsive. Keep automatic translation bounded and defer large
            // or active streams to the explicit structured-text controller/DXFunctions.
            if (ShouldTranslateStructuredText(text))
                text = structuredText.TranslatePlainJsonBlocksToMarkdown(text);
            // Provider-supplied reasoning is a first-class part of the user-visible transcript.
            // Keep completed thought panels expanded in both live chat and restored sessions; only
            // the temporary `open` CSS class is reserved for an unfinished/live thinking block.
            text = ThinkingDetailsStartRegex.Replace(
                text,
                "<details class=\"model-thinking\" open>");

            foreach (Match marker in CouncilCompletionMarkerRegex.Matches(text))
            {
                var streamId = marker.Groups["id"].Value;
                var liveStart = $"<details class=\"council-step council-live\" data-localgpt-stream-id=\"{streamId}\" open>";
                var completedStart = $"<details class=\"council-step\" data-localgpt-stream-id=\"{streamId}\">";
                text = text.Replace(liveStart, completedStart, StringComparison.OrdinalIgnoreCase);
            }
            // Leave authoritative completion comments in Council snapshots until Render has
            // isolated each participant. They are removed at the fragment boundary, rather
            // than letting an unfinished provider fence swallow the next role or consensus.
            if (!text.Contains("data-localgpt-stream-id=", StringComparison.OrdinalIgnoreCase))
                text = CouncilCompletionMarkerRegex.Replace(text, string.Empty);

            // Every provider-supplied thinking block stays expanded. Mark only the currently
            // unfinished block as live so the UI can show its streaming indicator without
            // mislabeling completed reasoning as still running.
            var lastThinkingStart = text.LastIndexOf(
                "<details class=\"model-thinking\" open>",
                StringComparison.OrdinalIgnoreCase);
            var lastDetailsEnd = text.LastIndexOf("</details>", StringComparison.OrdinalIgnoreCase);
            if (lastThinkingStart > lastDetailsEnd)
            {
                const string visibleStart = "<details class=\"model-thinking\" open>";
                const string liveStart = "<details class=\"model-thinking open\" open>";
                text = text.Remove(lastThinkingStart, visibleStart.Length)
                    .Insert(lastThinkingStart, liveStart);
            }

            text = AddStablePanelKeys(text);

            text = text.Replace("</details>\n", "</details>\n\n", StringComparison.OrdinalIgnoreCase);
            text = ListAfterHtmlRegex.Replace(text, "$1\n\n$2");

            // DXAIChat rerenders the whole accumulated response for every chunk.
            // Close LocalGPT-owned live markup only in the render snapshot so an
            // unfinished thinking/council block is visible immediately. The stored
            // stream remains untouched and receives its real closing tags later.
            var missingPreClosures = Math.Max(0, PreStartRegex.Matches(text).Count - PreEndRegex.Matches(text).Count);
            var missingDetailsClosures = Math.Max(
                0,
                ControlledDetailsStartRegex.Matches(text).Count - DetailsEndRegex.Matches(text).Count);

            // Independently close Council fragments AFTER Markdown rendering; raw counts
            // include HTML-looking strings inside provider source-code fences and are not
            // reliable for closing one huge multi-participant transcript.
            if (text.Contains("data-localgpt-stream-id=", StringComparison.OrdinalIgnoreCase)
                || (missingPreClosures == 0 && missingDetailsClosures == 0))
                return text.Trim();

            var suffix = string.Concat(Enumerable.Repeat("</pre>", missingPreClosures)) +
                         string.Concat(Enumerable.Repeat("</details>", missingDetailsClosures));
            return $"{text}{suffix}".Trim();
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Chat content normalization failed. LocalGPT will retain a sanitized snapshot; message content was omitted from logs.");
            return SanitizeInvalidUnicode(content ?? string.Empty).Trim();
        }
    }


    /// <summary>
    /// Performs should translate structured text for <see cref="ChatContentRenderer"/>, keeping the operation consistent with the state and invariants of the surrounding chat content workflow.
    /// </summary>
    /// <param name="text">Text value supplied to the chat content operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool ShouldTranslateStructuredText(string text)
    {
    try
    {
            if (text.Length > Math.Max(1, runtimePolicy.GetInt("StructuredTextMaximumInputCharacters")))
                return false;

            return !text.Contains(
                "<details class=\"council-step council-live\"",
                StringComparison.OrdinalIgnoreCase);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(ChatContentRenderer)}.{nameof(ShouldTranslateStructuredText)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(ChatContentRenderer)}.{nameof(ShouldTranslateStructuredText)} failed.");
        throw;
    }
}

    /// <summary>
    /// Closes a model fence left open when a LocalGPT-owned trace panel follows it, so the panel is not swallowed as code.
    /// Council snapshots (stream ids) are isolated per stream elsewhere and are left unchanged.
    /// </summary>
    /// <param name="text">Normalized chat snapshot.</param>
    /// <returns>The snapshot with a closing fence inserted before such a panel.</returns>
    private string CloseFenceBeforeLocalPanels(string text)
    {
        try
        {
            if (string.IsNullOrEmpty(text) || text.Contains("data-localgpt-stream-id=", StringComparison.OrdinalIgnoreCase))
                return text;
            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            var builder = new StringBuilder(text.Length + 8);
            string? fence = null;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var trimmed = line.TrimStart();
                if (fence is null)
                    fence = trimmed.StartsWith("```", StringComparison.Ordinal) ? "```" : trimmed.StartsWith("~~~", StringComparison.Ordinal) ? "~~~" : null;
                else if (trimmed.StartsWith(fence, StringComparison.Ordinal))
                    fence = null;
                else if (trimmed.StartsWith("<details class=\"council-step", StringComparison.Ordinal) ||
                         trimmed.StartsWith("<details class=\"model-thinking", StringComparison.Ordinal))
                {
                    builder.Append(fence).Append("\n\n");
                    fence = null;
                }
                if (i > 0) builder.Append('\n');
                builder.Append(line);
            }
            return builder.ToString();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Closing an open fence before a LocalGPT panel failed; the original snapshot is kept.");
            return text;
        }
    }

    /// <summary>Removes explicit DX call markup and placeholder tokens (raw or HTML-encoded) outside fenced code.</summary>
    /// <param name="text">Normalized chat snapshot.</param>
    /// <returns>The snapshot without model control markup; unchanged when the runtime patterns are not loaded.</returns>
    private string StripModelControlMarkup(string text)
    {
        try
        {
            if (string.IsNullOrEmpty(text) || text.Contains("data-localgpt-stream-id=", StringComparison.OrdinalIgnoreCase))
                return text;
            var dxCall = runtimePolicy.GetPattern("runtime.render.dx-call-markup");
            var placeholder = runtimePolicy.GetPattern("runtime.render.placeholder-token");
            var result = new StringBuilder(text.Length);
            var outside = new StringBuilder();
            void Flush()
            {
                if (outside.Length == 0) return;
                result.Append(placeholder.Replace(dxCall.Replace(outside.ToString(), string.Empty), string.Empty));
                outside.Clear();
            }
            string? fence = null;
            foreach (var line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                var trimmed = line.TrimStart();
                if (fence is null && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)))
                {
                    Flush();
                    fence = trimmed[..3];
                    result.Append(line).Append('\n');
                }
                else if (fence is not null)
                {
                    result.Append(line).Append('\n');
                    if (trimmed.StartsWith(fence, StringComparison.Ordinal)) fence = null;
                }
                else outside.Append(line).Append('\n');
            }
            Flush();
            return result.ToString().TrimEnd('\n');
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Stripping model control markup failed; the original snapshot is kept.");
            return text;
        }
    }

    /// <summary>
    /// Repairs conservative, display-only spacing omissions in prose without applying spacing edits inside fenced code, inline code or raw HTML lines.
    /// </summary>
    /// <param name="text">Text value supplied to the chat content operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RepairCommonProseSpacing(string text)
    {
        try
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            var builder = new StringBuilder(text.Length + 32);
            var inFence = false;

            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                var trimmed = line.TrimStart();
                var fenceLine = trimmed.StartsWith("```", StringComparison.Ordinal) ||
                                trimmed.StartsWith("~~~", StringComparison.Ordinal);
                if (fenceLine)
                {
                    inFence = !inFence;
                }
                else if (!inFence &&
                         !line.Contains('`') &&
                         !trimmed.StartsWith('<'))
                {
                    line = ProseLabelBoundaryRegex.Replace(line, "${label} ");
                    line = ProseUnitBoundaryRegex.Replace(line, " ");
                }

                if (index > 0)
                    builder.Append('\n');
                builder.Append(line);
            }

            return builder.ToString();
        }
        catch (RegexMatchTimeoutException ex)
        {
            logger.LogWarning(ex, "Prose spacing repair timed out; LocalGPT will render the original model text.");
            return text;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Prose spacing repair failed; LocalGPT will render the original model text.");
            return text;
        }
    }

    /// <summary>
    /// Performs render ascii frames for <see cref="ChatContentRenderer"/>, keeping the operation consistent with the state and invariants of the surrounding chat content workflow.
    /// </summary>
    /// <param name="text">Text value supplied to the chat content operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RenderAsciiFrames(string text)
    {
        try
        {
            return AsciiFrameRegex.Replace(text, match =>
            {
                var frame = match.Groups["frame"].Value
                    .Replace("\r\n", "\n", StringComparison.Ordinal)
                    .Trim('\n', '\r');
                var attributes = match.Groups["attributes"].Value.Trim();
                var encodedFrame = HtmlEncoder.Default.Encode(frame);
                var encodedAttributes = HtmlEncoder.Default.Encode(attributes);
                var label = string.IsNullOrWhiteSpace(attributes)
                    ? "ASCII game frame"
                    : $"ASCII game frame ({encodedAttributes})";
                return $"<pre class=\"localgpt-ascii-frame\" role=\"img\" aria-label=\"{label}\"><code>{encodedFrame}</code></pre>";
            });
        }
        catch (RegexMatchTimeoutException ex)
        {
            logger.LogWarning(ex, "ASCII frame marker parsing timed out; the original markers remain visible.");
            return text;
        }
    }

    /// <summary>
    /// Adds stable panel keys for <see cref="ChatContentRenderer"/>, keeping the operation consistent with the state and invariants of the surrounding chat content workflow.
    /// </summary>
    /// <param name="text">Text value supplied to the chat content operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string AddStablePanelKeys(string text)
    {
        try
        {
            var thinkingIndex = 0;
            var councilIndex = 0;
            var promptIndex = 0;

            return StablePanelStartRegex.Replace(text, match =>
            {
                var className = match.Groups["class"].Value;
                var attributes = match.Groups["attributes"].Value;
                if (attributes.Contains("data-localgpt-panel-key=", StringComparison.OrdinalIgnoreCase))
                    return match.Value;

                var streamIdMatch = StreamIdAttributeRegex.Match(attributes);
                string key;
                if (streamIdMatch.Success)
                {
                    key = $"council-stream-{streamIdMatch.Groups["id"].Value}";
                }
                else if (className.StartsWith("model-thinking", StringComparison.OrdinalIgnoreCase))
                {
                    key = $"thinking-{thinkingIndex++}";
                }
                else if (className.StartsWith("council-prompt", StringComparison.OrdinalIgnoreCase))
                {
                    key = $"council-prompt-{promptIndex++}";
                }
                else
                {
                    key = $"council-step-{councilIndex++}";
                }

                return $"<details class=\"{className}\" data-localgpt-panel-key=\"{key}\"{attributes}>";
            });
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Stable chat-panel key generation failed. LocalGPT will render the snapshot without generated panel keys; content was omitted from logs.");
            return text;
        }
    }

    /// <summary>
    /// Performs sanitize invalid unicode for <see cref="ChatContentRenderer"/>, keeping the operation consistent with the state and invariants of the surrounding chat content workflow.
    /// </summary>
    /// <param name="value">Value value supplied to the chat content operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string SanitizeInvalidUnicode(string value)
    {
        try
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            StringBuilder? repaired = null;
            var replacementCount = 0;
            for (var index = 0; index < value.Length; index++)
            {
                var current = value[index];
                if (char.IsHighSurrogate(current))
                {
                    if (index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
                    {
                        if (repaired is not null)
                        {
                            repaired.Append(current);
                            repaired.Append(value[++index]);
                        }
                        else
                        {
                            index++;
                        }
                        continue;
                    }

                    repaired ??= new StringBuilder(value.Length + 8).Append(value, 0, index);
                    repaired.Append('\uFFFD');
                    replacementCount++;
                    continue;
                }

                if (char.IsLowSurrogate(current))
                {
                    repaired ??= new StringBuilder(value.Length + 8).Append(value, 0, index);
                    repaired.Append('\uFFFD');
                    replacementCount++;
                    continue;
                }

                repaired?.Append(current);
            }

            if (replacementCount == 0)
                return value;

            logger.LogWarning(
                "Repaired {ReplacementCount} malformed UTF-16 code unit(s) before rendering a LocalGPT chat snapshot; content was omitted from logs.",
                replacementCount);
            return repaired?.ToString() ?? value;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Unicode sanitization failed for a LocalGPT chat snapshot; content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Builds safe fallback for <see cref="ChatContentRenderer"/>, keeping the operation consistent with the state and invariants of the surrounding chat content workflow.
    /// </summary>
    /// <param name="content">Content value supplied to the chat content operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildSafeFallback(string? content)
    {
        try
        {
            var sanitized = SanitizeInvalidUnicode(content ?? string.Empty);
            if (string.IsNullOrWhiteSpace(sanitized))
                return string.Empty;

            return $"<pre class=\"localgpt-render-fallback\">{HtmlEncoder.Default.Encode(sanitized)}</pre>";
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Plain-text chat rendering fallback failed; content was omitted from logs.");
            return "<p class=\"localgpt-render-fallback\">This message could not be rendered. Review the LocalGPT log for technical details.</p>";
        }
    }
}
