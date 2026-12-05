using iText.Kernel.Pdf;
using OverlayPDF.Application;
using OverlayPDF.Diagnostics;

namespace OverlayPDF.Utilities;

internal static class AtomicPdfOutput
{
    internal static void EnsureDistinct(string destination, params string[] sources)
    {
        var target = Path.GetFullPath(destination);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var source in sources)
        {
            if (target.Equals(Path.GetFullPath(source), comparison))
                throw new ArgumentException("The output PDF cannot overwrite an input or template.");
        }
    }

    internal static void Write(string destination, Action<string> render, CancellationToken cancellationToken = default) =>
        Write(destination, render, overwriteExisting: true, cancellationToken);

    internal static void Write(string destination, Action<string> render, bool overwriteExisting, CancellationToken cancellationToken)
    {
        using var atomic = PerformanceDiagnostics.StartPhase("output.atomic");
        cancellationToken.ThrowIfCancellationRequested();
        var target = Path.GetFullPath(destination);
        if (!overwriteExisting && (File.Exists(target) || Directory.Exists(target)))
            throw new OutputPublicationException($"Output already exists: '{target}'.", new IOException("Overwriting is disabled."));
        var directory = Path.GetDirectoryName(target) ?? Directory.GetCurrentDirectory();
        var staging = Path.Combine(directory, $".overlaypdf-{Guid.NewGuid():N}.pdf");
        var ownsStaging = false;
        try
        {
            try
            {
                using var reservation = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                ownsStaging = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new OutputPublicationException($"Cannot create staging PDF for '{target}'.", ex);
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                render(staging);
                cancellationToken.ThrowIfCancellationRequested();
                using var validation = PerformanceDiagnostics.StartPhase("output.validate");
                using var document = new PdfDocument(new PdfReader(staging));
                var pages = document.GetNumberOfPages();
                if (pages < 1)
                    throw new InvalidDataException("Generated PDF has no pages.");
                validation?.SetTag("pdf.pages", pages);
            }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested &&
                                       ex is not (OperationCanceledException or OutOfMemoryException))
            {
                // A synchronous PDF library can wrap cancellation raised by a resource callback.
                throw new OperationCanceledException("PDF rendering was cancelled.", ex, cancellationToken);
            }

            try
            {
                using var publication = PerformanceDiagnostics.StartPhase("output.publish");
                // This is the last cancellation checkpoint. Once the rename succeeds, publication is complete.
                cancellationToken.ThrowIfCancellationRequested();
                // Both paths are in the same directory: never truncate the destination in place.
                // The no-overwrite policy must also be enforced here: another process may
                // have created the destination after the initial existence check.
                File.Move(staging, target, overwrite: overwriteExisting);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new OutputPublicationException($"Cannot replace output PDF '{target}'.", ex);
            }
        }
        finally
        {
            // Best-effort cleanup must not mask a rendering/publication failure.
            try
            {
                if (ownsStaging)
                    File.Delete(staging);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning("Could not remove staging PDF '{0}': {1}", staging, ex.Message);
            }
        }
    }
}
