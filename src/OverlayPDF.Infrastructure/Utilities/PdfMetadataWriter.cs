using iText.Kernel.Pdf;
using iText.Kernel.XMP;
using iText.Kernel.XMP.Options;

namespace OverlayPDF.Utilities;

/// <summary>Updates the final document information dictionary and corresponding XMP properties.</summary>
internal static class PdfMetadataWriter
{
    internal const string CustomNamespace = "https://github.com/enijburg/OverlayPDF/ns/metadata/1.0/";

    internal static void Apply(PdfDocument document, PdfMetadataOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!options.RequiresApplication)
            return;

        options.Validate();
        // Initialize iText's information dictionary before replacing XMP properties: the
        // library imports existing XMP values when it first constructs the dictionary.
        var info = document.GetDocumentInfo();
        var replace = options.Policy == PdfMetadataPolicy.Replace;

        UpdateInfo(info, "Title", options.Title, replace);
        UpdateInfo(info, "Author", options.Author, replace);
        UpdateInfo(info, "Subject", options.Subject, replace);
        UpdateInfo(info, "Keywords", options.Keywords, replace);

        foreach (var (name, value) in options.CustomProperties)
        {
            cancellationToken.ThrowIfCancellationRequested();
            info.SetMoreInfo(name, value);
        }

        // PDF 2.0 requires XMP for descriptive properties. Do not remove existing XMP
        // when WriteXmp is false, and do not synthesize a packet for ordinary legacy PDFs.
        try
        {
            var metadata = document.GetXmpMetadata(options.WriteXmp || document.GetPdfVersion().CompareTo(PdfVersion.PDF_2_0) >= 0);
            if (metadata is null)
                return;

            UpdateXmpText(metadata, "title", options.Title, replace);
            UpdateXmpText(metadata, "description", options.Subject, replace);
            UpdateXmpArray(metadata, "creator", options.Author, replace, PropertyOptions.ARRAY_ORDERED);
            UpdateXmpArray(metadata, "subject", options.Keywords, replace, PropertyOptions.ARRAY);

            if (replace || options.Keywords is not null)
            {
                metadata.DeleteProperty(XMPConst.NS_PDF, "Keywords");
                if (options.Keywords is { } keywords)
                    metadata.SetProperty(XMPConst.NS_PDF, "Keywords", keywords);
            }

            if (options.CustomProperties.Count > 0)
            {
                _ = XMPMetaFactory.GetSchemaRegistry().RegisterNamespace(CustomNamespace, "overlaypdf");
                foreach (var (name, value) in options.CustomProperties)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    metadata.DeleteProperty(CustomNamespace, name);
                    metadata.SetProperty(CustomNamespace, name, value);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            document.SetXmpMetadata(metadata);
        }
        catch (XMPException ex)
        {
            throw new InvalidDataException("Unable to update PDF XMP metadata.", ex);
        }
    }

    private static void UpdateInfo(PdfDocumentInfo info, string key, string? value, bool replace)
    {
        if (value is not null || replace)
            info.SetMoreInfo(key, value);
    }

    private static void UpdateXmpText(XMPMeta metadata, string name, string? value, bool replace)
    {
        if (value is null && !replace)
            return;

        metadata.DeleteProperty(XMPConst.NS_DC, name);
        if (value is not null)
            metadata.SetLocalizedText(XMPConst.NS_DC, name, XMPConst.X_DEFAULT, XMPConst.X_DEFAULT, value);
    }

    private static void UpdateXmpArray(XMPMeta metadata, string name, string? value, bool replace, int arrayOption)
    {
        if (value is null && !replace)
            return;

        // iText appends Info authors and keywords to existing arrays at close. Remove the
        // old array first so an explicit replacement cannot leave stale authors or keywords.
        metadata.DeleteProperty(XMPConst.NS_DC, name);
        if (value is null)
            return;

        foreach (var item in value.Split([',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal))
            metadata.AppendArrayItem(XMPConst.NS_DC, name, new PropertyOptions(arrayOption), item, null);
    }
}
