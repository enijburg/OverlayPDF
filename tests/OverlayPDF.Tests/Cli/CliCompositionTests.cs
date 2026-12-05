using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Configuration;
using OverlayPDF.Cli;
using OverlayPDF.Domain;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class CliCompositionTests
{
    [TestMethod]
    public void Parse_Compose_PreservesOrderAndAllowsTemplateFreePdfInputs()
    {
        var arguments = CliArguments.Parse(["--compose", "--no-template", "-o", "result.pdf", "--no-overwrite",
            "first.pdf", "second.md", "third.pdf"]);

        Assert.IsNotNull(arguments.CompositionInputs);
        Assert.AreSequenceEqual<string>([Path.GetFullPath("first.pdf"), Path.GetFullPath("second.md"), Path.GetFullPath("third.pdf")],
            [.. arguments.CompositionInputs.Select(input => input.Path.Value)]);
        Assert.AreEqual(DocumentKind.Pdf, arguments.Input.Kind);
        Assert.IsTrue(arguments.NoTemplate);
        Assert.IsNotNull(arguments.ExplicitOutput);
        Assert.IsFalse(arguments.ExplicitOutput.OverwriteExisting);
    }

    [TestMethod]
    public void Parse_InvalidCompositionArguments_AreRejected()
    {
        string[][] invalid =
        [
            ["a.md", "b.pdf"],
            ["--compose", "a.md", "b.pdf"],
            ["--compose", "-o", "result.pdf", "a.md"],
            ["--compose", "-o", "result.pdf"],
            ["--compose", "-o", "b.pdf", "a.md", "b.pdf"],
            ["--compose", "-o", "result.pdf", "a.txt", "b.pdf"],
            ["--compose", "--list-templates"],
            ["--compose=true", "-o", "result.pdf", "a.md", "b.pdf"],
            ["--no-template", "a.pdf"]
        ];
        foreach (var args in invalid)
            Assert.ThrowsExactly<ArgumentException>(() => CliArguments.Parse(args));
    }

    [TestMethod]
    public void Resolve_CompositionWithNonBeginningTocPlacement_IsRejected()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PdfOverlayOptions:no_template:MarkdownLayout:Structure:GenerateTableOfContents"] = "true",
            ["PdfOverlayOptions:no_template:MarkdownLayout:Structure:TocPlacement"] = "Placeholder"
        }).Build();

        Assert.ThrowsExactly<InvalidOperationException>(() => CliRequest.Resolve(
            CliArguments.Parse(["--compose", "--no-template", "-o", "result.pdf", "a.md", "b.pdf"]), configuration));
    }

    [TestMethod]
    public void Run_Composition_DispatchesAllInputsAndHonorsOverwritePolicy()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-compose-");
        try
        {
            var first = Path.Combine(directory.FullName, "first.md");
            var second = Path.Combine(directory.FullName, "second.pdf");
            var third = Path.Combine(directory.FullName, "third.md");
            var output = Path.Combine(directory.FullName, "result.pdf");
            File.WriteAllText(first, "# First source");
            PdfTestFixtures.CreatePdf(second, PageSize.LETTER, 2);
            File.WriteAllText(third, "# Third source");

            string[] args = ["--compose", "--no-template", "--output", output, "--no-overwrite", first, second, third];
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(args));
            using (var document = new PdfDocument(new PdfReader(output)))
            {
                Assert.AreEqual(4, document.GetNumberOfPages());
                Assert.Contains("First source", PdfTextExtractor.GetTextFromPage(document.GetPage(1)));
                Assert.AreEqual(612f, document.GetPage(2).GetPageSize().GetWidth());
                Assert.Contains("Third source", PdfTextExtractor.GetTextFromPage(document.GetPage(4)));
            }

            var previous = File.ReadAllBytes(output);
            Assert.AreEqual(CliExitCode.OutputUnavailable, CliApplication.Run(args));
            Assert.AreSequenceEqual(previous, File.ReadAllBytes(output));
            File.Delete(second);
            Assert.AreEqual(CliExitCode.InputUnavailable, CliApplication.Run(args));
            Assert.AreSequenceEqual(previous, File.ReadAllBytes(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
