using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using SkiaSharp;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    private static void AssertProhibition(Window window, Point target, bool expected, double scale = 1)
    {
        using var frame = CapturePixels(window);
        var x = (int)((target.X + 16) * scale);
        var y = (int)((target.Y + 16) * scale);
        var radius = (int)Math.Round(6 * scale);
        static bool Red(SKColor color) => color is { Red: > 200, Green: < 140, Blue: < 140 };
        // The slash crosses the center, with an open area on either side.
        Assert.Equal(expected, Red(frame.GetPixel(x, y)));
        if (!expected) return;
        Assert.True(Red(frame.GetPixel(x, y - radius)));
        Assert.True(Red(frame.GetPixel(x + radius, y)));
        Assert.False(Red(frame.GetPixel(x + radius / 2, y - radius / 2)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public Task BlockedLayerPreservesTheSnapAndRecoversWithoutMovement(double scale) => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        var layer = viewport.Drawing!.Layers[0];
        layer.IsLocked = true;
        viewport.ActiveTool = "Circle";
        window.SetRenderScaling(scale);
        var endpoint = new Point(200, 200);
        window.MouseMove(new(202, 202));
        Assert.Equal("Endpoint", viewport.SnapModeText);
        Assert.Contains("unlocked layer", viewport.ToolHint);
        AssertProhibition(window, endpoint, true, scale);
        using var frame = CapturePixels(window);
        Assert.Equal(new SKColor(0xFF, 0xCA, 0x72), frame.GetPixel((int)(200 * scale), (int)(200 * scale)));
        Click(window, endpoint);
        Assert.Null(viewport.ReferenceText);
        Assert.Same(line, Assert.Single(viewport.Drawing.Entities));
        layer.IsLocked = false;
        viewport.LayerStyleRevision++;
        AssertProhibition(window, endpoint, false, scale);
        Click(window, endpoint);
        Assert.NotNull(viewport.ReferenceText);
    });

    [Theory]
    [InlineData("Line", 200, 100)]
    [InlineData("Polyline", 200, 100)]
    [InlineData("Circle", 200, 100)]
    [InlineData("Arc", 200, 100)]
    [InlineData("Rectangle", 250, 100)]
    [InlineData("Rectangle", 200, 150)]
    [InlineData("Dimension", 200, 100)]
    [InlineData("DimHorizontal", 200, 150)]
    [InlineData("DimVertical", 250, 100)]
    [InlineData("DimAngular3P", 200, 100)]
    public Task DegenerateSecondPointRecoversOnAValidPick(string tool, int x, int y) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = tool;
        var first = new Point(200, 100);
        var invalid = new Point(x, y);
        window.MouseMove(first);
        AssertProhibition(window, first, false);
        Click(window, first);
        var reference = viewport.ReferenceText;
        window.MouseMove(invalid);
        AssertProhibition(window, invalid, true);
        Click(window, invalid);
        Assert.Equal(reference, viewport.ReferenceText);
        Assert.Empty(viewport.Drawing!.Entities);
        window.MouseMove(new(275, 175));
        AssertProhibition(window, new(275, 175), false);
    });

    [Theory]
    [InlineData("Arc")]
    [InlineData("DimAngular3P")]
    public Task ThirdPointMustDefineAnArcOrDistinctRay(string tool) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = tool;
        Click(window, new(100, 100));
        Click(window, new(200, 100));
        window.MouseMove(new(150, 100));
        AssertProhibition(window, new(150, 100), true);
        window.MouseMove(new(150, 150));
        AssertProhibition(window, new(150, 150), false);
    });

    [Fact]
    public Task IncompleteMeasurementUsesTheProjectedTargetAndClearsWhenCorrected() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Line";
        Click(window, new(200, 100));
        window.MouseMove(new(300, 100));
        viewport.CommandText = "0";
        AssertProhibition(window, new(300, 100), true);
        viewport.CommandText = "50<";
        Assert.Equal("Typed", viewport.SnapModeText);
        AssertProhibition(window, new(250, 100), true);
        Assert.Contains("Enter angle", viewport.ToolHint);
        viewport.CommandText = "50<0";
        AssertProhibition(window, new(250, 100), false);
        Click(window, new(300, 100));
        Assert.Equal(new CadPoint(-50, 100), Assert.Single(viewport.Drawing!.Entities).Points[1]);
    });

    [Fact]
    public Task NavigationTemporarilyHidesTheInvalidAction() => InViewport((window, viewport) =>
    {
        viewport.Drawing!.Layers[0].IsLocked = true;
        var target = new Point(200, 100);
        window.MouseMove(target);
        AssertProhibition(window, target, true);
        window.MouseDown(target, MouseButton.Middle);
        Assert.Equal("BitmapCursor", viewport.Cursor?.ToString());
        AssertProhibition(window, target, false);
        window.MouseUp(target, MouseButton.Middle);
        AssertProhibition(window, target, true);
        Assert.Null(viewport.Navigate("ZoomWindow"));
        AssertProhibition(window, target, false);
        Assert.True(viewport.HandleEscape());
        AssertProhibition(window, target, true);
    });

    [Fact]
    public Task InvalidGripKeepsItsReferenceUntilCorrected() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        Click(window, new(250, 200));
        Click(window, new(300, 200));
        AssertProhibition(window, new(300, 200), false);
        window.MouseMove(new(200, 200));
        AssertProhibition(window, new(200, 200), true);
        Click(window, new(200, 200));
        Assert.Equal(new CadPoint(0, 0), line.Points[1]);
        window.MouseMove(new(350, 150));
        AssertProhibition(window, new(350, 150), false);
        Click(window, new(350, 150));
        Assert.Equal(new CadPoint(50, 50), line.Points[1]);
    });

    [Theory]
    [InlineData("Split")]
    [InlineData("Trim")]
    [InlineData("Extend")]
    public Task PathBadgeChecksTheActualCutOrExtension(string tool) => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        viewport.ActiveTool = tool;
        Click(window, new(250, 200));
        window.MouseMove(new(250, 150));
        AssertProhibition(window, new(250, 150), true);
        window.MouseMove(new(200, 200));
        AssertProhibition(window, new(200, 200), true);
        Assert.Same(line, Assert.Single(viewport.Drawing!.Entities));
        var x = tool == "Extend" ? 50 : -50;
        viewport.Drawing.Entities.Add(new DrawingEntity { LayerId = line.LayerId, Points = [new(x, -50), new(x, 50)] });
        window.MouseMove(new(275, 200));
        AssertProhibition(window, new(275, 200), false);
        Click(window, new(275, 200));
        Assert.Equal("Select", viewport.ActiveTool);
    });

    [Fact]
    public Task FirstClosedSplitPointIsValidButRepeatingItIsNot() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Circle,
            Points = [new(0, 0)],
            Radius = 50
        });
        viewport.ActiveTool = "Split";
        var first = new Point(350, 200);
        Click(window, first);
        AssertProhibition(window, first, false);
        Click(window, first);
        AssertProhibition(window, first, true);
        Assert.Single(drawing.Entities);
        window.MouseMove(new(250, 200));
        AssertProhibition(window, new(250, 200), false);
        Click(window, new(250, 200));
        Assert.Equal(2, drawing.Entities.Count);
    });

    [Theory]
    [InlineData("DimRadius")]
    [InlineData("DimDiameter")]
    public Task RadialDimensionsNeedACurveAndANoncentralLabel(string tool) => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        viewport.Drawing!.Entities.Add(new DrawingEntity
        {
            LayerId = line.LayerId,
            Kind = EntityKind.Circle,
            Points = [new(100, 0)],
            Radius = 50
        });
        viewport.ActiveTool = tool;
        window.MouseMove(new(250, 200));
        AssertProhibition(window, new(250, 200), true);
        window.MouseMove(new(350, 200));
        AssertProhibition(window, new(350, 200), false);
        Click(window, new(350, 200));
        window.MouseMove(new(400, 200));
        AssertProhibition(window, new(400, 200), true);
        window.MouseMove(new(475, 125));
        AssertProhibition(window, new(475, 125), false);
    });

    [Fact]
    public Task AngularDimensionRejectsParallelSecondLineBeforeClick() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        viewport.Drawing!.Entities.Add(new DrawingEntity { LayerId = line.LayerId, Points = [new(-100, 50), new(0, 50)] });
        viewport.Drawing.Entities.Add(new DrawingEntity { LayerId = line.LayerId, Points = [new(50, 0), new(50, 100)] });
        viewport.ActiveTool = "DimAngular";
        Click(window, new(250, 200));
        window.MouseMove(new(250, 150));
        AssertProhibition(window, new(250, 150), true);
        Assert.Contains("non-parallel", viewport.ToolHint);
        window.MouseMove(new(350, 150));
        AssertProhibition(window, new(350, 150), false);
    });

    [Theory]
    [InlineData("Rotate")]
    [InlineData("Scale")]
    public Task PickedPivotRequiresADistinctReference(string tool) => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        var engine = new DrawingCommandEngine(viewport.Drawing!) { Layout = viewport.Layout };
        viewport.CommandEngine = engine;
        engine.SetSelection([line.Id]);
        var activation = tool == "Rotate" ? engine.BeginRotationAroundPoint() : engine.BeginScaleAroundPoint();
        Assert.True(activation.Success);
        viewport.ActiveTool = tool;
        var pivot = new Point(200, 100);
        window.MouseMove(pivot);
        AssertProhibition(window, pivot, false);
        Click(window, pivot);
        Assert.True(engine.PickingPivotReference);
        AssertProhibition(window, pivot, true);
        window.MouseMove(new(300, 100));
        AssertProhibition(window, new(300, 100), false);
    });

    [Theory]
    [InlineData("Move")]
    [InlineData("Copy")]
    [InlineData("Mirror")]
    [InlineData("Scale")]
    [InlineData("Rotate")]
    public Task TransformRequiresAChangeAfterTheReference(string tool) => InViewport((window, viewport) =>
    {
        AddGripLine(viewport);
        Click(window, new(250, 200));
        viewport.ActiveTool = tool;
        window.MouseMove(new(300, 200));
        AssertProhibition(window, new(300, 200), false);
        Click(window, new(300, 200));
        AssertProhibition(window, new(300, 200), true);
        window.MouseMove(new(350, 100));
        AssertProhibition(window, new(350, 100), false);
    });
}
