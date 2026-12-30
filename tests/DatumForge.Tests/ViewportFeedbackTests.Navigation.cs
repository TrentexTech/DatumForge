using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Theory]
    [InlineData(DimensionKind.Linear)]
    [InlineData(DimensionKind.Angular)]
    [InlineData(DimensionKind.Radius)]
    [InlineData(DimensionKind.Diameter)]
    public Task BothFitCommandsIncludeDimensionLabelsAndDecorations(DimensionKind kind) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        var entity = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            DimensionKind = kind,
            Radius = kind == DimensionKind.Angular ? 6 : 5,
            Points = kind switch
            {
                DimensionKind.Angular => [new(7, 0), default, new(0, 7)],
                DimensionKind.Linear => [new(-5, 0), new(5, 0)],
                _ => [new(-4, 1), new(5, 1)]
            }
        };
        drawing.Entities.Add(entity);
        foreach (var action in new[] { "ZoomAll", "ZoomSelection" })
        {
            Assert.Null(viewport.Navigate(action));
            using var frame = CapturePixels(window);
            var label = Assert.Single(viewport.PaintedLabels).Bounds;
            Assert.True(new Rect(viewport.Bounds.Size).Contains(label));
            var view = CadSelectionBounds.FromPoints(viewport.ToWorld(default), viewport.ToWorld(new(600, 400)));
            var path = AnnotationPath.Create(entity, drawing.Units)!;
            Assert.Equal(view, path.IncludeIn(view));
            if (action == "ZoomAll")
            {
                Click(window, label.Center);
                Assert.Null(viewport.Navigate("100"));
            }
        }
    });

    [Fact]
    public Task NavigationFitsOnlyVisibleOrSelectedGeometryAndPreservesSelection() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var layout = viewport.Layout!;
        var hidden = new DrawingLayer { IsVisible = false };
        drawing.Layers.Add(hidden);
        Assert.NotNull(viewport.Navigate("ZoomAll"));
        Assert.NotNull(viewport.Navigate("ZoomSelection"));
        var line = AddGripLine(viewport);
        drawing.Entities.Add(new DrawingEntity { LayerId = hidden.Id, Points = [new(-5000, 0), new(5000, 0)] });
        drawing.Entities.Add(new DrawingEntity { LayerId = line.LayerId, Kind = EntityKind.Circle, Points = [new(50, 0)], Radius = 50 });
        Click(window, new(250, 200));
        Press(window, PhysicalKey.F);
        Assert.Equal(5.4, layout.Zoom, 9);
        Assert.Equal(new CadPoint(50, 0), layout.Pan);
        Press(window, PhysicalKey.Home);
        Assert.Equal(default, layout.Pan);
        Assert.Equal(5.4, layout.Zoom, 9);
        for (var i = 0; i < 2; i++)
        {
            window.MouseDown(new(325, 210), MouseButton.Middle);
            window.MouseUp(new(325, 210), MouseButton.Middle);
        }
        Assert.Equal(2.7, layout.Zoom, 9);
        Assert.Equal(default, layout.Pan);
        Assert.Null(viewport.Navigate("ZoomSelection"));
        Assert.Equal(5.4, layout.Zoom, 9);
        Assert.False(viewport.SubmitCoordinate("undo").Success);
    });

    [Fact]
    public Task MaximumZoomShowsDefaultDimensionAndLeaderTextInMeters() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select"; // Keep the Circle tool's readout off the leader text.
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Meters;
        var layer = drawing.Layers[0].Id;
        drawing.Entities.AddRange([
            new() { LayerId = layer, Kind = EntityKind.Dimension, Points = [new(-.02, .005), new(.02, .005)] },
            new() { LayerId = layer, Kind = EntityKind.Leader, Points = [new(-.02, -.01), new(0, -.005)], Text = "Note" }
        ]);
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        window.MouseWheel(new(300, 200), new Vector(0, 100));
        using var frame = CapturePixels(window);
        Assert.Equal(ViewportNavigation.MaximumZoom, viewport.Layout.Zoom);
        Assert.Equal(35, viewport.LabelSizeAt(viewport.Layout.Zoom));
        Assert.Equal(2, viewport.PaintedLabels.Count);
        Assert.All(viewport.PaintedLabels, label =>
        {
            Assert.True(new Rect(viewport.Bounds.Size).Contains(label.Bounds));
            var columns = Enumerable.Range((int)label.Bounds.Left, (int)label.Bounds.Width);
            var rows = Enumerable.Range((int)label.Bounds.Top, (int)label.Bounds.Height);
            Assert.True(rows.Count(y => columns.Any(x => frame.GetPixel(x, y).Red > 120)) >= 20);
        });
    });

    [Fact]
    public Task PercentageNavigationUsesTheWheelZoomLimit() => InViewport((_, viewport) =>
    {
        Assert.Null(viewport.Navigate("1000000"));
        Assert.Equal(ViewportNavigation.MaximumZoom, viewport.Layout!.Zoom);
        Assert.NotNull(viewport.Navigate("1000001"));
    });

    [Fact]
    public Task ZoomAllFitsTheWholeScaledLeaderLabel() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Leader,
            Text = "Inspect both faces",
            Points = [new(0, 0), new(5, 2)]
        });
        Assert.Null(viewport.Navigate("ZoomAll"));
        using var frame = CapturePixels(window);
        var label = Assert.Single(viewport.PaintedLabels);
        Assert.True(new Rect(viewport.Bounds.Size).Contains(label.Bounds));
    });

    [Fact]
    public Task ZoomWindowPreservesTypedConstructionAndEscCancelsOnlyTheBox() => InViewport((window, viewport) =>
    {
        var layout = viewport.Layout!;
        Click(window, new(300, 200));
        window.KeyTextInput("25");
        Press(window, PhysicalKey.Z);
        window.MouseDown(new(450, 300), MouseButton.Left);
        window.MouseMove(new(150, 100));
        Assert.False(viewport.HasPointTarget);
        Press(window, PhysicalKey.Escape);
        window.MouseUp(new(150, 100), MouseButton.Left);
        Assert.Equal(1, layout.Zoom);
        Assert.Equal("25", viewport.CommandText);
        Assert.Equal("Center  (0,0)", viewport.ReferenceText);
        Press(window, PhysicalKey.Z);
        window.MouseDown(new(450, 250), MouseButton.Left);
        window.MouseMove(new(300, 150));
        using var frame = CapturePixels(window);
        Assert.True(frame.GetPixel(321, 170).Green > frame.GetPixel(21, 170).Green);
        window.MouseUp(new(300, 150), MouseButton.Left);
        Assert.Equal(4, layout.Zoom);
        Assert.Equal(new CadPoint(-75, 0), layout.Pan);
        Assert.Empty(viewport.Drawing!.Entities);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(25, Assert.Single(viewport.Drawing.Entities).Radius);
    });

    [Fact]
    public Task NavigationGroupsPanAndWheelAndKeepsSeparateLayoutHistory() => InViewport((window, viewport) =>
    {
        var first = viewport.Layout!;
        viewport.Focus();
        var changes = 0;
        viewport.ViewChanged += (_, _) => changes++;
        window.MouseDown(new(300, 200), MouseButton.Middle);
        window.MouseMove(new(330, 210), RawInputModifiers.MiddleMouseButton);
        window.MouseMove(new(350, 235), RawInputModifiers.MiddleMouseButton);
        window.MouseUp(new(350, 235), MouseButton.Middle);
        Assert.Equal(1, changes);
        Assert.Equal(new CadPoint(50, -35), first.Pan);
        window.MouseWheel(new(200, 150), new Vector(0, 1));
        window.MouseWheel(new(200, 150), new Vector(0, 1));
        var zoomed = (first.Zoom, first.Pan);
        viewport.Layout = new LayoutDefinition();
        Assert.NotNull(viewport.Navigate("PreviousView"));
        viewport.Layout = first;
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        window.KeyReleaseQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        Assert.Equal((1d, new CadPoint(50, -35)), (first.Zoom, first.Pan));
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        window.KeyReleaseQwerty(PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        Assert.Equal(zoomed, (first.Zoom, first.Pan));
        Assert.Null(viewport.Navigate("PreviousView"));
        Assert.Null(viewport.Navigate("PreviousView"));
        Assert.Equal((1d, default(CadPoint)), (first.Zoom, first.Pan));
        Assert.NotNull(viewport.Navigate("PreviousView"));
        Assert.Null(viewport.Navigate("200"));
        Assert.NotNull(viewport.Navigate("NextView"));
    });
}
