using iText.Kernel.Geom;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Markdown;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Features.GenerateMarkdownPdf.Resources;

[TestClass]
public sealed class LocalMarkdownResourceRetrieverTests
{
    [TestMethod]
    public void Read_RegularLocalFile_ReturnsExactBytes()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var assets = directory.CreateSubdirectory("assets");
            var path = Path.Combine(assets.FullName, "image.bin");
            byte[] expected = [1, 2, 3];
            File.WriteAllBytes(path, expected);

            var retriever = new LocalMarkdownResourceRetriever(directory.FullName);
            Assert.AreSequenceEqual(expected, retriever.GetByteArrayByUrl(new Uri(path)));
            retriever.ThrowIfDenied();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow("https://example.invalid/image.png")]
    [DataRow("http://127.0.0.1/image.png")]
    [DataRow("file://remote-host/image.png")]
    public void Read_RemoteResource_IsRejected(string url)
    {
        var retriever = new LocalMarkdownResourceRetriever(Path.GetTempPath());
        Assert.ThrowsExactly<InvalidDataException>(() => retriever.GetByteArrayByUrl(new Uri(url)));
        Assert.ThrowsExactly<InvalidDataException>(retriever.ThrowIfDenied);
    }

    [TestMethod]
    public void Read_OutsideDocumentDirectory_IsRejected()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var root = directory.CreateSubdirectory("document");
            var outside = Path.Combine(directory.FullName, "private.txt");
            File.WriteAllText(outside, "private");
            var retriever = new LocalMarkdownResourceRetriever(root.FullName);

            Assert.ThrowsExactly<InvalidDataException>(() => retriever.GetByteArrayByUrl(new Uri(outside)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Read_OversizedLocalFile_IsRejected()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var path = Path.Combine(directory.FullName, "large.bin");
            using (var stream = File.Create(path))
                stream.SetLength(LocalMarkdownResourceRetriever.MaximumResourceBytes + 1L);

            var retriever = new LocalMarkdownResourceRetriever(directory.FullName);
            Assert.ThrowsExactly<InvalidDataException>(() => retriever.GetByteArrayByUrl(new Uri(path)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void GenerateMarkdown_RemoteImage_DoesNotPublishPartialDocument()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-resource-");
        try
        {
            var input = Path.Combine(directory.FullName, "input.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(input, "# Document\n\n![blocked](https://example.invalid/image.png)");
            File.WriteAllText(output, "previous destination");

            var processor = new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance));
            var options = Options.Create(new PdfOverlayOptions
            {
                TemplateDirectory = string.Empty,
                FirstPageTemplate = string.Empty,
                ContinuationPageTemplate = string.Empty,
                DefaultFontFamily = "Helvetica"
            });
            var generator = new PdfGenerator(options, processor, NullLogger<PdfGenerator>.Instance);
            Assert.ThrowsExactly<InvalidDataException>(() => generator.GeneratePdfFromMarkdown(input, output, PageSize.A4));
            Assert.AreEqual("previous destination", File.ReadAllText(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
