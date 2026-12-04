namespace OverlayPDF.Domain;

/// <summary>A normalized source location with its validated input format.</summary>
public sealed record DocumentInput
{
    private DocumentInput(DocumentPath path, DocumentKind kind)
    {
        Path = path;
        Kind = kind;
    }

    /// <summary>The source location.</summary>
    public DocumentPath Path { get; }

    /// <summary>The detected source format.</summary>
    public DocumentKind Kind { get; }

    /// <summary>Classifies a Markdown or PDF input by its extension.</summary>
    public static DocumentInput Create(string path)
    {
        var location = DocumentPath.Create(path);
        var extension = System.IO.Path.GetExtension(location.Value);
        if (extension.Equals(".md", StringComparison.OrdinalIgnoreCase))
            return new(location, DocumentKind.Markdown);
        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            return new(location, DocumentKind.Pdf);
        throw new ArgumentException("Only .md and .pdf inputs are supported.", nameof(path));
    }
}
