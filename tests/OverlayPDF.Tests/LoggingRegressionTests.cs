using iText.Forms;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Application;
using OverlayPDF.Cli;
using OverlayPDF.Domain;
using OverlayPDF.Markdown;
using Path = System.IO.Path;

namespace OverlayPDF.Tests;

[TestClass]
public sealed class LoggingRegressionTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GenerateMarkdown_LoggingEnabledOrDisabled_PreservesDocumentAndStructuredDiagnostics(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            var output = Path.Combine(directory.FullName, "document.pdf");
            var fonts = Directory.CreateDirectory(Path.Combine(directory.FullName, "fonts")).FullName;
            File.WriteAllText(input, """
                # First Page

                First page text.

                ```signatures
                ## Approval

                | Field | Manager |
                |-------|---------|
                | **Name** | ... |
                ```

                ----

                # Second Page

                Second page text.
                """);

            var logger = new RecordingLogger<PdfGenerator>(enabled);
            var options = CreateOptions() with { TemplateDirectory = directory.FullName, AddPageNumbers = true };
            CreateGenerator(logger, options).GeneratePdfFromMarkdown(input, output, PageSize.A4);

            using var result = new PdfDocument(new PdfReader(output));
            var pages = result.GetNumberOfPages();
            Assert.IsGreaterThanOrEqualTo(2, pages);
            Assert.Contains("First page text.", PdfTextExtractor.GetTextFromPage(result.GetPage(1)));
            var form = PdfAcroForm.GetAcroForm(result, false);
            Assert.IsNotNull(form);
            Assert.Contains("Approval_Manager_Name", form.GetAllFormFields().Keys);
            if (!enabled)
            {
                Assert.IsEmpty(logger.Entries);
                return;
            }

            Assert.Contains(entry => entry.Level == LogLevel.Debug &&
                entry.Template == "AcroForm creation enabled due to signature blocks in markdown", logger.Entries);
            var fontLog = logger.Entries.Single(entry => entry.Template == "Registered fonts from directory: {FontsDir}");
            Assert.AreEqual(fonts, fontLog.Properties["FontsDir"]);
            var outlineLog = logger.Entries.Single(entry => entry.Template == "Added {Count} outline entry/entries to PDF");
            Assert.IsInstanceOfType<int>(outlineLog.Properties["Count"]);
            var pageLog = logger.Entries.Single(entry => entry.Template == "Added page numbers to {Count} page(s)");
            Assert.AreEqual(pages - 1, pageLog.Properties["Count"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void GenerateTemplatedMarkdown_DebugLogging_ReportsOutlineCount()
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            var output = Path.Combine(directory.FullName, "document.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            CreatePdf(template);
            File.WriteAllText(input, "# Heading\n\nDocument text.");
            var logger = new RecordingLogger<PdfGenerator>(true);

            CreateGenerator(logger, CreateOptions()).GeneratePdfFromMarkdownWithTemplates(input, output, template, template);

            var entry = logger.Entries.Single(item => item.Template == "Added {Count} outline entry/entries to output PDF");
            Assert.AreEqual(LogLevel.Debug, entry.Level);
            Assert.AreEqual(1, entry.Properties["Count"]);
            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual("Heading", result.GetOutlines(false).GetAllChildren().Single().GetTitle());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Merge_LoggingEnabledOrDisabled_PreservesPagesAndReportsEachPage(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "source.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            CreatePdf(input, 2);
            CreatePdf(template);

            var logger = new RecordingLogger<PdfMerger>(enabled);
            var merger = new PdfMerger(logger, Options.Create(CreateOptions() with { AddPageNumbers = true }));
            merger.MergePdfsWithTwoTemplates(input, output, template, template);

            using var result = new PdfDocument(new PdfReader(output));
            Assert.AreEqual(2, result.GetNumberOfPages());
            Assert.AreEqual("2", PdfTextExtractor.GetTextFromPage(result.GetPage(2)).Trim());
            if (!enabled)
            {
                Assert.IsEmpty(logger.Entries);
                return;
            }

            Assert.Contains(entry => entry.Level == LogLevel.Warning &&
                entry.Template.StartsWith("Existing PDF content is preserved", StringComparison.Ordinal), logger.Entries);
            var pageLogs = logger.Entries.Where(entry => entry.Template == "Applied stationery to page {Page}").ToArray();
            Assert.HasCount(2, pageLogs);
            Assert.AreEqual(LogLevel.Information, pageLogs[0].Level);
            Assert.AreEqual(1, pageLogs[0].Properties["Page"]);
            Assert.AreEqual(2, pageLogs[1].Properties["Page"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Mermaid_UnsupportedDiagram_ReportsWarningWithoutChangingFallback(bool enabled)
    {
        var logger = new RecordingLogger<MermaidRenderer>(enabled);
        var renderer = new MermaidRenderer(logger);

        Assert.AreEqual("<pre>sequenceDiagram\nA-&gt;&gt;B: &lt;unsafe&gt;</pre>",
            renderer.RenderToSvg("sequenceDiagram\nA->>B: <unsafe>"));

        if (enabled)
        {
            var entry = logger.Entries.Single();
            Assert.AreEqual(LogLevel.Warning, entry.Level);
            Assert.Contains("Unsupported Mermaid diagram type", entry.Message);
        }
        else
        {
            Assert.IsEmpty(logger.Entries);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Execute_OutputPublicationFailure_ReportsExceptionAndPreservesDestination(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "document.md");
            var output = Path.Combine(directory.FullName, "output.pdf");
            File.WriteAllText(input, "# Document\n\nContent.");
            Directory.CreateDirectory(output);
            var marker = Path.Combine(output, "marker.txt");
            File.WriteAllText(marker, "Keep existing destination.");

            var options = CreateOptions();
            var logger = new RecordingLogger<PdfOverlayService>(enabled);
            var generator = CreateGenerator(NullLogger<PdfGenerator>.Instance, options);
            var merger = new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(options));
            var service = new PdfOverlayService(logger, new(generator), new(merger));
            var request = new CliRequest(DocumentInput.Create(input), PdfOutput.Create(output), options, null);

            Assert.AreEqual(CliExitCode.OutputUnavailable, service.Execute(request));
            Assert.AreEqual("Keep existing destination.", File.ReadAllText(marker));
            Assert.IsEmpty(directory.GetFiles(".overlaypdf-*.pdf"));
            if (enabled)
            {
                var entry = logger.Entries.Single();
                Assert.AreEqual(LogLevel.Error, entry.Level);
                Assert.AreEqual("Unable to publish output: {Output}", entry.Template);
                Assert.AreEqual(output, entry.Properties["Output"]);
                Assert.IsInstanceOfType<OutputPublicationException>(entry.Exception);
            }
            else
            {
                Assert.IsEmpty(logger.Entries);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Execute_ProcessingFailure_ReportsInputAndException(bool enabled)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-logging-");
        try
        {
            var input = Path.Combine(directory.FullName, "invalid.pdf");
            var output = Path.Combine(directory.FullName, "output.pdf");
            var template = Path.Combine(directory.FullName, "template.pdf");
            File.WriteAllText(input, "Not a PDF.");
            File.WriteAllText(output, "Previous output.");
            CreatePdf(template);

            var options = CreateOptions();
            var logger = new RecordingLogger<PdfOverlayService>(enabled);
            var service = new PdfOverlayService(logger,
                new(CreateGenerator(NullLogger<PdfGenerator>.Instance, options)),
                new(new PdfMerger(NullLogger<PdfMerger>.Instance, Options.Create(options))));
            var stationery = new StationeryTemplates(DocumentPath.Create(template), DocumentPath.Create(template));
            var request = new CliRequest(DocumentInput.Create(input), PdfOutput.Create(output), options, stationery);

            Assert.AreEqual(CliExitCode.ProcessingFailed, service.Execute(request));
            Assert.AreEqual("Previous output.", File.ReadAllText(output));
            if (enabled)
            {
                var entry = logger.Entries.Single();
                Assert.AreEqual(LogLevel.Error, entry.Level);
                Assert.AreEqual("PDF processing failed: {Input}", entry.Template);
                Assert.AreEqual(input, entry.Properties["Input"]);
                Assert.IsNotNull(entry.Exception);
            }
            else
            {
                Assert.IsEmpty(logger.Entries);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static PdfGenerator CreateGenerator(ILogger<PdfGenerator> logger, PdfOverlayOptions options) =>
        new(Options.Create(options), new MarkdownProcessor(new MermaidRenderer(NullLogger<MermaidRenderer>.Instance)), logger);

    private static PdfOverlayOptions CreateOptions() => new()
    {
        TemplateDirectory = string.Empty,
        FirstPageTemplate = string.Empty,
        ContinuationPageTemplate = string.Empty,
        DefaultFontFamily = "Helvetica"
    };

    private static void CreatePdf(string path, int pages = 1)
    {
        using var document = new PdfDocument(new PdfWriter(path));
        for (var i = 0; i < pages; i++)
            document.AddNewPage(PageSize.A4);
    }

    private sealed record RecordedLog(LogLevel Level, string Message, string Template,
        IReadOnlyDictionary<string, object?> Properties, Exception? Exception);

    private sealed class RecordingLogger<T>(bool enabled) : ILogger<T>
    {
        internal List<RecordedLog> Entries { get; } = [];

        public bool IsEnabled(LogLevel logLevel) => enabled;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!enabled)
                Assert.Fail("Disabled logging must not call ILogger.Log.");

            if (state is not IReadOnlyList<KeyValuePair<string, object?>> values)
                throw new InvalidDataException("Expected structured logging state.");

            var properties = values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            var template = properties["{OriginalFormat}"] as string ?? throw new InvalidDataException("Missing log template.");
            Entries.Add(new(logLevel, formatter(state, exception), template, properties, exception));
        }
    }
}
