using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.XMP;
using Microsoft.Extensions.Configuration;
using OverlayPDF.Cli;
using OverlayPDF.Tests.Shared.Pdf;
using OverlayPDF.Utilities;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli;

[TestClass]
public sealed class CliMetadataTests
{
    [TestMethod]
    public void Resolve_MetadataOverridesTakePrecedenceAndMergeCustomProperties()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PdfOverlayOptions:no_template:Metadata:Title"] = "Configured",
            ["PdfOverlayOptions:no_template:Metadata:Subject"] = "Configured subject",
            ["PdfOverlayOptions:no_template:Metadata:WriteXmp"] = "true",
            ["PdfOverlayOptions:no_template:Metadata:CustomProperties:Project"] = "original",
            ["PdfOverlayOptions:no_template:Metadata:CustomProperties:Department"] = "Finance"
        }).Build();

        var arguments = CliArguments.Parse(["--no-template", "--title=CLI title", "--author", "CLI author",
            "--keywords=first; second", "--metadata-policy", "REPLACE", "--property", "project=R=42",
            "--property=Code=C-1", "--no-xmp", "document.md"]);

        Assert.IsNotNull(arguments.MetadataOverrides);
        var metadata = CliRequest.Resolve(arguments, configuration).Options.Metadata;
        Assert.AreEqual("CLI title", metadata.Title);
        Assert.AreEqual("CLI author", metadata.Author);
        Assert.AreEqual("Configured subject", metadata.Subject);
        Assert.AreEqual("first; second", metadata.Keywords);
        Assert.AreEqual(PdfMetadataPolicy.Replace, metadata.Policy);
        Assert.IsFalse(metadata.WriteXmp);
        Assert.HasCount(3, metadata.CustomProperties);
        Assert.AreEqual("R=42", metadata.CustomProperties["Project"]);
        Assert.AreEqual("Finance", metadata.CustomProperties["Department"]);
        Assert.AreEqual("C-1", metadata.CustomProperties["Code"]);
    }

    [TestMethod]
    public void Parse_InvalidMetadataSyntax_IsRejected()
    {
        string[][] invalid =
        [
            ["--title", "one", "--title=two", "document.md"],
            ["--author=", "document.md"],
            ["--subject", "--no-template", "document.md"],
            ["--keywords"],
            ["--property", "missing-equals", "document.md"],
            ["--property", "=value", "document.md"],
            ["--property", "Project=", "document.md"],
            ["--property=Project=1", "--property=project=2", "document.md"],
            ["--metadata-policy", "unknown", "document.md"],
            ["--metadata-policy", "1", "document.md"],
            ["--metadata-policy=merge", "--metadata-policy=replace", "document.md"],
            ["--xmp", "--no-xmp", "document.md"],
            ["--xmp=true", "document.md"],
            ["--list-templates", "--title=Title"],
            ["--list-templates", "--metadata-policy=merge"],
            ["--list-templates", "--no-xmp"]
        ];
        foreach (var args in invalid)
            Assert.ThrowsExactly<ArgumentException>(() => CliArguments.Parse(args));
    }

    [TestMethod]
    [DataRow("merge", PdfMetadataPolicy.Merge)]
    [DataRow("preserve", PdfMetadataPolicy.Preserve)]
    public void Resolve_ExplicitPolicy_IsBound(string policy, PdfMetadataPolicy expected)
    {
        var arguments = CliArguments.Parse(["--no-template", "--metadata-policy", policy, "document.md"]);
        var metadata = CliRequest.Resolve(arguments, new ConfigurationBuilder().Build()).Options.Metadata;

        Assert.AreEqual(expected, metadata.Policy);
    }

    [TestMethod]
    [DataRow("standalone")]
    [DataRow("branded")]
    [DataRow("stamp")]
    [DataRow("compose")]
    public void Run_AllRenderingModes_WriteFinalMetadataAndPreserveContent(string mode)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-cli-metadata-");
        try
        {
            var template = Path.Combine(directory.FullName, "template.pdf");
            var markdown = Path.Combine(directory.FullName, "document.md");
            var pdf = Path.Combine(directory.FullName, "source.pdf");
            var output = Path.Combine(directory.FullName, "result.pdf");
            File.WriteAllText(markdown, "Body without headings.");
            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            CreateSourcePdf(pdf, withXmp: false);
            var original = File.ReadAllBytes(pdf);
            var configuration = CreateConfiguration(directory.FullName);
            string[] modeArgs = mode switch
            {
                "standalone" => ["--no-template", markdown],
                "branded" => ["--template=brand", markdown],
                "stamp" => ["--template=brand", pdf],
                _ => ["--compose", "--no-template", markdown, pdf]
            };
            string[] args = [.. modeArgs, "-o", output, "--title", "Final title", "--author", "New author",
                "--subject=Final subject", "--keywords=alpha; beta", "--xmp", "--property=Project=P-42"];

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(args, configuration));
            using var document = new PdfDocument(new PdfReader(output));
            var info = document.GetDocumentInfo();
            Assert.AreEqual("Final title", info.GetTitle());
            Assert.AreEqual("New author", info.GetAuthor());
            Assert.AreEqual("Final subject", info.GetSubject());
            Assert.AreEqual("alpha; beta", info.GetKeywords());
            Assert.AreEqual("P-42", info.GetMoreInfo("Project"));
            Assert.AreEqual(mode == "compose" ? 2 : 1, document.GetNumberOfPages());
            if (mode != "stamp")
                Assert.Contains("Body without headings.", PdfTextExtractor.GetTextFromPage(document.GetPage(1)));

            var metadata = document.GetXmpMetadata();
            Assert.IsNotNull(metadata);
            Assert.AreEqual("Final title", metadata.GetLocalizedText(XMPConst.NS_DC, "title", null, XMPConst.X_DEFAULT).GetValue());
            Assert.AreEqual("P-42", metadata.GetPropertyString(PdfMetadataWriter.CustomNamespace, "Project"));
            if (mode == "compose")
                Assert.IsNull(info.GetMoreInfo("OriginalProperty"));
            Assert.AreSequenceEqual(original, File.ReadAllBytes(pdf));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(PdfMetadataPolicy.Merge, false)]
    [DataRow(PdfMetadataPolicy.Merge, true)]
    [DataRow(PdfMetadataPolicy.Replace, false)]
    [DataRow(PdfMetadataPolicy.Replace, true)]
    [DataRow(PdfMetadataPolicy.Preserve, false)]
    [DataRow(PdfMetadataPolicy.Preserve, true)]
    public void Run_StampExistingPdf_UpdatesOnlyRequestedMetadata(PdfMetadataPolicy policy, bool withXmp)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-stamp-metadata-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.pdf");
            var output = Path.Combine(directory.FullName, "result.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            CreateSourcePdf(source, withXmp);
            PdfTestFixtures.CreatePdf(template, PageSize.A4);
            var original = File.ReadAllBytes(source);

            string[] args = ["--template=brand", "--output", output, "--metadata-policy", policy.ToString(), source];
            if (policy != PdfMetadataPolicy.Preserve)
                args = [.. args, "--author=New author", "--keywords=alpha; beta; alpha", "--property=Project=New value"];

            Assert.AreEqual(CliExitCode.Success, CliApplication.Run(args, CreateConfiguration(directory.FullName)));
            using var result = new PdfDocument(new PdfReader(output));
            var info = result.GetDocumentInfo();
            Assert.AreEqual(policy == PdfMetadataPolicy.Replace ? null : "Original title", info.GetTitle());
            Assert.AreEqual(policy == PdfMetadataPolicy.Replace ? null : "Original subject", info.GetSubject());
            Assert.AreEqual(policy == PdfMetadataPolicy.Preserve ? "Old author" : "New author", info.GetAuthor());
            Assert.AreEqual(policy == PdfMetadataPolicy.Preserve ? "old; previous" : "alpha; beta; alpha", info.GetKeywords());
            Assert.AreEqual("Original custom value", info.GetMoreInfo("OriginalProperty"));
            Assert.AreEqual(policy == PdfMetadataPolicy.Preserve ? "Original project" : "New value", info.GetMoreInfo("Project"));
            Assert.AreEqual("Original creator", info.GetCreator());

            var metadata = result.GetXmpMetadata();
            if (withXmp)
            {
                Assert.IsNotNull(metadata);
                Assert.AreEqual("https://example.com/copyright", metadata.GetPropertyString(XMPConst.NS_XMP_RIGHTS, "WebStatement"));
                Assert.AreEqual(policy != PdfMetadataPolicy.Replace, metadata.DoesPropertyExist(XMPConst.NS_DC, "title"));
                Assert.AreEqual(policy != PdfMetadataPolicy.Replace, metadata.DoesPropertyExist(XMPConst.NS_DC, "description"));
                Assert.AreEqual(1, metadata.CountArrayItems(XMPConst.NS_DC, "creator"));
                Assert.AreEqual(policy == PdfMetadataPolicy.Preserve ? "Old author" : "New author",
                    metadata.GetArrayItem(XMPConst.NS_DC, "creator", 1).GetValue());
                Assert.AreEqual(2, metadata.CountArrayItems(XMPConst.NS_DC, "subject"));
                Assert.AreEqual(policy == PdfMetadataPolicy.Preserve ? "old" : "alpha",
                    metadata.GetArrayItem(XMPConst.NS_DC, "subject", 1).GetValue());
                Assert.AreEqual(policy == PdfMetadataPolicy.Preserve ? "previous" : "beta",
                    metadata.GetArrayItem(XMPConst.NS_DC, "subject", 2).GetValue());
                if (policy != PdfMetadataPolicy.Preserve)
                    Assert.AreEqual("New value", metadata.GetPropertyString(PdfMetadataWriter.CustomNamespace, "Project"));
            }
            else
                Assert.IsNull(metadata);

            Assert.AreEqual(1, result.GetNumberOfPages());
            Assert.AreSequenceEqual(original, File.ReadAllBytes(source));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow("preserve-conflict")]
    [DataRow("reserved-property")]
    public void Run_InvalidMetadata_PreservesExistingDestination(string scenario)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-invalid-metadata-");
        try
        {
            var source = Path.Combine(directory.FullName, "document.md");
            var output = Path.Combine(directory.FullName, "result.pdf");
            File.WriteAllText(source, "Document content.");
            File.WriteAllText(output, "Previous output.");
            string[] args = scenario == "preserve-conflict"
                ? ["--metadata-policy=preserve", "--title=Override"]
                : ["--property=Producer=Invalid"];
            Assert.AreEqual(CliExitCode.InvalidConfiguration, CliApplication.Run(["--no-template", "-o", output, source, .. args]));
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            Assert.HasCount(2, directory.GetFileSystemInfos());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static IConfiguration CreateConfiguration(string directory) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PdfOverlayOptions:brand:TemplateDirectory"] = directory,
            ["PdfOverlayOptions:brand:FirstPageTemplate"] = "template.pdf",
            ["PdfOverlayOptions:brand:ContinuationPageTemplate"] = "template.pdf",
            ["PdfOverlayOptions:brand:DefaultFontFamily"] = "Helvetica"
        }).Build();

    private static void CreateSourcePdf(string path, bool withXmp)
    {
        using var document = new PdfDocument(new PdfWriter(path));
        document.AddNewPage(PageSize.A4);
        var info = document.GetDocumentInfo();
        info.SetTitle("Original title").SetAuthor("Old author").SetSubject("Original subject")
            .SetKeywords("old; previous").SetCreator("Original creator");
        info.SetMoreInfo("OriginalProperty", "Original custom value");
        info.SetMoreInfo("Project", "Original project");

        if (withXmp)
        {
            var metadata = XMPMetaFactory.Create();
            metadata.SetProperty(XMPConst.NS_XMP_RIGHTS, "WebStatement", "https://example.com/copyright");
            document.SetXmpMetadata(metadata);
        }
    }
}
