using System.Globalization;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;

namespace OverlayPDF.Utilities;

/// <summary>Draws page numbers in visible crop-box coordinates, reusing one font within the owning PDF.</summary>
internal sealed class PdfPageRenderer(PdfDocument document, PdfOverlayOptions options)
{
    internal const float PageNumberY = 18f;

    private PdfFont? _pageNumberFont;

    internal void AddPageNumber(int pageNumber,
        PageNumberAlignment alignment = PageNumberAlignment.Center,
        float leftMargin = 60f, float rightMargin = 60f)
    {
        var fontSize = options.PageNumberFontSizePoints;
        var page = document.GetPage(pageNumber);
        var geometry = PdfPageGeometry.FromPage(page);
        // PdfFont becomes bound to the output document when first written to its resources.
        // Never cache this object across documents. Defer creation until a page is numbered.
        var font = _pageNumberFont ??= PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
        var logicalNumber = (long)options.PageNumberStart + pageNumber - 1;
        var text = options.PageNumberFormat
            .Replace("{page}", logicalNumber.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{total}", document.GetNumberOfPages().ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        var textWidth = font.GetWidth(text, fontSize);
        var x = alignment switch
        {
            PageNumberAlignment.Left => leftMargin,
            PageNumberAlignment.Right => geometry.VisibleWidth - rightMargin - textWidth,
            _ => (geometry.VisibleWidth - textWidth) / 2
        };

        // Reject footer placement outside the visible page.
        var visibleHeight = geometry.Rotation is 90 or 270 ? geometry.Width : geometry.Height;
        if (x < 0 || x + textWidth > geometry.VisibleWidth ||
            options.PageNumberBottomOffsetPoints >= visibleHeight)
            throw new InvalidDataException($"Page {pageNumber} has no usable page-number area.");

        // Isolate decoration from the graphics state of pre-existing page content.
        var canvas = new PdfCanvas(page, wrapOldContent: true);
        canvas.SaveState();
        switch (geometry.Rotation)
        {
            case 90:
                canvas.ConcatMatrix(0, 1, -1, 0, geometry.Left + geometry.Width, geometry.Bottom);
                break;
            case 180:
                canvas.ConcatMatrix(-1, 0, 0, -1, geometry.Left + geometry.Width, geometry.Bottom + geometry.Height);
                break;
            case 270:
                canvas.ConcatMatrix(0, -1, 1, 0, geometry.Left, geometry.Bottom + geometry.Height);
                break;
            default:
                canvas.ConcatMatrix(1, 0, 0, 1, geometry.Left, geometry.Bottom);
                break;
        }

        canvas.BeginMarkedContent(PdfName.Artifact);
        canvas.BeginText()
            .SetFontAndSize(font, fontSize)
            .MoveText(x, options.PageNumberBottomOffsetPoints)
            .ShowText(text)
            .EndText();
        canvas.EndMarkedContent();
        canvas.RestoreState();
    }
}
