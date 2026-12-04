using System.Globalization;
using iText.IO.Font.Constants;
using iText.Kernel.Font;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;

namespace OverlayPDF.Utilities;

/// <summary>Shared helpers for drawing page decorations in visible crop-box coordinates.</summary>
internal static class PdfPageRenderer
{
    internal const float PageNumberY = 18f;

    internal static void AddPageNumber(PdfPage page, int pageNumber,
        PageNumberAlignment alignment = PageNumberAlignment.Center,
        float leftMargin = 60f, float rightMargin = 60f)
    {
        const float fontSize = 9f;
        var geometry = PdfPageGeometry.FromPage(page);
        var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
        var text = pageNumber.ToString(CultureInfo.InvariantCulture);
        var textWidth = font.GetWidth(text, fontSize);
        var x = alignment switch
        {
            PageNumberAlignment.Left => leftMargin,
            PageNumberAlignment.Right => geometry.VisibleWidth - rightMargin - textWidth,
            _ => (geometry.VisibleWidth - textWidth) / 2
        };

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
            .MoveText(x, PageNumberY)
            .ShowText(text)
            .EndText();
        canvas.EndMarkedContent();
        canvas.RestoreState();
    }
}
