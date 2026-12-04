using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Xobject;
using OverlayPDF.Domain;

namespace OverlayPDF.Utilities;

internal readonly record struct PdfStationeryTemplate(PdfFormXObject Background, PageGeometry Geometry)
{
    internal static PageGeometry ReadGeometry(PdfDocument template)
    {
        if (template.GetNumberOfPages() != 1)
            throw new InvalidDataException("Each stationery template must contain exactly one page.");
        return PdfPageGeometry.FromPage(template.GetPage(1));
    }

    internal static PdfStationeryTemplate Import(PdfDocument template, PdfDocument target) =>
        new(template.GetPage(1).CopyAsFormXObject(target), ReadGeometry(template));

    internal void Apply(PdfPage page, int pageNumber, ExistingPdfTemplateFit fit)
    {
        var geometry = PdfPageGeometry.FromPage(page);
        if (geometry.Rotation != Geometry.Rotation)
            throw new InvalidDataException($"Stationery and source page {pageNumber} have different rotations.");
        if (fit == ExistingPdfTemplateFit.RequireMatchingPageGeometry && !geometry.Matches(Geometry))
            throw new InvalidDataException($"Stationery dimensions do not match page {pageNumber}. Use compatible templates or explicitly enable proportional scaling for existing PDFs.");

        var scale = Math.Min(geometry.Width / Geometry.Width, geometry.Height / Geometry.Height);
        var width = Geometry.Width * scale;
        var height = Geometry.Height * scale;
        var bounds = new Rectangle(geometry.Left + (geometry.Width - width) / 2,
            geometry.Bottom + (geometry.Height - height) / 2, width, height);

        var canvas = new PdfCanvas(page.NewContentStreamBefore(), page.GetResources(), page.GetDocument());
        canvas.BeginMarkedContent(PdfName.Artifact);
        canvas.AddXObjectFittedIntoRectangle(Background, bounds);
        canvas.EndMarkedContent();
    }
}
