using OverlayPDF.Domain;

namespace OverlayPDF.Application.StampExistingPdf;

/// <summary>Requests stationery stamping of an existing PDF.</summary>
public sealed record StampExistingPdfCommand
{
    /// <summary>Creates a stamping command with mandatory stationery.</summary>
    public StampExistingPdfCommand(DocumentInput input, PdfOutput output, StationeryTemplates stationery)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(stationery);
        Input = input;
        Output = output;
        Stationery = stationery;
    }

    /// <summary>The existing PDF source.</summary>
    public DocumentInput Input { get; }

    /// <summary>The destination PDF.</summary>
    public PdfOutput Output { get; }

    /// <summary>First-page and continuation stationery.</summary>
    public StationeryTemplates Stationery { get; }
}
