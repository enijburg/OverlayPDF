using System.Globalization;
using System.Text;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf;

[TestClass]
public sealed class MarkdownRenderingRobustnessTests
{
    [TestMethod]
    [DataRow("missing-resource")]
    [DataRow("invalid-encoding")]
    [DataRow("oversized-source")]
    public void GeneratePdf_InvalidSourceOrMissingResource_PreservesExistingDestination(string scenario)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-robustness-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(output, "Previous output.");
            if (scenario == "missing-resource")
            {
                File.WriteAllText(source, "# Document\n\n![missing](missing.png)");
            }
            else if (scenario == "invalid-encoding")
            {
                File.WriteAllBytes(source, [0xc3, 0x28]);
            }
            else
            {
                using var stream = File.Create(source);
                stream.SetLength(MarkdownSourceReader.MaximumSourceBytes + 1L);
            }

            var generator = CreateGenerator();

            Assert.ThrowsExactly<InvalidDataException>(() =>
                generator.GeneratePdfFromMarkdown(source, output, PageSize.A4));
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void GeneratePdf_ManySectionsWithUnicodeAndTables_RetainsContentAndOutlines()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-robustness-");
        try
        {
            const int sectionCount = 12;
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var markdown = new StringBuilder();
            for (var section = 1; section <= sectionCount; section++)
            {
                if (section > 1)
                    markdown.AppendLine("\n----\n");

                markdown.AppendLine(CultureInfo.InvariantCulture, $"# Section {section:D2}");
                markdown.AppendLine("\nRésumé café, naïve. Amount €12.50.\n");
                markdown.AppendLine("| Key | Value |\n| --- | --- |\n| Status | Complete |");
            }
            File.WriteAllText(source, markdown.ToString());

            CreateGenerator().GeneratePdfFromMarkdown(source, output, PageSize.A4);

            using var document = new PdfDocument(new PdfReader(output));
            Assert.IsGreaterThanOrEqualTo(sectionCount, document.GetNumberOfPages());
            var text = new StringBuilder();
            for (var page = 1; page <= document.GetNumberOfPages(); page++)
                text.AppendLine(PdfTextExtractor.GetTextFromPage(document.GetPage(page)));
            var extracted = text.ToString();
            for (var section = 1; section <= sectionCount; section++)
                Assert.Contains(FormattableString.Invariant($"Section {section:D2}"), extracted);
            Assert.Contains("Résumé café", extracted);
            Assert.Contains("Complete", extracted);
            Assert.HasCount(sectionCount, document.GetOutlines(false).GetAllChildren());
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static PdfGenerator CreateGenerator() =>
        new(Options.Create(PdfTestFixtures.CreateOptions()),
            new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)),
            NullLogger<PdfGenerator>.Instance);
}
