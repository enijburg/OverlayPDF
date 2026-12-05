using Microsoft.Extensions.Configuration;
using OverlayPDF.Domain;

namespace OverlayPDF.Cli;

internal sealed record CliTemplateSettings(TemplateName Name, PdfOverlayOptions Options, StationeryTemplates? Stationery)
{
    internal static CliTemplateSettings Resolve(CliArguments arguments, IConfiguration configuration, bool strict = false)
    {
        var root = configuration.GetSection(nameof(PdfOverlayOptions));
        if (strict && root.Value is not null)
            throw new InvalidOperationException($"Configuration section '{root.Path}' must be an object.");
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
        if (strict)
            CliTemplateConfigurationShape.Validate(section, typeof(PdfOverlayOptions));
        section.Bind(options, binder => binder.ErrorOnUnknownConfiguration = strict);
        if (strict && (options.MarkdownLayout is null || options.Metadata is null ||
            options.MarkdownLayout.Structure is null || options.MarkdownLayout.DigitalSignatures is null ||
            options.MarkdownLayout.Mermaid is null || options.MarkdownLayout.Heading1 is null ||
            options.MarkdownLayout.Heading2 is null || options.MarkdownLayout.Heading3 is null))
            throw new InvalidOperationException($"Configuration section '{section.Path}' contains a null required options object.");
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

        return new(name, options, stationery);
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
