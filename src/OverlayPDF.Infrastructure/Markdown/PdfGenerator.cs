using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using iText.Html2pdf;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Navigation;
using iText.Layout.Font;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.Tables;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Diagnostics;
using OverlayPDF.Domain;
using OverlayPDF.Utilities;
using Path = System.IO.Path;

namespace OverlayPDF.Markdown;

/// <summary>
/// Generates PDF documents from markdown content.
/// </summary>
public partial class PdfGenerator(IOptions<PdfOverlayOptions> options, MarkdownProcessor markdownProcessor, ILogger<PdfGenerator> logger) : IMarkdownPdfRenderer
{
    private readonly PdfOverlayOptions _overlayOptions = options.Value;

    void IMarkdownPdfRenderer.RenderStandalone(DocumentPath source, PdfOutput output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var geometry = _overlayOptions.MarkdownLayout.ResolveStandaloneGeometry();
        GeneratePdfFromMarkdown(source.Value, output.Path.Value, new(geometry.Width, geometry.Height), output.OverwriteExisting, cancellationToken);
    }

    void IMarkdownPdfRenderer.RenderWithStationery(DocumentPath source, PdfOutput output, StationeryTemplates stationery, CancellationToken cancellationToken) =>
        GeneratePdfFromMarkdownWithTemplates(source.Value, output.Path.Value, stationery.First.Value, stationery.Continuation.Value, output.OverwriteExisting, cancellationToken);

    /// <summary>
    /// Generates a PDF from markdown content with template overlays applied during generation.
    /// This retains AcroForm fields, annotations and named destinations by stamping the generated document.
    /// </summary>
    public void GeneratePdfFromMarkdownWithTemplates(string markdownPath, string outputPdfPath,
        string firstTemplatePath, string continuationTemplatePath, CancellationToken cancellationToken = default) =>
        GeneratePdfFromMarkdownWithTemplates(markdownPath, outputPdfPath, firstTemplatePath, continuationTemplatePath, overwriteExisting: true, cancellationToken);

    private void GeneratePdfFromMarkdownWithTemplates(string markdownPath, string outputPdfPath,
        string firstTemplatePath, string continuationTemplatePath, bool overwriteExisting, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AtomicPdfOutput.EnsureDistinct(outputPdfPath, markdownPath, firstTemplatePath, continuationTemplatePath);
        EnsureStylesheetIsNotDestination(outputPdfPath);
        AtomicPdfOutput.Write(outputPdfPath, staging => ComposeTemplatedMarkdown(markdownPath, staging, firstTemplatePath, continuationTemplatePath, cancellationToken), overwriteExisting, cancellationToken);
    }

