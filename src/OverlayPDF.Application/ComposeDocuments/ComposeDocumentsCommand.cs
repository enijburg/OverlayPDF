using OverlayPDF.Domain;

namespace OverlayPDF.Application.ComposeDocuments;

/// <summary>Requests ordered composition of Markdown and PDF inputs.</summary>
public sealed record ComposeDocumentsCommand
{
    /// <summary>Creates a composition command and snapshots the input order.</summary>
    public ComposeDocumentsCommand(IEnumerable<DocumentInput> inputs, PdfOutput output, StationeryTemplates? stationery = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(output);
        DocumentInput[] sources = [.. inputs];
        if (sources.Length < 2)
            throw new ArgumentException("Composition requires at least two input documents.", nameof(inputs));

        foreach (var source in sources)
            ArgumentNullException.ThrowIfNull(source);

        Inputs = Array.AsReadOnly(sources);
        Output = output;
        Stationery = stationery;
    }

    /// <summary>Input documents in the requested order.</summary>
    public IReadOnlyList<DocumentInput> Inputs { get; }

    /// <summary>Destination PDF and publication policy.</summary>
    public PdfOutput Output { get; }

    /// <summary>Optional stationery for the complete document.</summary>
    public StationeryTemplates? Stationery { get; }
}
