namespace OverlayPDF.Utilities;

internal sealed class OutputPublicationException(string message, Exception innerException)
    : IOException(message, innerException)
{
}
