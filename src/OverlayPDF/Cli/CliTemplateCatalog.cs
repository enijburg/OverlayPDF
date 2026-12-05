using Microsoft.Extensions.Configuration;

namespace OverlayPDF.Cli;

internal static class CliTemplateCatalog
{
    internal static string[] Names(IConfiguration configuration) =>
        [.. configuration.GetSection(nameof(PdfOverlayOptions)).GetChildren()
            .Where(section => !section.Key.Equals("no_template", StringComparison.OrdinalIgnoreCase))
            .Select(section => section.Key)];

    internal static string? DefaultName(IConfiguration configuration)
    {
        var configured = configuration["DefaultTemplate"];
        return string.IsNullOrWhiteSpace(configured) ? Names(configuration).FirstOrDefault() : configured;
    }

    internal static void Write(IConfiguration configuration, TextWriter output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var names = Names(configuration);
        var defaultName = DefaultName(configuration);
        output.WriteLine($"Default stationery template: {defaultName ?? "(none)"}");
        output.WriteLine("Configured stationery templates:");
        foreach (var name in names)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.WriteLine($"  {name}");
        }

        output.WriteLine("Standalone Markdown: --no-template");
    }
}
