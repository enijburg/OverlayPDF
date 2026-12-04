using Microsoft.Extensions.Logging;
using OverlayPDF.Application;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Cli;
using OverlayPDF.Domain;

namespace OverlayPDF;

internal sealed class PdfOverlayService(
    ILogger<PdfOverlayService> logger,
    GenerateMarkdownPdfHandler generateMarkdown,
    StampExistingPdfHandler stampPdf)
{
    internal CliExitCode Execute(CliRequest request)
    {
        try
        {
            if (request.Input.Kind == DocumentKind.Markdown)
            {
                generateMarkdown.Execute(new(request.Input, request.Output, request.Stationery));
            }
            else
            {
                var stationery = request.Stationery ?? throw new InvalidOperationException("Existing PDFs require stationery.");
                stampPdf.Execute(new(request.Input, request.Output, stationery));
            }

            logger.LogInformation("Generated PDF: {Output}", request.Output.Path.Value);
            return CliExitCode.Success;
        }
        catch (OutputPublicationException ex)
        {
            logger.LogError(ex, "Unable to publish output: {Output}", request.Output.Path.Value);
            return CliExitCode.OutputUnavailable;
        }
        catch (OperationCanceledException)
        {
            return CliExitCode.Cancelled;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogError(ex, "PDF processing failed: {Input}", request.Input.Path.Value);
            return CliExitCode.ProcessingFailed;
        }
    }
}
