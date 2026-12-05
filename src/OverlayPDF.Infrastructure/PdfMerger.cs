using iText.Kernel.Pdf;
using iText.Signatures;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Diagnostics;
using OverlayPDF.Domain;
using OverlayPDF.Utilities;

namespace OverlayPDF;

/// <summary>Applies stationery backgrounds to existing PDFs without replacing their pages or clipping their content.</summary>
public partial class PdfMerger(ILogger<PdfMerger> logger, IOptions<PdfOverlayOptions> options) : IExistingPdfRenderer
{
    private readonly PdfOverlayOptions _overlayOptions = options.Value;

    void IExistingPdfRenderer.Stamp(DocumentPath source, PdfOutput output, StationeryTemplates stationery, CancellationToken cancellationToken) =>
        MergePdfsWithTwoTemplates(source.Value, output.Path.Value, stationery.First.Value, stationery.Continuation.Value, output.OverwriteExisting, cancellationToken);

    /// <summary>Stamps the first and continuation templates while retaining the source document's page geometry and document structures.</summary>
    public void MergePdfsWithTwoTemplates(string textPdfPath, string outputPdfPath,
        string firstTemplatePath, string continuationTemplatePath, CancellationToken cancellationToken = default) =>
        MergePdfsWithTwoTemplates(textPdfPath, outputPdfPath, firstTemplatePath, continuationTemplatePath, overwriteExisting: true, cancellationToken);

    private void MergePdfsWithTwoTemplates(string textPdfPath, string outputPdfPath,
        string firstTemplatePath, string continuationTemplatePath, bool overwriteExisting, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AtomicPdfOutput.EnsureDistinct(outputPdfPath, textPdfPath, firstTemplatePath, continuationTemplatePath);
        var margins = _overlayOptions.ValidateLayout();
        AtomicPdfOutput.Write(outputPdfPath, staging => MergeCore(textPdfPath, staging, firstTemplatePath, continuationTemplatePath, margins, cancellationToken), overwriteExisting, cancellationToken);
    }

    private void MergeCore(string textPdfPath, string outputPdfPath, string firstTemplatePath, string continuationTemplatePath, PageMargins margins, CancellationToken cancellationToken)
    {
        using var stamp = PerformanceDiagnostics.StartPhase("pdf.stamp");
        using var firstTemplate = new PdfDocument(new PdfReader(firstTemplatePath));
        using var continuationTemplate = new PdfDocument(new PdfReader(continuationTemplatePath));
        using var reader = new PdfReader(textPdfPath);
        using var writer = new PdfWriter(outputPdfPath);
        using var document = new PdfDocument(reader, writer);

        cancellationToken.ThrowIfCancellationRequested();
        if (reader.IsEncrypted())
            throw new InvalidDataException("Encrypted input PDFs are not supported.");
        if (new SignatureUtil(document).GetSignatureNames().Count > 0 ||
            document.GetCatalog().GetPdfObject().GetAsDictionary(PdfName.Perms)?.ContainsKey(PdfName.DocMDP) == true)
            throw new InvalidDataException("Signed or certified PDFs cannot be modified without invalidating their signatures.");

        var pageCount = document.GetNumberOfPages();
        if (pageCount < 1)
            throw new InvalidDataException("The input PDF must contain at least one page.");
        cancellationToken.ThrowIfCancellationRequested();
        var firstBackground = PdfStationeryTemplate.Import(firstTemplate, document);
        var continuationBackground = PdfStationeryTemplate.Import(continuationTemplate, document);

        if (margins.FirstTop > 0 || margins.FirstBottom > 0 ||
            margins.ContinuationTop > 0 || margins.ContinuationBottom > 0)
            LogExistingPdfContentPreserved();

        PdfPageRenderer? pageNumbers = _overlayOptions.AddPageNumbers ? new(document, _overlayOptions) : null;
        using var decorate = PerformanceDiagnostics.StartPhase("pdf.decorate-pages");
        for (var i = 1; i <= pageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = document.GetPage(i);
            var geometry = PdfPageGeometry.FromPage(page);
            var background = i == 1 ? firstBackground : continuationBackground;

            background.Apply(page, i, _overlayOptions.ExistingPdfTemplateFit);

            if ((i > 1 || _overlayOptions.NumberFirstPage) && pageNumbers is not null)
            {
                if (margins.Left + margins.Right >= geometry.VisibleWidth)
                    throw new InvalidDataException($"Page {i} has no usable page-number area.");
                pageNumbers.AddPageNumber(i, _overlayOptions.PageNumberAlignment,
                    margins.Left, margins.Right);
            }

            LogAppliedStationeryToPage(i);
        }

        PdfMetadataWriter.Apply(document, _overlayOptions.Metadata, cancellationToken);
    }

    [LoggerMessage(LogLevel.Warning, "Existing PDF content is preserved without translation or clipping. Top and bottom content margins apply only to Markdown.")]
    partial void LogExistingPdfContentPreserved();

    [LoggerMessage(LogLevel.Information, "Applied stationery to page {Page}")]
    partial void LogAppliedStationeryToPage(int page);
}
