using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;

namespace DatumForge.Tests;

public sealed class SpurGearTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;

    [Theory]
    [InlineData(6, 10)]
    [InlineData(24, 20)]
    [InlineData(60, 25)]
    [InlineData(256, 30)]
    public void ClosedProfileHasTheSpecifiedPitchThicknessAndInvoluteFlanks(int teeth, int pressure)
    {
        var result = _engine.Execute($"DRAFT GEAR {teeth} 2 {pressure}");
        Assert.True(result.Success, result.Message);
        var profile = Assert.Single(Drawing.Entities);
        Assert.Equal(EntityKind.Polyline, profile.Kind);
        Assert.Null(EntityGeometry.ValidationProblem(profile));
        var points = profile.Points;
        Assert.Equal(points[0], points[^1]);
        var alpha = double.DegreesToRadians(pressure);
        var baseRadius = teeth * Math.Cos(alpha);
        var step = Math.Tau / teeth;
        int pitchPoints = 0, flankPoints = 0, tips = 0;
        double travel = 0;
        for (var i = 0; i < points.Count - 1; i++)
        {
            var p = points[i];
            var q = points[i + 1];
            var radius = double.Hypot(p.X, p.Y);
            Assert.InRange(radius, teeth - 2.5 - 1e-10, teeth + 2 + 1e-10);
            var turn = Math.Atan2(p.X * q.Y - p.Y * q.X, p.X * q.X + p.Y * q.Y);
            Assert.InRange(turn, -1e-12, step);
            travel += turn;
            var offset = Math.Abs(Math.IEEERemainder(Math.Atan2(p.Y, p.X), step));
            if (Math.Abs(radius - teeth) < 1e-10)
            {
                Assert.Equal(step / 4, offset, 10);
                pitchPoints++;
            }
            if (Math.Abs(radius - teeth - 2) < 1e-10 && offset < 1e-10) tips++;
            if (radius <= Math.Max(baseRadius, teeth - 2.5) + 1e-10 || radius >= teeth + 2 - 1e-10) continue;
            var atRadius = Math.Acos(baseRadius / radius);
            Assert.Equal(step / 4 + Math.Tan(alpha) - alpha - Math.Tan(atRadius) + atRadius, offset, 10);
            flankPoints++;
        }
        Assert.Equal(Math.Tau, travel, 9);
        Assert.Equal(2 * teeth, pitchPoints);
        Assert.Equal(teeth, tips);
        Assert.True(flankPoints > pitchPoints);
        Assert.Equal(teeth - 2.5, points.Min(p => double.Hypot(p.X, p.Y)), 10);
    }

    [Fact]
    public void RotatedOutlineAndBoreShareCenterLayerAndUndoStep()
    {
        var layer = new DrawingLayer { Name = "Gears" };
        Drawing.Layers.Add(layer);
        Drawing.ActiveLayerId = layer.Id;
        var result = _engine.Execute("DRAFT GEAR 24 2 20 10 40 -8 3");
        Assert.True(result.Success, result.Message);
        Assert.Contains("Pitch Ø48", result.Message);
        Assert.DoesNotContain("undercut", result.Message);
        Assert.Equal(2, Drawing.Entities.Count);
        Assert.All(Drawing.Entities, e => Assert.Equal(layer.Id, e.LayerId));
        Assert.True(_engine.Selection.SetEquals(Drawing.Entities.Select(e => e.Id)));
        var hole = Drawing.Entities[1];
        Assert.Equal(EntityKind.Circle, hole.Kind);
        Assert.Equal(new CadPoint(40, -8), hole.Points[0]);
        Assert.Equal(5, hole.Radius);
        var profile = Drawing.Entities[0];
        var angle = double.DegreesToRadians(3);
        Assert.Contains(profile.Points, p => EntityGeometry.Distance(p, new(40 + 26 * Math.Cos(angle), -8 + 26 * Math.Sin(angle))) < 1e-10);
        Assert.True(_engine.Execute("UNDO").Success);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
        Assert.True(_engine.Execute("REDO").Success);
        Assert.Equal([profile.Id, hole.Id], Drawing.Entities.Select(e => e.Id));

        var restored = SvgDrawingImporter.Parse(SvgDrawingExporter.Create(Drawing).ToString()).Drawing;
        Assert.Equal(profile.Points, restored.Entities[0].Points);
        Assert.Equal(hole.Radius, restored.Entities[1].Radius);
    }

    [Fact]
    public void DefaultGearHasNoBoreAndWarnsForLowToothCounts()
    {
        var result = _engine.Execute("DRAFT GEAR 12 1");
        Assert.True(result.Success, result.Message);
        Assert.Contains("undercut", result.Message);
        var points = Assert.Single(Drawing.Entities).Points;
        Assert.Contains(new CadPoint(7, 0), points);
        Assert.True(_engine.Execute("DRAFT GEAR 12 1 20 0 0 0 0").Success);
        Assert.Equal(points, Drawing.Entities[1].Points);
    }

    [Theory]
    [InlineData("24")]
    [InlineData("24 2 20 0 4")]
    [InlineData("5 1")]
    [InlineData("257 1")]
    [InlineData("18.5 2")]
    [InlineData("24 0")]
    [InlineData("24 1e308")]
    [InlineData("24 1 31")]
    [InlineData("24 1 20 -1")]
    [InlineData("24 1 20 21.5")]
    [InlineData("24 1 20 21.49999")]
    [InlineData("24 1 20 0 1e100 0")]
    public void InvalidInputLeavesDrawingAndHistoryUntouched(string args)
    {
        Assert.False(_engine.Execute("DRAFT GEAR " + args).Success);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void LockedLayerAndFailedScriptLeaveNoPartialGear()
    {
        Drawing.Layers[0].IsLocked = true;
        Assert.False(_engine.Execute("DRAFT GEAR 24 2").Success);
        Drawing.Layers[0].IsLocked = false;
        Assert.False(_engine.ExecuteScript("DRAFT GEAR 24 2 20 10\nDRAFT GEAR 24 -1").Success);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.CanUndo);
    }
}