    private void ComposeTemplatedMarkdown(string markdownPath, string outputPdfPath, string firstTemplatePath, string continuationTemplatePath,
        CancellationToken cancellationToken)
    {
        using var compose = PerformanceDiagnostics.StartPhase("pdf.compose");
        using var firstTemplate = new PdfDocument(new PdfReader(firstTemplatePath));
        using var continuationTemplate = new PdfDocument(new PdfReader(continuationTemplatePath));
        cancellationToken.ThrowIfCancellationRequested();
        var geometry = PdfStationeryTemplate.ReadGeometry(firstTemplate);
        var continuationGeometry = PdfStationeryTemplate.ReadGeometry(continuationTemplate);
        if (geometry.Rotation != 0 || !geometry.Matches(continuationGeometry))
            throw new InvalidDataException("Markdown rendering requires unrotated first and continuation templates with matching dimensions.");

        var pageSize = new PageSize(geometry.Width, geometry.Height);
        var tempContentPdf = Path.GetTempFileName();
        try
        {
            var content = RenderMarkdownContent(markdownPath, tempContentPdf, pageSize, finalizeDocument: false, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            using var stationery = PerformanceDiagnostics.StartPhase("pdf.stationery");
            // Stamp the generated document directly: do not copy pages or reconstruct named destinations.
            // Existing form fields, annotations and destinations stay in their original document.
            using var reader = new PdfReader(tempContentPdf);
            using var writer = new PdfWriter(outputPdfPath);
            using var document = new PdfDocument(reader, writer);
            var firstBackground = PdfStationeryTemplate.Import(firstTemplate, document);
            var continuationBackground = PdfStationeryTemplate.Import(continuationTemplate, document);

            var totalPages = document.GetNumberOfPages();
            if (totalPages < 1)
                throw new InvalidDataException("The generated content PDF has no pages.");

            PdfPageRenderer? pageNumbers = _overlayOptions.AddPageNumbers ? new(document, _overlayOptions) : null;
            using var decorate = PerformanceDiagnostics.StartPhase("pdf.decorate-pages");
            for (var i = 1; i <= totalPages; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = document.GetPage(i);
                var background = i == 1 ? firstBackground : continuationBackground;
                background.Apply(page, i, ExistingPdfTemplateFit.RequireMatchingPageGeometry);

                if ((i > 1 || _overlayOptions.NumberFirstPage) && pageNumbers is not null)
                    pageNumbers.AddPageNumber(i, _overlayOptions.PageNumberAlignment,
                        _overlayOptions.LeftMarginPoints, _overlayOptions.RightMarginPoints);
            }

            decorate?.Stop();
            DigitalSignatureFieldFinalizer.Apply(document, content.DigitalSignatureFieldNames,
                _overlayOptions.MarkdownLayout.DigitalSignatures, cancellationToken);
            AddOutlines(document, content.Headings, cancellationToken);
            LogOutputOutlinesAdded(content.Headings.Count);
            PdfMetadataWriter.Apply(document, _overlayOptions.Metadata, cancellationToken);
        }
        finally
        {
            // Cleanup temp file
            if (File.Exists(tempContentPdf))
            {
                try
                {
                    File.Delete(tempContentPdf);
                }
                catch (Exception ex)
                {
                    LogTemporaryPdfDeletionFailed(ex, tempContentPdf);
                }
            }
        }
    }

    /// <summary>
    /// Generates a PDF from markdown content.
    /// </summary>
    internal void GeneratePdfFromMarkdown(string markdownPath, string outputPdfPath, PageSize pageSize, CancellationToken cancellationToken = default) =>
        GeneratePdfFromMarkdown(markdownPath, outputPdfPath, pageSize, overwriteExisting: true, cancellationToken);

    private void GeneratePdfFromMarkdown(string markdownPath, string outputPdfPath, PageSize pageSize, bool overwriteExisting, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AtomicPdfOutput.EnsureDistinct(outputPdfPath, markdownPath);
        EnsureStylesheetIsNotDestination(outputPdfPath);
        AtomicPdfOutput.Write(outputPdfPath, staging => RenderMarkdownContent(markdownPath, staging, pageSize, finalizeDocument: true, cancellationToken), overwriteExisting, cancellationToken);
    }

    private RenderedMarkdownContent RenderMarkdownContent(string markdownPath, string outputPdfPath, PageSize pageSize, bool finalizeDocument, CancellationToken cancellationToken)
    {
        using var render = PerformanceDiagnostics.StartPhase("markdown.render");
        cancellationToken.ThrowIfCancellationRequested();
        var margins = _overlayOptions.ValidateForPage(pageSize.GetWidth(), pageSize.GetHeight());

        // Read and validate source bytes before handing them to the Markdown parser.
        using var read = PerformanceDiagnostics.StartPhase("markdown.read");
        var markdown = MarkdownSourceReader.Read(markdownPath, cancellationToken);
        read?.Stop();
        using var preprocess = PerformanceDiagnostics.StartPhase("markdown.preprocess");
        var preprocessed = markdownProcessor.Preprocess(markdown, _overlayOptions.MarkdownLayout.DigitalSignatures,
            _overlayOptions.MarkdownLayout.Mermaid, cancellationToken);
        preprocess?.Stop();
        var hasSignatureBlocks = preprocessed.HasSignatureBlocks;
        markdown = preprocessed.Text;

        // Convert markdown to HTML using Markdig.
        // UseAutoIdentifiers with GitHub mode must come BEFORE UseAdvancedExtensions so that
        // heading anchor IDs are generated by the GitHub algorithm (numbers and hyphens kept,
        // e.g. "# 1. Overview" → id="1-overview").  UseAdvancedExtensions also calls
        // UseAutoIdentifiers internally with Default mode, which would strip the leading number
        // ("# 1. Overview" → id="overview").  Registering GitHub mode first wins because
        // Markdig skips duplicate extension registrations.
        using var toHtml = PerformanceDiagnostics.StartPhase("markdown.to-html");
        var pipeline = new MarkdownPipelineBuilder()
            .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
            .UseAdvancedExtensions()
            .Build();
        cancellationToken.ThrowIfCancellationRequested();
        var document = Markdig.Markdown.Parse(markdown, pipeline);
        ApplyLayoutToMarkdown(document, _overlayOptions.MarkdownLayout, cancellationToken);
        var headings = ExtractHeadings(document, cancellationToken);
        var toc = MarkdownDocumentStructure.Apply(document, headings, _overlayOptions.MarkdownLayout.Structure, cancellationToken);
        var html = document.ToHtml(pipeline);
        toHtml?.Stop();
        cancellationToken.ThrowIfCancellationRequested();
        using var prepare = PerformanceDiagnostics.StartPhase("pdf.prepare");
        using var prepareHtml = PerformanceDiagnostics.StartPhase("pdf.prepare-html");

        // Apply CSS styling
        var fontFamily = _overlayOptions.DefaultFontFamily;
        var layout = _overlayOptions.MarkdownLayout;

        // Convert points to pixels for CSS (1pt = 1.333px approximately, but we'll use pt directly in CSS)
        var topMarginFirstPage = margins.FirstTop;
        var bottomMarginFirstPage = margins.FirstBottom;
        var topMarginContinuation = margins.ContinuationTop;
        var bottomMarginContinuation = margins.ContinuationBottom;
        var leftMargin = margins.Left;
        var rightMargin = margins.Right;

        var style = FormattableString.Invariant($$"""
                      <style>
                          body {
                              font-family: {{fontFamily}};
                              font-size: {{layout.BodyFontSizePoints}}pt;
                              line-height: {{layout.BodyLineHeight}};
                              color: {{layout.BodyColor}};
                              margin: 0;
                          }

                          h1 {
                              font-size: {{layout.Heading1.FontSizePoints}}pt;
                              font-weight: bold;
                              margin-top: {{(layout.Heading1.MarginTopPixels == 0 ? "0" : FormattableString.Invariant($"{layout.Heading1.MarginTopPixels}px"))}};
                              margin-bottom: {{layout.Heading1.MarginBottomPixels}}px;
                              color: {{layout.Heading1.Color}};
                          }

                          h2 {
                              font-size: {{layout.Heading2.FontSizePoints}}pt;
                              font-weight: bold;
                              margin-top: {{layout.Heading2.MarginTopPixels}}px;
                              margin-bottom: {{layout.Heading2.MarginBottomPixels}}px;
                              color: {{layout.Heading2.Color}};
                          }

                          h3 {
                              font-size: {{layout.Heading3.FontSizePoints}}pt;
                              font-weight: bold;
                              margin-top: {{layout.Heading3.MarginTopPixels}}px;
                              margin-bottom: {{layout.Heading3.MarginBottomPixels}}px;
                              color: {{layout.Heading3.Color}};
                          }

                          p {
                              margin: 8px 0 14px 0;
                          }

                          /* iText-safe table styling */
                          table {
                              width: 100%;
                              border-collapse: collapse;
                              margin-bottom: 20px;
                              font-size: {{layout.TableFontSizePoints}}pt;
                          }

                          th {
                              background-color: {{layout.TableHeaderColor ?? "rgba(239, 239, 239, 0.25)"}};
                              font-weight: bold;
                              padding: {{layout.TableCellPaddingPixels}}px;
                              border-bottom: {{layout.TableHeaderBorderWidthPixels}}px solid {{layout.TableHeaderBorderColor}};
                              text-align: left;
                          }

                          td {
                              padding: {{layout.TableCellPaddingPixels}}px;
                              border-bottom: {{layout.TableCellBorderWidthPixels}}px solid {{layout.TableCellBorderColor}};
                              vertical-align: top;
                          }

                          /* Zebra striping � iText supports this only in this exact form */
                          tr.even td {
                              background-color: {{layout.TableEvenRowColor ?? "rgba(247, 247, 247, 0.25)"}};
                          }

                          /* Totals row � iText friendly */
                          .total-row td {
                              font-weight: bold;
                              background-color: rgba(242, 242, 242, 0.25);
                              border-top: 2px solid #cccccc;
                              border-bottom: 2px solid #cccccc;
                          }

                          .footer-note {
                              font-size: 9pt;
                              color: #666;
                              margin-top: 20px;
                          }

                          /* Code blocks */
                          pre {
                              font-family: {{layout.CodeFontFamily}};
                              font-size: {{layout.CodeFontSizePoints}}pt;
                              background-color: {{layout.CodeBackgroundColor ?? "rgba(245, 245, 245, 0.25)"}};
                              border: {{layout.CodeBorderWidthPixels}}px solid {{layout.CodeBorderColor}};
                              padding: 8px 10px;
                              margin: 8px 0;
                              white-space: pre-wrap;
                              word-wrap: break-word;
                          }

                          code {
                              font-family: {{layout.CodeFontFamily}};
                              font-size: {{layout.CodeFontSizePoints}}pt;
                              background-color: {{layout.CodeBackgroundColor ?? "rgba(245, 245, 245, 0.25)"}};
                              padding: 1px 4px;
                          }

                          pre code {
                              background-color: transparent;
                              padding: 0;
                              border: none;
                          }

                          /* Apply template margins via page rules */
                          @page {
                              margin-top: {{topMarginContinuation}}pt;
                              margin-bottom: {{bottomMarginContinuation}}pt;
                              margin-left: {{leftMargin}}pt;
                              margin-right: {{rightMargin}}pt;
                          }

                          @page :first {
                              margin-top: {{topMarginFirstPage}}pt;
                              margin-bottom: {{bottomMarginFirstPage}}pt;
                              margin-left: {{leftMargin}}pt;
                              margin-right: {{rightMargin}}pt;
                          }
                      </style>
                      """);

        var additionalStyles = new StringBuilder();
        AppendHeadingStyle(additionalStyles, 4, layout.Heading4);
        AppendHeadingStyle(additionalStyles, 5, layout.Heading5);
        AppendHeadingStyle(additionalStyles, 6, layout.Heading6);

        if (ResolveStylesheetPath() is { } stylesheet)
        {
            // This path is selected by trusted template configuration, not by Markdown input.
            var css = MarkdownSourceReader.Read(stylesheet, cancellationToken);
            if (css.Contains("</style", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A custom stylesheet must contain CSS, not HTML style elements.");
            additionalStyles.Append(css);
        }

        var htmlPrefix = additionalStyles.Length == 0
            ? style
            : style + "<style>" + additionalStyles.ToString() + "</style>";
        var htmlSuffix = string.Empty;

        // iText pdfHTML only creates named destinations (required for bookmarks and
        // internal TOC links) for headings that are referenced by at least one
        // <a href="#id"> link somewhere in the document.  Headings that have an id
        // attribute but are not linked would otherwise produce no named destination,
        // leaving all bookmark entries pointing to page 0.
        //
        // Injecting a hidden <div> with an empty anchor for every heading forces iText
        // to create the destinations without adding any visible content or link
        // annotations to the PDF (display:none suppresses layout).
        if (headings.Count > 0)
        {
            var sb = new StringBuilder("<div style=\"display:none\">");
            foreach (var (_, _, id) in headings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sb.Append($"<a href=\"#{WebUtility.HtmlEncode(id)}\"></a>");
            }
            sb.Append("</div>");
            htmlSuffix = sb.ToString();
        }

        prepareHtml?.Stop();
        ConvertHtmlToPdf(htmlPrefix + html + htmlSuffix, markdownPath, outputPdfPath, pageSize,
            hasSignatureBlocks, prepare, cancellationToken);

        if (toc is { IncludesPageNumbers: true })
        {
            // Re-render the same parsed document with resolved numbers. Re-read the actual
            // destinations after each pass; never publish stale numbers if layout reflows.
            MarkdownTableOfContents.StabilizePageNumbers(
                () => toc.ReadPageNumbers(outputPdfPath, _overlayOptions.PageNumberStart, cancellationToken),
                numbers =>
                {
                    using var numberedPrepare = PerformanceDiagnostics.StartPhase("pdf.prepare");
                    using var numberedHtml = PerformanceDiagnostics.StartPhase("pdf.prepare-html");
                    toc.Update(numbers, cancellationToken);
                    var numbered = htmlPrefix + document.ToHtml(pipeline) + htmlSuffix;
                    numberedHtml?.Stop();
                    ConvertHtmlToPdf(numbered, markdownPath, outputPdfPath, pageSize, hasSignatureBlocks,
                        numberedPrepare, cancellationToken);
                }, cancellationToken);
        }

        // Post-process only the final content PDF, preserving fields, destinations and annotations.
        RenderedMarkdownContent content = new(headings, preprocessed.DigitalSignatureFieldNames);
        if (finalizeDocument && (headings.Count > 0 || _overlayOptions.AddPageNumbers || content.DigitalSignatureFieldNames.Count > 0 ||
            _overlayOptions.Metadata.RequiresApplication))
            PostProcessPdf(outputPdfPath, content, cancellationToken);

        return content;
    }

    private void ConvertHtmlToPdf(string html, string markdownPath, string outputPdfPath, PageSize pageSize,
        bool hasSignatureBlocks, Activity? prepare, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Convert HTML to PDF using iText pdfHTML
        using var createDocument = PerformanceDiagnostics.StartPhase("pdf.create-document");
        using var writer = new PdfWriter(outputPdfPath);
        using var pdf = new PdfDocument(writer);
        pdf.SetDefaultPageSize(pageSize);
        createDocument?.Stop();

        using var configureConverter = PerformanceDiagnostics.StartPhase("pdf.configure-converter");
        var converterProperties = new ConverterProperties();
        var baseDir = Path.GetDirectoryName(Path.GetFullPath(markdownPath)) ?? Directory.GetCurrentDirectory();
        converterProperties.SetBaseUri(baseDir);
        var resourceRetriever = new LocalMarkdownResourceRetriever(baseDir, cancellationToken);
        converterProperties.SetResourceRetriever(resourceRetriever);

        // Only enable AcroForm creation if signature blocks are present
        if (hasSignatureBlocks)
        {
            converterProperties.SetCreateAcroForm(true);
            LogAcroFormEnabled();
        }

        configureConverter?.Stop();

        // Keep construction separate from registration: either may perform first-use library initialization.
        using var createFontProvider = PerformanceDiagnostics.StartPhase("pdf.create-font-provider");
        var fontProvider = new FontProvider();
        createFontProvider?.Stop();

        using var standardFonts = PerformanceDiagnostics.StartPhase("pdf.register-standard-fonts");
        StandardFontRegistration.AddTo(fontProvider, cancellationToken);
        standardFonts?.Stop();

        using var customFonts = PerformanceDiagnostics.StartPhase("pdf.register-custom-fonts");
        var fontsDir = _overlayOptions.FontsDirectory;
        if (string.IsNullOrEmpty(fontsDir) && !string.IsNullOrEmpty(_overlayOptions.TemplateDirectory))
        {
            try
            {
                fontsDir = Path.Combine(_overlayOptions.TemplateDirectory, "fonts");
            }
            catch (Exception ex)
            {
                LogFontsDirectoryPathFailed(ex);
                fontsDir = null;
            }
        }

        if (!string.IsNullOrEmpty(fontsDir) && Directory.Exists(fontsDir))
        {
            try
            {
                // Register all fonts in the directory
                fontProvider.AddDirectory(fontsDir);
                LogFontsRegistered(fontsDir);
            }
            catch (Exception ex)
            {
                LogFontRegistrationFailed(ex, fontsDir);
            }
        }

        customFonts?.Stop();
        using var assignFontProvider = PerformanceDiagnostics.StartPhase("pdf.assign-font-provider");
        converterProperties.SetFontProvider(fontProvider);
        assignFontProvider?.Stop();
        prepare?.Stop();

        using var convert = PerformanceDiagnostics.StartPhase("pdf.html-convert");
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            HtmlConverter.ConvertToPdf(html, pdf, converterProperties);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            // Keep the resource failure even when pdfHTML wraps it in a conversion exception.
            resourceRetriever.ThrowIfDenied();
            throw;
        }

        resourceRetriever.ThrowIfDenied();
        convert?.Stop();
        // pdf is now closed by HtmlConverter — named destinations exist in the file.
    }

    /// <summary>
    /// Reopens a finished PDF in stamping mode to finalize signature fields, bookmarks and page numbers,
    /// then writes the result back to the same path.
    /// </summary>
    private void PostProcessPdf(string pdfPath,
        RenderedMarkdownContent content, CancellationToken cancellationToken)
    {
        using var finalize = PerformanceDiagnostics.StartPhase("pdf.finalize");
        AtomicPdfOutput.Write(pdfPath, staging =>
        {
            using var reader = new PdfReader(pdfPath);
            using var writer = new PdfWriter(staging);
            using var doc = new PdfDocument(reader, writer);

            PdfMetadataWriter.Apply(doc, _overlayOptions.Metadata, cancellationToken);
            DigitalSignatureFieldFinalizer.Apply(doc, content.DigitalSignatureFieldNames,
                _overlayOptions.MarkdownLayout.DigitalSignatures, cancellationToken);

            if (content.Headings.Count > 0)
            {
                AddOutlines(doc, content.Headings, cancellationToken);
                LogOutlinesAdded(content.Headings.Count);
            }

            if (_overlayOptions.AddPageNumbers)
            {
                var totalPages = doc.GetNumberOfPages();
                PdfPageRenderer pageNumbers = new(doc, _overlayOptions);
                var firstNumberedPage = _overlayOptions.NumberFirstPage ? 1 : 2;
                using var decorate = PerformanceDiagnostics.StartPhase("pdf.decorate-pages");
                for (var i = firstNumberedPage; i <= totalPages; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    pageNumbers.AddPageNumber(i,
                        _overlayOptions.PageNumberAlignment,
                        _overlayOptions.LeftMarginPoints,
                        _overlayOptions.RightMarginPoints);
                }

                decorate?.Stop();
                LogPageNumbersAdded(totalPages - firstNumberedPage + 1);
            }
        }, cancellationToken);
    }

    private string? ResolveStylesheetPath()
    {
        if (_overlayOptions.MarkdownLayout.StylesheetPath is not { } stylesheet)
            return null;
        var directory = string.IsNullOrEmpty(_overlayOptions.TemplateDirectory)
            ? AppContext.BaseDirectory
            : _overlayOptions.TemplateDirectory;
        return Path.GetFullPath(stylesheet, Path.GetFullPath(directory));
    }

    private void EnsureStylesheetIsNotDestination(string outputPdfPath)
    {
        if (ResolveStylesheetPath() is { } stylesheet)
            AtomicPdfOutput.EnsureDistinct(outputPdfPath, stylesheet);
    }

    private static void AppendHeadingStyle(StringBuilder css, int level, MarkdownHeadingStyle? style)
    {
        if (style is null)
            return;
        css.Append(CultureInfo.InvariantCulture,
            $"h{level} {{ font-size: {style.FontSizePoints}pt; font-weight: bold; color: {style.Color}; margin-top: {style.MarginTopPixels}px; margin-bottom: {style.MarginBottomPixels}px; }}");
    }

    internal static void ApplyLayoutToMarkdown(MarkdownDocument document, MarkdownLayoutOptions layout, CancellationToken cancellationToken)
    {
        if (layout.NumberHeadings)
        {
            int[] counters = new int[6];
            foreach (var block in document)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (block is not HeadingBlock heading || heading.Inline?.FirstChild is not { } first)
                    continue;
                counters[heading.Level - 1]++;
                Array.Clear(counters, heading.Level, counters.Length - heading.Level);
                var number = string.Join(".", counters.Take(heading.Level).Select(value => value.ToString(CultureInfo.InvariantCulture)));
                first.InsertBefore(new LiteralInline(number + " "));
            }
        }

        if (layout.StripeTableRows)
        {
            foreach (var table in document.Descendants<Table>())
            {
                var bodyRow = 0;
                foreach (var block in table)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (block is TableRow { IsHeader: false } row && ++bodyRow % 2 == 0)
                        row.GetAttributes().AddClass("even");
                }
            }
        }
    }

