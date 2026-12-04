using iText.Kernel.Pdf;
using OverlayPDF.Application;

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

    internal static void Write(string destination, Action<string> render)
    {
        var target = Path.GetFullPath(destination);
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

            render(staging);
            using (var document = new PdfDocument(new PdfReader(staging)))
            {
                if (document.GetNumberOfPages() < 1)
                    throw new InvalidDataException("Generated PDF has no pages.");
            }

            try
            {
                // Both paths are in the same directory: never truncate the destination in place.
                File.Move(staging, target, overwrite: true);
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
