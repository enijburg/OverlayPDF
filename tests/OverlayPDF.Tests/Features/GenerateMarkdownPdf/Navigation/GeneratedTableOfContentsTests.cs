using iText.Forms;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Navigation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Logging;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Navigation;

[TestClass]
public sealed class GeneratedTableOfContentsTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void Render_ContentsLinksAndNumberedReferencesSurviveFinalPublication(bool templated, bool pageNumbers)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-toc-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            File.WriteAllText(source, """
                # Overview

                See [reference](xref:details) for more information.

                ----

                ## Details

                Content on the second document page.

                ```signatures
                ## Approvals

                | Field | Manager |
                | --- | --- |
                | **Name** | ... |
                ```
                """);

            var options = PdfTestFixtures.CreateOptions() with
            {
                PageNumberStart = 10,
                MarkdownLayout = new()
                {
                    NumberHeadings = true,
                    Structure = new()
                    {
                        GenerateTableOfContents = true,
                        TocTitle = "Document contents",
                        TocPageNumbers = pageNumbers,
                        TocPageBreakAfter = true,
                        EnableCrossReferences = true
                    }
                }
            };
            var generator = CreateGenerator(options);
            if (templated)
            {
                PdfTestFixtures.CreatePdf(template, PageSize.A4);
                generator.GeneratePdfFromMarkdownWithTemplates(source, output, template, template);
            }
            else
                generator.GeneratePdfFromMarkdown(source, output, PageSize.A4);

            using var pdf = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(3, pdf.GetNumberOfPages());
            var tocText = string.Join(" ", PdfTextExtractor.GetTextFromPage(pdf.GetPage(1))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            Assert.Contains("Document contents", tocText);
            Assert.Contains("1 Overview", tocText);
            Assert.Contains("1.1 Details", tocText);
            if (pageNumbers)
            {
                Assert.Contains("1 Overview 11", tocText);
                Assert.Contains("1.1 Details 12", tocText);
            }
            else
            {
                Assert.DoesNotContain("1 Overview 11", tocText);
                Assert.DoesNotContain("1.1 Details 12", tocText);
            }
            Assert.DoesNotContain("8888888888", tocText);
            Assert.Contains("See 1.1 Details for more information.", PdfTextExtractor.GetTextFromPage(pdf.GetPage(2)));

            var tocLinks = GetDestinationNames(pdf.GetPage(1));
            Assert.Contains("overview", tocLinks);
            Assert.Contains("details", tocLinks);
            Assert.Contains("details", GetDestinationNames(pdf.GetPage(2)));

            var names = pdf.GetCatalog().GetNameTree(PdfName.Dests).GetNames();
            (string Id, int Page)[] expectedDestinations = [("overview", 2), ("details", 3)];
            foreach (var (id, physicalPage) in expectedDestinations)
            {
                var destination = names.Single(entry => entry.Key.GetValue() == id).Value;
                Assert.IsExactInstanceOfType<PdfArray>(destination);
                var page = ((PdfArray)destination).GetAsDictionary(0);
                Assert.IsNotNull(page);
                Assert.AreEqual(physicalPage, pdf.GetPageNumber(page));
            }

            var outline = pdf.GetOutlines(false).GetAllChildren().Single();
            Assert.AreEqual("1 Overview", outline.GetTitle());
            Assert.AreEqual("1.1 Details", outline.GetAllChildren().Single().GetTitle());
            var form = PdfAcroForm.GetAcroForm(pdf, false);
            Assert.IsNotNull(form);
            Assert.HasCount(1, form.GetAllFormFields());
            Assert.Contains("Approvals_Manager_Name", form.GetAllFormFields().Keys);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Render_InvalidStructure_PreservesExistingDestination(bool missingPlaceholder)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-toc-invalid-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(source, missingPlaceholder ? "# Cover" : "# Cover\n\n[reference](xref:missing)");
            File.WriteAllText(output, "Previous output.");
            var options = PdfTestFixtures.CreateOptions() with
            {
                MarkdownLayout = new()
                {
                    Structure = new()
                    {
                        EnableCrossReferences = true,
                        GenerateTableOfContents = missingPlaceholder,
                        TocPlacement = TableOfContentsPlacement.Placeholder
                    }
                }
            };

            Assert.ThrowsExactly<InvalidDataException>(() =>
                CreateGenerator(options).GeneratePdfFromMarkdown(source, output, PageSize.A4));
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.HasCount(2, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void ReadPageNumbers_UsesLogicalPageOffset()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-toc-pages-");
        try
        {
            var path = Path.Combine(directory.FullName, "content.pdf");
            using (var document = new PdfDocument(new PdfWriter(path)))
            {
                document.AddNewPage(PageSize.A4);
                var second = document.AddNewPage(PageSize.A4);
                document.GetCatalog().GetNameTree(PdfName.Dests).AddEntry(new PdfString("second"),
                    PdfExplicitDestination.CreateFit(second).GetPdfObject());
            }

            MarkdownTableOfContents toc = new([(1, "Second", "second")], new() { TocPageNumbers = true });
            Assert.AreSequenceEqual<long>([11], toc.ReadPageNumbers(path, 10, CancellationToken.None));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReadPageNumbers_MissingOrInvalidDestination_Fails(bool invalidDestination)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-toc-pages-");
        try
        {
            var path = Path.Combine(directory.FullName, "content.pdf");
            using (var document = new PdfDocument(new PdfWriter(path)))
            {
                document.AddNewPage(PageSize.A4);
                if (invalidDestination)
                    document.GetCatalog().GetNameTree(PdfName.Dests).AddEntry(new PdfString("heading"), new PdfArray());
            }

            MarkdownTableOfContents toc = new([(1, "Heading", "heading")], new() { TocPageNumbers = true });
            Assert.ThrowsExactly<InvalidDataException>(() => toc.ReadPageNumbers(path, 1, CancellationToken.None));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Render_CancellationDuringNumberedPass_PreservesExistingDestination()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-toc-cancel-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var fonts = directory.CreateSubdirectory("fonts");
            File.WriteAllText(source, "# Heading\n\nBody text.");
            File.WriteAllText(output, "Previous output.");
            using var cancellation = new CancellationTokenSource();
            var conversions = 0;
            var logger = new RecordingLogger<PdfGenerator>(true, entry =>
            {
                if (entry.Template == "Registered fonts from directory: {FontsDir}" && ++conversions == 2)
                    cancellation.Cancel();
            });
            var options = PdfTestFixtures.CreateOptions() with
            {
                FontsDirectory = fonts.FullName,
                MarkdownLayout = new()
                {
                    Structure = new() { GenerateTableOfContents = true, TocPageNumbers = true }
                }
            };
            PdfGenerator generator = new(Options.Create(options),
                new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), logger);

            var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
                generator.GeneratePdfFromMarkdown(source, output, PageSize.A4, cancellation.Token));
            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
            Assert.AreEqual(2, conversions);
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static string[] GetDestinationNames(PdfPage page) =>
        [.. page.GetAnnotations().OfType<PdfLinkAnnotation>()
            .Select(link => link.GetAction()).OfType<PdfDictionary>()
            .Where(action => PdfName.GoTo.Equals(action.Get(PdfName.S)))
            .Select(action => action.Get(PdfName.D)).OfType<PdfString>()
            .Select(destination => destination.GetValue())];

    private static PdfGenerator CreateGenerator(PdfOverlayOptions options) =>
        new(Options.Create(options), new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)),
            NullLogger<PdfGenerator>.Instance);
}
