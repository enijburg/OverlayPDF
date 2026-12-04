using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Xobject;
using iText.Signatures;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OverlayPDF.Utilities;

namespace OverlayPDF;

/// <summary>Applies stationery backgrounds to existing PDFs without replacing their pages or clipping their content.</summary>
public class PdfMerger(ILogger<PdfMerger> logger, IOptions<PdfOverlayOptions> options)
{
    private readonly PdfOverlayOptions _overlayOptions = options.Value;

    /// <summary>Stamps the first and continuation templates while retaining the source document's page geometry and document structures.</summary>
    public void MergePdfsWithTwoTemplates(string textPdfPath, string outputPdfPath,
        string firstTemplatePath, string continuationTemplatePath)
    {
        AtomicPdfOutput.EnsureDistinct(outputPdfPath, textPdfPath, firstTemplatePath, continuationTemplatePath);
        _overlayOptions.Validate();
        AtomicPdfOutput.Write(outputPdfPath, staging => MergeCore(textPdfPath, staging, firstTemplatePath, continuationTemplatePath));
    }

    private void MergeCore(string textPdfPath, string outputPdfPath, string firstTemplatePath, string continuationTemplatePath)
    {
        using var firstTemplate = new PdfDocument(new PdfReader(firstTemplatePath));
        using var continuationTemplate = new PdfDocument(new PdfReader(continuationTemplatePath));
        using var reader = new PdfReader(textPdfPath);
        using var writer = new PdfWriter(outputPdfPath);
        using var document = new PdfDocument(reader, writer);

        if (reader.IsEncrypted())
            throw new InvalidDataException("Encrypted input PDFs are not supported.");
        if (new SignatureUtil(document).GetSignatureNames().Count > 0 ||
            document.GetCatalog().GetPdfObject().GetAsDictionary(PdfName.Perms)?.ContainsKey(PdfName.DocMDP) == true)
            throw new InvalidDataException("Signed or certified PDFs cannot be modified without invalidating their signatures.");

        var pageCount = document.GetNumberOfPages();
        if (pageCount < 1)
            throw new InvalidDataException("The input PDF must contain at least one page.");
        if (firstTemplate.GetNumberOfPages() != 1 || continuationTemplate.GetNumberOfPages() != 1)
            throw new InvalidDataException("Each stationery template must contain exactly one page.");

        var firstPage = firstTemplate.GetPage(1);
        var continuationPage = continuationTemplate.GetPage(1);
        var firstGeometry = PdfPageGeometry.FromPage(firstPage);
        var continuationGeometry = PdfPageGeometry.FromPage(continuationPage);
        var firstBackground = firstPage.CopyAsFormXObject(document);
        var continuationBackground = continuationPage.CopyAsFormXObject(document);

        if (_overlayOptions.FirstPageTopMarginPoints > 0 || _overlayOptions.FirstPageBottomMarginPoints > 0 ||
            _overlayOptions.ContinuationTopMarginPoints > 0 || _overlayOptions.ContinuationBottomMarginPoints > 0)
            logger.LogWarning("Existing PDF content is preserved without translation or clipping. Top and bottom content margins apply only to Markdown.");

        for (var i = 1; i <= pageCount; i++)
        {
            var page = document.GetPage(i);
            var geometry = PdfPageGeometry.FromPage(page);
            var templateGeometry = i == 1 ? firstGeometry : continuationGeometry;
            var background = i == 1 ? firstBackground : continuationBackground;

            StampBackground(document, page, geometry, background, templateGeometry, i);

            if (i > 1 && _overlayOptions.AddPageNumbers)
            {
                if (_overlayOptions.LeftMarginPoints + _overlayOptions.RightMarginPoints >= geometry.VisibleWidth)
                    throw new InvalidDataException($"Page {i} has no usable page-number area.");
                PdfPageRenderer.AddPageNumber(page, i, _overlayOptions.PageNumberAlignment,
                    _overlayOptions.LeftMarginPoints, _overlayOptions.RightMarginPoints);
            }

            logger.LogInformation("Applied stationery to page {Page}", i);
        }
    }

    private void StampBackground(PdfDocument document, PdfPage page, PdfPageGeometry geometry,
        PdfFormXObject background, PdfPageGeometry template, int pageNumber)
    {
        if (geometry.Rotation != template.Rotation)
            throw new InvalidDataException($"Stationery and source page {pageNumber} have different rotations.");

        if (_overlayOptions.ExistingPdfTemplateFit == ExistingPdfTemplateFit.RequireMatchingPageGeometry && !geometry.Matches(template))
            throw new InvalidDataException($"Stationery dimensions do not match page {pageNumber}. Use ScaleTemplateToFit to fit the background explicitly.");

        var scale = Math.Min(geometry.Width / template.Width, geometry.Height / template.Height);
        var width = template.Width * scale;
        var height = template.Height * scale;
        var bounds = new Rectangle(geometry.Left + (geometry.Width - width) / 2,
            geometry.Bottom + (geometry.Height - height) / 2, width, height);

        var canvas = new PdfCanvas(page.NewContentStreamBefore(), page.GetResources(), document);
        canvas.BeginMarkedContent(PdfName.Artifact);
        canvas.AddXObjectFittedIntoRectangle(background, bounds);
        canvas.EndMarkedContent();
    }
}