    /// <summary>
    /// Parses the markdown source and returns all ATX headings as a flat list ordered by
    /// document position, together with the level (1-6), the plain-text title, and the
    /// anchor ID that Markdig's AutoIdentifiers extension assigns to each heading.
    /// </summary>
    internal static List<(int Level, string Text, string Id)> ExtractHeadings(string markdown)
    {
        // Use the same GitHub-mode pipeline as the HTML conversion to guarantee that the
        // heading IDs extracted here exactly match the id= attributes written into the HTML.
        var pipeline = new MarkdownPipelineBuilder()
            .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
            .UseAdvancedExtensions()
            .Build();
        return ExtractHeadings(Markdig.Markdown.Parse(markdown, pipeline), CancellationToken.None);
    }

    internal static List<(int Level, string Text, string Id)> ExtractHeadings(MarkdownDocument document, CancellationToken cancellationToken)
    {
        List<(int Level, string Text, string Id)> headings = [];

        foreach (var block in document)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (block is not HeadingBlock heading)
                continue;

            var id = heading.TryGetAttributes()?.Id ?? string.Empty;
            if (string.IsNullOrEmpty(id))
                continue;

            var text = GetInlineText(heading.Inline);
            if (!string.IsNullOrWhiteSpace(text))
                headings.Add((heading.Level, text, id));
        }

