using System.Diagnostics;
using iText.Forms;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.ComposeDocuments;
using OverlayPDF.Domain;
using OverlayPDF.Markdown;
using OverlayPDF.Utilities;
using Path = System.IO.Path;

namespace OverlayPDF.Composition;

/// <summary>Composes independently rendered documents and decorates their combined pages once.</summary>
public sealed class PdfDocumentComposer(IOptions<PdfOverlayOptions> options, MarkdownProcessor processor,
    ILogger<PdfGenerator> markdownLogger) : ICompositionPdfRenderer
{
    private readonly PdfOverlayOptions _options = options.Value;

    /// <summary>Creates a single PDF in input order without changing the source documents.</summary>
    public void Compose(ComposeDocumentsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        var output = command.Output.Path.Value;
        foreach (var input in command.Inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AtomicPdfOutput.EnsureDistinct(output, input.Path.Value);
        }

        if (command.Stationery is { } stationery)
            AtomicPdfOutput.EnsureDistinct(output, stationery.First.Value, stationery.Continuation.Value);

        var margins = _options.ValidateLayout();
        var structure = _options.MarkdownLayout.Structure;
        if (structure.GenerateTableOfContents && structure.TocPlacement != TableOfContentsPlacement.Beginning)
            throw new InvalidOperationException("Composition supports a single table of contents at the beginning.");

        var hasGeneratedPages = structure.GenerateTableOfContents || command.Inputs.Any(input => input.Kind == DocumentKind.Markdown);
        if (hasGeneratedPages && _options.MarkdownLayout.StylesheetPath is { } stylesheet)
        {
            var directory = string.IsNullOrEmpty(_options.TemplateDirectory)
                ? AppContext.BaseDirectory
                : _options.TemplateDirectory;
            AtomicPdfOutput.EnsureDistinct(output, Path.GetFullPath(stylesheet, Path.GetFullPath(directory)));
        }

        AtomicPdfOutput.Write(output, staging => ComposeCore(command, staging, margins, hasGeneratedPages, cancellationToken),
            command.Output.OverwriteExisting, cancellationToken);
    }

    private void ComposeCore(ComposeDocumentsCommand command, string output, PageMargins margins,
        bool hasGeneratedPages, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var firstTemplate = command.Stationery is { } pair ? new PdfDocument(new PdfReader(pair.First.Value)) : null;
        using var continuationTemplate = command.Stationery is { } templates ? new PdfDocument(new PdfReader(templates.Continuation.Value)) : null;
        var geometry = _options.MarkdownLayout.ResolveStandaloneGeometry();
        if (firstTemplate is not null && continuationTemplate is not null)
        {
            geometry = PdfStationeryTemplate.ReadGeometry(firstTemplate);
            var continuationGeometry = PdfStationeryTemplate.ReadGeometry(continuationTemplate);
            if (hasGeneratedPages && (geometry.Rotation != 0 || !geometry.Matches(continuationGeometry)))
                throw new InvalidDataException("Generated composition pages require matching, unrotated stationery.");
        }

        var pageSize = new PageSize(geometry.Width, geometry.Height);
        if (hasGeneratedPages)
            margins.ValidateForPage(pageSize.GetWidth(), pageSize.GetHeight());

        var workspace = Directory.CreateTempSubdirectory("overlaypdf-compose-");
        try
        {
            using var target = new PdfDocument(new PdfWriter(output));
            List<CompositionOutline> parts = [];
            PdfPageFormCopier formCopier = new();
            for (var index = 0; index < command.Inputs.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var input = command.Inputs[index];
                var partNumber = index + 1;
                var prefix = CompositionNavigation.Prefix(partNumber);
                var partPath = input.Path.Value;
                if (input.Kind == DocumentKind.Markdown)
                {
                    partPath = Path.Combine(workspace.FullName, prefix + "rendered.pdf");
                    var firstPhysicalPart = index == 0 && !_options.MarkdownLayout.Structure.GenerateTableOfContents;
                    var generator = CreateGenerator(firstPhysicalPart);
                    generator.GeneratePdfFromMarkdown(input.Path.Value, partPath, pageSize, cancellationToken);
                }

                // Reopen a private copy for source-local normalization. The original source is read-only.
                var normalized = Path.Combine(workspace.FullName, prefix + "normalized.pdf");
                using (var source = new PdfDocument(new PdfReader(partPath), new PdfWriter(normalized)))
                {
                    if (source.GetNumberOfPages() < 1)
                        throw new InvalidDataException("Every composition input must contain at least one page.");
                    CompositionFormFields.ValidateAndNamespace(source, partNumber, cancellationToken);
                    CompositionNavigation.NormalizeLocalLinks(source, cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                using var content = new PdfDocument(new PdfReader(normalized));
                var offset = target.GetNumberOfPages();
                var count = content.GetNumberOfPages();
                if (PdfAcroForm.GetAcroForm(content, false) is not null)
                    content.CopyPagesTo(1, count, target, formCopier);
                else
                    content.CopyPagesTo(1, count, target);

                cancellationToken.ThrowIfCancellationRequested();
                CompositionFormFields.VerifyCopiedFields(content, target, offset, cancellationToken);
                CompositionNavigation.VerifyCopiedLinks(content, target, offset, cancellationToken);
                CompositionNavigation.CopyNamedDestinations(content, target, partNumber, offset, cancellationToken);
                var title = Path.GetFileNameWithoutExtension(input.Path.Value);
                if (string.IsNullOrWhiteSpace(title))
                    title = Path.GetFileName(input.Path.Value);
                parts.Add(CompositionNavigation.ReadPartOutline(content, target, title, offset, cancellationToken));
            }

            // Do not initialize target outlines until all pages (including the optional front matter)
            // are copied. Source outlines are rebuilt explicitly with remapped destinations.
            if (_options.MarkdownLayout.Structure.GenerateTableOfContents)
                CompositionTableOfContents.Prepend(target, parts, _options, CreateGenerator(firstPhysicalPart: true),
                    pageSize, workspace.FullName, cancellationToken);

            CompositionNavigation.AddOutlines(target, parts, cancellationToken);
            Decorate(target, firstTemplate, continuationTemplate, margins, cancellationToken);
            PdfMetadataWriter.Apply(target, _options.Metadata, cancellationToken);
        }
        finally
        {
            try
            {
                workspace.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not remove composition workspace '{0}': {1}", workspace.FullName, ex.Message);
            }
        }
    }

    private PdfGenerator CreateGenerator(bool firstPhysicalPart)
    {
        // Section heading numbering and cross-references remain source-local. The optional
        // document-wide TOC and page footers are produced only after all sections are assembled.
        var partOptions = _options with
        {
            AddPageNumbers = false,
            Metadata = new(),
            FirstPageTopMarginPoints = firstPhysicalPart ? _options.FirstPageTopMarginPoints : _options.ContinuationTopMarginPoints,
            FirstPageBottomMarginPoints = firstPhysicalPart ? _options.FirstPageBottomMarginPoints : _options.ContinuationBottomMarginPoints,
            MarkdownLayout = _options.MarkdownLayout with
            {
                Structure = _options.MarkdownLayout.Structure with { GenerateTableOfContents = false }
            }
        };
        return new(Options.Create(partOptions), processor, markdownLogger);
    }

    private void Decorate(PdfDocument target, PdfDocument? firstTemplate, PdfDocument? continuationTemplate,
        PageMargins margins, CancellationToken cancellationToken)
    {
        PdfStationeryTemplate? first = firstTemplate is null ? null : PdfStationeryTemplate.Import(firstTemplate, target);
        PdfStationeryTemplate? continuation = continuationTemplate is null ? null : PdfStationeryTemplate.Import(continuationTemplate, target);
        PdfPageRenderer? pageNumbers = _options.AddPageNumbers ? new(target, _options) : null;
        var total = target.GetNumberOfPages();
        for (var index = 1; index <= total; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = target.GetPage(index);
            var background = index == 1 ? first : continuation;
            background?.Apply(page, index, _options.ExistingPdfTemplateFit);

            if ((index > 1 || _options.NumberFirstPage) && pageNumbers is not null)
            {
                if (margins.Left + margins.Right >= PdfPageGeometry.FromPage(page).VisibleWidth)
                    throw new InvalidDataException($"Page {index} has no usable page-number area.");
                pageNumbers.AddPageNumber(index, _options.PageNumberAlignment, margins.Left, margins.Right);
            }
        }
    }
}
