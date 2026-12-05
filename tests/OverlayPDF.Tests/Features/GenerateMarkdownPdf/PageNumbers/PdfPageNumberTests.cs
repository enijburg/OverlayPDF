using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.PageNumbers;

/// <summary>
/// Tests for page number rendering.
/// Verifies that page numbers are added to all pages except the first when <see cref="PdfOverlayOptions.AddPageNumbers"/> is true.
/// </summary>
[TestClass]
public sealed class PdfPageNumberTests
{
    // Multi-page markdown: uses a manual page break so the output has at least two pages.
    private const string MultiPageMarkdown = """
        # First Page

        This content is on the first page.

        ----

        # Second Page

        This content is on the second page.
        """;

    [TestMethod]
    public void GeneratePdfFromMarkdownWithTemplates_AddPageNumbersFalse_NoPageNumberOnPage2()
    {
        var (markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath) = CreateTempPaths("no_pn");
        File.WriteAllText(markdownPath, MultiPageMarkdown);
        CreateMinimalTemplatePdf(firstTemplatePath);
        CreateMinimalTemplatePdf(contTemplatePath);

        try
        {
            CreatePdfGenerator(addPageNumbers: false)
                .GeneratePdfFromMarkdownWithTemplates(markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath);

            Assert.IsTrue(File.Exists(outputPdfPath), "Output PDF should be created");

            using var pdfDocWithout = new PdfDocument(new PdfReader(outputPdfPath));
            var totalPages = pdfDocWithout.GetNumberOfPages();
            Assert.IsGreaterThanOrEqualTo(2, totalPages, "PDF should have at least 2 pages");
            for (var i = 1; i <= totalPages; i++)
                Assert.IsEmpty(ReadFooter(pdfDocWithout.GetPage(i)).Entries, $"Unexpected footer on page {i}");

            // With page numbers disabled the extracted text should be the same whether
            // page numbers are enabled or not. Verify by comparing against the enabled variant.
            var outputWithNumbers = outputPdfPath + ".with_pn.pdf";
            CreatePdfGenerator(addPageNumbers: true)
                .GeneratePdfFromMarkdownWithTemplates(markdownPath, outputWithNumbers, firstTemplatePath, contTemplatePath);

            try
            {
                using var pdfDocWith = new PdfDocument(new PdfReader(outputWithNumbers));
                AssertPageNumbers(pdfDocWith);

                var page2Without = PdfTextExtractor.GetTextFromPage(pdfDocWithout.GetPage(2)).Trim();
                var page2With = PdfTextExtractor.GetTextFromPage(pdfDocWith.GetPage(2)).Trim();

                // When disabled, page 2 should have less text than when enabled (no page number).
                Assert.IsLessThan(page2With.Length, page2Without.Length,
                    "Page 2 should have more text when page numbers are enabled");
            }
            finally
            {
                Cleanup(outputWithNumbers);
            }
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath);
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdownWithTemplates_AddPageNumbersTrue_PageNumberOnPage2()
    {
        var (markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath) = CreateTempPaths("with_pn");
        File.WriteAllText(markdownPath, MultiPageMarkdown);
        CreateMinimalTemplatePdf(firstTemplatePath);
        CreateMinimalTemplatePdf(contTemplatePath);

        try
        {
            CreatePdfGenerator(addPageNumbers: true)
                .GeneratePdfFromMarkdownWithTemplates(markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath);

            Assert.IsTrue(File.Exists(outputPdfPath), "Output PDF should be created");

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var totalPages = pdfDoc.GetNumberOfPages();
            Assert.IsGreaterThanOrEqualTo(2, totalPages, "PDF should have at least 2 pages");

            AssertPageNumbers(pdfDoc);
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath);
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdownWithTemplates_AddPageNumbersTrue_FirstPageHasNoPageNumber()
    {
        var (markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath) = CreateTempPaths("first_no_pn");
        File.WriteAllText(markdownPath, MultiPageMarkdown);
        CreateMinimalTemplatePdf(firstTemplatePath);
        CreateMinimalTemplatePdf(contTemplatePath);

        try
        {
            var generatorWithNumbers = CreatePdfGenerator(addPageNumbers: true);
            var generatorWithoutNumbers = CreatePdfGenerator(addPageNumbers: false);

            var outputWithNumbers = outputPdfPath;
            var outputWithout = outputPdfPath + ".no_pn.pdf";

            generatorWithNumbers.GeneratePdfFromMarkdownWithTemplates(markdownPath, outputWithNumbers, firstTemplatePath, contTemplatePath);
            generatorWithoutNumbers.GeneratePdfFromMarkdownWithTemplates(markdownPath, outputWithout, firstTemplatePath, contTemplatePath);

            using var pdfWith = new PdfDocument(new PdfReader(outputWithNumbers));
            using var pdfWithout = new PdfDocument(new PdfReader(outputWithout));

            // Page 1 content should be the same whether page numbers are enabled or not.
            var page1With = PdfTextExtractor.GetTextFromPage(pdfWith.GetPage(1)).Trim();
            var page1Without = PdfTextExtractor.GetTextFromPage(pdfWithout.GetPage(1)).Trim();
            Assert.AreEqual(page1Without, page1With);
            AssertPageNumbers(pdfWith);

            // Page 2 should have extra content (the page number) when enabled.
            var page2With = PdfTextExtractor.GetTextFromPage(pdfWith.GetPage(2)).Trim();
            var page2Without = PdfTextExtractor.GetTextFromPage(pdfWithout.GetPage(2)).Trim();
            Assert.IsGreaterThan(page2Without.Length, page2With.Length,
                "Page 2 should have more text when page numbers are enabled");
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath, outputPdfPath + ".no_pn.pdf", firstTemplatePath, contTemplatePath);
        }
    }

    [TestMethod]
    [DataRow(PageNumberAlignment.Left)]
    [DataRow(PageNumberAlignment.Center)]
    [DataRow(PageNumberAlignment.Right)]
    public void GeneratePdfFromMarkdownWithTemplates_AddPageNumbers_AllAlignmentsProducePageNumber(
        PageNumberAlignment alignment)
    {
        var (markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath) =
            CreateTempPaths($"align_{alignment}");
        File.WriteAllText(markdownPath, MultiPageMarkdown);
        CreateMinimalTemplatePdf(firstTemplatePath);
        CreateMinimalTemplatePdf(contTemplatePath);

        try
        {
            CreatePdfGenerator(addPageNumbers: true, alignment)
                .GeneratePdfFromMarkdownWithTemplates(markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath);

            Assert.IsTrue(File.Exists(outputPdfPath), "Output PDF should be created");

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            Assert.IsGreaterThanOrEqualTo(2, pdfDoc.GetNumberOfPages(), "PDF should have at least 2 pages");

            AssertPageNumbers(pdfDoc);
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath, firstTemplatePath, contTemplatePath);
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdownWithTemplates_DifferentAlignments_ProduceDifferentXPositions()
    {
        var (markdownPath, leftPdfPath, firstTemplatePath, contTemplatePath) = CreateTempPaths("align_cmp_left");
        var centerPdfPath = leftPdfPath.Replace("align_cmp_left", "align_cmp_center");
        var rightPdfPath = leftPdfPath.Replace("align_cmp_left", "align_cmp_right");

        File.WriteAllText(markdownPath, MultiPageMarkdown);
        CreateMinimalTemplatePdf(firstTemplatePath);
        CreateMinimalTemplatePdf(contTemplatePath);

        try
        {
            CreatePdfGenerator(addPageNumbers: true, PageNumberAlignment.Left)
                .GeneratePdfFromMarkdownWithTemplates(markdownPath, leftPdfPath, firstTemplatePath, contTemplatePath);
            CreatePdfGenerator(addPageNumbers: true, PageNumberAlignment.Center)
                .GeneratePdfFromMarkdownWithTemplates(markdownPath, centerPdfPath, firstTemplatePath, contTemplatePath);
            CreatePdfGenerator(addPageNumbers: true, PageNumberAlignment.Right)
                .GeneratePdfFromMarkdownWithTemplates(markdownPath, rightPdfPath, firstTemplatePath, contTemplatePath);

            using var leftDoc = new PdfDocument(new PdfReader(leftPdfPath));
            using var centerDoc = new PdfDocument(new PdfReader(centerPdfPath));
            using var rightDoc = new PdfDocument(new PdfReader(rightPdfPath));

            var leftX = GetPageNumberXPosition(leftDoc.GetPage(2));
            var centerX = GetPageNumberXPosition(centerDoc.GetPage(2));
            var rightX = GetPageNumberXPosition(rightDoc.GetPage(2));

            Assert.IsNotNull(leftX);
            Assert.IsNotNull(centerX);
            Assert.IsNotNull(rightX);

            // Left < Center < Right
            Assert.IsLessThan(centerX.Value, leftX.Value,
                $"Left ({leftX}) should be less than Center ({centerX})");
            Assert.IsLessThan(rightX.Value, centerX.Value,
                $"Center ({centerX}) should be less than Right ({rightX})");
        }
        finally
        {
            Cleanup(markdownPath, leftPdfPath, centerPdfPath, rightPdfPath, firstTemplatePath, contTemplatePath);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GeneratePdfFromMarkdown_WithoutTemplates_RespectsPageNumberOption(bool addPageNumbers)
    {
        var (markdownPath, outputPdfPath, _, _) = CreateTempPaths("standalone");
        File.WriteAllText(markdownPath, MultiPageMarkdown);

        try
        {
            CreatePdfGenerator(addPageNumbers).GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);
            using var pdf = new PdfDocument(new PdfReader(outputPdfPath));
            Assert.IsGreaterThanOrEqualTo(2, pdf.GetNumberOfPages());
            if (addPageNumbers)
            {
                AssertPageNumbers(pdf);
            }
            else
            {
                for (var i = 1; i <= pdf.GetNumberOfPages(); i++)
                    Assert.IsEmpty(ReadFooter(pdf.GetPage(i)).Entries, $"Unexpected footer on page {i}");
            }
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GenerateMarkdown_MultipleDocuments_ReuseOnePageNumberFontPerDocument(bool withStationery)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-page-number-font-");
        try
        {
            const int pageCount = 12;
            var markdownPath = Path.Combine(directory.FullName, "source.md");
            var template = Path.Combine(directory.FullName, "template.pdf");
            File.WriteAllText(markdownPath, string.Join("\n\n----\n\n",
                Enumerable.Repeat("# Section\n\nBody text.", pageCount)));
            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            var generator = CreatePdfGenerator(addPageNumbers: true);

            // Reuse the generator, not the document-bound font, across independent outputs.
            for (var run = 1; run <= 2; run++)
            {
                var output = Path.Combine(directory.FullName, $"output-{run}.pdf");
                if (withStationery)
                    generator.GeneratePdfFromMarkdownWithTemplates(markdownPath, output, template, template);
                else
                    generator.GeneratePdfFromMarkdown(markdownPath, output, PageSize.A4);

                using var document = new PdfDocument(new PdfReader(output));
                Assert.AreEqual(pageCount, document.GetNumberOfPages());
                AssertPageNumbers(document);
                PdfPageNumberAssertions.AssertSharedFont(document);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // ── helpers ─────────────────────────────────────────────────────────────

    private static (string markdownPath, string outputPdfPath, string firstTemplatePath, string contTemplatePath)
        CreateTempPaths(string tag)
    {
        var id = Guid.NewGuid();
        var tmp = Path.GetTempPath();
        return (
            Path.Combine(tmp, $"test_pn_{tag}_{id}.md"),
            Path.Combine(tmp, $"test_pn_{tag}_{id}.pdf"),
            Path.Combine(tmp, $"test_pn_{tag}_{id}_first_tpl.pdf"),
            Path.Combine(tmp, $"test_pn_{tag}_{id}_cont_tpl.pdf")
        );
    }

    /// <summary>Creates a minimal single-page A4 PDF to serve as a template.</summary>
    private static void CreateMinimalTemplatePdf(string path)
    {
        using var writer = new PdfWriter(path);
        using var pdfDoc = new PdfDocument(writer);
        pdfDoc.AddNewPage(PageSize.A4);
    }

    private static void Cleanup(params string[] paths)
    {
        foreach (var path in paths)
            if (File.Exists(path))
                File.Delete(path);
    }

    private static PdfGenerator CreatePdfGenerator(bool addPageNumbers,
        PageNumberAlignment alignment = PageNumberAlignment.Center)
    {
        var options = Options.Create(new PdfOverlayOptions
        {
            TemplateDirectory = Path.GetTempPath(),
            DefaultFontFamily = "Helvetica",
            FontsDirectory = null,
            FirstPageTemplate = "dummy.pdf",
            ContinuationPageTemplate = "dummy.pdf",
            AddPageNumbers = addPageNumbers,
            PageNumberAlignment = alignment
        });

        var mermaidRenderer = new MermaidRenderer(Microsoft.Extensions.Logging.Abstractions.NullLogger<MermaidRenderer>.Instance);
        var markdownProcessor = new MarkdownProcessor(mermaidRenderer);

        return new PdfGenerator(options, markdownProcessor, Microsoft.Extensions.Logging.Abstractions.NullLogger<PdfGenerator>.Instance);
    }

    /// <summary>
    /// Extracts the x-coordinate of the page number text at the bottom of the page.
    /// Returns null if no text is found near the expected page number y-position.
    /// </summary>
    private static float? GetPageNumberXPosition(PdfPage page) => ReadFooter(page).X;

    private static TextPositionStrategy ReadFooter(PdfPage page)
    {
        var strategy = new TextPositionStrategy();
        var processor = new PdfCanvasProcessor(strategy);
        processor.ProcessPageContent(page);
        return strategy;
    }

    private static void AssertPageNumbers(PdfDocument pdf)
    {
        Assert.IsEmpty(ReadFooter(pdf.GetPage(1)).Entries, "First page must not be numbered");
        for (var i = 2; i <= pdf.GetNumberOfPages(); i++)
        {
            var entries = ReadFooter(pdf.GetPage(i)).Entries;
            Assert.HasCount(1, entries, $"Page {i} must contain exactly one page number");
            Assert.AreEqual(i.ToString(System.Globalization.CultureInfo.InvariantCulture), entries[0].Text);
        }
    }
}
