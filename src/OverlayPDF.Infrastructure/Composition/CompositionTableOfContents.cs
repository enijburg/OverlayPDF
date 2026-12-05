using System.Globalization;
using System.Net;
using System.Text;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Action;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Navigation;
using OverlayPDF.Markdown;
using Path = System.IO.Path;

namespace OverlayPDF.Composition;

/// <summary>Builds a front-matter index from the assembled source outlines and actual content page numbers.</summary>
internal static class CompositionTableOfContents
{
    private const string MarkerPrefix = "https://overlaypdf.invalid/composition/";
    private const int MaximumNumberedPasses = 3;

    internal static void Prepend(PdfDocument target, IReadOnlyList<CompositionOutline> parts,
        PdfOverlayOptions options, PdfGenerator generator, PageSize pageSize, string workspace,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var structure = options.MarkdownLayout.Structure;
        var entries = CollectEntries(parts, structure, cancellationToken);
        var source = Path.Combine(workspace, "composition-toc.md");
        var output = Path.Combine(workspace, "composition-toc.pdf");
        var pages = Render(0);
        if (structure.TocPageNumbers)
            pages = Stabilize(pages, Render, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        using var toc = new PdfDocument(new PdfReader(output));
        toc.CopyPagesTo(1, pages, target, 1);
        ReplaceMarkerLinks(target, pages, entries, cancellationToken);

        int Render(int offset)
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.WriteAllText(source, BuildHtml(entries, structure, options.PageNumberStart, offset, cancellationToken));
            generator.GeneratePdfFromMarkdown(source, output, pageSize, cancellationToken);
            using var document = new PdfDocument(new PdfReader(output));
            return document.GetNumberOfPages();
        }
    }

    internal static int Stabilize(int expectedPages, Func<int, int> render, CancellationToken cancellationToken)
    {
        for (var pass = 0; pass < MaximumNumberedPasses; pass++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var actual = render(expectedPages);
            cancellationToken.ThrowIfCancellationRequested();
            if (actual == expectedPages)
                return actual;

            expectedPages = actual;
        }

        throw new InvalidDataException("Composition table of contents pagination did not stabilize.");
    }

    internal static IReadOnlyList<TocEntry> CollectEntries(IReadOnlyList<CompositionOutline> parts,
        MarkdownStructureOptions structure, CancellationToken cancellationToken)
    {
        List<TocEntry> entries = [];
        foreach (var part in parts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Collect(part, 0);
        }

        return entries;

        void Collect(CompositionOutline node, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((depth == 0 || depth >= structure.TocMinimumHeadingLevel && depth <= structure.TocMaximumHeadingLevel) &&
                node.ContentPage is { } page && node.Destination is { } destination)
                entries.Add(new(node.Title, depth, page, destination));

            if (depth >= structure.TocMaximumHeadingLevel)
                return;

            foreach (var child in node.Children)
                Collect(child, depth + 1);
        }
    }

    internal static string BuildHtml(IReadOnlyList<TocEntry> entries, MarkdownStructureOptions structure,
        int pageNumberStart, int offset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var html = new StringBuilder("<div class=\"overlaypdf-composition-toc\">");
        html.Append("<div style=\"font-size:16pt;font-weight:bold;margin:0 0 8pt 0;\">");
        html.Append(Encode(structure.TocTitle));
        html.Append("</div><table style=\"width:100%;table-layout:fixed;font-size:10pt;\">");
        if (structure.TocPageNumbers)
            html.Append("<colgroup><col/><col style=\"width:72pt;\"/></colgroup>");
        html.Append("<tbody>");

        for (var index = 0; index < entries.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = entries[index];
            html.Append(CultureInfo.InvariantCulture,
                $"<tr><td style=\"border:none;padding:2pt 2pt 2pt {entry.Depth * 12}pt;\"><a href=\"{MarkerPrefix}{index}\">");
            html.Append(Encode(entry.Title));
            html.Append("</a></td>");
            if (structure.TocPageNumbers)
            {
                var pageNumber = (long)pageNumberStart + entry.ContentPage + offset - 1;
                html.Append(CultureInfo.InvariantCulture,
                    $"<td style=\"width:72pt;border:none;text-align:right;padding:2pt;white-space:nowrap;\">{pageNumber}</td>");
            }
            html.Append("</tr>");
        }

        html.Append("</tbody></table></div>");
        return html.ToString();
    }

    private static string Encode(string text) => WebUtility.HtmlEncode(text.Replace('\r', ' ').Replace('\n', ' '));

    internal static void ReplaceMarkerLinks(PdfDocument target, int tocPages, IReadOnlyList<TocEntry> entries,
        CancellationToken cancellationToken)
    {
        HashSet<int> seen = [];
        for (var page = 1; page <= tocPages; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var link in target.GetPage(page).GetAnnotations().OfType<PdfLinkAnnotation>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var action = link.GetAction();
                var uri = action?.GetAsString(PdfName.URI)?.ToUnicodeString();
                if (action is null || !PdfName.URI.Equals(action.GetAsName(PdfName.S)) ||
                    uri is null || !uri.StartsWith(MarkerPrefix, StringComparison.Ordinal) ||
                    !int.TryParse(uri.AsSpan(MarkerPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var index) ||
                    index < 0 || index >= entries.Count)
                    throw new InvalidDataException("Unexpected link in the generated composition table of contents.");

                link.SetAction(PdfAction.CreateGoTo(entries[index].Destination));
                seen.Add(index);
            }
        }

        if (seen.Count != entries.Count)
            throw new InvalidDataException("Not every composition table of contents entry has a rendered link.");
    }

    internal sealed record TocEntry(string Title, int Depth, int ContentPage, PdfDestination Destination);
}
