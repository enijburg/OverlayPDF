using System.Globalization;
using iText.IO.Font.Constants;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;

namespace OverlayPDF.Tests.Shared.Pdf;

/// <summary>Structural checks for synthetic documents whose footer is the only numeric text on each page.</summary>
internal static class PdfPageNumberAssertions
{
    internal static void AssertSharedFont(PdfDocument document)
    {
        var pageCount = document.GetNumberOfPages();
        Assert.IsGreaterThanOrEqualTo(3, pageCount, "At least two numbered pages are required to verify reuse.");

        PdfIndirectReference? shared = null;
        for (var i = 2; i <= pageCount; i++)
        {
            var listener = new PageNumberFontListener(i.ToString(CultureInfo.InvariantCulture));
            new PdfCanvasProcessor(listener).ProcessPageContent(document.GetPage(i));
            Assert.HasCount(1, listener.Fonts, $"Page {i} must contain exactly one matching page number.");

            var (reference, baseFont) = listener.Fonts[0];
            Assert.AreEqual(StandardFonts.HELVETICA, baseFont);
            Assert.IsNotNull(reference, $"Page {i} must use an indirect font resource.");
            shared ??= reference;
            Assert.AreEqual(shared.GetObjNumber(), reference.GetObjNumber(), $"Page {i} must reuse the page-number font.");
            Assert.AreEqual(shared.GetGenNumber(), reference.GetGenNumber());
        }
    }

    private sealed class PageNumberFontListener(string expectedText) : IEventListener
    {
        private readonly List<(PdfIndirectReference? Reference, string? BaseFont)> _fonts = [];

        internal IReadOnlyList<(PdfIndirectReference? Reference, string? BaseFont)> Fonts => _fonts;

        public void EventOccurred(IEventData data, EventType type)
        {
            if (type != EventType.RENDER_TEXT || data is not TextRenderInfo text || text.GetText() != expectedText)
                return;

            var dictionary = text.GetFont().GetPdfObject();
            _fonts.Add((dictionary.GetIndirectReference(), dictionary.GetAsName(PdfName.BaseFont)?.GetValue()));
        }

        public ICollection<EventType> GetSupportedEvents() => [EventType.RENDER_TEXT];
    }
}
