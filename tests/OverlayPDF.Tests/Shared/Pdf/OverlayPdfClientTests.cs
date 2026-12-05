using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Application;
using OverlayPDF.Domain;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Shared.Pdf;

[TestClass]
public sealed class OverlayPdfClientTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Client_AllOperations_UseConfiguredSettingsWithoutModifyingInputs(bool useDependencyInjection)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-library-");
        try
        {
            var source = Path.Combine(directory.FullName, "report.md");
            var first = Path.Combine(directory.FullName, "first.pdf");
            var continuation = Path.Combine(directory.FullName, "continuation.pdf");
            var standalone = Path.Combine(directory.FullName, "standalone.pdf");
            var branded = Path.Combine(directory.FullName, "branded.pdf");
            var stamped = Path.Combine(directory.FullName, "stamped.pdf");
            var composed = Path.Combine(directory.FullName, "composed.pdf");
            File.WriteAllText(source, "# Heading\n\nLibrary report.");
            PdfTestFixtures.CreatePdf(first, PageSize.A4);
            PdfTestFixtures.CreatePdf(continuation, PageSize.A4);
            StationeryTemplates stationery = new(DocumentPath.Create(first), DocumentPath.Create(continuation));
            var original = File.ReadAllBytes(source);
            var originalFirst = File.ReadAllBytes(first);
            var originalContinuation = File.ReadAllBytes(continuation);
            var options = PdfTestFixtures.CreateOptions() with
            {
                AddPageNumbers = true,
                NumberFirstPage = true,
                Metadata = new()
                {
                    Title = "Library document",
                    CustomProperties = new() { ["Project"] = "Example" }
                }
            };
            ServiceCollection services = new();
            services.AddOverlayPdf(options);
            using var provider = services.BuildServiceProvider();
            var client = useDependencyInjection ? provider.GetRequiredService<OverlayPdfClient>() : OverlayPdfClient.Create(options);

            // A caller can reuse and modify its DTO for another client without changing this client.
            options.DefaultFontFamily = string.Empty;
            options.Metadata.Title = "Changed";
            options.Metadata.CustomProperties["Project"] = "Changed";
            options.MarkdownLayout.PageFormat = MarkdownPageFormat.Letter;

            Assert.AreEqual(595f, client.ValidateTemplate().Width);
            Assert.AreEqual(595f, client.ValidateTemplate(stationery).Width);
            var input = DocumentInput.Create(source);
            client.GenerateMarkdown(new(input, PdfOutput.Create(standalone, false)));
            client.GenerateMarkdown(new(input, PdfOutput.Create(branded, false), stationery));
            var existing = DocumentInput.Create(standalone);
            client.StampPdf(new(existing, PdfOutput.Create(stamped, false), stationery));
            client.Compose(new([input, existing], PdfOutput.Create(composed, false)));

            AssertDocument(standalone, 1);
            AssertDocument(branded, 1);
            AssertDocument(stamped, 1);
            AssertDocument(composed, 2);
            Assert.AreSequenceEqual(original, File.ReadAllBytes(source));
            Assert.AreSequenceEqual(originalFirst, File.ReadAllBytes(first));
            Assert.AreSequenceEqual(originalContinuation, File.ReadAllBytes(continuation));

            var previous = File.ReadAllBytes(standalone);
            Assert.ThrowsExactly<OutputPublicationException>(() =>
                client.GenerateMarkdown(new(input, PdfOutput.Create(standalone, false))));
            Assert.AreSequenceEqual(previous, File.ReadAllBytes(standalone));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Client_PreCancelledCommandsAndPreflight_PropagateTokenWithoutOpeningFiles()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var client = OverlayPdfClient.Create(PdfTestFixtures.CreateOptions());
        var markdown = DocumentInput.Create("missing.md");
        var pdf = DocumentInput.Create("missing.pdf");
        var destination = PdfOutput.Create("result.pdf");
        StationeryTemplates stationery = new(DocumentPath.Create("first.pdf"), DocumentPath.Create("next.pdf"));

        Action[] operations =
        [
            () => client.GenerateMarkdown(new(markdown, destination), cancellation.Token),
            () => client.StampPdf(new(pdf, destination, stationery), cancellation.Token),
            () => client.Compose(new([markdown, pdf], destination), cancellation.Token),
            () => client.ValidateTemplate(stationery, cancellation.Token)
        ];
        foreach (var operation in operations)
        {
            var exception = Assert.ThrowsExactly<OperationCanceledException>(operation);
            Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        }
    }

    [TestMethod]
    public void Register_ReturnsCollectionPreservesHostLoggingAndCreatesTransientClients()
    {
        using var factory = LoggerFactory.Create(_ => { });
        ServiceCollection services = new();
        services.AddSingleton<ILoggerFactory>(factory);

        Assert.AreSame(services, services.AddOverlayPdf(PdfTestFixtures.CreateOptions()));
        using var provider = services.BuildServiceProvider();

        Assert.AreSame(factory, provider.GetRequiredService<ILoggerFactory>());
        Assert.AreNotSame(provider.GetRequiredService<OverlayPdfClient>(), provider.GetRequiredService<OverlayPdfClient>());
        Assert.AreEqual(595f, OverlayPdfClient.Create(PdfTestFixtures.CreateOptions(), factory).ValidateTemplate().Width);
    }

    [TestMethod]
    public void Register_WithoutLogging_UsesNullFactory()
    {
        ServiceCollection services = new();
        services.AddOverlayPdf(PdfTestFixtures.CreateOptions());
        using var provider = services.BuildServiceProvider();

        Assert.AreSame(NullLoggerFactory.Instance, provider.GetRequiredService<ILoggerFactory>());
        Assert.AreEqual(595f, provider.GetRequiredService<OverlayPdfClient>().ValidateTemplate().Width);
    }

    [TestMethod]
    public void Register_DuplicateConfigurationAndInvalidOptions_AreRejected()
    {
        var options = PdfTestFixtures.CreateOptions();
        ServiceCollection services = new();
        services.AddOverlayPdf(options);
        Assert.ThrowsExactly<InvalidOperationException>(() => services.AddOverlayPdf(options));

        ServiceCollection preconfigured = new();
        preconfigured.AddSingleton(Options.Create(options));
        Assert.ThrowsExactly<InvalidOperationException>(() => preconfigured.AddOverlayPdf(options));

        var invalid = options with { DefaultFontFamily = string.Empty };
        ServiceCollection unconfigured = new();
        Assert.ThrowsExactly<InvalidOperationException>(() => unconfigured.AddOverlayPdf(invalid));
        Assert.IsEmpty(unconfigured);
        Assert.ThrowsExactly<InvalidOperationException>(() => OverlayPdfClient.Create(invalid));
    }

    [TestMethod]
    public void Snapshot_CopiesEveryNestedOptionsObjectAndDictionary()
    {
        var original = PdfTestFixtures.CreateOptions();
        original.MarkdownLayout.Heading4 = new();
        original.MarkdownLayout.Heading5 = new();
        original.MarkdownLayout.Heading6 = new();
        original.Metadata.CustomProperties["Project"] = "Original";
        var snapshot = PdfOptionsSnapshot.Create(original);

        Assert.AreNotSame(original, snapshot);
        Assert.AreNotSame(original.MarkdownLayout, snapshot.MarkdownLayout);
        Assert.AreNotSame(original.MarkdownLayout.Heading1, snapshot.MarkdownLayout.Heading1);
        Assert.AreNotSame(original.MarkdownLayout.Heading2, snapshot.MarkdownLayout.Heading2);
        Assert.AreNotSame(original.MarkdownLayout.Heading3, snapshot.MarkdownLayout.Heading3);
        Assert.AreNotSame(original.MarkdownLayout.Heading4, snapshot.MarkdownLayout.Heading4);
        Assert.AreNotSame(original.MarkdownLayout.Heading5, snapshot.MarkdownLayout.Heading5);
        Assert.AreNotSame(original.MarkdownLayout.Heading6, snapshot.MarkdownLayout.Heading6);
        Assert.AreNotSame(original.MarkdownLayout.Structure, snapshot.MarkdownLayout.Structure);
        Assert.AreNotSame(original.MarkdownLayout.DigitalSignatures, snapshot.MarkdownLayout.DigitalSignatures);
        Assert.AreNotSame(original.MarkdownLayout.Mermaid, snapshot.MarkdownLayout.Mermaid);
        Assert.AreNotSame(original.Metadata, snapshot.Metadata);
        Assert.AreNotSame(original.Metadata.CustomProperties, snapshot.Metadata.CustomProperties);
        original.Metadata.CustomProperties["Project"] = "Updated";
        Assert.AreEqual("Original", snapshot.Metadata.CustomProperties["project"]);
        Assert.AreSame(original.Metadata.CustomProperties.Comparer, snapshot.Metadata.CustomProperties.Comparer);

        var defaults = PdfOptionsSnapshot.Create(PdfTestFixtures.CreateOptions());
        Assert.IsNull(defaults.MarkdownLayout.Heading4);
        Assert.IsNull(defaults.MarkdownLayout.Heading5);
        Assert.IsNull(defaults.MarkdownLayout.Heading6);
    }

    private static void AssertDocument(string path, int pages)
    {
        using var document = new PdfDocument(new PdfReader(path));
        Assert.AreEqual(pages, document.GetNumberOfPages());
        Assert.AreEqual("Library document", document.GetDocumentInfo().GetTitle());
        Assert.AreEqual("Example", document.GetDocumentInfo().GetMoreInfo("Project"));
        for (var index = 1; index <= pages; index++)
        {
            Assert.AreEqual(595f, document.GetPage(index).GetPageSize().GetWidth());
            Assert.Contains("Library report.", PdfTextExtractor.GetTextFromPage(document.GetPage(index)));
        }
    }
}
