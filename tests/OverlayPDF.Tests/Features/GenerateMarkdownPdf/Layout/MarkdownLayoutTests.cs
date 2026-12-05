using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Domain;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Layout;

[TestClass]
public sealed class MarkdownLayoutTests
{
    [TestMethod]
    [DataRow(MarkdownPageFormat.A4, false, 595f, 842f)]
    [DataRow(MarkdownPageFormat.A3, false, 842f, 1191f)]
    [DataRow(MarkdownPageFormat.Letter, true, 792f, 612f)]
    [DataRow(MarkdownPageFormat.Legal, false, 612f, 1008f)]
    [DataRow(MarkdownPageFormat.Custom, false, 400f, 600f)]
    [DataRow(MarkdownPageFormat.Custom, true, 600f, 400f)]
    public void ResolveGeometry_SupportsFormats(MarkdownPageFormat format, bool landscape, float width, float height)
    {
        MarkdownLayoutOptions layout = new() { PageFormat = format, Landscape = landscape };
        if (format == MarkdownPageFormat.Custom)
        {
            layout.CustomWidthPoints = 600f;
            layout.CustomHeightPoints = 400f;
        }

        var geometry = layout.ResolveStandaloneGeometry();
        Assert.AreEqual(width, geometry.Width);
        Assert.AreEqual(height, geometry.Height);
    }

    [TestMethod]
    public void Validate_RejectsInvalidLayout()
    {
        MarkdownLayoutOptions layout = new();
        MarkdownLayoutOptions[] invalid =
        [
            layout with { PageFormat = (MarkdownPageFormat)999 },
            layout with { PageFormat = MarkdownPageFormat.Custom },
            layout with { CustomWidthPoints = 600 },
            layout with { PageFormat = MarkdownPageFormat.Custom, CustomWidthPoints = 500, CustomHeightPoints = float.NaN },
            layout with { BodyFontSizePoints = 0 },
            layout with { BodyLineHeight = float.PositiveInfinity },
            layout with { BodyColor = "red" },
            layout with { BodyColor = "#xx22aa" },
            layout with { Heading1 = new() { MarginBottomPixels = -1 } },
            layout with { Heading2 = new() { Color = "#12345" } },
            layout with { Heading3 = new() { FontSizePoints = -1 } },
            layout with { Heading4 = new() { MarginTopPixels = -1 } },
            layout with { Heading5 = new() { FontSizePoints = 0 } },
            layout with { Heading6 = new() { Color = "black" } },
            layout with { TableFontSizePoints = -1 },
            layout with { TableCellPaddingPixels = -1 },
            layout with { TableHeaderColor = "red" },
            layout with { TableHeaderBorderColor = "red" },
            layout with { TableHeaderBorderWidthPixels = -1 },
            layout with { TableCellBorderColor = "red" },
            layout with { TableCellBorderWidthPixels = -1 },
            layout with { TableEvenRowColor = "red" },
            layout with { CodeFontFamily = " " },
            layout with { CodeFontSizePoints = -1 },
            layout with { CodeBackgroundColor = "red" },
            layout with { CodeBorderColor = "red" },
            layout with { CodeBorderWidthPixels = -1 },
            layout with { StylesheetPath = "" }
        ];
        foreach (var value in invalid)
            Assert.ThrowsExactly<InvalidOperationException>(value.Validate);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("{total}")]
    [DataRow("{page} {unknown}")]
    [DataRow("{page} \u00e9")]
    public void Validate_RejectsInvalidPageNumberFormat(string format)
    {
        var options = CreateOptions() with { PageNumberFormat = format };
        Assert.ThrowsExactly<InvalidOperationException>(options.Validate);
    }

    [TestMethod]
    public void Validate_RejectsInvalidPageNumberValues()
    {
        var options = CreateOptions();
        Assert.ThrowsExactly<InvalidOperationException>((options with { PageNumberStart = 0 }).Validate);
        Assert.ThrowsExactly<InvalidOperationException>((options with { PageNumberFontSizePoints = 0 }).Validate);
        Assert.ThrowsExactly<InvalidOperationException>((options with { PageNumberBottomOffsetPoints = -1 }).Validate);
        Assert.ThrowsExactly<InvalidOperationException>((options with { PageNumberFormat = new string('a', 129) + "{page}" }).Validate);
    }

