using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class PrecisionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1000000000)]
    public void FullCardinalTurnsReturnExactlyAndUndoRestoresThePreviousStep(int origin)
    {
        Run($"LINE {origin},0 @100,0");
        var line = Drawing.Entities.Single();
        var original = line.Points.ToArray();
        for (var i = 0; i < 4; i++)
        {
            Run("SELECT ALL");
            Run("ROTATE 90");
        }
        Assert.Equal(original, line.Points);
        Run("U");
        Assert.Equal(new CadPoint(origin + 50, 50), line.Points[0]);
        Run("REDO");
        Assert.Equal(original, line.Points);
    }

    [Theory]
    [InlineData(0, 2e-12)]
    [InlineData(1000000000, 5e-6)]
    public void RepeatedOneDegreeTurnsKeepEndpointDriftBounded(int origin, double limit)
    {
        Run($"LINE {origin},0 @100,0");
        var line = Drawing.Entities.Single();
        var original = line.Points.ToArray();
        for (var i = 0; i < 360; i++)
        {
            Run("SELECT ALL");
            Run("ROTATE 1");
        }
        foreach (var (before, after) in original.Zip(line.Points))
            Assert.InRange(EntityGeometry.Distance(before, after), 0, limit);
    }

    [Fact]
    public void StableDistanceDoesNotBypassConstructionRangeLimits()
    {
        Assert.Equal(1e308, EntityGeometry.Distance(default, new(1e308, 0)));
        Assert.False(_engine.Execute("LINE 0,0 1e308,0").Success);
        Assert.False(_engine.Execute("CIRCLE 0,0 1e308,0").Success);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void PrecisionLossCannotCollapseAnEdgeOrPartiallyCommitASelection()
    {
        Run("LINE 0,0 100,0");
        Run("LINE 0,1 0.001,1");
        Run("SELECT ALL");
        Assert.False(_engine.Execute("MOVE @1e16,0").Success);
        Assert.Equal(default, Drawing.Entities[0].Points[0]);
        Assert.Equal(.001, Drawing.Entities[1].Points[1].X);
        Run("U");
        Assert.Single(Drawing.Entities);
    }

    [Fact]
    public void TypedTransformsKeepSmallChangesAtLargeWorldCoordinates()
    {
        Run("LINE 999000000,1000000000 1001000000,1000000000");
        Run("SELECT ALL");
        Run("SCALE 1.00000001");
        var line = Drawing.Entities.Single();
        Assert.Equal(1001000000.01, line.Points[1].X);
        Run("SELECT ALL");
        Run("ROTATE 0.000001");
        Assert.InRange(line.Points[1].Y - 1e9, .0174532, .0174534);
    }
}
