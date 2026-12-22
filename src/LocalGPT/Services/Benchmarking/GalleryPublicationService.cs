using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Build an independent native publication from media selected in the local results panel.</summary>
public sealed class GalleryPublicationService(ILocalAiArtifactService artifacts, ILogger<GalleryPublicationService> logger)
{
    internal sealed class Item(MediaRun run)
    {
        public MediaRun Run { get; } = run;
        public string Section { get; set; } = "";
        public string Caption { get; set; } = "";
        public bool IsVideo => Path.GetExtension(Run.Preview)?.Equals(".mp4", StringComparison.OrdinalIgnoreCase) == true;
    }

    internal void MoveEarlier(List<Item> items, Item item)
    {
        try
        {
            var index = items.IndexOf(item);
            if (index <= 0) return;
            items.RemoveAt(index);
            items.Insert(index - 1, item);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryPublicationService.MoveEarlier failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal sealed record Slide(string Url, string? Digest, string Section, string Caption);
    internal sealed record Section(Guid PageId, Guid TableId, string Label, Slide[] Items);
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);

    internal async Task<LocalAiArtifactDescriptor> CreateAsync(string title, string introduction, Slide[] slides, CancellationToken token, GalleryPlan? design = null)
    {
        try
        {
            if (design != null) Validate(design);
            title = Label(title, 48);
            introduction = Label(introduction, 220);
            if (slides.Length is < 1 or > 48 || slides.Any(s => s == null) ||
                slides.Select(s => s.Url).Distinct().Count() != slides.Length)
                throw new InvalidDataException("Choose up to 48 distinct outputs.");
            var sections = slides.GroupBy(s => Label(s.Section, 26), StringComparer.OrdinalIgnoreCase)
                .Select(g => new Section(Guid.NewGuid(), Guid.NewGuid(), g.Key, g.ToArray())).ToArray();
            if (sections.Length > 6) throw new InvalidDataException("Use up to six menu sections.");
            var tables = new List<object>();
            var pages = new List<object>();
            long remaining = 32 * 1024 * 1024;
            foreach (var section in sections)
            {
                var rows = new List<object>();
                foreach (var slide in section.Items)
                {
                    token.ThrowIfCancellationRequested();
                    var caption = Label(slide.Caption, 100);
                    var media = artifacts.GetChatPreviews(slide.Url).SingleOrDefault();
                    if (media == null || media.DownloadUrl != slide.Url || media.Length <= 0 || media.Length > remaining ||
                        media.ContentType is not ("image/png" or "image/jpeg" or "image/webp" or "video/mp4") ||
                        new FileInfo(media.FullPath).LinkTarget != null ||
                        new DirectoryInfo(Path.GetDirectoryName(media.FullPath)!).LinkTarget != null)
                        throw new InvalidDataException("Choose local PNG, JPEG, WebP or MP4 previews totalling up to 32 MiB.");
                    remaining -= media.Length;
                    var bytes = new byte[media.Length];
                    await using (var stream = File.OpenRead(media.FullPath))
                    {
                        if (stream.Length != bytes.Length) throw new InvalidDataException("Output changed. Refresh first.");
                        await stream.ReadExactlyAsync(bytes, token);
                    }
                    if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(slide.Digest, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The selected output changed or has no verified hash.");
                    var dataUri = $"data:{media.ContentType};base64,{Convert.ToBase64String(bytes)}";
                    rows.Add(new { values = new { id = (rows.Count + 1).ToString(), text = caption, altText = caption,
                        mediaType = media.SupportsVideoPreview ? "video" : "image", source = dataUri } });
                }
                tables.Add(new { id = section.TableId, name = section.Label, sourceKind = "Json", rawSource = "",
                    columns = new[] { "id", "text", "altText", "mediaType", "source" }
                        .Select(name => new { name, valueKind = "Text", valueKindExplicit = true }), rows });
                pages.Add(Page(title, introduction, sections, section, pages.Count, design));
            }
            var scratch = LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "InputScratch");
            Directory.CreateDirectory(scratch);
            var path = Path.Combine(scratch, Guid.NewGuid().ToString("N") + ".json");
            try
            {
                await using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await JsonSerializer.SerializeAsync(stream, new { name = title, pages, dataObjects = tables,
                        view = new { gridVisible = false, guidesVisible = false, rulersVisible = false } }, json, token);
                return await artifacts.PublishAsync(path, "gallery.pubstudio.json", token);
            }
            finally
            {
                try { File.Delete(path); }
                catch (Exception ex) { logger.LogWarning("Gallery scratch cleanup failed ({Type}).", ex.GetType().Name); }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryPublicationService.CreateAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Label(string? text, int limit)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > limit || text.Any(char.IsControl))
                throw new InvalidDataException("Fill in each title, section and caption using a single line.");
            return text.Trim();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryPublicationService.Label failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Validate(GalleryPlan? plan)
    {
        try
        {
            if (plan?.Frames is not { Length: > 0 and <= 12 } || plan.Layout is not ("image-left" or "image-right") ||
                plan.Entrance is not ("Float" or "Zoom" or "Fade" or "Fly") || plan.Navigation is not ("tabs" or "underline"))
                throw new InvalidDataException();
            Label(plan.Title, 48);
            Label(plan.Introduction, 220);
            var colors = new[] { plan.Background, plan.Text, plan.Accent };
            if (colors.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3 ||
                colors.Any(c => c is not { Length: 7 } || c[0] != '#' || !c.Skip(1).All(char.IsAsciiHexDigit))) throw new InvalidDataException();
            foreach (var frame in plan.Frames)
            {
                if (frame == null || frame.Seed < 0 || frame.Seed > int.MaxValue) throw new InvalidDataException();
                Label(frame.Section, 18);
                Label(frame.Caption, 100);
                Label(frame.Prompt, 450);
            }
            var sections = plan.Frames.Select(f => f.Section.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (sections > 6 || (plan.SectionAccents is { } palette &&
                (palette.Length != sections || palette[0] != plan.Accent ||
                 palette.Any(c => c is not { Length: 7 } || c[0] != '#' || !c.Skip(1).All(char.IsAsciiHexDigit) ||
                    string.Equals(c, plan.Background, StringComparison.OrdinalIgnoreCase) || string.Equals(c, plan.Text, StringComparison.OrdinalIgnoreCase)))))
                throw new InvalidDataException();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryPublicationService.Validate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private object Page(string title, string introduction, Section[] sections, Section section, int index, GalleryPlan? design)
    {
        try
        {
            // PublisherStudio's polymorphic element discriminator must be the first JSON property.
            JsonObject Element(string type, string name, int order, double x, double y, double w, double h, object content, string? entrance = null)
            {
                var element = new JsonObject { ["$type"] = type, ["name"] = name, ["id"] = Guid.NewGuid(),
                    ["zIndex"] = order, ["x"] = x, ["y"] = y, ["width"] = w, ["height"] = h };
                foreach (var field in JsonSerializer.SerializeToElement(content, json).EnumerateObject())
                    element.Add(field.Name, JsonNode.Parse(field.Value.GetRawText()));
                if (entrance != null)
                    element["animations"] = JsonSerializer.SerializeToNode(new[] { new { effect = entrance, name = name + " entrance",
                        phase = "Entrance", trigger = "OnPageEnter", direction = "Up", easing = "EaseOut",
                        order, durationSeconds = .72, delaySeconds = order * .065, distancePercent = 9 } }, json);
                return element;
            }
            JsonObject Text(string name, string text, string color, double size, double x, double y, double w, double h,
                int order, bool serif = false, string? entrance = null) =>
                Element("text", name, order, x, y, w, h, new { paddingMm = 0, previewHtml =
                    $"<p style=\"margin:0;color:{color};font-family:{(serif ? "Georgia" : "Arial")};font-size:{size}pt;line-height:1.16\">{WebUtility.HtmlEncode(text)}</p>" }, entrance);
            var ink = design?.Background ?? "#10272C";
            var ivory = design?.Text ?? "#FFF6DC";
            var gold = design?.SectionAccents?[index] ?? design?.Accent ?? "#FFC577";
            var mint = design?.SectionAccents?[index] ?? design?.Accent ?? "#8BDBC5";
            var copyX = design?.Layout == "image-left" ? 260 : 12;
            var galleryX = design?.Layout == "image-left" ? 12 : 108;
            var menuWidth = Math.Min(58, 222.0 / sections.Length);
            JsonObject Link(Section target, int position)
            {
                var active = target.PageId == section.PageId;
                var filled = active && design?.Navigation != "underline";
                var size = target.Label.Length > 12 ? 9 : 11;
                var label = WebUtility.HtmlEncode(target.Label);
                var style = $"color:{(filled ? ink : active ? gold : ivory)};font-family:Arial;font-size:{size}pt;text-align:center;margin:0";
                return Element("text", $"Menu · {target.Label}", 20 + position, 350 - (sections.Length - position) * menuWidth,
                    7, menuWidth - 2, 13, new { paddingMm = 3.2, background = filled ? gold : ink,
                        borderWidth = active && !filled ? .4 : 0, borderColor = gold,
                        previewHtml = $"<p style=\"{style}\"><strong>{(active && !filled ? $"<u>{label}</u>" : label)}</strong></p>",
                        interaction = new { action = "GoToPage", targetPageId = target.PageId, openInNewWindow = false } });
            }
            var number = (index + 1).ToString("00");
            return new
            {
                id = section.PageId, name = section.Label, widthMm = 360, heightMm = 202.5, background = ink,
                transition = new { kind = "Fade", durationSeconds = .48, advanceOnClick = false },
                elements = new[]
                {
                    Text("Masthead", title, ivory, title.Length > 23 ? 13 : 20, 12, 8, 117, 18, 1, true),
                    Text("Section count", $"COLLECTION   /   {number}    OF    {sections.Length:00}", gold, 10, copyX, 42, 94, 10, 3),
                    Text("Collection title", section.Label, ivory, section.Label.Length > 16 ? 26 : 34, copyX, 57, 91, 48, 4, true, design?.Entrance ?? "Float"),
                    Text("Welcome", introduction, design?.Text ?? "#D5E6E0", introduction.Length > 140 ? 12 : 14, copyX, 108, 88, 59, 5, false, "Fade"),
                    Text("Gallery instructions", section.Items.Length > 1 ? "Use the arrows to explore" : "Choose another collection",
                        mint, 11, copyX, 172, 92, 12, 6),
                    Element("devExtremeComponent", section.Label + " gallery", 7, galleryX, 30, 240, 150, new
                    {
                        componentKind = "Gallery", showTitle = false, showBorders = false, displayField = "text",
                        mediaSourceField = "source", mediaKindField = "mediaType", mediaAltTextField = "altText",
                        mediaShowControls = true, mediaMuted = true, mediaLoop = true,
                        connection = new { mode = "PublicationDataObject", dataObjectId = section.TableId, keyField = "id" }
                    }, "Fade"),
                    Text("Credits", "LOCALGPT     ×     PUBLISHERSTUDIO                                      AI-GENERATED MEDIA", mint, 9, 12, 190, 246, 8, 8),
                    Text("Slide count", $"{section.Items.Length:00}   /   WORKS", gold, 9, 320, 190, 38, 8, 9)
                }.Concat(sections.Select(Link)).ToArray()
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryPublicationService.Page failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
