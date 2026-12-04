using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Configuration;
using OverlayPDF.Cli;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class CliCoverageTests
{
    [TestMethod]
    [DataRow("--template=stationery")]
    [DataRow("-t=stationery")]
    public void Parse_InlineTemplateOption_ResolvesTemplate(string option)
    {
        var arguments = CliArguments.Parse([option, "document.md"]);

        Assert.AreEqual("stationery", arguments.TemplateName);
        Assert.AreEqual(Path.GetFullPath("document.md"), arguments.Input.Path.Value);
        Assert.IsFalse(arguments.NoTemplate);
    }

    [TestMethod]
    public void Parse_EndOfOptions_AllowsDashPrefixedFileName()
    {
        var arguments = CliArguments.Parse(["--", "-document.md"]);
        Assert.AreEqual(Path.GetFullPath("-document.md"), arguments.Input.Path.Value);
    }

    [TestMethod]
    public void Parse_NoTemplateEqualsTrue_EnablesStandaloneRendering()
    {
        Assert.IsTrue(CliArguments.Parse(["--no-template=true", "document.md"]).NoTemplate);
    }

    [TestMethod]
    [DataRow("--template=")]
    [DataRow("-t=")]
    public void Parse_EmptyInlineTemplate_RejectsArguments(string option)
    {
        Assert.ThrowsExactly<ArgumentException>(() => CliArguments.Parse([option, "document.md"]));
    }

    [TestMethod]
    public void Parse_DuplicateInlineTemplate_RejectsArguments()
    {
        Assert.ThrowsExactly<ArgumentException>(() => CliArguments.Parse(["--template=one", "-t=two", "document.md"]));
    }

    [TestMethod]
    [DataRow("--help")]
    [DataRow("-h")]
    public void Run_Help_ReturnsSuccess(string option)
    {
        Assert.AreEqual(CliExitCode.Success, CliApplication.Run([option]));
    }

    [TestMethod]
    public void Resolve_NoStationeryConfigured_RejectsRequest()
    {
        var configuration = new ConfigurationBuilder().Build();
        Assert.ThrowsExactly<InvalidOperationException>(() => CliRequest.Resolve(CliArguments.Parse(["document.pdf"]), configuration));
    }

    [TestMethod]
    [DataRow("no_template")]
    [DataRow("../other")]
    [DataRow("nested\\other")]
    [DataRow("drive:name")]
    [DataRow(".")]
    [DataRow("..")]
    public void Resolve_ReservedOrUnsafeTemplateName_RejectsRequest(string name)
    {
        var configuration = new ConfigurationBuilder().Build();
        Assert.ThrowsExactly<InvalidOperationException>(() => CliRequest.Resolve(CliArguments.Parse(["--template", name, "document.md"]), configuration));
    }

    [TestMethod]
    public void Resolve_MissingTemplateSettings_RejectsRequest()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PdfOverlayOptions:stationery:DefaultFontFamily"] = "Helvetica"
        }).Build();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            CliRequest.Resolve(CliArguments.Parse(["--template", "stationery", "document.md"]), configuration));
    }

    [TestMethod]
    public void Resolve_MissingTemplateFile_RejectsRequest()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-");
        try
        {
            using (var document = new PdfDocument(new PdfWriter(Path.Combine(directory.FullName, "template.pdf"))))
                document.AddNewPage(PageSize.A4);

            var configuration = CreateConfiguration(directory.FullName, "missing.pdf");
            Assert.ThrowsExactly<InvalidOperationException>(() => CliRequest.Resolve(CliArguments.Parse(["document.md"]), configuration));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Run_TemplatedDocument_ReturnsSuccessAndPublishesPdf(bool markdown)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-");
        try
        {
            using (var document = new PdfDocument(new PdfWriter(Path.Combine(directory.FullName, "template.pdf"))))
                document.AddNewPage(PageSize.A4);

            var input = Path.Combine(directory.FullName, markdown ? "document.md" : "document.pdf");
            if (markdown)
            {
                File.WriteAllText(input, "# Example\n\nDocument text");
            }
            else
            {
                using var document = new PdfDocument(new PdfWriter(input));
                document.AddNewPage(PageSize.A4);
            }

            var configuration = CreateConfiguration(directory.FullName);
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run([input], configuration));

            var output = Path.Combine(directory.FullName, "document_coverage.pdf");
            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(1, result.GetNumberOfPages());
            if (markdown)
                Assert.Contains("Document text", PdfTextExtractor.GetTextFromPage(result.GetPage(1)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_MalformedPdf_ReturnsProcessingErrorAndPreservesDestination()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-");
        try
        {
            using (var document = new PdfDocument(new PdfWriter(Path.Combine(directory.FullName, "template.pdf"))))
                document.AddNewPage(PageSize.A4);

            var input = Path.Combine(directory.FullName, "document.pdf");
            var output = Path.Combine(directory.FullName, "document_coverage.pdf");
            File.WriteAllText(input, "Not a PDF");
            File.WriteAllText(output, "Previous output");

            Assert.AreEqual(CliExitCode.ProcessingFailed, CliApplication.Run([input], CreateConfiguration(directory.FullName)));
            Assert.AreEqual("Previous output", File.ReadAllText(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static IConfiguration CreateConfiguration(string directory, string continuation = "template.pdf") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DefaultTemplate"] = "coverage",
            ["PdfOverlayOptions:coverage:TemplateDirectory"] = directory,
            ["PdfOverlayOptions:coverage:FirstPageTemplate"] = "template.pdf",
            ["PdfOverlayOptions:coverage:ContinuationPageTemplate"] = continuation,
            ["PdfOverlayOptions:coverage:DefaultFontFamily"] = "Helvetica"
        }).Build();
}
