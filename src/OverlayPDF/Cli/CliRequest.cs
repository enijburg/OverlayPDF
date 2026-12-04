using Microsoft.Extensions.Configuration;

namespace OverlayPDF.Cli;

internal sealed record CliRequest(
    string InputPath,
    string OutputPath,
    PdfOverlayOptions Options,
    string? FirstTemplatePath,
    string? ContinuationTemplatePath)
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

        // Configuration names also form the output suffix; they must never be paths.
        if (templateName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            templateName.Contains('/') || templateName.Contains('\\') || templateName.Contains(':') ||
            templateName is "." or "..")
            throw new InvalidOperationException("Template names must be safe file-name components.");

        var section = root.GetSection(templateName);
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
        string? first = null;
        string? continuation = null;
        if (!arguments.NoTemplate)
        {
            if (string.IsNullOrWhiteSpace(options.TemplateDirectory) ||
                string.IsNullOrWhiteSpace(options.FirstPageTemplate) ||
                string.IsNullOrWhiteSpace(options.ContinuationPageTemplate))
                throw new InvalidOperationException("Template directory and both template files are required.");

            first = Path.GetFullPath(Path.Combine(options.TemplateDirectory, options.FirstPageTemplate));
            continuation = Path.GetFullPath(Path.Combine(options.TemplateDirectory, options.ContinuationPageTemplate));
            if (!File.Exists(first) || !File.Exists(continuation))
                throw new InvalidOperationException($"Template files do not exist: '{first}' and '{continuation}'.");
        }

        var suffix = arguments.NoTemplate ? "no-template" : templateName.ToLowerInvariant();
        var directory = Path.GetDirectoryName(arguments.InputPath) ?? Directory.GetCurrentDirectory();
        var output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(arguments.InputPath)}_{suffix}.pdf");
        return new(arguments.InputPath, output, options, first, continuation);
    }
}
