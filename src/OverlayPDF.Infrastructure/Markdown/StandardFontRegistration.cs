using iText.IO.Font;
using iText.IO.Font.Constants;
using iText.Layout.Font;

namespace OverlayPDF.Markdown;

/// <summary>Registers standard font programs once for a conversion without sharing document-bound PDF fonts.</summary>
internal static class StandardFontRegistration
{
    // Keep the full set and the selection order of iText 9.8.1.1 FontProvider.AddStandardPdfFonts.
    private static readonly string[] FontNames =
    [
        StandardFonts.COURIER,
        StandardFonts.COURIER_BOLD,
        StandardFonts.COURIER_BOLDOBLIQUE,
        StandardFonts.COURIER_OBLIQUE,
        StandardFonts.HELVETICA,
        StandardFonts.HELVETICA_BOLD,
        StandardFonts.HELVETICA_BOLDOBLIQUE,
        StandardFonts.HELVETICA_OBLIQUE,
        StandardFonts.SYMBOL,
        StandardFonts.TIMES_ROMAN,
        StandardFonts.TIMES_BOLD,
        StandardFonts.TIMES_BOLDITALIC,
        StandardFonts.TIMES_ITALIC,
        StandardFonts.ZAPFDINGBATS
    ];

    internal static void AddTo(FontProvider provider, CancellationToken cancellationToken)
    {
        foreach (var name in FontNames)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Register the parsed program, not just its name and descriptor. iText can
            // otherwise parse metrics again when the selected font is used for rendering.
            // Use iText's existing FontProgram cache; each FontProvider and its PdfFonts
            // still belong to one output document. Null preserves default encoding selection.
            var program = FontProgramFactory.CreateFont(name, cached: true);
            provider.AddFont(program, null);
        }
    }
}
