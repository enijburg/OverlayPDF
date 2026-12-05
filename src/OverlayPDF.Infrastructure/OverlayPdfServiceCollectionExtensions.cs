using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OverlayPDF.Application.ComposeDocuments;
using OverlayPDF.Application.GenerateMarkdownPdf;
using OverlayPDF.Application.StampExistingPdf;
using OverlayPDF.Composition;
using OverlayPDF.Markdown;

namespace OverlayPDF;

/// <summary>Registers the OverlayPDF rendering services without starting a host or background worker.</summary>
public static class OverlayPdfServiceCollectionExtensions
{
    /// <summary>
    /// Registers one rendering configuration and transient clients and handlers.
    /// Existing host logging is retained; registered options must be treated as read-only.
    /// </summary>
    /// <param name="services">The consumer's service collection.</param>
    /// <param name="options">Settings snapshotted at registration time.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddOverlayPdf(this IServiceCollection services, PdfOverlayOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(service => service.ServiceType == typeof(OverlayPdfClient) ||
            service.ServiceType == typeof(IOptions<PdfOverlayOptions>)))
            throw new InvalidOperationException("OverlayPDF rendering configuration is already registered.");

        var snapshot = PdfOptionsSnapshot.Create(options);
        services.AddSingleton(Options.Create(snapshot));
        services.TryAddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.TryAddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddSingleton<MermaidRenderer>();
        services.AddSingleton<MarkdownProcessor>();
        services.AddTransient<IMarkdownPdfRenderer, PdfGenerator>();
        services.AddTransient<IExistingPdfRenderer, PdfMerger>();
        services.AddTransient<ICompositionPdfRenderer, PdfDocumentComposer>();
        services.AddTransient<GenerateMarkdownPdfHandler>();
        services.AddTransient<StampExistingPdfHandler>();
        services.AddTransient<ComposeDocumentsHandler>();
        services.AddTransient(provider => new OverlayPdfClient(
            provider.GetRequiredService<GenerateMarkdownPdfHandler>(),
            provider.GetRequiredService<StampExistingPdfHandler>(),
            provider.GetRequiredService<ComposeDocumentsHandler>(),
            snapshot));
        return services;
    }
}
