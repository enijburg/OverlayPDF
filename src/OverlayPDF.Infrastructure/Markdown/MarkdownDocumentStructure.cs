using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace OverlayPDF.Markdown;

/// <summary>Applies opt-in document structure using the already parsed Markdown tree and heading IDs.</summary>
internal static class MarkdownDocumentStructure
{
    internal static MarkdownTableOfContents? Apply(MarkdownDocument document,
        IReadOnlyList<(int Level, string Text, string Id)> headings,
        MarkdownStructureOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!options.GenerateTableOfContents && !options.EnableCrossReferences)
            return null;

        var byId = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (_, title, id) in headings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!byId.TryAdd(id, title))
                throw new InvalidDataException($"Ambiguous heading ID '{id}'.");
        }

        if (options.EnableCrossReferences)
            ResolveCrossReferences(document, byId, cancellationToken);

        if (!options.GenerateTableOfContents)
            return null;

        var insertionIndex = GetInsertionIndex(document, options.TocPlacement, cancellationToken);
        var entries = headings.Where(heading => heading.Level >= options.TocMinimumHeadingLevel &&
            heading.Level <= options.TocMaximumHeadingLevel).ToArray();

        // Placeholder placement consumes the directive even if no headings qualify.
        if (options.TocPlacement == TableOfContentsPlacement.Placeholder)
            document.RemoveAt(insertionIndex);
        if (entries.Length == 0)
            return null;

        MarkdownTableOfContents toc = new(entries, options);
        toc.Update(null, cancellationToken);
        document.Insert(insertionIndex, toc.Block);
        return toc;
    }

    private static void ResolveCrossReferences(MarkdownDocument document, IReadOnlyDictionary<string, string> headings,
        CancellationToken cancellationToken)
    {
        foreach (var block in document.Descendants<LeafBlock>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (block.Inline is not { } inline)
                continue;

            foreach (var link in inline.Descendants<LinkInline>().ToArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (link.IsImage || link.IsAutoLink || link.Url is not { } url ||
                    !url.StartsWith("xref:", StringComparison.Ordinal))
                    continue;

                // Heading titles must already be final before cross-references are resolved.
                // Disallow references within headings instead of recursively expanding titles.
                if (block is HeadingBlock)
                    throw new InvalidDataException("Cross-references are not supported inside headings.");

                var id = url["xref:".Length..];
                if (!headings.TryGetValue(id, out var title))
                    throw new InvalidDataException($"Unknown cross-reference heading ID '{id}'.");

                link.Url = "#" + id;
                link.GetDynamicUrl = null;
                link.Clear();
                link.AppendChild(new LiteralInline(title));
            }
        }
    }

    private static int GetInsertionIndex(MarkdownDocument document, TableOfContentsPlacement placement,
        CancellationToken cancellationToken)
    {
        if (placement == TableOfContentsPlacement.Beginning)
            return 0;

        if (placement == TableOfContentsPlacement.AfterFirstHeading)
        {
            for (var index = 0; index < document.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (document[index] is HeadingBlock)
                    return index + 1;
            }

            return 0;
        }

        var markerIndex = -1;
        for (var index = 0; index < document.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (document[index] is not FencedCodeBlock fence ||
                !string.Equals(fence.Info, "toc", StringComparison.OrdinalIgnoreCase) ||
                fence.ClosingFencedCharCount < fence.OpeningFencedCharCount ||
                !string.IsNullOrWhiteSpace(fence.Arguments) ||
                !string.IsNullOrWhiteSpace(fence.Lines.ToString()))
                continue;

            if (markerIndex >= 0)
                throw new InvalidDataException("Multiple table of contents placeholders were found.");
            markerIndex = index;
        }

        if (markerIndex < 0)
            throw new InvalidDataException("Table of contents placeholder placement requires one complete, empty top-level toc fence.");

        return markerIndex;
    }
}
