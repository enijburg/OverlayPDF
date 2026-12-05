using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.ComposeDocuments;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Composition;
using OverlayPDF.Diagnostics;
using OverlayPDF.Markdown;
using OverlayPDF.Utilities;

namespace OverlayPDF.Cli;

internal static class CliApplication
{
    internal static CliExitCode Run(string[] args, IConfiguration? configurationOverrides = null,
        CancellationToken cancellationToken = default)
    {
        using var run = PerformanceDiagnostics.StartPhase("cli.run");
        if (cancellationToken.IsCancellationRequested)
            return CliExitCode.Cancelled;

        if (args is ["--help" or "-h"])
        {
            Console.WriteLine("""
                Usage: OverlayPDF [--template NAME | --no-template] [--output FILE.pdf] [--config FILE.json]
                                  [--overwrite | --no-overwrite] INPUT.md|INPUT.pdf
                       OverlayPDF --compose --output FILE.pdf [--template NAME | --no-template] INPUT INPUT [INPUT ...]
                       OverlayPDF --list-templates [--config FILE.json]
                       OverlayPDF --validate-templates [--config FILE.json] [--template NAME | --no-template]

                Options:
                  -t, --template NAME     Select a named stationery template.
                      --no-template        Render Markdown or a composition without stationery.
                      --compose            Combine two or more Markdown/PDF inputs in the supplied order.
                  -o, --output FILE.pdf   Choose the destination PDF (default: beside the input).
                  -c, --config FILE.json  Use an explicit JSON configuration instead of appsettings.json.
                      --overwrite          Replace an existing output after successful rendering (default).
                      --no-overwrite       Fail if the destination already exists.
                      --title VALUE        Override the document title.
                      --author VALUE       Override the document author.
                      --subject VALUE      Override the document subject.
                      --keywords VALUE     Override the document keywords.
                      --metadata-policy POLICY  Merge (default), preserve or replace descriptive metadata.
                      --xmp                Create XMP metadata if missing.
                      --no-xmp             Do not request a new XMP packet; retain existing XMP.
                      --property NAME=VALUE  Set a custom document property (repeatable).
                      --list-templates     List configured stationery names and the default selection.
                      --validate-templates Validate template configuration and assets without rendering an input.
                  -h, --help               Show usage.
                """);
            return CliExitCode.Success;
        }

        CliArguments arguments;
        try
        {
            arguments = CliArguments.Parse(args);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            Console.Error.WriteLine(ex.Message);
            return CliExitCode.InvalidArguments;
        }

        if (!arguments.ListTemplates && !arguments.ValidateTemplates)
        {
            foreach (var input in arguments.CompositionInputs ?? [arguments.Input])
            {
                if (!File.Exists(input.Path.Value))
                {
                    Console.Error.WriteLine($"Input file not found: {input.Path.Value}");
                    return CliExitCode.InputUnavailable;
                }
            }
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var configuration = PerformanceDiagnostics.StartPhase("cli.configure");
            // Do not feed positional file names into the generic host configuration parser.
            // Locate appsettings.json beside the executable, including when launched via drag and drop.
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                Args = [],
                ContentRootPath = AppContext.BaseDirectory,
                DisableDefaults = arguments.ConfigurationFile is not null
            });
            if (arguments.ConfigurationFile is { } configFile)
            {
                builder.Configuration.AddJsonFile(configFile.Value, optional: false, reloadOnChange: false);
                builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));
            }
            if (configurationOverrides is not null)
                builder.Configuration.AddConfiguration(configurationOverrides);

            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(options => options.FormatterName = "custom");
            builder.Logging.AddConsoleFormatter<CustomConsoleFormatter, ConsoleFormatterOptions>();

            if (arguments.ListTemplates)
            {
                using var catalogHost = builder.Build();
                CliTemplateCatalog.Write(builder.Configuration, Console.Out, cancellationToken);
                return CliExitCode.Success;
            }

            if (arguments.ValidateTemplates)
                return CliTemplateValidation.Run(arguments, builder.Configuration, Console.Out, Console.Error, cancellationToken);

            var request = CliRequest.Resolve(arguments, builder.Configuration);
            cancellationToken.ThrowIfCancellationRequested();
            builder.Services.AddSingleton(Options.Create(request.Options));
            builder.Services.AddSingleton<MermaidRenderer>();
            builder.Services.AddSingleton<MarkdownProcessor>();
            builder.Services.AddTransient<IMarkdownPdfRenderer, PdfGenerator>();
            builder.Services.AddTransient<IExistingPdfRenderer, PdfMerger>();
            builder.Services.AddTransient<GenerateMarkdownPdfHandler>();
            builder.Services.AddTransient<StampExistingPdfHandler>();
            builder.Services.AddTransient<ICompositionPdfRenderer, PdfDocumentComposer>();
            builder.Services.AddTransient<ComposeDocumentsHandler>();
            builder.Services.AddTransient<PdfOverlayService>();

            using var host = builder.Build();
            configuration?.Stop();
            using var execute = PerformanceDiagnostics.StartPhase("cli.execute");
            // The host is only a composition root. Never start a background worker for a one-shot command.
            return host.Services.GetRequiredService<PdfOverlayService>().Execute(request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return CliExitCode.Cancelled;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
        {
            Console.Error.WriteLine($"Invalid configuration: {ex.Message}");
            return CliExitCode.InvalidConfiguration;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"Unexpected failure: {ex.Message}");
            return CliExitCode.UnexpectedFailure;
        }
    }
}
