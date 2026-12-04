namespace OverlayPDF.Domain;

/// <summary>Immutable page crop geometry and rotation, expressed in PDF points and degrees.</summary>
public sealed record PageGeometry
{
    private PageGeometry(float left, float bottom, float width, float height, int rotation)
    {
        Left = left;
        Bottom = bottom;
        Width = width;
        Height = height;
        Rotation = rotation;
    }

    /// <summary>Horizontal crop origin.</summary>
    public float Left { get; }

    /// <summary>Vertical crop origin.</summary>
    public float Bottom { get; }

    /// <summary>Unrotated crop width.</summary>
    public float Width { get; }

    /// <summary>Unrotated crop height.</summary>
    public float Height { get; }

    /// <summary>Clockwise rotation in degrees.</summary>
    public int Rotation { get; }

    /// <summary>The visible width after rotation.</summary>
    public float VisibleWidth => Rotation is 90 or 270 ? Height : Width;

    /// <summary>Creates finite, positive geometry with a supported orthogonal rotation.</summary>
    public static PageGeometry Create(float left, float bottom, float width, float height, int rotation)
    {
        if (!float.IsFinite(left) || !float.IsFinite(bottom) ||
            !float.IsFinite(width) || !float.IsFinite(height) ||
            width <= 0 || height <= 0 || rotation is not (0 or 90 or 180 or 270))
            throw new InvalidDataException("Unsupported PDF page geometry.");

        return new(left, bottom, width, height, rotation);
    }

    /// <summary>Determines whether rotation and crop dimensions match within one point.</summary>
    public bool Matches(PageGeometry other) =>
        Rotation == other.Rotation && Math.Abs(Width - other.Width) <= 1f && Math.Abs(Height - other.Height) <= 1f;
}
