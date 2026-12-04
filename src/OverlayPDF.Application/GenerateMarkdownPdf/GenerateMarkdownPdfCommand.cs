using OverlayPDF.Domain;

namespace OverlayPDF.Application.GenerateMarkdownPdf;

/// <summary>Requests Markdown rendering with optional stationery.</summary>
public sealed record GenerateMarkdownPdfCommand
{
    /// <summary>Creates a Markdown rendering command.</summary>
    public GenerateMarkdownPdfCommand(DocumentInput input, PdfOutput output, StationeryTemplates? stationery = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        Input = input;
        Output = output;
        Stationery = stationery;
    }

    /// <summary>The source document.</summary>
    public DocumentInput Input { get; }

    /// <summary>The destination PDF.</summary>
    public PdfOutput Output { get; }

    /// <summary>The optional stationery pair.</summary>
    public StationeryTemplates? Stationery { get; }
}
