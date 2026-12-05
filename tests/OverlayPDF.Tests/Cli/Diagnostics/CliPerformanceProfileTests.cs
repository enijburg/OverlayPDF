using System.Diagnostics;
using System.Text.Json;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Configuration;
using OverlayPDF.Cli;
using OverlayPDF.Tests.Shared.Pdf;
using Path = System.IO.Path;

namespace OverlayPDF.Tests.Cli.Diagnostics;

[TestClass]
public sealed class CliPerformanceProfileTests
{
    [TestMethod]
    public void Run_ProfilingDisabled_DoesNotWriteProfile()
    {
        using var output = new StringWriter();

        Assert.AreEqual(CliExitCode.Success, CliPerformanceProfile.Run(["--help"], false, output));
        Assert.IsEmpty(output.ToString());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Run_HelpOrInvalidArguments_ReportsOriginalExitCode(bool help)
    {
        using var output = new StringWriter();
        string[] args = help ? ["--help"] : [];
        var expected = help ? CliExitCode.Success : CliExitCode.InvalidArguments;
        var ambient = Activity.Current;

        Assert.AreEqual(expected, CliPerformanceProfile.Run(args, true, output));
        Assert.AreSame(ambient, Activity.Current);
        using var report = ReadProfile(output);
        var root = report.RootElement;
        Assert.AreEqual((int)expected, root.GetProperty("exitCode").GetInt32());
        Assert.AreEqual(1, root.GetProperty("schemaVersion").GetInt32());
        var phases = root.GetProperty("phases");
        Assert.AreEqual(1, phases.GetArrayLength());
        Assert.AreEqual("cli.run", phases[0].GetProperty("name").GetString());
        Assert.AreEqual(root.GetProperty("rootSpanId").GetString(), phases[0].GetProperty("parentId").GetString());
        Assert.IsGreaterThanOrEqualTo(0.0, root.GetProperty("elapsedMilliseconds").GetDouble());
        Assert.IsGreaterThanOrEqualTo(0L, root.GetProperty("managedAllocatedBytes").GetInt64());
    }

    [TestMethod]
    public void Run_PreCancelled_ReportsCancellationWithoutRendering()
    {
        using var output = new StringWriter();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.AreEqual(CliExitCode.Cancelled,
            CliPerformanceProfile.Run(["--help"], true, output, cancellationToken: cancellation.Token));
        using var report = ReadProfile(output);
        Assert.AreEqual(130, report.RootElement.GetProperty("exitCode").GetInt32());
        Assert.AreEqual(1, report.RootElement.GetProperty("phases").GetArrayLength());
    }

    [TestMethod]
    [DataRow("standalone", false)]
    [DataRow("standalone", true)]
    [DataRow("templated", false)]
    [DataRow("templated", true)]
    [DataRow("stamp", false)]
    public void Run_ProfilingEnabled_RecordsRenderingPhasesAndPublishedPageCount(string scenario, bool createFontDirectory)
    {
        var directory = Directory.CreateTempSubdirectory("overlaypdf-profile-");
        try
        {
            var input = Path.Combine(directory.FullName, scenario == "stamp" ? "private-source.pdf" : "private-source.md");
            var suffix = scenario == "standalone" ? "no-template" : "profile";
            var destination = Path.Combine(directory.FullName, $"private-source_{suffix}.pdf");
            if (scenario == "stamp")
                PdfTestFixtures.CreatePdf(input, PageSize.A4, 2);
            else
                File.WriteAllText(input, "# Confidential example\n\nBody.\n\n----\n\n# Second page\n\nBody.");

            PdfTestFixtures.CreatePdf(Path.Combine(directory.FullName, "first.pdf"), PageSize.A4);
            PdfTestFixtures.CreatePdf(Path.Combine(directory.FullName, "continuation.pdf"), PageSize.A4);
            var fontsDirectory = Path.Combine(directory.FullName, "fonts");
            if (createFontDirectory)
                Directory.CreateDirectory(fontsDirectory);

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:LogLevel:Default"] = "Warning",
                ["PdfOverlayOptions:profile:TemplateDirectory"] = directory.FullName,
                ["PdfOverlayOptions:profile:FirstPageTemplate"] = "first.pdf",
                ["PdfOverlayOptions:profile:ContinuationPageTemplate"] = "continuation.pdf",
                ["PdfOverlayOptions:profile:DefaultFontFamily"] = "Helvetica",
                ["PdfOverlayOptions:profile:FontsDirectory"] = fontsDirectory,
                ["PdfOverlayOptions:profile:AddPageNumbers"] = "true",
                ["PdfOverlayOptions:no_template:DefaultFontFamily"] = "Helvetica",
                ["PdfOverlayOptions:no_template:FontsDirectory"] = fontsDirectory,
                ["PdfOverlayOptions:no_template:AddPageNumbers"] = "true"
            }).Build();
            string[] args = scenario == "standalone" ? ["--no-template", input] : ["--template", "profile", input];
            using var output = new StringWriter();

            Assert.AreEqual(CliExitCode.Success, CliPerformanceProfile.Run(args, true, output, configuration));
            using var result = new PdfDocument(new PdfReader(destination));
            Assert.AreEqual(2, result.GetNumberOfPages());
            using var report = ReadProfile(output);
            var root = report.RootElement;
            JsonElement[] phases = [.. root.GetProperty("phases").EnumerateArray()];
            string?[] names = [.. phases.Select(phase => phase.GetProperty("name").GetString())];

            Assert.Contains("cli.run", names);
            Assert.Contains("cli.configure", names);
            Assert.Contains("cli.execute", names);
            Assert.Contains("output.atomic", names);
            Assert.Contains("output.validate", names);
            Assert.Contains("output.publish", names);
            var decoration = phases.Single(phase => phase.GetProperty("name").GetString() == "pdf.decorate-pages");
            var decorationParent = phases.Single(phase => phase.GetProperty("id").GetString() == decoration.GetProperty("parentId").GetString());
            Assert.AreEqual(scenario switch
            {
                "standalone" => "output.atomic",
                "templated" => "pdf.stationery",
                _ => "pdf.stamp"
            }, decorationParent.GetProperty("name").GetString());
            if (scenario == "stamp")
            {
                Assert.Contains("pdf.stamp", names);
                Assert.DoesNotContain("markdown.render", names);
                Assert.DoesNotContain("pdf.prepare", names);
                Assert.DoesNotContain("pdf.register-standard-fonts", names);
                Assert.DoesNotContain("pdf.register-custom-fonts", names);
            }
            else
            {
                Assert.Contains("markdown.read", names);
                Assert.Contains("markdown.preprocess", names);
                Assert.Contains("markdown.to-html", names);
                Assert.Contains("pdf.prepare", names);
                Assert.Contains("pdf.html-convert", names);
                AssertPreparationPhases(phases);
                Assert.Contains(scenario == "standalone" ? "pdf.finalize" : "pdf.stationery", names);
            }

            var finalValidation = phases.Last(phase => phase.GetProperty("name").GetString() == "output.validate");
            Assert.AreEqual(result.GetNumberOfPages(), finalValidation.GetProperty("pdfPages").GetInt32());
            Assert.DoesNotContain("private-source", output.ToString());
            Assert.DoesNotContain("Confidential example", output.ToString());

            HashSet<string?> ids = [.. phases.Select(phase => phase.GetProperty("id").GetString())];
            ids.Add(root.GetProperty("rootSpanId").GetString());
            Assert.HasCount(phases.Length + 1, ids);
            foreach (var phase in phases)
            {
                Assert.Contains(phase.GetProperty("parentId").GetString(), ids);
                Assert.IsGreaterThanOrEqualTo(0.0, phase.GetProperty("elapsedMilliseconds").GetDouble());
                Assert.IsGreaterThanOrEqualTo(0L, phase.GetProperty("managedAllocatedBytes").GetInt64());
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Run_DisposedDiagnosticWriter_DoesNotChangeExitCode()
    {
        using var output = new StringWriter();
        output.Dispose();

        Assert.AreEqual(CliExitCode.Success, CliPerformanceProfile.Run(["--help"], true, output));
    }

    [TestMethod]
    public async Task Run_ConcurrentProfiles_KeepTraceRecordsSeparate()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            using var output = new StringWriter();
            Assert.AreEqual(CliExitCode.Success, CliPerformanceProfile.Run(["--help"], true, output));
            return output.ToString();
        })));

        HashSet<string?> roots = [];
        foreach (var result in results)
        {
            using var report = JsonDocument.Parse(result[CliPerformanceProfile.Prefix.Length..]);
            var root = report.RootElement;
            roots.Add(root.GetProperty("rootSpanId").GetString());
            Assert.AreEqual(1, root.GetProperty("phases").GetArrayLength());
        }

        Assert.HasCount(4, roots);
    }

    private static void AssertPreparationPhases(JsonElement[] phases)
    {
        var prepare = phases.Single(phase => phase.GetProperty("name").GetString() == "pdf.prepare");
        var conversion = phases.Single(phase => phase.GetProperty("name").GetString() == "pdf.html-convert");
        var prepareId = prepare.GetProperty("id").GetString();
        Assert.AreEqual(prepare.GetProperty("parentId").GetString(), conversion.GetProperty("parentId").GetString());

        // The profiler returns spans in start order. These phases must be direct siblings,
        // not accidentally nested within earlier work or within the HTML conversion.
        string[] expected =
        [
            "pdf.prepare-html",
            "pdf.create-document",
            "pdf.configure-converter",
            "pdf.create-font-provider",
            "pdf.register-standard-fonts",
            "pdf.register-custom-fonts",
            "pdf.assign-font-provider"
        ];
        string?[] actual = [.. phases.Where(phase => phase.GetProperty("parentId").GetString() == prepareId)
            .Select(phase => phase.GetProperty("name").GetString())];
        Assert.AreSequenceEqual(expected, actual);
    }

    private static JsonDocument ReadProfile(StringWriter output)
    {
        var text = output.ToString();
        Assert.Contains(CliPerformanceProfile.Prefix, text);
        Assert.AreEqual(CliPerformanceProfile.Prefix, text[..CliPerformanceProfile.Prefix.Length]);
        return JsonDocument.Parse(text[CliPerformanceProfile.Prefix.Length..]);
    }
}
