using System.Globalization;
using iText.Kernel.Geom;
using Microsoft.Extensions.Configuration;
using OverlayPDF.Cli;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class CliTemplateValidationTests
{
    [TestMethod]
    public void Parse_TemplateValidation_DoesNotRequireAnInput()
    {
        var all = CliArguments.Parse(["--validate-templates", "--config=brand.json"]);
        Assert.IsTrue(all.ValidateTemplates);
        Assert.IsNull(all.Document);
        Assert.IsNull(all.TemplateName);
        Assert.IsFalse(all.NoTemplate);
        Assert.AreEqual(Path.GetFullPath("brand.json"), all.ConfigurationFile?.Value);
        Assert.IsFalse(all.ListTemplates);

        var selected = CliArguments.Parse(["--template=brand", "--validate-templates"]);
        Assert.AreEqual("brand", selected.TemplateName);
        Assert.IsTrue(selected.ValidateTemplates);
        Assert.IsTrue(CliArguments.Parse(["--validate-templates", "--no-template"]).NoTemplate);
    }

    [TestMethod]
    public void Parse_TemplateValidation_RejectsOtherCommandsAndOutputOptions()
    {
        string[][] invalid =
        [
            ["--validate-templates", "report.md"],
            ["--validate-templates", "--compose"],
            ["--validate-templates", "--list-templates"],
            ["--validate-templates", "--output=result.pdf"],
            ["--validate-templates", "--no-overwrite"],
            ["--validate-templates", "--overwrite"],
            ["--validate-templates", "--title=Report"],
            ["--validate-templates", "--property=Code=1"],
            ["--validate-templates", "--template=brand", "--no-template"],
            ["--validate-templates", "--validate-templates"],
            ["--validate-templates=true"]
        ];
        foreach (var args in invalid)
            Assert.ThrowsExactly<ArgumentException>(() => CliArguments.Parse(args));
    }

    [TestMethod]
    public void Validate_AllTemplates_ReportsValidGeometryAndDoesNotModifyAssets()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-template-validation-");
        try
        {
            var stationery = directory.CreateSubdirectory("stationery");
            directory.CreateSubdirectory("fonts");
            var first = Path.Combine(stationery.FullName, "first.pdf");
            var continuation = Path.Combine(stationery.FullName, "continuation.pdf");
            var stylesheet = Path.Combine(stationery.FullName, "layout.css");
            PdfTestFixtures.CreatePdf(first, PageSize.A4);
            PdfTestFixtures.CreatePdf(continuation, PageSize.A4);
            File.WriteAllText(stylesheet, "p { color: #123456; }");
            var original = File.ReadAllBytes(first);
            var originalContinuation = File.ReadAllBytes(continuation);
            var settings = BrandConfiguration("stationery");
            settings["DefaultTemplate"] = "BRAND";
            settings["PdfOverlayOptions:brand:FontsDirectory"] = "fonts";
            settings["PdfOverlayOptions:brand:MarkdownLayout:StylesheetPath"] = "layout.css";
            settings["PdfOverlayOptions:no_template:MarkdownLayout:PageFormat"] = "Letter";
            settings["PdfOverlayOptions:no_template:MarkdownLayout:Landscape"] = "true";

            var (result, output, errors) = Validate(settings,
                ["--validate-templates", "--config", Path.Combine(directory.FullName, "brand.json")]);

            Assert.AreEqual(CliExitCode.Success, result);
            Assert.Contains("Default stationery template: BRAND", output);
            Assert.Contains("PASS no_template: 792 x 612 pt", output);
            Assert.Contains("PASS brand: 595 x 842 pt", output);
            Assert.Contains("Template validation: PASSED", output);
            Assert.IsEmpty(errors);
            Assert.AreSequenceEqual(original, File.ReadAllBytes(first));
            Assert.AreSequenceEqual(originalContinuation, File.ReadAllBytes(continuation));
            Assert.AreEqual("p { color: #123456; }", File.ReadAllText(stylesheet));
            Assert.HasCount(3, Directory.GetFiles(stationery.FullName));
            Assert.IsEmpty(Directory.GetFiles(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Validate_AllTemplates_ReportsErrorsWithoutStoppingAtFirstFailure()
    {
        Dictionary<string, string?> settings = new()
        {
            ["DefaultTemplate"] = "absent",
            ["PdfOverlayOptions:no_template:DefaultFontFamily"] = "Helvetica",
            ["PdfOverlayOptions:broken:LeftMarginPoints"] = "-1",
            ["PdfOverlayOptions:typo:MarkdownLayout:BodyColour"] = "#123456"
        };
        var (result, output, errors) = Validate(settings, ["--validate-templates"]);

        Assert.AreEqual(CliExitCode.InvalidConfiguration, result);
        Assert.Contains("PASS no_template", output);
        Assert.Contains("Template validation: FAILED", output);
        Assert.Contains("FAIL DefaultTemplate", errors);
        Assert.Contains("FAIL broken", errors);
        Assert.Contains("Page margins must be finite and non-negative", errors);
        Assert.Contains("FAIL typo", errors);
        Assert.Contains("PdfOverlayOptions:typo:MarkdownLayout:BodyColour", errors);
    }

    [TestMethod]
    public void Validate_StandaloneSelection_IgnoresUnrelatedTemplatesAndDefault()
    {
        Dictionary<string, string?> settings = new()
        {
            ["DefaultTemplate"] = "missing",
            ["PdfOverlayOptions:broken:UnknownSetting"] = "invalid"
        };
        var (result, output, errors) = Validate(settings, ["--validate-templates", "--no-template"]);

        Assert.AreEqual(CliExitCode.Success, result);
        Assert.Contains("PASS no_template", output);
        Assert.DoesNotContain("broken", output);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    public void Validate_EmptyCatalog_ValidatesImplicitStandaloneDefaults()
    {
        var (result, output, errors) = Validate([], ["--validate-templates"]);

        Assert.AreEqual(CliExitCode.Success, result);
        Assert.Contains("Default stationery template: (none)", output);
        Assert.Contains("PASS no_template: 595 x 842 pt", output);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    [DataRow("PdfOverlayOptions", "text", "must be an object")]
    [DataRow("PdfOverlayOptions:no_template", "text", "must be an object")]
    [DataRow("PdfOverlayOptions:no_template:MarkdownLayout", "text", "must be an object")]
    [DataRow("PdfOverlayOptions:no_template:Metadata:CustomProperties", "text", "object of named string values")]
    [DataRow("PdfOverlayOptions:no_template:Metadata:CustomProperties:Project:Value", "text", "must be a scalar value")]
    [DataRow("PdfOverlayOptions:no_template:DefaultFontFamily:Invalid", "text", "must be a scalar value")]
    [DataRow("PdfOverlayOptions:no_template:MarkdownLayout:Mermaid:FontSizePixel", "14", "Unknown configuration setting")]
    [DataRow("PdfOverlayOptions:no_template:AddPageNumbers", "maybe", "AddPageNumbers")]
    [DataRow("PdfOverlayOptions:no_template:MarkdownLayout:PageFormat", "Custom", "CustomWidthPoints")]
    [DataRow("PdfOverlayOptions:no_template:MarkdownLayout:BodyColor", "red", "hexadecimal")]
    [DataRow("PdfOverlayOptions:no_template:LeftMarginPoints", "1000", "no usable content area")]
    [DataRow("PdfOverlayOptions:no_template:Metadata:Policy", "unknown", "Policy")]
    public void Validate_InvalidSettings_ReturnActionableConfigurationError(string key, string value, string reason)
    {
        var (result, output, errors) = Validate(new() { [key] = value },
            ["--validate-templates", "--no-template"]);

        Assert.AreEqual(CliExitCode.InvalidConfiguration, result);
        Assert.Contains("FAIL no_template", errors);
        Assert.Contains(reason, errors);
        Assert.Contains("Template validation: FAILED", output);
    }

    [TestMethod]
    [DataRow("absent", "Unknown template")]
    [DataRow("no_template", "Use --no-template")]
    [DataRow("../brand", "safe file-name components")]
    public void Validate_UnknownOrUnsafeSelectedTemplate_ReturnsConfigurationError(string name, string reason)
    {
        var (result, output, errors) = Validate([], ["--validate-templates", "--template", name]);

        Assert.AreEqual(CliExitCode.InvalidConfiguration, result);
        Assert.Contains(reason, errors);
        Assert.Contains("Template validation: FAILED", output);
    }

    [TestMethod]
    public void Validate_DefaultTemplateObject_IsRejected()
    {
        var (result, _, errors) = Validate(new() { ["DefaultTemplate:Name"] = "brand" }, ["--validate-templates"]);

        Assert.AreEqual(CliExitCode.InvalidConfiguration, result);
        Assert.Contains("FAIL DefaultTemplate: Expected a stationery template name.", errors);
    }

    [TestMethod]
    public void Resolve_RenderingRemainsTolerantOfUnknownSettings()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PdfOverlayOptions:no_template:LegacySetting"] = "ignored"
        }).Build();

        var request = CliRequest.Resolve(CliArguments.Parse(["--no-template", "report.md"]), config);
        Assert.IsNull(request.Stationery);
        Assert.AreEqual("sans-serif", request.Options.DefaultFontFamily);
    }

    [TestMethod]
    [DataRow("missing-first", "Template files do not exist")]
    [DataRow("missing-continuation", "Template files do not exist")]
    [DataRow("invalid-pdf", "FirstPageTemplate")]
    [DataRow("multiple-pages", "exactly one page")]
    [DataRow("continuation-pages", "ContinuationPageTemplate")]
    [DataRow("mismatched", "matching dimensions")]
    [DataRow("rotated-first", "unrotated")]
    [DataRow("rotated-continuation", "unrotated")]
    [DataRow("margins", "no usable content area")]
    [DataRow("missing-stylesheet", "StylesheetPath")]
    [DataRow("invalid-stylesheet", "not HTML style elements")]
    [DataRow("invalid-encoding", "invalid encoded text")]
    [DataRow("missing-fonts", "FontsDirectory")]
    [DataRow("font-file", "FontsDirectory")]
    public void Validate_InvalidAssets_RejectsTemplateWithoutProducingOutput(string scenario, string reason)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-invalid-template-");
        try
        {
            var first = Path.Combine(directory.FullName, "first.pdf");
            var continuation = Path.Combine(directory.FullName, "continuation.pdf");
            var stylesheet = Path.Combine(directory.FullName, "layout.css");
            var settings = BrandConfiguration(directory.FullName);
            if (scenario == "invalid-pdf")
                File.WriteAllText(first, "Not a PDF.");
            else if (scenario != "missing-first")
                PdfTestFixtures.CreatePdf(first, PageSize.A4, scenario == "multiple-pages" ? 2 : 1,
                    scenario == "rotated-first" ? 90 : 0);

            if (scenario != "missing-continuation")
                PdfTestFixtures.CreatePdf(continuation, scenario == "mismatched" ? PageSize.LETTER : PageSize.A4,
                    scenario == "continuation-pages" ? 2 : 1, scenario == "rotated-continuation" ? 90 : 0);

            switch (scenario)
            {
                case "margins":
                    settings["PdfOverlayOptions:brand:LeftMarginPoints"] = "1000";
                    break;
                case "missing-stylesheet":
                case "invalid-stylesheet":
                case "invalid-encoding":
                    settings["PdfOverlayOptions:brand:MarkdownLayout:StylesheetPath"] = stylesheet;
                    if (scenario == "invalid-stylesheet")
                        File.WriteAllText(stylesheet, "</STYLE><script>");
                    else if (scenario == "invalid-encoding")
                        File.WriteAllBytes(stylesheet, [0xc3, 0x28]);
                    break;
                case "missing-fonts":
                case "font-file":
                    settings["PdfOverlayOptions:brand:FontsDirectory"] = Path.Combine(directory.FullName, "fonts");
                    if (scenario == "font-file")
                        File.WriteAllText(Path.Combine(directory.FullName, "fonts"), "Not a directory.");
                    break;
            }

            var original = directory.GetFiles().Select(file => (file.Name, Bytes: File.ReadAllBytes(file.FullName))).ToArray();
            var (result, output, errors) = Validate(settings, ["--validate-templates", "--template=brand"]);

            Assert.AreEqual(CliExitCode.InvalidConfiguration, result);
            Assert.Contains("FAIL brand", errors);
            Assert.Contains(reason, errors);
            Assert.Contains("Template validation: FAILED", output);
            Assert.HasCount(original.Length, directory.GetFiles());
            foreach (var asset in original)
                Assert.AreSequenceEqual(asset.Bytes, File.ReadAllBytes(Path.Combine(directory.FullName, asset.Name)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_ExplicitConfig_ValidatesSelectedStandaloneAssetsAndPreservesConfiguration()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-validate-config-");
        try
        {
            var config = Path.Combine(directory.FullName, "settings.json");
            var stylesheet = Path.Combine(directory.FullName, "layout.css");
            const string json = """
                {
                  "PdfOverlayOptions": {
                    "no_template": {
                      "DefaultFontFamily": "Helvetica",
                      "MarkdownLayout": { "StylesheetPath": "layout.css" }
                    }
                  }
                }
                """;
            File.WriteAllText(config, json);
            File.WriteAllText(stylesheet, "p { color: #123456; }");
            string[] args = ["--config", config, "--validate-templates", "--no-template"];

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(args));
            File.Delete(stylesheet);
            Assert.AreEqual(CliExitCode.InvalidConfiguration, CliApplication.Run(args));
            Assert.AreEqual(json, File.ReadAllText(config));
            Assert.HasCount(1, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Validate_PreCancelled_StopsBeforeResolvingAnyConfiguration()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var args = CliArguments.Parse(["--validate-templates"]);
        using StringWriter output = new(CultureInfo.InvariantCulture);
        using StringWriter errors = new(CultureInfo.InvariantCulture);
        var config = new ConfigurationBuilder().Build();

        var exception = Assert.ThrowsExactly<OperationCanceledException>(() =>
            CliTemplateValidation.Run(args, config, output, errors, cancellation.Token));

        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsEmpty(output.ToString());
        Assert.IsEmpty(errors.ToString());
        Assert.AreEqual(CliExitCode.Cancelled,
            CliApplication.Run(["--validate-templates"], cancellationToken: cancellation.Token));
    }

    private static Dictionary<string, string?> BrandConfiguration(string directory) => new()
    {
        ["PdfOverlayOptions:brand:TemplateDirectory"] = directory,
        ["PdfOverlayOptions:brand:FirstPageTemplate"] = "first.pdf",
        ["PdfOverlayOptions:brand:ContinuationPageTemplate"] = "continuation.pdf",
        ["PdfOverlayOptions:brand:DefaultFontFamily"] = "Helvetica"
    };

    private static (CliExitCode Result, string Output, string Errors) Validate(Dictionary<string, string?> settings, string[] args)
    {
        using StringWriter output = new(CultureInfo.InvariantCulture);
        using StringWriter errors = new(CultureInfo.InvariantCulture);
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var result = CliTemplateValidation.Run(CliArguments.Parse(args), config, output, errors, CancellationToken.None);
        return (result, output.ToString(), errors.ToString());
    }
}
