using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Colors;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Xobject;

namespace OverlayPDF.Markdown;

/// <summary>Replaces only explicitly registered layout placeholders with unsigned native signature fields.</summary>
internal static class DigitalSignatureFieldFinalizer
{
    internal static void Apply(PdfDocument document, IReadOnlyList<string> fieldNames, DigitalSignatureOptions options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (fieldNames.Count == 0)
            return;

        options.Validate();
        var form = PdfAcroForm.GetAcroForm(document, false)
            ?? throw new InvalidDataException("Digital signature placeholders were not rendered as AcroForm fields.");

        foreach (var name in fieldNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReplacePlaceholder(document, form, name, options);
        }

        // Advertise the presence of signature fields, not that any signature has been applied.
        form.SetSignatureFlag(PdfAcroForm.SIGNATURE_EXIST);
    }

    private static void ReplacePlaceholder(PdfDocument document, PdfAcroForm form, string name, DigitalSignatureOptions options)
    {
        // Never infer the type from a field name or convert unrelated HTML inputs.
        if (form.GetField(name) is not PdfTextFormField placeholder ||
            placeholder.GetParent() is not null ||
            !string.IsNullOrEmpty(placeholder.GetValueAsString()))
            throw new InvalidDataException($"Digital signature placeholder '{name}' is missing or is not an empty, flat text field.");

        var widgets = placeholder.GetWidgets();
        if (widgets.Count != 1)
            throw new InvalidDataException($"Digital signature placeholder '{name}' must have exactly one widget.");

        var original = widgets[0];
        var page = original.GetPage();
        var rectangle = original.GetRectangle()?.ToRectangle();
        if (page is null || rectangle is null || !FitsPage(rectangle, page.GetCropBox(), options.BorderWidthPoints))
            throw new InvalidDataException($"Digital signature placeholder '{name}' has an invalid page or widget rectangle.");

        if (!form.RemoveField(name))
            throw new InvalidDataException($"Unable to replace digital signature placeholder '{name}'.");

        // RemoveField handles merged field/widget dictionaries. Also handle separate widget dictionaries.
        if (page.GetAnnotations().Any(annotation => annotation.GetPdfObject().Equals(original.GetPdfObject())))
            page.RemoveAnnotation(original);

        var signature = new SignatureFormFieldBuilder(document, name)
            .SetWidgetRectangle(rectangle)
            .SetPage(page)
            .CreateSignature();
        form.AddField(signature, page, throwExceptionOnError: true);

        var signatureWidgets = signature.GetWidgets();
        if (signatureWidgets.Count != 1)
            throw new InvalidDataException($"Unable to create a single digital signature widget for '{name}'.");

        SetUnsignedAppearance(document, signatureWidgets[0], rectangle, options);
    }

    internal static bool FitsPage(Rectangle rectangle, Rectangle page, float borderWidth)
    {
        var width = rectangle.GetWidth();
        var height = rectangle.GetHeight();
        var x = rectangle.GetX();
        var y = rectangle.GetY();
        return float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(width) && float.IsFinite(height) &&
            width > 2 * borderWidth && height > 2 * borderWidth &&
            x >= page.GetLeft() - 0.1f && y >= page.GetBottom() - 0.1f &&
            rectangle.GetRight() <= page.GetRight() + 0.1f && rectangle.GetTop() <= page.GetTop() + 0.1f;
    }

    private static void SetUnsignedAppearance(PdfDocument document, PdfWidgetAnnotation widget, Rectangle rectangle,
        DigitalSignatureOptions options)
    {
        var width = rectangle.GetWidth();
        var height = rectangle.GetHeight();
        var border = options.BorderWidthPoints;
        var borderColor = WebColors.GetRGBColor(options.BorderColor);
        var appearance = new PdfFormXObject(new Rectangle(width, height));
        appearance.MakeIndirect(document);
        var canvas = new PdfCanvas(appearance, document);
        var characteristics = new PdfDictionary();
        if (options.BackgroundColor is { } background)
        {
            var color = WebColors.GetRGBColor(background);
            characteristics.Put(PdfName.BG, new PdfArray(color.GetColorValue()));
            canvas.SetFillColor(color).Rectangle(0, 0, width, height).Fill();
        }

        if (border > 0)
        {
            characteristics.Put(PdfName.BC, new PdfArray(borderColor.GetColorValue()));
            var inset = border / 2;
            canvas.SetStrokeColor(borderColor).SetLineWidth(border)
                .Rectangle(inset, inset, width - border, height - border).Stroke();
        }

        canvas.Release();
        var borderStyle = new PdfDictionary();
        borderStyle.Put(PdfName.S, PdfName.S);
        borderStyle.Put(PdfName.W, new PdfNumber(border));
        widget.SetBorderStyle(borderStyle);
        widget.SetAppearanceCharacteristics(characteristics);
        widget.SetNormalAppearance(appearance.GetPdfObject());
        widget.SetFlag(PdfAnnotation.PRINT);
    }
}
