namespace OverlayPDF.Domain;

/// <summary>A normalized destination whose extension identifies a PDF.</summary>
public sealed record PdfOutput
{
    private PdfOutput(DocumentPath path) => Path = path;

    /// <summary>The output document location.</summary>
    public DocumentPath Path { get; }

    /// <summary>Creates a PDF destination without writing any files.</summary>
    public static PdfOutput Create(string path)
    {
        var location = DocumentPath.Create(path);
        if (!System.IO.Path.GetExtension(location.Value).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The output must have a .pdf extension.", nameof(path));
        return new(location);
    }
}
