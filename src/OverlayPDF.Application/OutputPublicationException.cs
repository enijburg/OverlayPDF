namespace OverlayPDF.Application;

/// <summary>Indicates that a generated document could not be staged or published.</summary>
public sealed class OutputPublicationException(string message, Exception innerException)
    : IOException(message, innerException)
{
}
