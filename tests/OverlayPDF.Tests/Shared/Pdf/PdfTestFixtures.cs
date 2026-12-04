using iText.Kernel.Geom;
using iText.Kernel.Pdf;

namespace OverlayPDF.Tests.Shared.Pdf;

internal static class PdfTestFixtures
{
    internal static PdfOverlayOptions CreateOptions() => new()
    {
        TemplateDirectory = string.Empty,
        FirstPageTemplate = string.Empty,
        ContinuationPageTemplate = string.Empty,
        DefaultFontFamily = "Helvetica"
    };

    internal static void CreatePdf(string path, PageSize size, int pages = 1, int rotation = 0)
    {
        using var document = new PdfDocument(new PdfWriter(path));
        for (var i = 0; i < pages; i++)
            document.AddNewPage(size).SetRotation(rotation);
    }
}
