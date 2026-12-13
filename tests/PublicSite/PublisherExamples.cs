using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

// Only these two exact upstream templates have been reviewed for public use.
// This projection intentionally doesn't implement arbitrary publication imports.
internal static class PublisherExamples
{
    private const string Source = "https://github.com/Michi0403/BlazorPublisher/blob/2a433a906028f08dc7ad623845fe9c43d676e626/";
    private sealed record Project(string Name, Page[] Pages);
    private sealed record Page(string Name, string Background, int WidthMm, int HeightMm, Block[] Elements);
    private sealed record Block([property: JsonPropertyName("$type")] string Kind, string Name, int ZIndex,
        double X, double Y, double Width, double Height, string? Fill, string? Shape, double CornerRadiusMm,
        string? PreviewHtml, string? DataUrl);

    internal static void Build(string output)
    {
        Directory.CreateDirectory(output);
        foreach (var (file, hash) in new[]
        {
            ("photo-blog", "e63056ee73229c17a049ae3220b6421c51187ff8c024434625f7ebda071626e4"),
            ("business-presentation", "fe24b75879ee4d44406758000fdee0e32ce5ac2951e8b320b1f89fa99a719e6f")
        })
        {
            var path = "src/PublisherStudio.Web/Configuration/Templates/Publisher/" + file + ".pubstudio.json";
            var bytes = File.ReadAllBytes(Path.Combine("../BlazorPublisher", path));
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != hash)
                throw new InvalidDataException("Review the changed template before publishing it.");
            var model = JsonSerializer.Deserialize<Project>(bytes, JsonSerializerOptions.Web)!;
            var links = model.Pages.Select((p, i) => $"<a href=\"#page{i}\">{p.Name}</a>");
            var sections = model.Pages.Select((p, i) =>
            {
                if (p.WidthMm != 297 || p.HeightMm != 167) throw new InvalidDataException("Unexpected canvas.");
                var blocks = p.Elements.OrderBy(e => e.ZIndex).Select(Render);
                return $"<section id=\"page{i}\" aria-label=\"{p.Name}\" style=\"background:{p.Background}\">" +
                    string.Join('\n', blocks) + "</section>";
            });
            var html = string.Join('\n',
                "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">",
                "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\">",
                $"<title>{model.Name} · PublisherStudio sample</title>",
                """<style>body{background:#121127;color:#faf8ff;margin:0 auto;width:min(96%,84rem);font:1rem/1.4 system-ui}a{color:#b4eddf}nav,footer{display:flex;align-items:center;gap:1em;flex-wrap:wrap;margin:1em 0}section{position:relative;container-type:inline-size;aspect-ratio:297/167;overflow:hidden;margin-bottom:1em;scroll-margin:.5rem}section>*{position:absolute}img{object-fit:cover;object-position:left}section:target{outline:2px solid #b4eddf}footer{font-size:.875rem}</style>""",
                $"<nav><a href=\"/publisherstudio/features\">← Gallery</a><strong>{model.Name}</strong>{string.Join(' ', links)}</nav>",
                $"<main>{string.Join('\n', sections)}</main>",
                "<footer>Static adaptation of the PublisherStudio template · © 2026 Michael Fleischer",
                $"<a href=\"{Source}{path}\">Original project</a><a href=\"{Source}LICENSE\">Apache 2.0</a></footer></html>", "");
            File.WriteAllText(Path.Combine(output, file + ".html"), html);
        }
    }

    private static string Render(Block e)
    {
        var rect = FormattableString.Invariant($"left:{e.X/2.97}%;top:{e.Y/1.67}%;width:{e.Width/2.97}%;height:{e.Height/1.67}%");
        switch (e.Kind)
        {
            case "shape":
                var radius = e.Shape == "Ellipse" ? "50%" : FormattableString.Invariant($"{e.CornerRadiusMm/2.97}cqw");
                return $"<div style=\"{rect};background:{e.Fill};border-radius:{radius}\"></div>";
            case "image" when Regex.IsMatch(e.DataUrl!, @"\Adata:image/svg\+xml;base64,[a-zA-Z0-9+/=]+\z"):
                return $"<img alt=\"{e.Name}\" style=\"{rect}\" src=\"{e.DataUrl}\">";
            case "text":
                static string Scale(Match match, double factor) =>
                    (double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * factor).ToString("F3", CultureInfo.InvariantCulture) + "cqw";
                var text = Regex.Replace(e.PreviewHtml!, @"([0-9.]+)pt(/[0-9.]+)? Segoe UI",
                    m => Scale(m, 25.4/72/2.97) + m.Groups[2].Value + " system-ui,sans-serif");
                text = Regex.Replace(text, @"(\d+)px", m => Scale(m, 1/11.22));
                if (Regex.IsMatch(text, @"[0-9]pt|<(?!/?(?:h[123]|p|br|strong)\b)|\bon\w+\s*=|url\(", RegexOptions.IgnoreCase))
                    throw new InvalidDataException("Unexpected template content.");
                return $"<div style=\"{rect}\">{text}</div>";
            default:
                throw new InvalidDataException("Unexpected template object.");
        }
    }
}
