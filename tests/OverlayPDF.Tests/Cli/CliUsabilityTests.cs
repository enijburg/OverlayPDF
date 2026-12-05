using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Configuration;
using OverlayPDF.Cli;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class CliUsabilityTests
{
    [TestMethod]
    public void Parse_SeparateValueOptions_NormalizesPathsAndKeepsPolicy()
    {
        var arguments = CliArguments.Parse(["--no-template", "--output", "reports/result.pdf", "--config", "configs/brand.json", "--no-overwrite", "document.md"]);

        Assert.AreEqual(Path.GetFullPath("reports/result.pdf"), arguments.ExplicitOutput?.Path.Value);
        Assert.AreEqual(Path.GetFullPath("configs/brand.json"), arguments.ConfigurationFile?.Value);
        Assert.IsFalse(arguments.OverwriteExisting);
        Assert.IsNotNull(arguments.ExplicitOutput);
        Assert.IsFalse(arguments.ExplicitOutput.OverwriteExisting);
        Assert.IsTrue(arguments.NoTemplate);
        Assert.IsFalse(arguments.ListTemplates);
    }

    [TestMethod]
    [DataRow("--output=report.pdf", "--config=brand.json")]
    [DataRow("-o=report.pdf", "-c=brand.json")]
    public void Parse_InlineValueOptions_AcceptsAliases(string output, string config)
    {
        var arguments = CliArguments.Parse(["--overwrite", output, config, "document.md"]);

        Assert.AreEqual(Path.GetFullPath("report.pdf"), arguments.ExplicitOutput?.Path.Value);
        Assert.AreEqual(Path.GetFullPath("brand.json"), arguments.ConfigurationFile?.Value);
        Assert.IsTrue(arguments.OverwriteExisting);
    }

    [TestMethod]
    public void Parse_ShortValueOptionsAndEndMarker_PreserveDashPrefixedInput()
    {
        var arguments = CliArguments.Parse(["-o", "output.pdf", "-c", "brand.json", "--", "-document.md"]);

        Assert.AreEqual(Path.GetFullPath("-document.md"), arguments.Input.Path.Value);
        Assert.AreEqual(Path.GetFullPath("output.pdf"), arguments.ExplicitOutput?.Path.Value);
        Assert.IsTrue(arguments.OverwriteExisting);
    }

    [TestMethod]
    public void Parse_InvalidOptionCombinations_RejectsArguments()
    {
        string[][] invalid =
        [
            ["--output"],
            ["--output", "--no-template", "document.md"],
            ["--output=", "document.md"],
            ["--output", "result.txt", "document.md"],
            ["--output=one.pdf", "-o=two.pdf", "document.md"],
            ["--config"],
            ["--config", "--no-template", "document.md"],
            ["--config=", "document.md"],
            ["--config=one.json", "-c=two.json", "document.md"],
            ["--overwrite", "--no-overwrite", "document.md"],
            ["--overwrite", "--overwrite", "document.md"],
            ["--overwrite=true", "document.md"],
            ["--list-templates", "document.md"],
            ["--list-templates", "--template", "brand"],
            ["--list-templates", "--no-template"],
            ["--list-templates", "--output", "result.pdf"],
            ["--list-templates", "--no-overwrite"],
            ["--list-templates=true"],
            ["--output", "source.pdf", "source.pdf"]
        ];
        foreach (var args in invalid)
            Assert.ThrowsExactly<ArgumentException>(() => CliArguments.Parse(args));
    }

    [TestMethod]
    public void Parse_TemplateDiscovery_HasNoInput()
    {
        var arguments = CliArguments.Parse(["--list-templates", "--config=brand.json"]);

        Assert.IsTrue(arguments.ListTemplates);
        Assert.IsNull(arguments.Document);
        Assert.AreEqual(Path.GetFullPath("brand.json"), arguments.ConfigurationFile?.Value);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = arguments.Input);
    }

    [TestMethod]
    public void Catalog_ListsNamesAndConfiguredDefault_WithoutResolvingTemplates()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DefaultTemplate"] = "zeta",
            ["PdfOverlayOptions:alpha:TemplateDirectory"] = "missing",
            ["PdfOverlayOptions:zeta:TemplateDirectory"] = "also missing",
            ["PdfOverlayOptions:NO_TEMPLATE:DefaultFontFamily"] = "Helvetica"
        }).Build();

        Assert.AreSequenceEqual<string>(["alpha", "zeta"], CliTemplateCatalog.Names(configuration));
        Assert.AreEqual("zeta", CliTemplateCatalog.DefaultName(configuration));

        using StringWriter output = new(System.Globalization.CultureInfo.InvariantCulture);
        CliTemplateCatalog.Write(configuration, output, CancellationToken.None);
        var text = output.ToString();
        Assert.Contains("Default stationery template: zeta", text);
        Assert.Contains("  alpha", text);
        Assert.Contains("  zeta", text);
        Assert.Contains("--no-template", text);
        Assert.DoesNotContain("missing", text);
        Assert.DoesNotContain("NO_TEMPLATE", text);
    }

    [TestMethod]
    public void Catalog_NoConfiguredDefault_UsesSameFallbackAsRendering()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PdfOverlayOptions:beta:TemplateDirectory"] = "missing",
            ["PdfOverlayOptions:alpha:TemplateDirectory"] = "missing"
        }).Build();

        Assert.AreEqual("alpha", CliTemplateCatalog.DefaultName(configuration));

        var empty = new ConfigurationBuilder().Build();
        Assert.IsEmpty(CliTemplateCatalog.Names(empty));
        Assert.IsNull(CliTemplateCatalog.DefaultName(empty));
        using StringWriter output = new(System.Globalization.CultureInfo.InvariantCulture);
        CliTemplateCatalog.Write(empty, output, CancellationToken.None);
        Assert.Contains("Default stationery template: (none)", output.ToString());
    }

    [TestMethod]
    public void Resolve_DefaultDestination_RetainsSuffixAndOverwritePolicy()
    {
        var configuration = new ConfigurationBuilder().Build();
        var request = CliRequest.Resolve(CliArguments.Parse(["--no-template", "--no-overwrite", "document.md"]), configuration);

        Assert.AreEqual(Path.GetFullPath("document_no-template.pdf"), request.Output.Path.Value);
        Assert.IsFalse(request.Output.OverwriteExisting);
    }

    [TestMethod]
    public void Run_ExplicitConfig_ResolvesRelativeStationeryAndDoesNotMergeDefaultTemplates()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-config-");
        try
        {
            var configurationDirectory = directory.CreateSubdirectory("config");
            var templates = configurationDirectory.CreateSubdirectory("stationery");
            var fonts = configurationDirectory.CreateSubdirectory("fonts");
            var stylesheet = Path.Combine(templates.FullName, "layout.css");
            File.WriteAllText(stylesheet, "p { color: #123456; }");
            var template = Path.Combine(templates.FullName, "letterhead.pdf");
            PdfTestFixtures.CreatePdf(template, PageSize.A4);

            var config = Path.Combine(configurationDirectory.FullName, "brand.json");
            File.WriteAllText(config, """
                {
                  "DefaultTemplate": "brand",
                  "PdfOverlayOptions": {
                    "brand": {
                      "TemplateDirectory": "stationery",
                      "FirstPageTemplate": "letterhead.pdf",
                      "ContinuationPageTemplate": "letterhead.pdf",
                      "FontsDirectory": "fonts",
                      "DefaultFontFamily": "Helvetica",
                      "MarkdownLayout": { "StylesheetPath": "layout.css" }
                    }
                  }
                }
                """);

            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "custom name.pdf");
            File.WriteAllText(source, "# Heading\n\nDocument text.");
            string[] args = ["--config", config, "--output", output, source];
            var configuration = new ConfigurationBuilder().AddJsonFile(config, optional: false, reloadOnChange: false).Build();
            var request = CliRequest.Resolve(CliArguments.Parse(args), configuration);
            Assert.AreEqual(template, request.Stationery?.First.Value);
            Assert.AreEqual(templates.FullName, request.Options.TemplateDirectory);
            Assert.AreEqual(fonts.FullName, request.Options.FontsDirectory);
            Assert.AreEqual(output, request.Output.Path.Value);
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(args));

            using (var document = new PdfDocument(new PdfReader(output)))
            {
                Assert.AreEqual(1, document.GetNumberOfPages());
                Assert.Contains("Document text.", PdfTextExtractor.GetTextFromPage(document.GetPage(1)));
            }

            Assert.IsFalse(File.Exists(Path.Combine(directory.FullName, "source_brand.pdf")));
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--list-templates", "--config", config]));
            Assert.AreEqual(CliExitCode.InvalidConfiguration, CliApplication.Run(["--config", config, "--template", "template_1", source]));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_ExplicitStandaloneConfig_ResolvesStylesheetRelativeToConfigDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-css-");
        try
        {
            var configurationDirectory = directory.CreateSubdirectory("config");
            var stylesheet = Path.Combine(configurationDirectory.FullName, "layout.css");
            File.WriteAllText(stylesheet, "p { color: #345678; }");
            var config = Path.Combine(configurationDirectory.FullName, "brand.json");
            File.WriteAllText(config, """
                {
                  "PdfOverlayOptions": {
                    "no_template": {
                      "DefaultFontFamily": "Helvetica",
                      "MarkdownLayout": {
                        "PageFormat": "Letter",
                        "Landscape": true,
                        "StylesheetPath": "layout.css"
                      }
                    }
                  }
                }
                """);
            var source = Path.Combine(directory.FullName, "source.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(source, "# Heading\n\nBody text.");
            string[] args = ["--config", config, "--no-template", "--output", output, source];
            var configuration = new ConfigurationBuilder().AddJsonFile(config, optional: false, reloadOnChange: false).Build();
            var request = CliRequest.Resolve(CliArguments.Parse(args), configuration);
            Assert.AreEqual(stylesheet, request.Options.MarkdownLayout.StylesheetPath);

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(args));
            using var document = new PdfDocument(new PdfReader(output));
            var size = document.GetPage(1).GetPageSize();
            Assert.AreEqual(792f, size.GetWidth());
            Assert.AreEqual(612f, size.GetHeight());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Run_MissingOrMalformedConfig_ReturnsConfigurationError(bool malformed)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-config-");
        try
        {
            var config = Path.Combine(directory.FullName, "brand.json");
            if (malformed)
                File.WriteAllText(config, "{");
            Assert.AreEqual(CliExitCode.InvalidConfiguration, CliApplication.Run(["--config", config, "--list-templates"]));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_OutputEqualsExplicitConfiguration_PreservesConfiguration()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-config-");
        try
        {
            var config = Path.Combine(directory.FullName, "configuration.pdf");
            File.WriteAllText(config, "{}");
            var input = Path.Combine(directory.FullName, "source.md");
            File.WriteAllText(input, "# Heading");

            Assert.AreEqual(CliExitCode.InvalidConfiguration,
                CliApplication.Run(["--no-template", "--config", config, "--output", config, input]));
            Assert.AreEqual("{}", File.ReadAllText(config));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow("standalone")]
    [DataRow("branded")]
    [DataRow("stamp")]
    public void Run_OverwritePolicy_AllRenderersHonorExplicitDestination(string mode)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-output-");
        try
        {
            var template = Path.Combine(directory.FullName, "template.pdf");
            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            var input = Path.Combine(directory.FullName, mode == "stamp" ? "source.pdf" : "source.md");
            if (mode == "stamp")
                PdfTestFixtures.CreatePdf(input, PageSize.A4);
            else
                File.WriteAllText(input, "# Heading\n\nBody text.");

            var output = Path.Combine(directory.FullName, "result.pdf");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PdfOverlayOptions:brand:TemplateDirectory"] = directory.FullName,
                ["PdfOverlayOptions:brand:FirstPageTemplate"] = "template.pdf",
                ["PdfOverlayOptions:brand:ContinuationPageTemplate"] = "template.pdf",
                ["PdfOverlayOptions:brand:DefaultFontFamily"] = "Helvetica"
            }).Build();
            string[] args = mode == "standalone"
                ? ["--no-template", "--output", output, input]
                : ["--template", "brand", "--output", output, input];

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run([.. args, "--no-overwrite"], configuration));

            var original = File.ReadAllBytes(output);
            Assert.AreEqual(CliExitCode.OutputUnavailable, CliApplication.Run([.. args, "--no-overwrite"], configuration));
            Assert.AreSequenceEqual(original, File.ReadAllBytes(output));
            File.WriteAllText(output, "previous destination");
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run([.. args, "--overwrite"], configuration));
            using var document = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(1, document.GetNumberOfPages());
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
