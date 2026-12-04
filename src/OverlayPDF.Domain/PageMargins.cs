namespace OverlayPDF.Domain;

/// <summary>Immutable, validated first-page, continuation and horizontal margins in PDF points.</summary>
public sealed record PageMargins
{
    private PageMargins(float firstTop, float firstBottom, float continuationTop, float continuationBottom, float left, float right)
    {
        FirstTop = firstTop;
        FirstBottom = firstBottom;
        ContinuationTop = continuationTop;
        ContinuationBottom = continuationBottom;
        Left = left;
        Right = right;
    }

    /// <summary>First-page top margin in points.</summary>
    public float FirstTop { get; }

    /// <summary>First-page bottom margin in points.</summary>
    public float FirstBottom { get; }

    /// <summary>Continuation-page top margin in points.</summary>
    public float ContinuationTop { get; }

    /// <summary>Continuation-page bottom margin in points.</summary>
    public float ContinuationBottom { get; }

    /// <summary>Left margin in points.</summary>
    public float Left { get; }

    /// <summary>Right margin in points.</summary>
    public float Right { get; }

    /// <summary>Creates margins, rejecting negative or nonfinite values.</summary>
    public static PageMargins Create(float firstTop, float firstBottom, float continuationTop, float continuationBottom, float left, float right)
    {
        float[] margins = [firstTop, firstBottom, continuationTop, continuationBottom, left, right];
        if (margins.Any(margin => !float.IsFinite(margin) || margin < 0))
            throw new InvalidOperationException("Page margins must be finite and non-negative.");

        return new(firstTop, firstBottom, continuationTop, continuationBottom, left, right);
    }

    /// <summary>Rejects page dimensions that leave no usable content area.</summary>
    public void ValidateForPage(float width, float height)
    {
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0 || height <= 0 ||
            Left + Right >= width || FirstTop + FirstBottom >= height || ContinuationTop + ContinuationBottom >= height)
            throw new InvalidOperationException("Page margins leave no usable content area.");
    }
}
