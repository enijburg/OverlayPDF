namespace OverlayPDF.Application.ComposeDocuments;

/// <summary>Coordinates the composition use case.</summary>
public sealed class ComposeDocumentsHandler(ICompositionPdfRenderer renderer)
{
    /// <summary>Executes an ordered composition request.</summary>
    public void Execute(ComposeDocumentsCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        renderer.Compose(command, cancellationToken);
    }
}
