using Microsoft.Extensions.Logging;
using OverlayPDF.Application;
using OverlayPDF.Application.ComposeDocuments;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Cli;
using OverlayPDF.Domain;

namespace OverlayPDF;

internal sealed partial class PdfOverlayService(
    ILogger<PdfOverlayService> logger,
    GenerateMarkdownPdfHandler generateMarkdown,
    StampExistingPdfHandler stampPdf,
    ComposeDocumentsHandler composeDocuments)
{
    internal CliExitCode Execute(CliRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.CompositionInputs is { } inputs)
            {
                composeDocuments.Execute(new(inputs, request.Output, request.Stationery), cancellationToken);
            }
            else if (request.Input.Kind == DocumentKind.Markdown)
            {
                generateMarkdown.Execute(new(request.Input, request.Output, request.Stationery), cancellationToken);
            }
            else
            {
                var stationery = request.Stationery ?? throw new InvalidOperationException("Existing PDFs require stationery.");
                stampPdf.Execute(new(request.Input, request.Output, stationery), cancellationToken);
            }

            LogPdfGenerated(request.Output.Path.Value);
            return CliExitCode.Success;
        }
        catch (OutputPublicationException ex)
        {
            LogOutputPublicationFailed(ex, request.Output.Path.Value);
            return CliExitCode.OutputUnavailable;
        }
        catch (OperationCanceledException)
        {
            return CliExitCode.Cancelled;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogPdfProcessingFailed(ex, request.Input.Path.Value);
            return CliExitCode.ProcessingFailed;
        }
    }

    [LoggerMessage(LogLevel.Information, "Generated PDF: {Output}")]
    partial void LogPdfGenerated(string output);

    [LoggerMessage(LogLevel.Error, "Unable to publish output: {Output}")]
    partial void LogOutputPublicationFailed(Exception exception, string output);

    [LoggerMessage(LogLevel.Error, "PDF processing failed: {Input}")]
    partial void LogPdfProcessingFailed(Exception exception, string input);
}
