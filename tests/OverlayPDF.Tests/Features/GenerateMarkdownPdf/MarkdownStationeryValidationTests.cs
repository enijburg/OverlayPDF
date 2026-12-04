using iText.Kernel.Geom;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf;

[TestClass]
public sealed class MarkdownStationeryValidationTests
{
    [TestMethod]
    [DataRow("multiple-pages")]
    [DataRow("different-size")]
    [DataRow("different-rotation")]
    public void GenerateTemplatedMarkdown_InvalidStationery_PreservesExistingDestination(string scenario)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-validation-");
        try
        {
            var input = Path.Combine(directory.FullName, "source.md");
            var first = Path.Combine(directory.FullName, "first.pdf");
            var continuation = Path.Combine(directory.FullName, "continuation.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(input, "# Example\n\nDocument.");
            File.WriteAllText(output, "Previous output.");
            PdfTestFixtures.CreatePdf(first, PageSize.A4);
            PdfTestFixtures.CreatePdf(continuation, scenario == "different-size" ? PageSize.LETTER : PageSize.A4,
                scenario == "multiple-pages" ? 2 : 1, scenario == "different-rotation" ? 90 : 0);

            var generator = new PdfGenerator(Options.Create(PdfTestFixtures.CreateOptions()),
                new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), NullLogger<PdfGenerator>.Instance);
            Assert.ThrowsExactly<InvalidDataException>(() =>
                generator.GeneratePdfFromMarkdownWithTemplates(input, output, first, continuation));
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