    [TestMethod]
    public void ApplyLayout_NumbersActualHeadingsAndStripesBodyRowsWithoutChangingIds()
    {
        var pipeline = new MarkdownPipelineBuilder().UseAutoIdentifiers(AutoIdentifierOptions.GitHub).UseAdvancedExtensions().Build();
        const string markdown = """
            # Start

            ## Details

            #### Skipped

            ## Next

            # End

            [Start](#start)

            | Header |
            | --- |
            | First |
            | Second |
            | Third |

            ```
            # Literal
            ```
            """;
        var document = Markdig.Markdown.Parse(markdown, pipeline);
        PdfGenerator.ApplyLayoutToMarkdown(document, new() { NumberHeadings = true, StripeTableRows = true }, CancellationToken.None);
        var html = document.ToHtml(pipeline);

        Assert.Contains("id=\"start\">1 Start", html);
        Assert.Contains("id=\"details\">1.1 Details", html);
        Assert.Contains("id=\"skipped\">1.1.0.1 Skipped", html);
        Assert.Contains("id=\"next\">1.2 Next", html);
        Assert.Contains("id=\"end\">2 End", html);
        Assert.Contains("href=\"#start\"", html);
        Assert.Contains("class=\"even\"", html);
        Assert.Contains("# Literal", html);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Render_UsesConfiguredLayoutAndPageNumbers(bool withStationery)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-layout-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var stylesheet = Path.Combine(directory.FullName, "layout.css");
            File.WriteAllText(stylesheet, "p { color: #345678; }");
            File.WriteAllText(source, "# Heading\n\nBody text.\n\n----\n\n## Next\n\nMore text.");
            var options = CreateOptions() with
            {
                MarkdownLayout = new()
                {
                    PageFormat = MarkdownPageFormat.Letter,
                    Landscape = true,
                    BodyFontSizePoints = 12f,
                    BodyLineHeight = 1.5f,
                    Heading1 = new() { FontSizePoints = 24f },
                    Heading4 = new(),
                    Heading5 = new(),
                    Heading6 = new(),
                    NumberHeadings = true,
                    TableHeaderColor = "#abc",
                    TableEvenRowColor = "#def",
                    CodeBackgroundColor = "#eee",
                    StylesheetPath = stylesheet
                },
                AddPageNumbers = true,
                NumberFirstPage = true,
                PageNumberStart = 10,
                PageNumberFormat = "Page {page} of {total}",
                PageNumberFontSizePoints = 10f,
                PageNumberBottomOffsetPoints = 24f
            };

            IMarkdownPdfRenderer renderer = CreateGenerator(options);
            var input = DocumentPath.Create(source);
            var destination = PdfOutput.Create(output);
            if (withStationery)
            {
                var template = Path.Combine(directory.FullName, "template.pdf");
                PdfTestFixtures.CreatePdf(template, PageSize.A4);
                var path = DocumentPath.Create(template);
                renderer.RenderWithStationery(input, destination, new(path, path), CancellationToken.None);
            }
            else
                renderer.RenderStandalone(input, destination, CancellationToken.None);

            using var pdf = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(2, pdf.GetNumberOfPages());
            var size = pdf.GetPage(1).GetPageSize();
            Assert.AreEqual(withStationery ? 595f : 792f, size.GetWidth());
            Assert.AreEqual(withStationery ? 842f : 612f, size.GetHeight());
            Assert.Contains("1 Heading", PdfTextExtractor.GetTextFromPage(pdf.GetPage(1)));
            Assert.Contains("Page 10 of 2", PdfTextExtractor.GetTextFromPage(pdf.GetPage(1)));
            Assert.Contains("Page 11 of 2", PdfTextExtractor.GetTextFromPage(pdf.GetPage(2)));

            var heading = pdf.GetOutlines(false).GetAllChildren().Single();
            Assert.AreEqual("1 Heading", heading.GetTitle());
            Assert.Contains("heading", pdf.GetCatalog().GetNameTree(PdfName.Dests).GetNames().Keys.Select(key => key.GetValue()));

            TextStyleListener listener = new();
            new PdfCanvasProcessor(listener).ProcessPageContent(pdf.GetPage(1));
            var body = listener.Entries.Single(entry => entry.Text == "Body text.");
            Assert.AreEqual(12f, body.Size, 0.1f);
            Assert.HasCount(3, body.Color);
            Assert.AreEqual(52f / 255, body.Color[0], 0.01f);
            Assert.AreEqual(86f / 255, body.Color[1], 0.01f);
            Assert.AreEqual(120f / 255, body.Color[2], 0.01f);
            var footer = listener.Entries.Single(entry => entry.Text == "Page 10 of 2");
            Assert.AreEqual(10f, footer.Size, 0.1f);
            Assert.AreEqual(24f, footer.Y, 0.1f);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Render_InvalidStylesheet_PreservesExistingDestination(bool containsMarkup)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-css-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var stylesheet = Path.Combine(directory.FullName, "layout.css");
            File.WriteAllText(source, "# Heading");
            File.WriteAllText(output, "previous destination");
            if (containsMarkup)
                File.WriteAllText(stylesheet, "</STYLE><p>Not CSS</p>");
            var options = CreateOptions() with { MarkdownLayout = new() { StylesheetPath = stylesheet } };
            var generator = CreateGenerator(options);
            if (containsMarkup)
                Assert.ThrowsExactly<InvalidDataException>(() => generator.GeneratePdfFromMarkdown(source, output, PageSize.A4));
            else
                Assert.ThrowsExactly<FileNotFoundException>(() => generator.GeneratePdfFromMarkdown(source, output, PageSize.A4));
            Assert.AreEqual("previous destination", File.ReadAllText(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Render_StylesheetCannotBeOverwrittenByOutput()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-css-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "layout.css");
            File.WriteAllText(source, "# Heading");
            File.WriteAllText(output, "p { color: #fff; }");
            var options = CreateOptions() with { MarkdownLayout = new() { StylesheetPath = output } };
            var generator = CreateGenerator(options);

            Assert.ThrowsExactly<ArgumentException>(() => generator.GeneratePdfFromMarkdown(source, output, PageSize.A4));
            Assert.AreEqual("p { color: #fff; }", File.ReadAllText(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class TextStyleListener : IEventListener
    {
        internal List<(string Text, float Size, float Y, float[] Color)> Entries { get; } = [];

        public void EventOccurred(IEventData data, EventType type)
        {
            if (data is TextRenderInfo text)
                Entries.Add((text.GetText(), text.GetFontSize(), text.GetBaseline().GetStartPoint().Get(1), text.GetFillColor().GetColorValue()));
        }

        public ICollection<EventType> GetSupportedEvents() => [EventType.RENDER_TEXT];
    }

    private static PdfOverlayOptions CreateOptions() => new()
    {
        TemplateDirectory = string.Empty,
        FirstPageTemplate = string.Empty,
        ContinuationPageTemplate = string.Empty,
        DefaultFontFamily = "Helvetica"
    };

    private static PdfGenerator CreateGenerator(PdfOverlayOptions options) =>
        new(Options.Create(options), new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), NullLogger<PdfGenerator>.Instance);
}
