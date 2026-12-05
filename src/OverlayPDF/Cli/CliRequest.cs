using Microsoft.Extensions.Configuration;
using OverlayPDF.Domain;

namespace OverlayPDF.Cli;

internal sealed record CliRequest(
    DocumentInput Input,
    PdfOutput Output,
    PdfOverlayOptions Options,
    StationeryTemplates? Stationery)
{
    internal static CliRequest Resolve(CliArguments arguments, IConfiguration configuration)
    {
        var root = configuration.GetSection(nameof(PdfOverlayOptions));
        var templateName = arguments.NoTemplate ? "no_template" : arguments.TemplateName;
        if (!arguments.NoTemplate && templateName is null)
        {
            templateName = configuration["DefaultTemplate"];
            if (string.IsNullOrWhiteSpace(templateName))
            {
                templateName = root.GetChildren()
                    .FirstOrDefault(section => !section.Key.Equals("no_template", StringComparison.OrdinalIgnoreCase))?.Key;
            }
        }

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

        if (arguments.NoTemplate)
        {
            options.TemplateDirectory = string.Empty;
            options.FirstPageTemplate = string.Empty;
            options.ContinuationPageTemplate = string.Empty;
        }

        options.Validate();
        if (arguments.NoTemplate)
        {
            var geometry = options.MarkdownLayout.ResolveStandaloneGeometry();
            _ = options.ValidateForPage(geometry.Width, geometry.Height);
        }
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
        return new(arguments.Input, PdfOutput.Create(output), options, stationery);
    }
}
