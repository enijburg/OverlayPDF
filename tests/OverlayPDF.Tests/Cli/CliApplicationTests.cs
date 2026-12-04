using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Configuration;
using OverlayPDF.Cli;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class CliApplicationTests
{
    [TestMethod]
    public void Run_InvalidArguments_ReturnsArgumentError()
    {
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run([]));
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run(["--template"]));
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run(["--unknown", "document.md"]));
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run(["document.txt"]));
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run(["--no-template", "document.pdf"]));
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run(["--no-template", "-t", "test", "document.md"]));
        Assert.AreEqual(CliExitCode.InvalidArguments, CliApplication.Run(["first.md", "second.md"]));
    }

    [TestMethod]
    public void Run_MissingInput_ReturnsInputError()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.md");
        Assert.AreEqual(CliExitCode.InputUnavailable, CliApplication.Run([path]));
    }

    [TestMethod]
    public void Resolve_DefaultTemplate_IgnoresReservedNoTemplateSection()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-");
        try
        {
            var template = Path.Combine(directory.FullName, "template.pdf");
            using (var document = new PdfDocument(new PdfWriter(template)))
                document.AddNewPage(PageSize.A4);

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PdfOverlayOptions:no_template:DefaultFontFamily"] = "Helvetica",
                ["PdfOverlayOptions:stationery:TemplateDirectory"] = directory.FullName,
                ["PdfOverlayOptions:stationery:FirstPageTemplate"] = "template.pdf",
                ["PdfOverlayOptions:stationery:ContinuationPageTemplate"] = "template.pdf"
            }).Build();

            var request = CliRequest.Resolve(CliArguments.Parse([Path.Combine(directory.FullName, "document.md")]), configuration);

            Assert.AreEqual(template, request.Stationery?.First.Value);
            Assert.AreEqual(template, request.Stationery?.Continuation.Value);
            Assert.AreEqual(Path.Combine(directory.FullName, "document_stationery.pdf"), request.Output.Path.Value);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_UnknownTemplate_ReturnsConfigurationError()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            File.WriteAllText(input, "# Document");
            Assert.AreEqual(CliExitCode.InvalidConfiguration, CliApplication.Run(["--template", Guid.NewGuid().ToString("N"), input]));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_StandaloneMarkdown_PublishesPdfAndReturnsSuccess()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            File.WriteAllText(input, "# Document\n\nBody");
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--no-template", input]));

            using var document = new PdfDocument(new PdfReader(Path.Combine(directory.FullName, "document_no-template.pdf")));
            Assert.AreEqual(1, document.GetNumberOfPages());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_OutputIsDirectory_ReturnsOutputError()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            File.WriteAllText(input, "# Document");
            var output = Directory.CreateDirectory(Path.Combine(directory.FullName, "document_no-template.pdf"));
            Assert.AreEqual(CliExitCode.OutputUnavailable, CliApplication.Run(["--no-template", input]));
            Assert.IsTrue(output.Exists);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Resolve_InvalidMargins_ReturnsConfigurationError()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PdfOverlayOptions:no_template:LeftMarginPoints"] = "-1"
        }).Build();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            CliRequest.Resolve(CliArguments.Parse(["--no-template", "document.md"]), configuration));
    }
}
