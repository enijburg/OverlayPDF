using Microsoft.Extensions.Configuration;
using OverlayPDF.Domain;

namespace OverlayPDF.Cli;

internal sealed record CliRequest(
    DocumentInput Input,
    PdfOutput Output,
    PdfOverlayOptions Options,
    StationeryTemplates? Stationery,
    IReadOnlyList<DocumentInput>? CompositionInputs = null)
{
    internal static CliRequest Resolve(CliArguments arguments, IConfiguration configuration)
    {
        var settings = CliTemplateSettings.Resolve(arguments, configuration);
        var options = settings.Options;
        var stationery = settings.Stationery;
        var name = settings.Name;

        var suffix = arguments.NoTemplate ? "no-template" : name.Value.ToLowerInvariant();
        var directory = Path.GetDirectoryName(arguments.Input.Path.Value) ?? Directory.GetCurrentDirectory();
        var output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(arguments.Input.Path.Value)}_{suffix}.pdf");
        var destination = arguments.ExplicitOutput ?? PdfOutput.Create(output, arguments.OverwriteExisting);
        if (arguments.ConfigurationFile is { } configFile &&
            destination.Path.Value.Equals(configFile.Value, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidOperationException("The output PDF cannot overwrite the configuration file.");

        return new(arguments.Input, destination, options, stationery, arguments.CompositionInputs);
    }
}
