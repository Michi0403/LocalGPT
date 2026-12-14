namespace LocalGPT.BusinessObjects;

/// <summary>Bounded, plain-text metadata for a single source article. The original body stays in the source cache.</summary>
internal sealed record MarkdownArticle(string Title, string Description, string[] Sections, string Sha256);

/// <summary>Carry the reviewed file and its source together into the same knowledge write.</summary>
internal sealed record ReviewedMarkdownArticle(MarkdownArticle Article, string SourceUrl, string[] Tags);
