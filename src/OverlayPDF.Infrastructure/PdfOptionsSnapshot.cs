namespace OverlayPDF;

internal static class PdfOptionsSnapshot
{
    internal static PdfOverlayOptions Create(PdfOverlayOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        var layout = options.MarkdownLayout;
        var snapshot = options with
        {
            MarkdownLayout = layout with
            {
                Heading1 = layout.Heading1 with { },
                Heading2 = layout.Heading2 with { },
                Heading3 = layout.Heading3 with { },
                Heading4 = layout.Heading4 is { } h4 ? h4 with { } : null,
                Heading5 = layout.Heading5 is { } h5 ? h5 with { } : null,
                Heading6 = layout.Heading6 is { } h6 ? h6 with { } : null,
                Structure = layout.Structure with { },
                DigitalSignatures = layout.DigitalSignatures with { },
                Mermaid = layout.Mermaid with { }
            },
            Metadata = options.Metadata with
            {
                CustomProperties = new(options.Metadata.CustomProperties, options.Metadata.CustomProperties.Comparer)
            }
        };
        return snapshot;
    }
}
