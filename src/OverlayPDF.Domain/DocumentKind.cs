namespace OverlayPDF.Domain;

/// <summary>Supported document inputs.</summary>
public enum DocumentKind
{
    /// <summary>A Markdown source document.</summary>
    Markdown,
    /// <summary>An existing PDF document.</summary>
    Pdf
}
