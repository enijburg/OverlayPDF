using iText.Kernel.Pdf;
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
        var firstBackground = PdfStationeryTemplate.Import(firstTemplate, document);
        var continuationBackground = PdfStationeryTemplate.Import(continuationTemplate, document);

        if (_overlayOptions.FirstPageTopMarginPoints > 0 || _overlayOptions.FirstPageBottomMarginPoints > 0 ||
            _overlayOptions.ContinuationTopMarginPoints > 0 || _overlayOptions.ContinuationBottomMarginPoints > 0)
            logger.LogWarning("Existing PDF content is preserved without translation or clipping. Top and bottom content margins apply only to Markdown.");

        for (var i = 1; i <= pageCount; i++)
        {
            var page = document.GetPage(i);
            var geometry = PdfPageGeometry.FromPage(page);
            var background = i == 1 ? firstBackground : continuationBackground;

            background.Apply(page, i, _overlayOptions.ExistingPdfTemplateFit);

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
}
