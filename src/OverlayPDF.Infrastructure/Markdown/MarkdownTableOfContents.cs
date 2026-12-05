using System.Globalization;
using System.Net;
using System.Text;
using iText.Kernel.Pdf;
using Markdig.Syntax;

namespace OverlayPDF.Markdown;

/// <summary>Renders a table of contents and resolves its page numbers from the generated PDF.</summary>
internal sealed class MarkdownTableOfContents(
    IReadOnlyList<(int Level, string Text, string Id)> entries, MarkdownStructureOptions options)
{
    private const int MaximumNumberedPasses = 3;

    internal HtmlBlock Block { get; } = new(null);

    internal bool IncludesPageNumbers => options.TocPageNumbers;

    internal void Update(long[]? pageNumbers, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = new StringBuilder("<div class=\"overlaypdf-toc\">");
        html.Append("<div class=\"overlaypdf-toc-title\" style=\"font-size:16pt;font-weight:bold;margin:0 0 8pt 0;\">");
        html.Append(WebUtility.HtmlEncode(options.TocTitle));
        html.Append("</div>");

        if (IncludesPageNumbers)
            html.Append("<table style=\"width:100%;table-layout:fixed;margin:0 0 14pt 0;font-size:10pt;\"><colgroup><col/><col style=\"width:72pt;\"/></colgroup><tbody>");

        for (var index = 0; index < entries.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (level, title, id) = entries[index];
            var indent = (level - options.TocMinimumHeadingLevel) * 12;
            if (IncludesPageNumbers)
                html.Append(CultureInfo.InvariantCulture, $"<tr><td style=\"border:none;padding:2pt 2pt 2pt {indent}pt;vertical-align:top;\">");
            else
                html.Append(CultureInfo.InvariantCulture, $"<div style=\"margin-left:{indent}pt;margin-bottom:3pt;\">");

            html.Append("<a href=\"#");
            html.Append(WebUtility.HtmlEncode(id));
            html.Append("\">");
            html.Append(WebUtility.HtmlEncode(title));
            html.Append("</a>");

            if (IncludesPageNumbers)
            {
                // Reserve the same column for the provisional and resolved numbers.
                // A logical page number (int start + int page index - 1) needs at most ten digits.
                var number = pageNumbers is null
                    ? "8888888888"
                    : pageNumbers[index].ToString(CultureInfo.InvariantCulture);
                html.Append("</td><td style=\"width:72pt;border:none;padding:2pt;text-align:right;vertical-align:top;white-space:nowrap;font-family:Helvetica;font-size:10pt;\">");
                html.Append(number);
                html.Append("</td></tr>");
            }
            else
                html.Append("</div>");
        }

        if (IncludesPageNumbers)
            html.Append("</tbody></table>");
        html.Append("</div>");
        if (options.TocPageBreakAfter)
            html.Append("<div style=\"page-break-after: always;\"></div>");

        // This HTML is generated from escaped heading text, not from an unparsed source replacement.
        Block.Lines = new(html.ToString());
    }

    internal long[] ReadPageNumbers(string pdfPath, int pageNumberStart, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = new PdfDocument(new PdfReader(pdfPath));
        var namedDestinations = document.GetCatalog().GetNameTree(PdfName.Dests).GetNames();
        Dictionary<string, PdfObject> destinations = new(namedDestinations.Count, StringComparer.Ordinal);
        foreach (var destination in namedDestinations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destinations[destination.Key.GetValue()] = destination.Value;
        }

        var numbers = new long[entries.Count];
        for (var index = 0; index < entries.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = entries[index].Id;
            if (!destinations.TryGetValue(id, out var destination) ||
                destination is not PdfArray array || array.Size() == 0 ||
                array.GetAsDictionary(0) is not { } page)
                throw new InvalidDataException($"No PDF page destination was generated for table of contents heading '{id}'.");

            var physicalPage = document.GetPageNumber(page);
            if (physicalPage < 1 || physicalPage > document.GetNumberOfPages())
                throw new InvalidDataException($"Invalid PDF page destination for table of contents heading '{id}'.");

            numbers[index] = (long)pageNumberStart + physicalPage - 1;
        }

        return numbers;
    }

    internal static void StabilizePageNumbers(Func<long[]> readPages, Action<long[]> renderPages,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var expected = readPages();
        for (var attempt = 0; attempt < MaximumNumberedPasses; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            renderPages(expected);
            cancellationToken.ThrowIfCancellationRequested();
            var actual = readPages();
            if (expected.AsSpan().SequenceEqual(actual))
                return;
            expected = actual;
        }

        throw new InvalidDataException("Table of contents page numbers did not stabilize after three numbered rendering passes.");
    }
}
