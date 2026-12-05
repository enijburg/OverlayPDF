using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Diagrams;

[TestClass]
public sealed class ExtendedMermaidPdfTests
{
    [TestMethod]
    [DataRow("sequenceDiagram\nactor User\nparticipant Service\nUser->>Service: Request", "Request")]
    [DataRow("stateDiagram-v2\n[*] --> Waiting\nWaiting --> Ready: Complete\nReady --> [*]", "Complete")]
    [DataRow("classDiagram\nclass Order {\n+int Number\n}\nOrder --> Item : Contains", "Contains")]
    [DataRow("erDiagram\nCUSTOMER ||--o{ ORDER : Places", "Places")]
    [DataRow("gantt\nsection Delivery\nPrepare :work, 2025-01-01, 2d", "Prepare")]
    public void GeneratePdf_ExtendedMermaidFence_EmbedsDiagramAndPreservesBody(string definition, string label)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-extended-mermaid-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(source, $"# Document\n\nBefore diagram.\n\n```mermaid\n{definition}\n```\n\nAfter diagram.");
            var processor = new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
            var options = PdfTestFixtures.CreateOptions() with
            {
                MarkdownLayout = new() { Mermaid = new() { MaximumWidthPixels = 540, MaximumHeightPixels = 660, FontSizePixels = 14 } }
            };
            var generator = new PdfGenerator(Options.Create(options), processor, NullLogger<PdfGenerator>.Instance);
            generator.GeneratePdfFromMarkdown(source, output, PageSize.A4);

            using var document = new PdfDocument(new PdfReader(output));
            List<string> text = [];
            var hasForm = false;
            for (var pageNumber = 1; pageNumber <= document.GetNumberOfPages(); pageNumber++)
            {
                var page = document.GetPage(pageNumber);
                text.Add(PdfTextExtractor.GetTextFromPage(page));
                var xobjects = page.GetResources().GetPdfObject().GetAsDictionary(PdfName.XObject);
                if (xobjects is not null && xobjects.Values().OfType<PdfStream>()
                    .Any(stream => PdfName.Form.Equals(stream.GetAsName(PdfName.Subtype))))
                    hasForm = true;
            }

            var extracted = string.Join(" ", text);
            Assert.Contains("Before diagram.", extracted);
            Assert.Contains(label, extracted);
            Assert.Contains("After diagram.", extracted);
            Assert.DoesNotContain(definition.Split('\n')[0], extracted);
            Assert.IsTrue(hasForm, "Expected an embedded SVG form XObject.");
            Assert.AreEqual("Document", document.GetOutlines(false).GetAllChildren().Single().GetTitle());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Preprocess_ExtendedDiagramWithConfiguredTheme_BindsPaletteAndKeepsLiteralFences()
    {
        const string markdown = """
            ```mermaid
            sequenceDiagram
            A->>B: Actual diagram
            ```

            ````markdown
            ```mermaid
            sequenceDiagram
            A->>B: Literal example
            ```
            ````
            """;
        var processor = new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
        var result = processor.Preprocess(markdown, new(), new() { NodeFillColor = "#123456" }, CancellationToken.None);

        Assert.Contains("#123456", result.Text);
        Assert.Contains("Actual diagram", result.Text);
        Assert.Contains("A->>B: Literal example", result.Text);
        Assert.IsFalse(result.HasSignatureBlocks);
    }
}
