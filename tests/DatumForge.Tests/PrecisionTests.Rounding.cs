using DatumForge.App.Controls;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class PrecisionTests
{
    [Theory]
    [InlineData(1.0625, "1.062")]
    [InlineData(1.1875, "1.188")]
    [InlineData(1.2345, "1.234")]
    [InlineData(1.2345000000000002, "1.235")]
    public void ReadoutsAgreeAtAndAroundMidpoints(double value, string expected)
    {
        var dim = new CadDimension(default, default, default, value);
        Assert.Equal(expected + " mm", DimensionGeometry.Label(dim, DrawingUnits.Millimeters));
        Assert.Equal(expected + " mm", DimensionGeometry.Label(dim, DrawingUnits.Millimeters, new(Precision: 3)));
        Assert.Equal($"X: {expected}   Y: -{expected}", ViewportCoordinateDisplay.Format(new(value, -value)));
        Assert.Equal(value, dim.Length);
    }

    [Fact]
    public void CalculatorAndSnappingUseEvenStepsOnBothSides()
    {
        Assert.Equal("2", Run("CALC ROUND(2.5)"));
        Assert.Equal("-4", Run("CALC ROUND(-3.5)"));
        Assert.Equal(new CadPoint(2, -4), TrackingConstraints.ApplyGrid(new(2.5, -3.5), 1));
        Assert.Equal(new CadPoint(.2, -.2), TrackingConstraints.ApplyGrid(new(.15, -.25), .1));
        Assert.Equal(0, TrackingConstraints.ApplyPolar(default, new(1, 1), 90).Y);
        Assert.Equal(0, TrackingConstraints.ApplyPolar(default, new(1, -1), 90).Y);
        Assert.Equal(0, TrackingConstraints.ApplyPolar(default, new(1, 1.00001), 90).X);
        Assert.Equal("2.68 mm", DimensionGeometry.Label(new(default, default, default, 2.675),
            DrawingUnits.Millimeters, new(Precision: 2)));
    }
}
