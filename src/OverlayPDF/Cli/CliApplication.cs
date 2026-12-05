using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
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
            Console.WriteLine("Usage: OverlayPDF [--template NAME | --no-template] INPUT.md|INPUT.pdf");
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

        if (!File.Exists(arguments.Input.Path.Value))
        {
            Console.Error.WriteLine($"Input file not found: {arguments.Input.Path.Value}");
            return CliExitCode.InputUnavailable;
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
                ContentRootPath = AppContext.BaseDirectory
            });
            if (configurationOverrides is not null)
                builder.Configuration.AddConfiguration(configurationOverrides);

            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(options => options.FormatterName = "custom");
            builder.Logging.AddConsoleFormatter<CustomConsoleFormatter, ConsoleFormatterOptions>();

            var request = CliRequest.Resolve(arguments, builder.Configuration);
            cancellationToken.ThrowIfCancellationRequested();
            builder.Services.AddSingleton(Options.Create(request.Options));
            builder.Services.AddSingleton<MermaidRenderer>();
            builder.Services.AddSingleton<MarkdownProcessor>();
            builder.Services.AddTransient<IMarkdownPdfRenderer, PdfGenerator>();
            builder.Services.AddTransient<IExistingPdfRenderer, PdfMerger>();
            builder.Services.AddTransient<GenerateMarkdownPdfHandler>();
            builder.Services.AddTransient<StampExistingPdfHandler>();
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
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or FormatException)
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
