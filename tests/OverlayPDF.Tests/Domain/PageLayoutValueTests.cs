using OverlayPDF.Domain;

namespace OverlayPDF.Tests.Domain;

[TestClass]
public sealed class PageLayoutValueTests
{
    [TestMethod]
    [DataRow(0, 595f)]
    [DataRow(90, 842f)]
    [DataRow(180, 595f)]
    [DataRow(270, 842f)]
    public void Geometry_SupportedRotation_ProvidesVisibleWidth(int rotation, float visibleWidth)
    {
        var geometry = PageGeometry.Create(-5, 10, 595, 842, rotation);

        Assert.AreEqual(-5f, geometry.Left);
        Assert.AreEqual(10f, geometry.Bottom);
        Assert.AreEqual(595f, geometry.Width);
        Assert.AreEqual(842f, geometry.Height);
        Assert.AreEqual(rotation, geometry.Rotation);
        Assert.AreEqual(visibleWidth, geometry.VisibleWidth);
    }

    [TestMethod]
    [DataRow(float.NaN, 0f, 595f, 842f, 0)]
    [DataRow(0f, float.PositiveInfinity, 595f, 842f, 0)]
    [DataRow(0f, 0f, float.NaN, 842f, 0)]
    [DataRow(0f, 0f, 595f, float.PositiveInfinity, 0)]
    [DataRow(0f, 0f, 0f, 842f, 0)]
    [DataRow(0f, 0f, 595f, 0f, 0)]
    [DataRow(0f, 0f, 595f, 842f, 45)]
    public void Geometry_InvalidValues_AreRejected(float left, float bottom, float width, float height, int rotation)
    {
        Assert.ThrowsExactly<InvalidDataException>(() => PageGeometry.Create(left, bottom, width, height, rotation));
    }

    [TestMethod]
    public void Geometry_Matches_RequiresDimensionsAndRotationWithinTolerance()
    {
        var original = PageGeometry.Create(0, 0, 595, 842, 0);

        Assert.IsTrue(original.Matches(PageGeometry.Create(10, -5, 596, 841, 0)));
        Assert.IsFalse(original.Matches(PageGeometry.Create(0, 0, 597, 842, 0)));
        Assert.IsFalse(original.Matches(PageGeometry.Create(0, 0, 595, 844, 0)));
        Assert.IsFalse(original.Matches(PageGeometry.Create(0, 0, 595, 842, 90)));
    }

    [TestMethod]
    public void Margins_ValidValues_PreserveAllSixDimensions()
    {
        var margins = PageMargins.Create(10, 20, 30, 40, 50, 60);

        Assert.AreEqual(10f, margins.FirstTop);
        Assert.AreEqual(20f, margins.FirstBottom);
        Assert.AreEqual(30f, margins.ContinuationTop);
        Assert.AreEqual(40f, margins.ContinuationBottom);
        Assert.AreEqual(50f, margins.Left);
        Assert.AreEqual(60f, margins.Right);
        margins.ValidateForPage(595, 842);
    }
}