        return headings;
    }

    /// <summary>
    /// Recursively extracts plain text from a Markdig inline tree.
    /// </summary>
    private static string GetInlineText(ContainerInline? container)
    {
        if (container is null)
            return string.Empty;

        var sb = new StringBuilder();
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    sb.Append(literal.Content.ToString());
                    break;
                case CodeInline code:
                    sb.Append(code.Content);
                    break;
                case ContainerInline nested:
                    sb.Append(GetInlineText(nested));
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Builds a hierarchical PDF outline (bookmark tree) in <paramref name="pdfDoc"/> from the
    /// supplied heading list.  Each entry targets the named destination that iText pdfHTML creates
    /// from the heading's HTML <c>id</c> attribute, so the bookmarks navigate to the correct page.
    /// </summary>
    internal static void AddOutlines(PdfDocument pdfDoc, IReadOnlyList<(int Level, string Text, string Id)> headings,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (headings.Count == 0)
            return;

        var root = pdfDoc.GetOutlines(false);

        // Build a lookup from heading-id → explicit destination (a PdfArray such as [pageRef /Fit])
        // from the document's names tree.  Using explicit destinations guarantees correct page
        // references; PdfStringDestination (a lazy name lookup) leaves all entries at page 0
        // when the outline is written before HtmlConverter populates the names tree.
        var rawNamesTree = pdfDoc.GetCatalog().GetNameTree(PdfName.Dests).GetNames();
        var namesLookup = rawNamesTree != null
            ? new Dictionary<string, PdfObject>(rawNamesTree.Count, StringComparer.Ordinal)
            : null;
        if (rawNamesTree != null && namesLookup != null)
        {
            foreach (var kvp in rawNamesTree)
            {
                cancellationToken.ThrowIfCancellationRequested();
                namesLookup[kvp.Key.GetValue()] = kvp.Value;
            }
        }

        // Maps heading level → the most-recently-added outline at that level so we can nest children.
        var parentsByLevel = new Dictionary<int, PdfOutline> { [0] = root };

        foreach (var (level, text, id) in headings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Walk up to find the nearest defined parent level.
            var parentLevel = level - 1;
            while (parentLevel > 0 && !parentsByLevel.ContainsKey(parentLevel))
                parentLevel--;

            var parent = parentsByLevel.GetValueOrDefault(parentLevel, root);
            var outline = parent.AddOutline(text);

            // Prefer an explicit destination resolved from the names tree.  This directly
            // references the page object, so PDF viewers can navigate without resolving a
            // string key.  Fall back to a string destination only when the entry is missing.
            if (namesLookup != null && namesLookup.TryGetValue(id, out var destObj))
                outline.AddDestination(PdfDestination.MakeDestination(destObj));
            else
                outline.AddDestination(new PdfStringDestination(id));

            // Register this entry as the current parent for deeper levels and
            // remove any stale entries from previously-visited deeper levels.
            parentsByLevel[level] = outline;
            foreach (var stale in parentsByLevel.Keys.Where(k => k > level).ToList())
                parentsByLevel.Remove(stale);
        }
    }

    [LoggerMessage(LogLevel.Debug, "Added {Count} outline entry/entries to output PDF")]
    partial void LogOutputOutlinesAdded(int count);

    [LoggerMessage(LogLevel.Warning, "Failed to delete temporary PDF file: {TempFile}")]
    partial void LogTemporaryPdfDeletionFailed(Exception exception, string tempFile);

    [LoggerMessage(LogLevel.Debug, "AcroForm creation enabled due to signature blocks in markdown")]
    partial void LogAcroFormEnabled();

    [LoggerMessage(LogLevel.Debug, "Failed to construct fonts directory path from template directory")]
    partial void LogFontsDirectoryPathFailed(Exception exception);

    [LoggerMessage(LogLevel.Debug, "Registered fonts from directory: {FontsDir}")]
    partial void LogFontsRegistered(string fontsDir);

    [LoggerMessage(LogLevel.Warning, "Failed to register fonts from directory: {FontsDir}")]
    partial void LogFontRegistrationFailed(Exception exception, string fontsDir);

    [LoggerMessage(LogLevel.Debug, "Added {Count} outline entry/entries to PDF")]
    partial void LogOutlinesAdded(int count);

    [LoggerMessage(LogLevel.Debug, "Added page numbers to {Count} page(s)")]
    partial void LogPageNumbersAdded(int count);
}
