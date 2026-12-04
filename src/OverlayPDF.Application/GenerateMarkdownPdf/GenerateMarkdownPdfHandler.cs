namespace OverlayPDF.Application.GenerateMarkdownPdf;

/// <summary>Coordinates standalone and stationery-backed Markdown rendering.</summary>
public sealed class GenerateMarkdownPdfHandler(IMarkdownPdfRenderer renderer)
{
    /// <summary>Validates the source kind and invokes the selected rendering operation.</summary>
    public void Execute(GenerateMarkdownPdfCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (command.Input.Kind != Domain.DocumentKind.Markdown)
            throw new ArgumentException("Markdown rendering requires a Markdown input.", nameof(command));

        if (command.Stationery is { } stationery)
            renderer.RenderWithStationery(command.Input.Path, command.Output, stationery, cancellationToken);
        else
            renderer.RenderStandalone(command.Input.Path, command.Output, cancellationToken);
    }
}
