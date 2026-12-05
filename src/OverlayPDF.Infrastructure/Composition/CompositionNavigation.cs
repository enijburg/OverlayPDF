using System.Globalization;
using iText.IO.Font;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Action;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Navigation;

namespace OverlayPDF.Composition;

/// <summary>Remaps source-local navigation without merging identically named destinations.</summary>
internal static class CompositionNavigation
{
    internal static void NormalizeLocalLinks(PdfDocument source, CancellationToken cancellationToken)
    {
        for (var pageNumber = 1; pageNumber <= source.GetNumberOfPages(); pageNumber++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var link in source.GetPage(pageNumber).GetAnnotations().OfType<PdfLinkAnnotation>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var dictionary = link.GetPdfObject();
                var action = link.GetAction();
                var destination = LocalDestination(link);
                if (destination is null)
                    continue;

                var resolved = Resolve(source, destination);
                var explicitDestination = Remap(resolved.Array, source.GetPage(resolved.Page));
                if (action is not null && PdfName.GoTo.Equals(action.GetAsName(PdfName.S)))
                {
                    action.Put(PdfName.D, explicitDestination);
                    action.SetModified();
                    dictionary.SetModified();
                }
                else
                {
                    dictionary.Put(PdfName.Dest, explicitDestination);
                    dictionary.SetModified();
                }
            }
        }
    }

    private static PdfObject? LocalDestination(PdfLinkAnnotation link)
    {
        var direct = link.GetPdfObject().Get(PdfName.Dest);
        var action = link.GetAction();
        if (action is not null && action.ContainsKey(PdfName.Next))
            throw new InvalidDataException("Chained PDF link actions are not supported in composition.");

        if (direct is not null && action is not null)
            throw new InvalidDataException("A PDF link has both a destination and an action.");
        if (action is not null && PdfName.GoTo.Equals(action.GetAsName(PdfName.S)))
        {
            if (action.ContainsKey(PdfName.SD))
                throw new InvalidDataException("Structure destinations are not supported in composition.");
            return action.Get(PdfName.D) ?? throw new InvalidDataException("A PDF GoTo link has no destination.");
        }

        return direct;
    }

    internal static (int Page, PdfArray Array) Resolve(PdfDocument source, PdfObject destination)
    {
        if (destination is PdfString text)
            destination = source.GetCatalog().GetNameTree(PdfName.Dests).GetEntry(text)
                ?? throw new InvalidDataException($"Unresolved PDF destination '{text.ToUnicodeString()}'.");
        else if (destination is PdfName name)
            destination = source.GetCatalog().GetNameTree(PdfName.Dests).GetEntry(name.GetValue())
                ?? throw new InvalidDataException($"Unresolved PDF destination '{name.GetValue()}'.");

        if (destination is PdfDictionary dictionary)
            destination = dictionary.Get(PdfName.D) ?? throw new InvalidDataException("Invalid PDF destination dictionary.");

        if (destination is not PdfArray array || array.Size() < 2 || array.Get(1) is not PdfName)
            throw new InvalidDataException("A local PDF destination must contain a page and a view.");

        var pageNumber = array.Get(0) switch
        {
            PdfDictionary page => source.GetPageNumber(page),
            PdfNumber index when index.IntValue() >= 0 && index.IntValue() < source.GetNumberOfPages() => index.IntValue() + 1,
            _ => 0
        };
        if (pageNumber < 1 || pageNumber > source.GetNumberOfPages())
            throw new InvalidDataException("A local PDF destination points outside its source document.");

        return (pageNumber, array);
    }

    internal static PdfArray Remap(PdfArray source, PdfPage page)
    {
        PdfArray destination = new();
        destination.Add(page.GetPdfObject());
        for (var index = 1; index < source.Size(); index++)
        {
            destination.Add(source.Get(index) switch
            {
                PdfName name => new PdfName(name.GetValue()),
                PdfNumber number => new PdfNumber(number.GetValue()),
                PdfNull => PdfNull.PDF_NULL,
                _ => throw new InvalidDataException("Unsupported local PDF destination parameter.")
            });
        }

        return destination;
    }

    internal static void VerifyCopiedLinks(PdfDocument source, PdfDocument target, int offset,
        CancellationToken cancellationToken)
    {
        for (var page = 1; page <= source.GetNumberOfPages(); page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var expected = ReadLinkPages(source, page, cancellationToken);
            var actual = ReadLinkPages(target, offset + page, cancellationToken);
            if (!expected.Select(number => number + offset).SequenceEqual(actual))
                throw new InvalidDataException($"Composition did not preserve the local links on source page {page}.");
        }
    }

    private static int[] ReadLinkPages(PdfDocument document, int page, CancellationToken cancellationToken)
    {
        List<int> pages = [];
        foreach (var link in document.GetPage(page).GetAnnotations().OfType<PdfLinkAnnotation>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (LocalDestination(link) is { } destination)
                pages.Add(Resolve(document, destination).Page);
        }

        pages.Sort();
        return [.. pages];
    }

    internal static string Prefix(int partNumber) =>
        "part" + partNumber.ToString(CultureInfo.InvariantCulture) + "_";

    internal static void CopyNamedDestinations(PdfDocument source, PdfDocument target, int partNumber, int offset,
        CancellationToken cancellationToken)
    {
        var names = source.GetCatalog().GetNameTree(PdfName.Dests).GetNames();
        foreach (var entry in names)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resolved = Resolve(source, entry.Value);
            var key = new PdfString(Prefix(partNumber) + entry.Key.ToUnicodeString(), PdfEncodings.UNICODE_BIG);
            target.AddNamedDestination(key, Remap(resolved.Array, target.GetPage(offset + resolved.Page)));
        }
    }

    internal static CompositionOutline ReadPartOutline(PdfDocument source, PdfDocument target, string title,
        int offset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var children = source.GetOutlines(false)?.GetAllChildren();
        IReadOnlyList<CompositionOutline> outlines = children is null
            ? []
            : ReadOutlines(source, target, children, offset, cancellationToken);
        return new(title, offset + 1, PdfExplicitDestination.CreateFit(target.GetPage(offset + 1)), null, outlines);
    }

    private static IReadOnlyList<CompositionOutline> ReadOutlines(PdfDocument source, PdfDocument target,
        IList<PdfOutline> outlines, int offset, CancellationToken cancellationToken)
    {
        List<CompositionOutline> result = [];
        foreach (var outline in outlines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = outline.GetContent();
            var action = content.GetAsDictionary(PdfName.A);
            var destination = content.Get(PdfName.Dest);
            string? uri = null;
            if (action is not null)
            {
                if (destination is not null || action.ContainsKey(PdfName.Next) || action.ContainsKey(PdfName.SD))
                    throw new InvalidDataException("Ambiguous or chained PDF outline destinations are not supported in composition.");

                if (PdfName.GoTo.Equals(action.GetAsName(PdfName.S)))
                    destination = action.Get(PdfName.D) ?? throw new InvalidDataException("A PDF outline has no GoTo destination.");
                else if (PdfName.URI.Equals(action.GetAsName(PdfName.S)))
                    uri = action.GetAsString(PdfName.URI)?.ToUnicodeString()
                        ?? throw new InvalidDataException("A PDF outline URI is missing.");
                else
                    throw new InvalidDataException("Only local and URI outline actions are supported in composition.");
            }

            var children = ReadOutlines(source, target, outline.GetAllChildren(), offset, cancellationToken);
            if (destination is not null)
            {
                var resolved = Resolve(source, destination);
                var page = offset + resolved.Page;
                result.Add(new(outline.GetTitle(), page,
                    PdfDestination.MakeDestination(Remap(resolved.Array, target.GetPage(page))),
                    null, children, outline.IsOpen()));
            }
            else
                result.Add(new(outline.GetTitle(), null, null, uri, children, outline.IsOpen()));
        }

        return result;
    }

    internal static void AddOutlines(PdfDocument target, IReadOnlyList<CompositionOutline> outlines,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        target.InitializeOutlines();
        AddChildren(target.GetOutlines(false), outlines, cancellationToken);
    }

    private static void AddChildren(PdfOutline parent, IReadOnlyList<CompositionOutline> outlines,
        CancellationToken cancellationToken)
    {
        foreach (var outline in outlines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var child = parent.AddOutline(outline.Title);
            if (outline.Destination is { } destination)
                child.AddDestination(destination);
            else if (outline.ExternalUri is { } uri)
                child.AddAction(PdfAction.CreateURI(uri));

            AddChildren(child, outline.Children, cancellationToken);
            child.SetOpen(outline.Open);
        }
    }
}
