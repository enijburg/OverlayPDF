using Microsoft.Extensions.Configuration;

namespace OverlayPDF.Cli;

internal static class CliTemplateValidation
{
    internal static CliExitCode Run(CliArguments arguments, IConfiguration configuration, TextWriter output, TextWriter errors,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var all = !arguments.NoTemplate && arguments.TemplateName is null;
        var names = CliTemplateCatalog.Names(configuration);
        var defaultName = CliTemplateCatalog.DefaultName(configuration);
        var failures = 0;

        if (all)
        {
            output.WriteLine($"Default stationery template: {defaultName ?? "(none)"}");
            if (configuration.GetSection("DefaultTemplate").GetChildren().Any())
            {
                errors.WriteLine("FAIL DefaultTemplate: Expected a stationery template name.");
                failures++;
            }
            else if (defaultName is not null && !names.Contains(defaultName, StringComparer.OrdinalIgnoreCase))
            {
                errors.WriteLine($"FAIL DefaultTemplate: '{defaultName}' is not a configured stationery template.");
                failures++;
            }

            ValidateSelection(arguments with { NoTemplate = true }, "no_template");
            foreach (var name in names)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ValidateSelection(arguments with { TemplateName = name }, name);
            }
        }
        else
            ValidateSelection(arguments, arguments.NoTemplate ? "no_template" : arguments.TemplateName ?? string.Empty);

        cancellationToken.ThrowIfCancellationRequested();
        output.WriteLine(failures == 0 ? "Template validation: PASSED" : "Template validation: FAILED");
        return failures == 0 ? CliExitCode.Success : CliExitCode.InvalidConfiguration;

        void ValidateSelection(CliArguments selection, string label)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var settings = CliTemplateSettings.Resolve(selection, configuration, strict: true);
                var geometry = PdfTemplateValidator.Validate(settings.Options, settings.Stationery, cancellationToken);
                output.WriteLine(FormattableString.Invariant($"PASS {label}: {geometry.Width:0.##} x {geometry.Height:0.##} pt"));
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or InvalidOperationException or
                UnauthorizedAccessException or NotSupportedException or FormatException or InvalidDataException)
            {
                // Configuration binding may wrap the useful key/conversion diagnostic.
                errors.WriteLine($"FAIL {label}: {ex.Message}");
                if (ex.InnerException is { } cause)
                    errors.WriteLine($"  {cause.Message}");
                failures++;
            }
        }
    }
}
