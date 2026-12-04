namespace OverlayPDF.Application.StampExistingPdf;

/// <summary>Coordinates existing-PDF stamping.</summary>
public sealed class StampExistingPdfHandler(IExistingPdfRenderer renderer)
{
    /// <summary>Validates the source kind and invokes the stamping port.</summary>
    public void Execute(StampExistingPdfCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Input.Kind != Domain.DocumentKind.Pdf)
            throw new ArgumentException("Stamping requires an existing PDF input.", nameof(command));

        renderer.Stamp(command.Input.Path, command.Output, command.Stationery);
    }
}
