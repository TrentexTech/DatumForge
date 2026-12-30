using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;

namespace DatumForge.Tests;

public sealed partial class PrecisionTests
{
    [Theory]
    [InlineData(1e-120)]
    [InlineData(4e-7)]
    [InlineData(1)]
    [InlineData(1e120)]
    public void ArcValidityAndEndpointChoiceAreIndependentOfDrawingScale(double r)
    {
        Assert.True(ArcGeometry.TryCreate(new(-r, 0), new(0, r), new(r, 0), out var arc));
        Assert.Equal(1, arc.Radius / r, 12);
        Assert.Equal(-Math.PI, arc.SweepAngle, 12);
        Assert.Equal(arc.End, ArcGeometry.NearestPoint(arc, new(r, -r)));
        Assert.False(ArcGeometry.TryCreate(new(-r, 0), new(0, r * 1e-14), new(r, 0), out _));
    }

    [Theory]
    [InlineData("0,0.0000001")]
    [InlineData("0,-0.0000001")]
    [InlineData("0,0.0001")]
    public void ShallowSvgArcsRetainRadiusAndTraversalAcrossRepeatedExports(string through)
    {
        Run($"ARC -5,0 5,0 {through}");
        var drawing = Drawing;
        var source = drawing.Entities.Single();
        for (var i = 0; i < 10; i++)
        {
            var result = SvgDrawingImporter.Parse(SvgDrawingExporter.Create(drawing).ToString());
            Assert.Empty(result.Warnings);
            drawing = result.Drawing;
            var arc = Assert.Single(drawing.Entities);
            Assert.Equal(EntityKind.Arc, arc.Kind);
            Assert.Equal(1, arc.Radius / source.Radius, 12);
            Assert.Equal(1, arc.Points[1].Y / source.Points[1].Y, 12);
        }
    }

    [Fact]
    public void TinyClosedBoundariesHatchButCollinearOnesDoNot()
    {
        Drawing.Units = DrawingUnits.Meters;
        Run("RECT 0,0 0.0000004,0.0000004");
        Run("SELECT LAST");
        Run("HATCH 1 45 Solid");
        Run("PL 0,0 1,1 2,2 CLOSE");
        Run("SELECT LAST");
        Assert.False(_engine.Execute("HATCH 1 45 Solid").Success);
    }
}
