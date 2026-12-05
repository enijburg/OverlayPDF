namespace OverlayPDF.Application.ComposeDocuments;

/// <summary>The rendering port for ordered document composition.</summary>
public interface ICompositionPdfRenderer
{
    /// <summary>Renders and atomically publishes the requested composition.</summary>
    void Compose(ComposeDocumentsCommand command, CancellationToken cancellationToken);
}
