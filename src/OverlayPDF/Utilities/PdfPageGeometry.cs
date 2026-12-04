using iText.Kernel.Pdf;

namespace OverlayPDF.Utilities;

internal readonly record struct PdfPageGeometry(float Left, float Bottom, float Width, float Height, int Rotation)
{
    internal float VisibleWidth => Rotation is 90 or 270 ? Height : Width;

    internal static PdfPageGeometry FromPage(PdfPage page)
    {
        var crop = page.GetCropBox();
        var result = new PdfPageGeometry(crop.GetLeft(), crop.GetBottom(), crop.GetWidth(), crop.GetHeight(), page.GetRotation());
        if (!float.IsFinite(result.Left) || !float.IsFinite(result.Bottom) ||
            !float.IsFinite(result.Width) || !float.IsFinite(result.Height) ||
            result.Width <= 0 || result.Height <= 0 || result.Rotation is not (0 or 90 or 180 or 270))
            throw new InvalidDataException("Unsupported PDF page geometry.");
        return result;
    }

    internal bool Matches(PdfPageGeometry other) =>
        Rotation == other.Rotation && Math.Abs(Width - other.Width) <= 1f && Math.Abs(Height - other.Height) <= 1f;
}
