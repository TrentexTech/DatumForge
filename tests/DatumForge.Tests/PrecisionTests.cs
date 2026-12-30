using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class PrecisionTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;

    private string Run(string command)
    {
        var result = _engine.Execute(command);
        Assert.True(result.Success, $"{command}: {result.Message}");
        return result.Message;
    }

    [Theory]
    [InlineData("PL 0.1,0.1 @10,0 @0,10 @-10,0 @0,-10", 4)]
    [InlineData("PL 0,0 @10<0 @10<120 @10<240", 3)]
    [InlineData("PL 1000000000,0 @10,0 @0,10 @-10,0 1000000000.0000001,0", 4)]
    public void RoundoffAtSeamAgreesAcrossInspectionGripsAndHatch(string command, int count)
    {
        Run(command);
        var outline = Drawing.Entities.Single();
        var stored = outline.Points.ToArray();
        Assert.NotEqual(stored[0], stored[^1]);
        Run("CHECK CLOSED LAST");
        Assert.False(_engine.Execute("CHECK CLOSED LAST TOL 0").Success);
        Assert.Contains("closed", Run("INSPECT LAST"));
        Run("MEASURE AREA LAST");
        Assert.Contains("0 found", Run("FIND OPEN_ENDPOINTS"));
        Assert.Equal(count, EntityGrip.Handles(outline).Count());
        Run("SELECT LAST");
        Run("HATCH");
        var loop = HatchGeometry.Contours(Drawing.Entities.Last()).Single();
        Assert.Equal(loop.Points[0], loop.Points[^1]);
        Assert.Equal(stored, outline.Points);
        Run("U");
        Assert.Equal(stored, Drawing.Entities.Single().Points);
    }

    [Theory]
    [InlineData("PL 0,0 1,0 1,1 0,0.000000001")]
    [InlineData("PL 1000000000,0 @0.001,0 @0,0.001 1000000000.0000001,0")]
    [InlineData("PL 1000000000,0 @10,0 @0,10 1000000000,0.00000001")]
    public void IntentionalOpenSeamSurvivesLooseInspection(string command)
    {
        Run(command);
        Run("CHECK CLOSED LAST TOL 0.001");
        Assert.False(_engine.Execute("CHECK CLOSED LAST").Success);
        Assert.False(_engine.Execute("MEASURE AREA LAST").Success);
        Run("SELECT LAST");
        Assert.False(_engine.Execute("HATCH").Success);
    }
}
