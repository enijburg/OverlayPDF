using iText.Forms;
using iText.Kernel.Pdf;
using iText.Signatures;

namespace OverlayPDF.Composition;

/// <summary>Protects independent form-field identities and rejects unsupported signing/form semantics.</summary>
internal static class CompositionFormFields
{
    internal static void ValidateAndNamespace(PdfDocument source, int partNumber, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.GetReader().IsEncrypted())
            throw new InvalidDataException("Encrypted input PDFs are not supported in composition.");
        if (new SignatureUtil(source).GetSignatureNames().Count > 0 ||
            source.GetCatalog().GetPdfObject().GetAsDictionary(PdfName.Perms)?.ContainsKey(PdfName.DocMDP) == true)
            throw new InvalidDataException("Signed or certified PDFs cannot be composed without invalidating their signatures.");

        var form = PdfAcroForm.GetAcroForm(source, false);
        if (form is null)
            return;

        if (form.HasXfaForm() || form.GetPdfObject().GetAsArray(PdfName.CO) is { } calculationOrder && calculationOrder.Size() > 0)
            throw new InvalidDataException("XFA and calculation-order forms are not supported in composition.");

        foreach (var field in form.GetAllFormFieldsAndAnnotations())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dictionary = field.GetPdfObject();
            if (dictionary.ContainsKey(PdfName.A) || dictionary.ContainsKey(PdfName.AA) || dictionary.ContainsKey(PdfName.Lock))
                throw new InvalidDataException("Form actions and signature field locks are not supported in composition.");
        }

        foreach (var field in form.GetAllFormFields().Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (PdfName.Sig.Equals(field.GetFormType()) && field.GetValue() is not (null or PdfNull))
                throw new InvalidDataException("Signed or populated signature fields cannot be composed.");
        }

        var prefix = CompositionNavigation.Prefix(partNumber);
        // Longest names first: a pre-existing name such as part1_Name must be moved
        // before Name is renamed into that location.
        string[] rootNames = [.. form.GetRootFormFields().Keys.OrderByDescending(name => name.Length)];
        foreach (var name in rootNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(name) || name.Contains('.'))
                throw new InvalidDataException("Composition requires valid, named AcroForm root fields.");

            form.RenameField(name, prefix + name);
        }
    }

    internal static void VerifyCopiedFields(PdfDocument source, PdfDocument target, int offset,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sourceForm = PdfAcroForm.GetAcroForm(source, false);
        if (sourceForm is null)
            return;

        var targetForm = PdfAcroForm.GetAcroForm(target, false)
            ?? throw new InvalidDataException("Composition lost the source AcroForm.");
        var targetFields = targetForm.GetAllFormFields();
        foreach (var entry in sourceForm.GetAllFormFields())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!targetFields.TryGetValue(entry.Key, out var field) ||
                !Equals(entry.Value.GetFormType(), field.GetFormType()) ||
                !string.Equals(entry.Value.GetValueAsString(), field.GetValueAsString(), StringComparison.Ordinal))
                throw new InvalidDataException($"Composition did not preserve form field '{entry.Key}'.");

            var expected = entry.Value.GetWidgets();
            var actual = field.GetWidgets();
            if (expected.Count != actual.Count)
                throw new InvalidDataException($"Composition changed the widget count of field '{entry.Key}'.");

            int[] expectedPages = [.. expected.Select(widget => source.GetPageNumber(widget.GetPage()) + offset).Order()];
            int[] actualPages = [.. actual.Select(widget => target.GetPageNumber(widget.GetPage())).Order()];
            if (!expectedPages.AsSpan().SequenceEqual(actualPages))
                throw new InvalidDataException($"Composition changed the widget pages of field '{entry.Key}'.");

            if (PdfName.Sig.Equals(field.GetFormType()))
                targetForm.SetSignatureFlag(PdfAcroForm.SIGNATURE_EXIST);
        }
    }
}
