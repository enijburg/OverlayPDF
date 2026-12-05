using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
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
    public void Run_StandaloneLayout_BindsNestedOptionsAndUsesConfiguredPageSize()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-layout-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            File.WriteAllText(input, "# Document");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PdfOverlayOptions:no_template:MarkdownLayout:PageFormat"] = "Custom",
                ["PdfOverlayOptions:no_template:MarkdownLayout:CustomWidthPoints"] = "420",
                ["PdfOverlayOptions:no_template:MarkdownLayout:CustomHeightPoints"] = "600",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Landscape"] = "true",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Heading1:FontSizePoints"] = "25",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Heading1:Color"] = "#123456",
                ["PdfOverlayOptions:no_template:NumberFirstPage"] = "true"
            }).Build();

            var request = CliRequest.Resolve(CliArguments.Parse(["--no-template", input]), configuration);
            Assert.AreEqual(25f, request.Options.MarkdownLayout.Heading1.FontSizePoints);
            Assert.AreEqual("#123456", request.Options.MarkdownLayout.Heading1.Color);
            Assert.AreEqual(12f, request.Options.MarkdownLayout.Heading1.MarginBottomPixels);
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--no-template", input], configuration));
            using var document = new PdfDocument(new PdfReader(request.Output.Path.Value));
            var size = document.GetPage(1).GetPageSize();
            Assert.AreEqual(600f, size.GetWidth());
            Assert.AreEqual(420f, size.GetHeight());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_DocumentStructure_BindsOptionsAndRendersPlaceholder()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-structure-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            File.WriteAllText(input, "# Cover\n\n```toc\n```\n\n## Introduction\n\nSee [reference](xref:conclusion).\n\n## Conclusion");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PdfOverlayOptions:no_template:MarkdownLayout:NumberHeadings"] = "true",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Structure:GenerateTableOfContents"] = "true",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Structure:TocPlacement"] = "Placeholder",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Structure:TocTitle"] = "Section index",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Structure:TocMinimumHeadingLevel"] = "2",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Structure:TocMaximumHeadingLevel"] = "2",
                ["PdfOverlayOptions:no_template:MarkdownLayout:Structure:EnableCrossReferences"] = "true"
            }).Build();

            var request = CliRequest.Resolve(CliArguments.Parse(["--no-template", input]), configuration);
            var structure = request.Options.MarkdownLayout.Structure;
            Assert.IsTrue(structure.GenerateTableOfContents);
            Assert.AreEqual(TableOfContentsPlacement.Placeholder, structure.TocPlacement);
            Assert.AreEqual(2, structure.TocMinimumHeadingLevel);
            Assert.AreEqual(2, structure.TocMaximumHeadingLevel);
            Assert.IsTrue(structure.EnableCrossReferences);
            Assert.IsFalse(structure.TocPageNumbers);

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--no-template", input], configuration));
            using var document = new PdfDocument(new PdfReader(request.Output.Path.Value));
            Assert.AreEqual(1, document.GetNumberOfPages());
            var text = PdfTextExtractor.GetTextFromPage(document.GetPage(1));
            Assert.Contains("Section index", text);
            Assert.Contains("1.1 Introduction", text);
            Assert.Contains("See 1.2 Conclusion.", text);
            Assert.IsLessThan(text.IndexOf("Section index", StringComparison.Ordinal), text.IndexOf("1 Cover", StringComparison.Ordinal));
            Assert.IsLessThan(text.IndexOf("1.1 Introduction", StringComparison.Ordinal), text.IndexOf("Section index", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_DigitalSignatureOptions_BindAndCreateUnsignedField()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-signature-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            File.WriteAllText(input, "```digital-signatures\n| Field | Reviewer |\n| --- | --- |\n| Signature | ... |\n```");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PdfOverlayOptions:no_template:MarkdownLayout:DigitalSignatures:WidthPercent"] = "80",
                ["PdfOverlayOptions:no_template:MarkdownLayout:DigitalSignatures:HeightPoints"] = "50",
                ["PdfOverlayOptions:no_template:MarkdownLayout:DigitalSignatures:BorderWidthPoints"] = "2",
                ["PdfOverlayOptions:no_template:MarkdownLayout:DigitalSignatures:BorderColor"] = "#123456",
                ["PdfOverlayOptions:no_template:MarkdownLayout:DigitalSignatures:BackgroundColor"] = "#eeeeee"
            }).Build();

            var request = CliRequest.Resolve(CliArguments.Parse(["--no-template", input]), configuration);
            var digital = request.Options.MarkdownLayout.DigitalSignatures;
            Assert.AreEqual(80f, digital.WidthPercent);
            Assert.AreEqual(50f, digital.HeightPoints);
            Assert.AreEqual(2f, digital.BorderWidthPoints);
            Assert.AreEqual("#123456", digital.BorderColor);
            Assert.AreEqual("#eeeeee", digital.BackgroundColor);

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--no-template", input], configuration));
            using var document = new PdfDocument(new PdfReader(request.Output.Path.Value));
            var form = PdfAcroForm.GetAcroForm(document, false);
            Assert.IsNotNull(form);
            var field = form.GetField("Unknown_Reviewer_Signature");
            Assert.IsExactInstanceOfType<PdfSignatureFormField>(field);
            Assert.IsFalse(field.GetPdfObject().ContainsKey(PdfName.V));
            Assert.AreEqual(2f, field.GetWidgets().Single().GetBorderStyle().GetAsNumber(PdfName.W).FloatValue());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Resolve_CustomLayoutWithNoContentArea_RejectsConfiguration()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PdfOverlayOptions:no_template:MarkdownLayout:PageFormat"] = "Custom",
            ["PdfOverlayOptions:no_template:MarkdownLayout:CustomWidthPoints"] = "100",
            ["PdfOverlayOptions:no_template:MarkdownLayout:CustomHeightPoints"] = "400",
            ["PdfOverlayOptions:no_template:LeftMarginPoints"] = "60",
            ["PdfOverlayOptions:no_template:RightMarginPoints"] = "60"
        }).Build();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            CliRequest.Resolve(CliArguments.Parse(["--no-template", "document.md"]), configuration));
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
