using Microsoft.Extensions.DependencyInjection;
using OverlayPDF;
using OverlayPDF.Application;
using OverlayPDF.Application.ComposeDocuments;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Domain;

if (args.Length != 1)
    throw new ArgumentException("Supply an output directory.");

var directory = Directory.CreateDirectory(args[0]).FullName;
var source = Path.Combine(directory, "report.md");
var stationerySource = Path.Combine(directory, "stationery.md");
var stationeryPdf = Path.Combine(directory, "stationery.pdf");
var standalone = Path.Combine(directory, "standalone.pdf");
var branded = Path.Combine(directory, "branded.pdf");
var stamped = Path.Combine(directory, "stamped.pdf");
var composed = Path.Combine(directory, "composed.pdf");
File.WriteAllText(source, "# Consumer report\n\nRendered through NuGet packages.");
File.WriteAllText(stationerySource, "# Sample stationery");
var options = new PdfOverlayOptions
{
    TemplateDirectory = directory,
    FirstPageTemplate = "stationery.pdf",
    ContinuationPageTemplate = "stationery.pdf",
    DefaultFontFamily = "Helvetica",
    FirstPageTopMarginPoints = 90,
    FirstPageBottomMarginPoints = 54,
    AddPageNumbers = true,
    NumberFirstPage = true,
    Metadata = new() { Title = "Consumer report", WriteXmp = true }
};

var direct = OverlayPdfClient.Create(options);
direct.GenerateMarkdown(new(DocumentInput.Create(stationerySource), PdfOutput.Create(stationeryPdf, false)));
direct.GenerateMarkdown(new(DocumentInput.Create(source), PdfOutput.Create(standalone, false)));
var location = DocumentPath.Create(stationeryPdf);
StationeryTemplates stationery = new(location, location);
if (direct.ValidateTemplate(stationery).Width != 595)
    throw new InvalidDataException("Unexpected stationery geometry.");

ServiceCollection services = new();
services.AddOverlayPdf(options);
using var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<OverlayPdfClient>();
client.GenerateMarkdown(new(DocumentInput.Create(source), PdfOutput.Create(branded, false), stationery));
client.StampPdf(new(DocumentInput.Create(standalone), PdfOutput.Create(stamped, false), stationery));
client.Compose(new([DocumentInput.Create(source), DocumentInput.Create(standalone)], PdfOutput.Create(composed, false)));

var previous = File.ReadAllBytes(standalone);
try
{
    client.GenerateMarkdown(new(DocumentInput.Create(source), PdfOutput.Create(standalone, false)));
    throw new InvalidDataException("No-overwrite publication was not enforced.");
}
catch (OutputPublicationException)
{
    if (!previous.AsSpan().SequenceEqual(File.ReadAllBytes(standalone)))
        throw new InvalidDataException("No-overwrite publication changed the original file.");
}

using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
var cancelledPath = Path.Combine(directory, "cancelled.pdf");
try
{
    client.GenerateMarkdown(new(DocumentInput.Create(source), PdfOutput.Create(cancelledPath)), cancelled.Token);
    throw new InvalidDataException("Cancellation was not propagated.");
}
catch (OperationCanceledException ex) when (ex.CancellationToken == cancelled.Token)
{
    if (File.Exists(cancelledPath))
        throw new InvalidDataException("Cancelled generation published an output.");
}

foreach (var output in new[] { stationeryPdf, standalone, branded, stamped, composed })
{
    using var stream = File.OpenRead(output);
    byte[] prefix = new byte[5];
    stream.ReadExactly(prefix);
    if (!prefix.AsSpan().SequenceEqual("%PDF-"u8))
        throw new InvalidDataException($"Invalid PDF header: {output}");
}

Console.WriteLine("Package-only consumer: PASSED");
