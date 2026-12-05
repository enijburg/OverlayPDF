using System.Text.Json;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Signatures;
using OverlayPDF.Cli;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class TemplateSchemaTests
{
    [TestMethod]
    public void Schema_AllPublicConfigurationPropertiesHaveEditorDefinitions()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRoot(), "src", "OverlayPDF", "overlaypdf.schema.json")));
        var definitions = schema.RootElement.GetProperty("$defs");
        Type[] configurationTypes =
        [
            typeof(PdfOverlayOptions), typeof(MarkdownLayoutOptions), typeof(MarkdownHeadingStyle),
            typeof(MarkdownStructureOptions), typeof(DigitalSignatureOptions), typeof(MermaidDiagramOptions),
            typeof(PdfMetadataOptions)
        ];

        foreach (var type in configurationTypes)
        {
            var definition = definitions.GetProperty(type.Name);
            var properties = definition.GetProperty("properties");
            Assert.AreSequenceEqual<string>([.. type.GetProperties().Select(property => property.Name).Order(StringComparer.Ordinal)],
                [.. properties.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)], type.Name);
            Assert.IsFalse(definition.GetProperty("additionalProperties").GetBoolean());
        }

        AssertEnum<MarkdownPageFormat>("MarkdownLayoutOptions", "PageFormat");
        AssertEnum<TableOfContentsPlacement>("MarkdownStructureOptions", "TocPlacement");
        AssertEnum<PdfMetadataPolicy>("PdfMetadataOptions", "Policy");
        AssertEnum<PageNumberAlignment>("PdfOverlayOptions", "PageNumberAlignment");
        AssertEnum<ExistingPdfTemplateFit>("PdfOverlayOptions", "ExistingPdfTemplateFit");

        void AssertEnum<T>(string definition, string property) where T : struct, Enum =>
            Assert.AreSequenceEqual<string>([.. Enum.GetNames<T>().Order(StringComparer.Ordinal)],
                [.. definitions.GetProperty(definition).GetProperty("properties").GetProperty(property)
                    .GetProperty("enum").EnumerateArray().Select(value => value.GetString() ?? string.Empty).Order(StringComparer.Ordinal)]);
    }

    [TestMethod]
    public void Schema_IsDistributedBesideDefaultConfiguration()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "overlaypdf.schema.json");
        using var schema = JsonDocument.Parse(File.ReadAllText(path));
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));

        Assert.AreEqual("https://json-schema.org/draft/2020-12/schema", schema.RootElement.GetProperty("$schema").GetString());
        Assert.AreEqual("./overlaypdf.schema.json", config.RootElement.GetProperty("$schema").GetString());
    }

    [TestMethod]
    public void Examples_ValidateAndRenderStandaloneAndBrandedReports()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-template-examples-");
        try
        {
            var examples = Path.Combine(FindRoot(), "examples", "templates");
            string[] files = ["standalone.json", "stationery.json", "layout.css", "report.md",
                "stationery-first.md", "stationery-continuation.md"];
            foreach (var file in files)
                File.Copy(Path.Combine(examples, file), Path.Combine(directory.FullName, file));
            var standalone = Path.Combine(directory.FullName, "standalone.json");
            var branded = Path.Combine(directory.FullName, "stationery.json");
            var report = Path.Combine(directory.FullName, "report.md");
            var standalonePdf = Path.Combine(directory.FullName, "standalone.pdf");
            var brandedPdf = Path.Combine(directory.FullName, "branded.pdf");

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--validate-templates", "--config", standalone]));
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--no-template", "--config", standalone, "-o", standalonePdf, report]));
            Assert.AreEqual(CliExitCode.InvalidConfiguration, CliApplication.Run(["--validate-templates", "--config", branded]));

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--no-template", "--config", branded, "-o",
                Path.Combine(directory.FullName, "first-page.pdf"), Path.Combine(directory.FullName, "stationery-first.md")]));
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--no-template", "--config", branded, "-o",
                Path.Combine(directory.FullName, "continuation-page.pdf"), Path.Combine(directory.FullName, "stationery-continuation.md")]));
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--validate-templates", "--config", branded]));
            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(["--template", "example", "--config", branded, "-o", brandedPdf, report]));

            AssertReport(standalonePdf, "Example report", false);
            AssertReport(brandedPdf, "Example branded report", true);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void AssertReport(string path, string title, bool branded)
    {
        using var document = new PdfDocument(new PdfReader(path));
        Assert.AreEqual(title, document.GetDocumentInfo().GetTitle());
        Assert.IsNotNull(document.GetXmpMetadata());
        Assert.IsGreaterThanOrEqualTo(2, document.GetNumberOfPages());
        var firstPage = PdfTextExtractor.GetTextFromPage(document.GetPage(1));
        Assert.Contains("Example report", firstPage);
        Assert.Contains("Contents", firstPage);
        Assert.HasCount(1, new SignatureUtil(document).GetBlankSignatureNames());
        if (branded)
            Assert.Contains("Example organisation", firstPage);
    }

    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "OverlayPDF.slnx")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException("OverlayPDF repository root not found.");
    }
}
