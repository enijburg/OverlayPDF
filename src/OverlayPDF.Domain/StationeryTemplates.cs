namespace OverlayPDF.Domain;

/// <summary>A complete pair of first-page and continuation-page stationery locations.</summary>
public sealed record StationeryTemplates
{
    /// <summary>Creates a stationery pair. Both locations are required.</summary>
    public StationeryTemplates(DocumentPath first, DocumentPath continuation)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(continuation);
        First = first;
        Continuation = continuation;
    }

    /// <summary>Stationery for the first page.</summary>
    public DocumentPath First { get; }

    /// <summary>Stationery for subsequent pages.</summary>
    public DocumentPath Continuation { get; }
}
