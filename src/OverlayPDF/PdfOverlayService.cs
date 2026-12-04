using iText.Kernel.Geom;
using Microsoft.Extensions.Logging;
using OverlayPDF.Cli;
using OverlayPDF.Markdown;
using OverlayPDF.Utilities;
using Path = System.IO.Path;

namespace OverlayPDF;

internal sealed class PdfOverlayService(
    ILogger<PdfOverlayService> logger,
    PdfGenerator pdfGenerator,
    PdfMerger pdfMerger)
{
    internal CliExitCode Execute(CliRequest request)
    {
        try
        {
            if (request.FirstTemplatePath is not string first || request.ContinuationTemplatePath is not string continuation)
            {
                pdfGenerator.GeneratePdfFromMarkdown(request.InputPath, request.OutputPath, PageSize.A4);
            }
            else if (Path.GetExtension(request.InputPath).Equals(".md", StringComparison.OrdinalIgnoreCase))
            {
                pdfGenerator.GeneratePdfFromMarkdownWithTemplates(request.InputPath, request.OutputPath, first, continuation);
            }
            else
            {
                pdfMerger.MergePdfsWithTwoTemplates(request.InputPath, request.OutputPath, first, continuation);
            }

            logger.LogInformation("Generated PDF: {Output}", request.OutputPath);
            return CliExitCode.Success;
        }
        catch (OutputPublicationException ex)
        {
            logger.LogError(ex, "Unable to publish output: {Output}", request.OutputPath);
            return CliExitCode.OutputUnavailable;
        }
        catch (OperationCanceledException)
        {
            return CliExitCode.Cancelled;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogError(ex, "PDF processing failed: {Input}", request.InputPath);
            return CliExitCode.ProcessingFailed;
        }
    }
}
