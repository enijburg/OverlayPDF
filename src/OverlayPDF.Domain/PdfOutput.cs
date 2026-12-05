namespace OverlayPDF.Domain;

/// <summary>A normalized destination whose extension identifies a PDF.</summary>
public sealed record PdfOutput
{
    private PdfOutput(DocumentPath path, bool overwriteExisting)
    {
        Path = path;
        OverwriteExisting = overwriteExisting;
    }

    /// <summary>The output document location.</summary>
    public DocumentPath Path { get; }

    /// <summary>Whether a successfully rendered PDF may replace an existing destination.</summary>
    public bool OverwriteExisting { get; }

    /// <summary>Creates a PDF destination with the legacy replace-on-success policy.</summary>
    public static PdfOutput Create(string path) => Create(path, overwriteExisting: true);

    /// <summary>Creates a PDF destination with an explicit overwrite policy, without writing any files.</summary>
    public static PdfOutput Create(string path, bool overwriteExisting)
    {
        var location = DocumentPath.Create(path);
        if (!System.IO.Path.GetExtension(location.Value).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The output must have a .pdf extension.", nameof(path));
        return new(location, overwriteExisting);
    }
}
