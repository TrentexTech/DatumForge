using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class PrecisionTests
{
    [Theory]
    [InlineData(DrawingUnits.Millimeters)]
    [InlineData(DrawingUnits.Centimeters)]
    [InlineData(DrawingUnits.Meters)]
    [InlineData(DrawingUnits.Inches)]
    [InlineData(DrawingUnits.Feet)]
    public void SamePhysicalGapsGiveSameResults(DrawingUnits units)
    {
        Drawing.Units = units;
        var scale = units.MillimetersPerUnit();
        string U(double mm) => FormattableString.Invariant($"{mm / scale:R}");
        Run($"LINE 0,0 {U(10)},0");
        Run($"LINE 0,0 {U(10 + 5e-9)},0");
        Run($"LINE 0,0 {U(10 + 2e-8)},0");
        Run("CHECK EQUAL_LENGTH #1 #2");
        Assert.False(_engine.Execute("CHECK EQUAL_LENGTH #1 #3").Success);
        Assert.Contains("1 found", Run("FIND DUPLICATES"));
        Assert.False(_engine.Execute("CHECK EQUAL_LENGTH #1 #2 TOL 0").Success);
        Run($"LINE {U(10 + 2e-8)},0 {U(20)},0");
        Assert.False(_engine.Execute("JOIN #1 #4").Success);
        Run("JOIN #3 #4");
        Run($"LINE {U(10 + 5e-9)},0 {U(20)},0");
        Run("JOIN #1 #4");
    }

    [Fact]
    public void SmallEditsInMetersHonorMillimeterToleranceAcrossTools()
    {
        Drawing.Units = DrawingUnits.Meters;
        Run("LINE 0,0 1,0");
        Run("LINE 1.000000005,-1 1.000000005,1");
        Run("SELECT #1");
        Run("EXTEND END TO #2");
        Assert.Equal(1.000000005, Drawing.Entities[0].Points[^1].X);
        Run("SELECT #1");
        Run("SPLIT 5e-9,0");
        Assert.Equal(5e-9, Drawing.Entities[0].Points[^1].X, 15);
        Run("RECT 0,0 1,1");
        Run("CHAMFER #4 5e-9 0,0");
        Assert.Equal(6, Drawing.Entities.Last().Points.Count);
    }

    [Fact]
    public void FarOriginLengthComparisonAccountsForResolutionOnlyAlongTheMeasuredAxis()
    {
        Run("LINE 0,0 0.001,0");
        Run("LINE 1000000000,0 1000000000.001,0");
        Run("CHECK EQUAL_LENGTH #1 #2");
        Assert.False(_engine.Execute("CHECK EQUAL_LENGTH #1 #2 TOL 1e-8").Success);
        Run("LINE 0,1000000000 0.00100005,1000000000");
        Assert.False(_engine.Execute("CHECK EQUAL_LENGTH #1 #3").Success);
        Assert.False(_engine.Execute("CHECK EQUAL_LENGTH #1 #2 #3").Success);
        Run("LINE 1000000000,0 1000000000.001001,0");
        Assert.False(_engine.Execute("CHECK EQUAL_LENGTH #1 #4").Success);
    }
}
