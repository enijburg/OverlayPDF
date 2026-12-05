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
        var root = configuration.GetSection(nameof(PdfOverlayOptions));
        var templateName = arguments.NoTemplate ? "no_template" : arguments.TemplateName ?? CliTemplateCatalog.DefaultName(configuration);

        if (string.IsNullOrWhiteSpace(templateName))
            throw new InvalidOperationException("No stationery template is configured.");
        if (!arguments.NoTemplate && templateName.Equals("no_template", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Use --no-template to select template-free Markdown rendering.");

        var name = TemplateName.Create(templateName);

        var section = root.GetSection(name.Value);
        if (!arguments.NoTemplate && !section.Exists())
            throw new InvalidOperationException($"Unknown template '{templateName}'.");

        var options = new PdfOverlayOptions
        {
            TemplateDirectory = string.Empty,
            FirstPageTemplate = string.Empty,
            ContinuationPageTemplate = string.Empty,
            DefaultFontFamily = "sans-serif"
        };
        section.Bind(options);
        if (arguments.MetadataOverrides is { } metadata)
            options.Metadata = metadata.Apply(options.Metadata);

        if (arguments.NoTemplate)
        {
            options.TemplateDirectory = string.Empty;
            options.FirstPageTemplate = string.Empty;
            options.ContinuationPageTemplate = string.Empty;
        }

        if (arguments.NoTemplate)
            options.ValidateStandalone();
        else
            options.Validate();

        if (arguments.CompositionInputs is not null && options.MarkdownLayout.Structure.GenerateTableOfContents &&
            options.MarkdownLayout.Structure.TocPlacement != TableOfContentsPlacement.Beginning)
            throw new InvalidOperationException("Composition supports a single table of contents at the beginning.");

        ResolveExplicitConfigurationPaths(arguments, options);

        StationeryTemplates? stationery = null;
        if (!arguments.NoTemplate)
        {
            if (string.IsNullOrWhiteSpace(options.TemplateDirectory) ||
                string.IsNullOrWhiteSpace(options.FirstPageTemplate) ||
                string.IsNullOrWhiteSpace(options.ContinuationPageTemplate))
                throw new InvalidOperationException("Template directory and both template files are required.");

            var first = DocumentPath.Create(Path.Combine(options.TemplateDirectory, options.FirstPageTemplate));
            var continuation = DocumentPath.Create(Path.Combine(options.TemplateDirectory, options.ContinuationPageTemplate));
            if (!File.Exists(first.Value) || !File.Exists(continuation.Value))
                throw new InvalidOperationException($"Template files do not exist: '{first.Value}' and '{continuation.Value}'.");

            stationery = new(first, continuation);
        }

        var suffix = arguments.NoTemplate ? "no-template" : name.Value.ToLowerInvariant();
        var directory = Path.GetDirectoryName(arguments.Input.Path.Value) ?? Directory.GetCurrentDirectory();
        var output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(arguments.Input.Path.Value)}_{suffix}.pdf");
        var destination = arguments.ExplicitOutput ?? PdfOutput.Create(output, arguments.OverwriteExisting);
        if (arguments.ConfigurationFile is { } configFile &&
            destination.Path.Value.Equals(configFile.Value, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidOperationException("The output PDF cannot overwrite the configuration file.");

        return new(arguments.Input, destination, options, stationery, arguments.CompositionInputs);
    }

    private static void ResolveExplicitConfigurationPaths(CliArguments arguments, PdfOverlayOptions options)
    {
        if (arguments.ConfigurationFile is not { } configFile)
            return;

        var directory = Path.GetDirectoryName(configFile.Value)
            ?? throw new InvalidOperationException("The configuration file has no parent directory.");
        if (!string.IsNullOrWhiteSpace(options.TemplateDirectory))
            options.TemplateDirectory = Path.GetFullPath(options.TemplateDirectory, directory);
        if (!string.IsNullOrWhiteSpace(options.FontsDirectory))
            options.FontsDirectory = Path.GetFullPath(options.FontsDirectory, directory);
        if (arguments.NoTemplate && options.MarkdownLayout.StylesheetPath is { } stylesheet)
            options.MarkdownLayout.StylesheetPath = Path.GetFullPath(stylesheet, directory);
    }
}
