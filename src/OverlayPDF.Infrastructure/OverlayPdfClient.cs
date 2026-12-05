using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.ComposeDocuments;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Composition;
using OverlayPDF.Domain;
using OverlayPDF.Markdown;

namespace OverlayPDF;

/// <summary>File-based PDF rendering API independent of the executable and its configuration host.</summary>
/// <remarks>
/// Operations are synchronous and forward cooperative cancellation. Use independent clients for concurrent
/// rendering requests, and do not write concurrently to the same destination.
/// </remarks>
public sealed class OverlayPdfClient
{
    private readonly GenerateMarkdownPdfHandler _generateMarkdown;
    private readonly StampExistingPdfHandler _stampPdf;
    private readonly ComposeDocumentsHandler _compose;
    private readonly PdfOverlayOptions _options;

    internal OverlayPdfClient(GenerateMarkdownPdfHandler generateMarkdown, StampExistingPdfHandler stampPdf,
        ComposeDocumentsHandler compose, PdfOverlayOptions options)
    {
        _generateMarkdown = generateMarkdown;
        _stampPdf = stampPdf;
        _compose = compose;
        _options = options;
    }

    /// <summary>
    /// Creates a client with a private snapshot of the supplied settings and optional caller-owned logger factory.
    /// No generic host or appsettings file is loaded.
    /// </summary>
    /// <param name="options">Rendering configuration. Provide stationery paths in each command.</param>
    /// <param name="loggerFactory">Optional logging factory, retained but not disposed by the client.</param>
    public static OverlayPdfClient Create(PdfOverlayOptions options, ILoggerFactory? loggerFactory = null)
    {
        var snapshot = PdfOptionsSnapshot.Create(options);
        var settings = Options.Create(snapshot);
        var factory = loggerFactory ?? NullLoggerFactory.Instance;
        var processor = new MarkdownProcessor(new MermaidRenderer(factory.CreateLogger<MermaidRenderer>()));
        var markdownLogger = factory.CreateLogger<PdfGenerator>();
        return new(
            new(new PdfGenerator(settings, processor, markdownLogger)),
            new(new PdfMerger(factory.CreateLogger<PdfMerger>(), settings)),
            new(new PdfDocumentComposer(settings, processor, markdownLogger)),
            snapshot);
    }

    /// <summary>Renders Markdown with optional stationery and atomically publishes the destination.</summary>
    public void GenerateMarkdown(GenerateMarkdownPdfCommand command, CancellationToken cancellationToken = default) =>
        _generateMarkdown.Execute(command, cancellationToken);

    /// <summary>Applies stationery to an existing PDF without changing the source document.</summary>
    public void StampPdf(StampExistingPdfCommand command, CancellationToken cancellationToken = default) =>
        _stampPdf.Execute(command, cancellationToken);

    /// <summary>Composes ordered Markdown and PDF inputs and atomically publishes the result.</summary>
    public void Compose(ComposeDocumentsCommand command, CancellationToken cancellationToken = default) =>
        _compose.Execute(command, cancellationToken);

    /// <summary>Checks standalone settings or stationery assets for Markdown compatibility without rendering.</summary>
    public PageGeometry ValidateTemplate(StationeryTemplates? stationery = null, CancellationToken cancellationToken = default) =>
        PdfTemplateValidator.Validate(_options, stationery, cancellationToken);
}
