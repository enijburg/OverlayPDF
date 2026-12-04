using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Navigation;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OverlayPDF.Markdown;
using Path = System.IO.Path;

namespace OverlayPDF.Tests;

/// <summary>
/// Tests for PdfGenerator's PDF bookmark (outline) generation.
/// Verifies that PDF bookmarks are created from markdown headings so that the
/// TOC sidebar is populated and heading entries are navigable in PDF viewers.
/// </summary>
[TestClass]
public sealed class PdfGeneratorBookmarksTests
{
    // Markdown with a two-level heading hierarchy so we can verify nesting and titles.
    private const string MarkdownWithHeadings = """
        # Document Title

        ## Introduction

        Some introductory text.

        ## Overview

        Some overview text.

        ### Details

        Detail text under Overview.

        ## Conclusion

        Closing remarks.
        """;

    [TestMethod]
    public void GeneratePdfFromMarkdown_WithHeadings_OutlineIsCreated()
    {
        var (markdownPath, outputPdfPath) = CreateTempPaths("outline");
        File.WriteAllText(markdownPath, MarkdownWithHeadings);

        try
        {
            CreatePdfGenerator().GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            Assert.IsTrue(File.Exists(outputPdfPath), "PDF file should be created");

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var outlines = pdfDoc.GetOutlines(false);
            Assert.IsNotNull(outlines);
            var topLevel = outlines.GetAllChildren();
            Assert.IsNotEmpty(topLevel, "PDF outline should have at least one top-level entry");
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath);
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdown_WithHeadings_OutlineTitlesMatchHeadings()
    {
        var (markdownPath, outputPdfPath) = CreateTempPaths("titles");
        File.WriteAllText(markdownPath, MarkdownWithHeadings);

        try
        {
            CreatePdfGenerator().GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var allTitles = CollectOutlineTitles(pdfDoc.GetOutlines(false));

            Assert.Contains("Document Title", allTitles);
            Assert.Contains("Introduction", allTitles);
            Assert.Contains("Overview", allTitles);
            Assert.Contains("Details", allTitles);
            Assert.Contains("Conclusion", allTitles);
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath);
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdown_WithHeadings_OutlineIsHierarchical()
    {
        var (markdownPath, outputPdfPath) = CreateTempPaths("hierarchy");
        File.WriteAllText(markdownPath, MarkdownWithHeadings);

        try
        {
            CreatePdfGenerator().GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var root = pdfDoc.GetOutlines(false);

            // H1 "Document Title" should be at root level.
            var h1Entry = root.GetAllChildren().FirstOrDefault(o => o.GetTitle() == "Document Title");
            Assert.IsNotNull(h1Entry);

            // H2 headings should be children of the H1 entry.
            var h2Titles = h1Entry.GetAllChildren().Select(o => o.GetTitle()).ToList();
            Assert.Contains("Introduction", h2Titles);
            Assert.Contains("Overview", h2Titles);
            Assert.Contains("Conclusion", h2Titles);

            // H3 "Details" should be a child of "Overview".
            var overviewEntry = h1Entry.GetAllChildren().First(o => o.GetTitle() == "Overview");
            var h3Titles = overviewEntry.GetAllChildren().Select(o => o.GetTitle()).ToList();
            Assert.Contains("Details", h3Titles);
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath);
        }
    }

    [TestMethod]
    public void GeneratePdfFromMarkdown_WithHeadings_OutlineEntriesHaveDestinations()
    {
        var (markdownPath, outputPdfPath) = CreateTempPaths("dests");
        File.WriteAllText(markdownPath, MarkdownWithHeadings);

        try
        {
            CreatePdfGenerator().GeneratePdfFromMarkdown(markdownPath, outputPdfPath, PageSize.A4);

            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            var allOutlines = CollectAllOutlines(pdfDoc.GetOutlines(false));
            Assert.IsNotEmpty(allOutlines, "Expected outline entries in PDF");

            foreach (var outline in allOutlines)
            {
                var dest = outline.GetDestination();
                Assert.IsNotNull(dest);

                // Destinations must be explicit (PdfArray-backed) so they reference the
                // correct page object directly.  A PdfString-backed destination leaves all
                // bookmarks pointing to page 0, which is the bug this test guards against.
                Assert.IsExactInstanceOfType<PdfExplicitDestination>(dest);
            }
        }
        finally
        {
            Cleanup(markdownPath, outputPdfPath);
        }
    }

    [TestMethod]
    public void ExtractHeadings_ReturnsCorrectLevelsAndIds()
    {
        var headings = PdfGenerator.ExtractHeadings(MarkdownWithHeadings);

        Assert.HasCount(5, headings);
        Assert.AreEqual((1, "Document Title", "document-title"), headings[0]);
        Assert.AreEqual((2, "Introduction", "introduction"), headings[1]);
        Assert.AreEqual((2, "Overview", "overview"), headings[2]);
        Assert.AreEqual((3, "Details", "details"), headings[3]);
        Assert.AreEqual((2, "Conclusion", "conclusion"), headings[4]);
    }

    [TestMethod]
    public void AddOutlines_EmptyHeadings_DoesNotCreateOutlineEntries()
    {
        var (_, outputPdfPath) = CreateTempPaths("empty");
        // Create a minimal valid PDF and add outlines to it.
        using (var writer = new PdfWriter(outputPdfPath))
        using (var pdfDoc = new PdfDocument(writer))
        {
            pdfDoc.AddNewPage();
            PdfGenerator.AddOutlines(pdfDoc, []);
        }

        try
        {
            using var pdfDoc = new PdfDocument(new PdfReader(outputPdfPath));
            // No outlines should be present (root outline may exist but has no children).
            var outlines = pdfDoc.GetOutlines(false);
            var children = outlines?.GetAllChildren() ?? [];
            Assert.IsEmpty(children);
        }
        finally
        {
            Cleanup(outputPdfPath);
        }
    }

    // ── helpers ─────────────────────────────────────────────────────────────

    private static List<string> CollectOutlineTitles(PdfOutline root)
    {
        List<string> result = [];
        foreach (var child in root.GetAllChildren())
        {
            result.Add(child.GetTitle());
            result.AddRange(CollectOutlineTitles(child));
        }
        return result;
    }

    private static List<PdfOutline> CollectAllOutlines(PdfOutline root)
    {
        List<PdfOutline> result = [];
        foreach (var child in root.GetAllChildren())
        {
            result.Add(child);
            result.AddRange(CollectAllOutlines(child));
        }
        return result;
    }

    private static (string markdownPath, string outputPdfPath) CreateTempPaths(string tag)
    {
        var id = Guid.NewGuid();
        return (
            Path.Combine(Path.GetTempPath(), $"test_bookmarks_{tag}_{id}.md"),
            Path.Combine(Path.GetTempPath(), $"test_bookmarks_{tag}_{id}.pdf")
        );
    }

    private static void Cleanup(params string[] paths)
    {
        foreach (var path in paths)
            if (File.Exists(path))
                File.Delete(path);
    }

    private static PdfGenerator CreatePdfGenerator()
    {
        var options = Options.Create(new PdfOverlayOptions
        {
            TemplateDirectory = Path.GetTempPath(),
            DefaultFontFamily = "Helvetica",
            FontsDirectory = null,
            FirstPageTemplate = "dummy.pdf",
            ContinuationPageTemplate = "dummy.pdf"
        });

        var flowchartRenderer = new FlowchartRenderer();
        var mermaidRenderer = new MermaidRenderer(Microsoft.Extensions.Logging.Abstractions.NullLogger<MermaidRenderer>.Instance, flowchartRenderer);
        var markdownProcessor = new MarkdownProcessor(
            new TimelineRenderer(),
            new SignatureBlockRenderer(),
            mermaidRenderer);

        return new PdfGenerator(options, markdownProcessor, Microsoft.Extensions.Logging.Abstractions.NullLogger<PdfGenerator>.Instance);
    }
}
