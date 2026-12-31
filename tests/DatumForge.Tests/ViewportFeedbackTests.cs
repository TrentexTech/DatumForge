using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.App;
using DatumForge.App.Controls;
using DatumForge.App.ViewModels;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

[CollectionDefinition("Viewport input", DisableParallelization = true)]
public sealed class ViewportInputCollection;

[Collection("Viewport input")]
public sealed partial class ViewportFeedbackTests
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<Application>()
        .UseSkia().WithDatumForgeFonts().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    private static async Task InViewport(Action<Window, DrawingViewport> test)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ViewportFeedbackTests));
        await session.Dispatch(() =>
        {
            var viewport = new DrawingViewport
            {
                Drawing = new DrawingDocument { Layers = [new DrawingLayer()], Units = DrawingUnits.Inches },
                Layout = new LayoutDefinition { GridSpacing = 25 },
                ActiveTool = "Circle",
                Focusable = true
            };
            var window = new Window { Width = 600, Height = 400, Content = viewport };
            window.Show();
            try { test(window, viewport); }
            finally { window.Close(); }
        }, CancellationToken.None);
    }

    private static void Click(Window window, Point mouse)
    {
        window.MouseDown(mouse, MouseButton.Left);
        window.MouseUp(mouse, MouseButton.Left);
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
    }

    [Fact]
    public Task SplineClosesThroughKeyboardAndAcceptsChordLength() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { SnappingAidsEnabled = false, ShowGrid = false };
        viewport.ActiveTool = "Spline";
        Click(window, new(300, 200));
        window.MouseMove(new(450, 200));
        window.KeyTextInput("50");
        Press(window, PhysicalKey.Enter);
        Click(window, new(350, 100));
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        var curve = Assert.Single(viewport.Drawing!.Entities);
        Assert.True(SplineGeometry.Closed(curve.Points));
        Assert.Equal(new CadPoint(50, 0), curve.Points[1]);
        Assert.Equal(3, EntityGrip.Handles(curve).Count());
    });

    [Fact]
    public Task SplinePreviewsAndDrawsTheCurveThroughPickedPoints() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { SnappingAidsEnabled = false, ShowGrid = false };
        viewport.ActiveTool = "Spline";
        Click(window, new(150, 75));
        Click(window, new(150, 275));
        Click(window, new(330, 275));
        Press(window, PhysicalKey.Backspace);
        Click(window, new(350, 275));
        window.MouseMove(new(350, 75));
        Assert.Contains("Enter to finish", viewport.ToolHint);
        // The middle span bows 25 pixels below its horizontal chord.
        using var preview = CapturePixels(window);
        Assert.Contains(Enumerable.Range(240, 20), x => preview.GetPixel(x, 300).Green > 100);
        Assert.Empty(viewport.Drawing!.Entities);
        Click(window, new(350, 75));
        Press(window, PhysicalKey.Enter);
        var curve = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal(EntityKind.Spline, curve.Kind);
        Assert.Equal(4, curve.Points.Count);
        using var rendered = CapturePixels(window);
        Assert.Contains(Enumerable.Range(240, 20), x => rendered.GetPixel(x, 300).Green > 100);
        Assert.DoesNotContain(Enumerable.Range(240, 20), x => rendered.GetPixel(x, 275).Green > 100);
    });

    [Fact]
    public Task RepeatToolAndPolylineKeysRespectMeasurementInput() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Polyline";
        viewport.ActiveTool = "Select";
        viewport.Focus();
        Press(window, PhysicalKey.Space);
        Assert.Equal("Polyline", viewport.ActiveTool);
        Click(window, new(300, 200));
        Click(window, new(400, 200));
        Click(window, new(450, 250));
        viewport.CommandText = "5";
        Press(window, PhysicalKey.Backspace);
        Assert.Empty(viewport.CommandText!);
        Press(window, PhysicalKey.Backspace);
        Click(window, new(400, 100));
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        var points = Assert.Single(viewport.Drawing!.Entities).Points;
        Assert.Equal(4, points.Count);
        Assert.Equal(points[0], points[^1]);
        Assert.Equal(points[1].X, points[2].X);
    });

    private static SkiaSharp.SKBitmap CapturePixels(Window window)
    {
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using var stream = new MemoryStream();
        frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        return SkiaSharp.SKBitmap.Decode(stream.ToArray());
    }

    private static void AssertDirectionMarkers(Window window, PixelPoint aim, PixelPoint endpoint, PixelPoint mouse)
    {
        using var pixels = CapturePixels(window);
        // Sample the solid centers, away from antialiased glyph edges.
        Assert.True(pixels.GetPixel(aim.X, aim.Y) is { Red: > 220, Green: > 150, Blue: < 150 }, "Missing gold direction marker");
        Assert.True(pixels.GetPixel(endpoint.X, endpoint.Y) is { Red: < 150, Green: > 190, Blue: > 150 }, "Missing green endpoint");
        Assert.True(pixels.GetPixel(mouse.X, mouse.Y) is { Red: > 220, Green: > 220, Blue: > 220 }, "Missing white pointer");
    }

    [Fact]
    public Task PolygonPreviewFollowsTypedRadiusAndAngleAndCancelsCleanly() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnappingAidsEnabled = false };
        viewport.ActiveTool = "Polygon";
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(450, 200));
        Assert.Contains("6 sides", viewport.ToolHint);
        using var preview = CapturePixels(window);
        // The upper edge is at y = 200 - 150 sin(60°), clear of the measurement readout.
        Assert.Contains(Enumerable.Range(235, 50), x => preview.GetPixel(x, 70).Green > 110);
        Assert.Empty(viewport.Drawing!.Entities);
        Assert.True(viewport.HandleEscape());
        using var cancelled = CapturePixels(window);
        Assert.DoesNotContain(Enumerable.Range(235, 50), x => cancelled.GetPixel(x, 70).Green > 110);
        Click(window, new Point(300, 200));
        window.KeyTextInput("60");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("90");
        Press(window, PhysicalKey.Enter);
        var polygon = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal(7, polygon.Points.Count);
        Assert.Equal(new CadPoint(0, 60), polygon.Points[0]);
        Assert.Equal(polygon.Points[0], polygon.Points[^1]);
    });

    [Fact]
    public Task EllipticalArcPreviewsAndRendersOnlyTheSignedSweep() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { SnappingAidsEnabled = false, ShowGrid = false };
        viewport.ActiveTool = "EllipticalArc";
        Click(window, new(300, 200));
        Click(window, new(400, 200));
        Click(window, new(300, 140));
        window.MouseMove(new(400, 200));
        Assert.Contains("Start", viewport.ToolHint);
        Click(window, new(400, 200));
        window.MouseMove(new(300, 140));
        Assert.Contains("90°", viewport.ToolHint);
        window.KeyTextInput("-180");
        Assert.Contains("-180°", viewport.ToolHint);
        Assert.Empty(viewport.Drawing!.Entities);
        Press(window, PhysicalKey.Enter);
        var entity = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal(EntityKind.EllipticalArc, entity.Kind);
        Assert.Equal(-Math.PI, entity.EllipseSweep, 10);
        viewport.ActiveTool = "Select";
        window.MouseMove(new(20, 20));
        using var frame = CapturePixels(window);
        Assert.True(frame.GetPixel(300, 260).Green > 100);
        Assert.True(frame.GetPixel(300, 140).Green < 100);
    });

    [Fact]
    public Task EllipseAcceptsTypedFirstAxisAndAngleThenAProjectedPick() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { SnappingAidsEnabled = false };
        viewport.ActiveTool = "Ellipse";
        Click(window, new Point(300, 200));
        window.KeyTextInput("60");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("45");
        Press(window, PhysicalKey.Enter);
        Assert.Empty(viewport.Drawing!.Entities);
        Click(window, new Point(300, 100));
        Assert.True(CadEllipse.TryCreate(Assert.Single(viewport.Drawing.Entities), out var ellipse));
        Assert.Equal(60, ellipse.RadiusX, 9);
        Assert.Equal(Math.PI / 4, ellipse.Angle, 9);
        Assert.Equal(50 * Math.Sqrt(2), ellipse.RadiusY, 9);
    });

    [Fact]
    public Task EllipsePreviewsPerpendicularExtentWithOrthoOnAndAcceptsTypedRadius() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnapToGrid = false, SnapToObjects = false, OrthographicTracking = true };
        viewport.ActiveTool = "Ellipse";
        Click(window, new Point(300, 200));
        Click(window, new Point(300, 120));
        window.MouseMove(new Point(340, 140));
        using var preview = CapturePixels(window);
        Assert.Empty(viewport.Drawing!.Entities);
        Assert.Equal("First radius  80 in    Second radius  40 in", viewport.ToolHint);
        // Follow the lower left of the dashed curve, away from guides and labels.
        Assert.Contains(Enumerable.Range(205, 40), degrees =>
        {
            var (sin, cos) = double.SinCosPi(degrees / 180d);
            return preview.GetPixel((int)(300 + 40 * cos), (int)(200 - 80 * sin)).Green > 110;
        });
        window.KeyTextInput("50");
        Press(window, PhysicalKey.Enter);
        Assert.True(CadEllipse.TryCreate(Assert.Single(viewport.Drawing.Entities), out var ellipse));
        Assert.Equal(80, ellipse.RadiusX);
        Assert.Equal(50, ellipse.RadiusY);
        viewport.ActiveTool = "Select";
        window.MouseMove(new Point(20, 20));
        using var finished = CapturePixels(window);
        Assert.True(finished.GetPixel(250, 200).Green > 100);
        Assert.True(finished.GetPixel(300, 145).Green < 100);
    });

    [Fact]
    public Task ArrayPreviewsEveryGridCellWithOrthoOnAndClearsOnEscape() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var engine = new Core.Commands.DrawingCommandEngine(drawing);
        viewport.CommandEngine = engine;
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnapToGrid = false, SnapToObjects = false, OrthographicTracking = true };
        engine.Execute("LINE -240,120 -200,120");
        engine.Execute("SELECT ALL");
        engine.ConfigureArray(new(ArrayMode.Rectangular, 3, 2));
        engine.Execute("ARRAY");
        viewport.ActiveTool = "Array";
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(370, 260));
        using var preview = CapturePixels(window);
        foreach (var (x, y) in new[] { (150, 80), (220, 80), (80, 140), (150, 140), (220, 140) })
            Assert.True(preview.GetPixel(x, y) is { Red: < 150, Green: > 190, Blue: > 150 }, $"Missing copy at {x},{y}");
        Assert.Single(drawing.Entities);
        Assert.True(viewport.HandleEscape());
        using var cancelled = CapturePixels(window);
        Assert.True(cancelled.GetPixel(220, 140).Green < 150);
        Click(window, new Point(300, 200));
        Click(window, new Point(370, 260));
        Assert.Equal(6, drawing.Entities.Count);
        Assert.Equal(new CadPoint(-100, 60), drawing.Entities[^1].Points[0]);
    });

    [Fact]
    public Task ArcStrokeHasNoInteriorSeamsAtHighZoom() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        drawing.Layers[0].Color = "#FFFFFF";
        drawing.Layers[0].LineWeightMm = 0.75;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Arc,
            Points = [new(0, 10), new(-10, 0), new(0, -10)]
        });
        viewport.Layout = new LayoutDefinition { Zoom = 100, Pan = new(10, 0), ShowGrid = false, ScaleLineWeights = true };
        using var pixels = CapturePixels(window);
        // The left semicircle has a screen radius of 1000 and a 75-pixel stroke.
        // Check a strip inside both antialiased edges, including the former joins.
        for (var y = 0; y < pixels.Height; y++)
        {
            var center = (int)Math.Round(1300 - Math.Sqrt(1000 * 1000 - Math.Pow(y + 0.5 - 200, 2)));
            for (var x = center - 22; x <= center + 22; x++)
                Assert.True(pixels.GetPixel(x, y).Red >= 250, $"Gap inside the arc at ({x}, {y})");
        }
    });

    [Theory]
    [InlineData(ArcPointOrder.StartEndMid)]
    [InlineData(ArcPointOrder.StartMidEnd)]
    public Task ArcPreviewDashesFollowTheLongClockwiseSweep(ArcPointOrder order) => InViewport((window, viewport) =>
    {
        viewport.Drawing!.Layers[0].LineWeightMm = 2;
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        viewport.ActiveTool = "Arc";
        viewport.ArcOrder = order;
        var endSecond = order == ArcPointOrder.StartEndMid;
        var third = new Point(300, endSecond ? 350 : 50);
        Click(window, new Point(450, 200));
        window.MouseMove(new Point(300, 200));
        Assert.Equal(endSecond ? "Pick end point" : "Pick a point on the arc", viewport.ToolHint);
        Click(window, new Point(300, endSecond ? 50 : 350));
        window.MouseMove(third);
        Assert.Equal(endSecond ? "End  (0,150)" : "Mid  (0,-150)", viewport.ReferenceText);
        Assert.Equal("Radius  150 in    -270°", viewport.ToolHint);
        using var preview = CapturePixels(window);
        // Follow the lower left quadrant, away from guides and the readout.
        var gaps = 0;
        var strokes = 0;
        for (var degrees = 205; degrees <= 245; degrees++)
        {
            var (sin, cos) = double.SinCosPi(degrees / 180d);
            var color = preview.GetPixel((int)(300 + 150 * cos), (int)(200 - 150 * sin));
            if (color.Green < 40) gaps++;
            if (color.Green > 110) strokes++;
        }
        Assert.True(gaps >= 6 && strokes >= 10, $"Expected a dashed curve, found {strokes} strokes and {gaps} gaps");

        Click(window, third);
        viewport.ActiveTool = "Select";
        window.MouseMove(new Point(20, 20));
        using var finished = CapturePixels(window);
        Assert.True(finished.GetPixel(210, 320).Red > 200);
        Assert.True(finished.GetPixel(390, 80).Red < 50);
    });

    [Fact]
    public Task RadiusCanBeTypedAtCenterAndEditedWithoutMovingTheMouse() => InViewport((window, viewport) =>
    {
        Click(window, new Point(300, 200));
        window.KeyTextInput("105");
        Press(window, PhysicalKey.Backspace);
        window.KeyTextInput("0,25");
        Assert.Equal("Typed", viewport.SnapModeText);
        Assert.Null(viewport.DirectionText);
        Assert.Equal("Radius  100.25 in", viewport.ToolHint);
        Assert.Equal("X: 100.25   Y: 0", viewport.CursorPositionText);
        Assert.Empty(viewport.Drawing!.Entities);
        Press(window, PhysicalKey.Enter);
        var circle = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal(100.25, circle.Radius);
        Assert.Equal(new CadPoint(100.25, 0), circle.Points[1]);
        Assert.Equal(string.Empty, viewport.CommandText);
        Assert.Null(viewport.ReferenceText);
    });

    [Fact]
    public Task DirectionFollowsPointerWhileTypedLengthStaysFixed() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Line";
        Click(window, new Point(300, 200));
        window.KeyTextInput("75");
        Press(window, PhysicalKey.Enter);
        Assert.Empty(viewport.Drawing!.Entities);
        Assert.Contains("Point away", viewport.ToolHint);
        window.MouseMove(new Point(390, 80));
        Assert.Null(viewport.DirectionText);
        Assert.Equal("X: 45   Y: 60", viewport.CursorPositionText);
        window.MouseMove(new Point(140, 320));
        Assert.Equal("X: -60   Y: -45", viewport.CursorPositionText);
        Press(window, PhysicalKey.Enter);
        var line = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal([new CadPoint(0, 0), new CadPoint(-60, -45)], line.Points);
    });

    [Fact]
    public Task TabLocksTheTypedAngleEvenOverAnObjectSnap() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(100, 0), new(150, 0)]
        });
        viewport.ActiveTool = "Line";
        viewport.Layout!.OrthographicTracking = true;
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(402, 197));
        window.KeyTextInput("50");
        Assert.Contains("Endpoint", viewport.DirectionText);
        Assert.Equal("X: 50   Y: 0", viewport.CursorPositionText);
        Press(window, PhysicalKey.Tab);
        Assert.Equal("50<", viewport.CommandText);
        Assert.True(viewport.IsFocused);
        Assert.Equal("X: 50   Y: 0", viewport.CursorPositionText);
        Assert.Contains("Endpoint", viewport.DirectionText);
        Assert.Contains("Length  50 in", viewport.ToolHint);
        Press(window, PhysicalKey.Enter);
        Assert.Single(drawing.Entities);
        Assert.Contains("angle", viewport.ToolHint);
        window.KeyTextInput("-");
        window.MouseMove(new Point(310, 80));
        Assert.Equal("X: 0   Y: 50", viewport.CursorPositionText);
        Assert.Contains("Length  50 in", viewport.ToolHint);
        Click(window, new Point(310, 80));
        Assert.Single(drawing.Entities);
        Assert.Equal("50<-", viewport.CommandText);
        window.KeyTextInput("30,5");
        Assert.Equal("Length  50 in    Angle  -30.5°", viewport.ToolHint);
        Press(window, PhysicalKey.Backspace);
        Press(window, PhysicalKey.Backspace);
        Assert.Null(viewport.DirectionText);
        Assert.Equal("Typed", viewport.SnapModeText);
        Assert.Equal("X: 43.301   Y: -25", viewport.CursorPositionText);
        window.MouseMove(new Point(200, 125));
        Assert.Equal("X: 43.301   Y: -25", viewport.CursorPositionText);
        Press(window, PhysicalKey.Enter);
        var end = drawing.Entities[1].Points[1];
        Assert.Equal(25 * Math.Sqrt(3), end.X, 10);
        Assert.Equal(-25, end.Y, 10);
        Assert.Equal("", viewport.CommandText);
    });

    [Fact]
    public Task AngleFirstAllowsLengthEntryAndBackspaceEditsOnlyTheSelectedField() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Dimension";
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(330, 160));
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("90");
        Assert.Equal("X: 0   Y: 50", viewport.CursorPositionText);
        Press(window, PhysicalKey.Tab);
        Assert.Equal("<90", viewport.CommandText);
        window.KeyTextInput("12,5");
        Assert.Equal("12.5<90", viewport.CommandText);
        Assert.Equal("X: 0   Y: 12.5", viewport.CursorPositionText);
        Press(window, PhysicalKey.Tab);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal("12.5<9", viewport.CommandText);
        window.KeyTextInput("0");
        Press(window, PhysicalKey.Tab);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal("12.<90", viewport.CommandText);
        window.KeyTextInput("75");
        Assert.Equal("Distance  12.75 in    Angle  90°", viewport.ToolHint);
        Click(window, new Point(173, 275));
        Assert.Empty(viewport.Drawing!.Entities);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(0, 12.75), Assert.Single(viewport.Drawing!.Entities).Points[1]);
    });

    [Fact]
    public Task ShiftTabKeepsTheAngleWhileReplacingAnIncompleteLength() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Line";
        Click(window, new Point(300, 200));
        window.KeyTextInput("50<90");
        Assert.Equal("Length  50 in    Angle  90°", viewport.ToolHint);
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Equal("Length  50 in    Angle  90°", viewport.ToolHint);
        window.MouseMove(new Point(330, 160));
        window.KeyTextInput(".");
        Assert.Equal(".<90", viewport.CommandText);
        Assert.Equal("X: 0   Y: 50", viewport.CursorPositionText);
        Press(window, PhysicalKey.Enter);
        Assert.Empty(viewport.Drawing!.Entities);
        window.KeyTextInput("5");
        Assert.Equal("X: 0   Y: 0.5", viewport.CursorPositionText);
        Press(window, PhysicalKey.Escape);
        Assert.Empty(viewport.CommandText!);
        Assert.NotNull(viewport.ReferenceText);
        window.KeyTextInput("80");
        Assert.Equal("80", viewport.CommandText);
    });

    [Fact]
    public Task TabReturnsFromAnEmptyAngleToMouseAiming() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Line";
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(330, 160));
        window.KeyTextInput("75");
        Press(window, PhysicalKey.Tab);
        Press(window, PhysicalKey.Tab);
        Assert.Equal("75", viewport.CommandText);
        Assert.Equal("X: 45   Y: 60", viewport.CursorPositionText);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(45, 60), Assert.Single(viewport.Drawing!.Entities).Points[1]);
    });

    [Fact]
    public Task SwitchingFieldsSupportsDirectPolarInputAndResetsBetweenVertices() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Polyline";
        Click(window, new Point(300, 200));
        window.KeyTextInput("20<-90");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("15");
        Assert.Equal("15<-90", viewport.CommandText);
        Press(window, PhysicalKey.Enter);
        window.KeyTextInput("180°");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("30");
        Assert.Equal("30<180°", viewport.CommandText);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.Enter);
        Assert.Equal([new CadPoint(0, 0), new(0, -15), new(-30, -15)], Assert.Single(viewport.Drawing!.Entities).Points);
    });

    [Fact]
    public Task AngleOnlyUsesMouseDistanceAndEscapeRestoresTracking() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Dimension";
        viewport.Layout!.PolarTracking = true;
        Click(window, new Point(300, 200));
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("90");
        window.MouseMove(new Point(330, 160));
        Assert.Equal("X: 0   Y: 50", viewport.CursorPositionText);
        window.MouseMove(new Point(360, 120));
        Assert.Equal("X: 0   Y: 100", viewport.CursorPositionText);
        Press(window, PhysicalKey.Escape);
        Assert.Equal("Grid + Polar", viewport.SnapModeText);
        Assert.NotNull(viewport.ReferenceText);
        window.KeyTextInput("<-90");
        Click(window, new Point(330, 160));
        Assert.Empty(viewport.Drawing!.Entities);
        Click(window, new Point(350, 240));
        var dimension = Assert.Single(viewport.Drawing!.Entities);
        Assert.Equal(50, dimension.DimensionOffset, 8);
        Assert.Equal(new CadPoint(0, -50), dimension.Points[1]);
    });

    [Fact]
    public Task PolarLengthsUseEachVertexAndRejectIncompleteAngles() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Polyline";
        Assert.True(viewport.SubmitCoordinate("5,7").Success);
        foreach (var invalid in new[] { "10<", "10<-", "0<30", "-2<90", "5<1<2", "1<1e999", "1e308<0", "<30" })
            Assert.False(viewport.SubmitCoordinate(invalid).Success);
        Assert.True(viewport.SubmitCoordinate("12<450°").Success);
        Assert.True(viewport.SubmitCoordinate("3<180").Success);
        Assert.True(viewport.SubmitCoordinate("@2,1").Success);
        Assert.True(viewport.SubmitCoordinate("").Completed);
        var polyline = Assert.Single(viewport.Drawing!.Entities);
        Assert.Equal([new CadPoint(5, 7), new(5, 19), new(2, 19), new(4, 20)], polyline.Points);
    });

    [Fact]
    public Task RotationAcceptsSignedDegreesFromTheReferenceAroundTheSelectionCenter() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(0, 0), new(100, 0)]
        });
        viewport.ActiveTool = "Select";
        Click(window, new Point(350, 200));
        viewport.ActiveTool = "Rotate";
        Click(window, new Point(350, 150));
        EntityTransformRequestedEventArgs? request = null;
        viewport.TransformRequested += (_, args) => request = args;
        window.KeyTextInput("-90");
        Assert.Equal("Rotation  -90°", viewport.ToolHint);
        Assert.Equal("X: 100   Y: 0", viewport.CursorPositionText);
        Press(window, PhysicalKey.Enter);
        Assert.NotNull(request);
        Assert.Equal(EntityTransformKind.Rotate, request.Kind);
        Assert.Equal(new CadPoint(50, 50), request.Reference);
        Assert.Equal(new CadPoint(100, 0), request.Target);
    });

    [Fact]
    public Task EscapeClearsOnlyTheNumberAndClickConfirmsATrackedLength() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Dimension";
        viewport.Layout!.OrthographicTracking = true;
        Click(window, new Point(300, 200));
        var mouse = new Point(230, 170);
        window.MouseMove(mouse);
        window.KeyTextInput("0");
        Click(window, mouse);
        Assert.Empty(viewport.Drawing!.Entities);
        Assert.Contains("positive", viewport.ToolHint);
        Press(window, PhysicalKey.Escape);
        Assert.Equal("Grid + Ortho", viewport.SnapModeText);
        Assert.Equal("Start  (0,0)", viewport.ReferenceText);
        window.KeyTextInput("33.5");
        Assert.Equal("X: -33.5   Y: 0", viewport.CursorPositionText);
        Assert.Equal("Aim  ·  Ortho  (-70,0)", viewport.DirectionText);
        AssertDirectionMarkers(window, new(230, 200), new(267, 200), new(230, 170));
        Click(window, mouse);
        Assert.Empty(viewport.Drawing!.Entities);
        window.KeyTextInput("-15");
        Press(window, PhysicalKey.Enter);
        Assert.Null(viewport.DirectionText);
        var dimension = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal(-15, dimension.DimensionOffset);
        Assert.Equal(new CadPoint(-33.5, 0), dimension.Points[1]);
    });

    [Fact]
    public Task EnterAddsTypedPolylineVerticesBeforeFinishing() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Polyline";
        viewport.Layout!.PolarTracking = true;
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(400, 194));
        window.KeyTextInput("34");
        Assert.Equal("Aim  ·  Polar  (100.18,0)", viewport.DirectionText);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("Vertex 2  (34,0)", viewport.ReferenceText);
        window.MouseMove(new Point(334, 120));
        window.KeyTextInput("50");
        Press(window, PhysicalKey.Enter);
        Assert.Empty(viewport.Drawing!.Entities);
        Press(window, PhysicalKey.Enter);
        var polyline = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal([new CadPoint(0, 0), new CadPoint(34, 0), new CadPoint(34, 50)], polyline.Points);
    });

    [Fact]
    public Task CommandBarAndCanvasShareDistanceAndRespectUndo() => InViewport((window, viewport) =>
    {
        var directory = Path.Combine(Path.GetTempPath(), $"DatumForge.Distance.{Guid.NewGuid():N}");
        var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(directory))
        {
            SelectedDrawingTab = new DrawingTabViewModel(viewport.Drawing!, "drawing.dfdraw", true),
            ActiveTool = "Circle"
        };
        var module = new ViewportModuleView { DataContext = owner.ViewportModules.Single(item => item.IsViewer) };
        window.Content = module;
        window.UpdateLayout();
        Click(window, new Point(300, 216));
        window.KeyTextInput("25");
        Assert.Equal("25", owner.CoordinateInputText);
        owner.CoordinateInputText = "48.125";
        Press(window, PhysicalKey.Enter);
        Assert.Equal(48.125, Assert.Single(owner.ActiveDrawing!.Entities).Radius);
        Assert.Equal(string.Empty, owner.CoordinateInputText);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
        owner.RedoCommand.Execute(null);
        Assert.Equal(48.125, Assert.Single(owner.ActiveDrawing.Entities).Radius);
    });

    [Fact]
    public void RadiusEntryDoesNotRequirePointerAndInvalidValuesKeepTheCenter()
    {
        var viewport = new DrawingViewport
        {
            Drawing = new DrawingDocument { Layers = [new DrawingLayer()] },
            ActiveTool = "Circle"
        };
        Assert.False(viewport.SubmitCoordinate("12").Success);
        Assert.True(viewport.SubmitCoordinate("3,7").Success);
        foreach (var invalid in new[] { "0", "-1", "1..2", "NaN", "Infinity", "1e308" })
            Assert.False(viewport.SubmitCoordinate(invalid).Success);

        Assert.True(viewport.SubmitCoordinate("12.34567").Completed);
        var circle = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal(12.34567, circle.Radius);
        Assert.Equal(new CadPoint(3, 7), circle.Points[0]);
        Assert.Equal(15.34567, circle.Points[1].X, 10);
        Assert.Equal(7, circle.Points[1].Y);
    }

    [Theory]
    [InlineData("Move")]
    [InlineData("Copy")]
    public Task ObjectSnapSuppliesDirectionWhileDistanceControlsTransform(string tool) => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(0, 0), new(90, 120)]
        });
        viewport.ActiveTool = "Select";
        Click(window, new Point(345, 140));
        viewport.ActiveTool = tool;
        viewport.Layout!.OrthographicTracking = true;
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(391, 77));
        Assert.Equal("Endpoint", viewport.SnapModeText);
        EntityTransformRequestedEventArgs? request = null;
        viewport.TransformRequested += (_, args) => request = args;
        window.KeyTextInput("10");
        Assert.Equal("X: 6   Y: 8", viewport.CursorPositionText);
        Assert.Equal("Aim  ·  Endpoint  (90,120)", viewport.DirectionText);
        Press(window, PhysicalKey.Enter);
        Assert.NotNull(request);
        Assert.Equal(tool, request.Kind.ToString());
        Assert.Equal(new CadPoint(6, 8), request.Target);
    });

    [Fact]
    public Task TypedLineUsesTangentForDirectionAndKeepsTheContactMarker() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Circle,
            Points = [new(0, 0)],
            Radius = 75
        });
        viewport.Layout!.ObjectSnaps |= ObjectSnapMode.Tangent;
        viewport.Layout.OrthographicTracking = true;
        viewport.ActiveTool = "Line";
        var mouse = new Point(352, 135);
        window.MouseMove(mouse);
        Assert.Equal("Grid", viewport.SnapModeText);
        Click(window, new Point(425, 200));
        window.MouseMove(mouse);
        Assert.Equal("Tangent", viewport.SnapModeText);
        Assert.Equal("X: 45   Y: 60", viewport.CursorPositionText);
        window.KeyTextInput("50");
        Assert.Equal("Aim  ·  Tangent  (45,60)", viewport.DirectionText);
        AssertDirectionMarkers(window, new(345, 140), new(385, 170), new(352, 135));
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(85, 30), drawing.Entities[^1].Points[1]);
    });

    [Fact]
    public Task PerpendicularUsesTheLatestPolylineVertexAndCommitsThePreviewedPoint() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(-50, 100), new(250, 100)]
        });
        viewport.Layout!.ObjectSnaps |= ObjectSnapMode.Perpendicular;
        viewport.ActiveTool = "Polyline";
        Click(window, new Point(300, 200));
        viewport.SubmitCoordinate("37,20");
        var mouse = new Point(341, 98);
        window.MouseMove(mouse);
        Assert.Equal("Perpendicular", viewport.SnapModeText);
        Assert.Equal("X: 37   Y: 100", viewport.CursorPositionText);
        viewport.Layout.SnappingAidsEnabled = false;
        viewport.LayoutRevision++;
        Assert.Equal("Free", viewport.SnapModeText);
        viewport.Layout.SnappingAidsEnabled = true;
        viewport.LayoutRevision++;
        Click(window, mouse);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(37, 100), drawing.Entities[^1].Points[^1]);
    });

    [Fact]
    public Task TypedLineShowsTheIntersectionThatSetsItsDirection() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var layer = drawing.Layers[0].Id;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = layer,
            Kind = EntityKind.Line,
            Points = [new(-50, 90), new(250, 90)]
        });
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = layer,
            Kind = EntityKind.Line,
            Points = [new(120, -40), new(120, 150)]
        });
        viewport.ActiveTool = "Line";
        Click(window, new Point(200, 275));
        window.MouseMove(new Point(428, 103));
        Assert.Equal("Intersection", viewport.SnapModeText);
        window.KeyTextInput("125");
        Assert.Equal("Typed", viewport.SnapModeText);
        Assert.Equal("X: 0   Y: 0", viewport.CursorPositionText);
        Assert.Equal("Aim  ·  Intersection  (120,90)", viewport.DirectionText);
        AssertDirectionMarkers(window, new(420, 110), new(300, 200), new(428, 103));
        viewport.CommandText = "350";
        AssertDirectionMarkers(window, new(420, 110), new(480, 65), new(428, 103));
        viewport.CommandText = "125";

        viewport.Layout!.SnapToObjects = false;
        viewport.LayoutRevision++;
        Assert.Null(viewport.DirectionText);
        viewport.Layout.SnapToObjects = true;
        viewport.LayoutRevision++;
        Assert.Equal("Aim  ·  Intersection  (120,90)", viewport.DirectionText);
        Press(window, PhysicalKey.Escape);
        Assert.Null(viewport.DirectionText);
        Assert.Equal("Intersection", viewport.SnapModeText);
        window.KeyTextInput("125");
        Press(window, PhysicalKey.Enter);
        Assert.Null(viewport.DirectionText);
        Assert.Equal([new CadPoint(-100, -75), new CadPoint(0, 0)], drawing.Entities[^1].Points);
    });

    [Fact]
    public Task SwitchingToolsDiscardsInputAndPointCoordinatesStillWork() => InViewport((window, viewport) =>
    {
        Click(window, new Point(300, 200));
        window.KeyTextInput("10");
        viewport.ActiveTool = "Select";
        Assert.Equal(string.Empty, viewport.CommandText);
        viewport.ActiveTool = "Line";
        Click(window, new Point(300, 200));
        viewport.CommandText = "10,20";
        Assert.True(viewport.SubmitCoordinate(viewport.CommandText).Completed);
        Assert.Equal(new CadPoint(10, 20), Assert.Single(viewport.Drawing!.Entities).Points[1]);
    });

    [Fact]
    public Task GridAppearanceSeparatesMajorMinorAndHiddenLines() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { GridSpacing = 50, GridOpacity = .6 };
        using var grid = CapturePixels(window);
        var background = grid.GetPixel(165, 77);
        Assert.True(grid.GetPixel(150, 77).Red > grid.GetPixel(160, 77).Red);
        Assert.True(grid.GetPixel(160, 77).Red > background.Red);
        viewport.Layout.ShowMinorGrid = false;
        viewport.LayoutRevision++;
        using var major = CapturePixels(window);
        Assert.Equal(background, major.GetPixel(160, 77));
        Assert.Equal(grid.GetPixel(150, 77), major.GetPixel(150, 77));
        viewport.Layout.GridOpacity = 0;
        viewport.LayoutRevision++;
        using var hidden = CapturePixels(window);
        Assert.Equal(background, hidden.GetPixel(150, 77));
        Assert.True(viewport.Layout.SnapToGrid);
        Assert.Equal(50, viewport.Layout.GridSpacing);
    });

    [Fact]
    public Task GridOriginDoesNotDisplayNegativeZero() => InViewport((window, viewport) =>
    {
        window.MouseMove(new Point(295, 205));
        Assert.Equal("X: 0   Y: 0", viewport.CursorPositionText);
        Click(window, new Point(295, 205));
        Assert.Equal("Center  (0,0)", viewport.ReferenceText);
    });

    [Fact]
    public Task GridCursorAndRadiusMatchCommittedCircle() => InViewport((window, viewport) =>
    {
        var center = new Point(242, 230);
        window.MouseMove(center);
        Assert.Equal("Grid", viewport.SnapModeText);
        Assert.Equal("Pick center", viewport.ToolHint);
        Assert.Equal("X: -50   Y: -25", viewport.CursorPositionText);
        Click(window, center);
        Assert.Equal("Center  (-50,-25)", viewport.ReferenceText);
        Assert.Equal("Radius  0 in", viewport.ToolHint);
        Click(window, center);
        Assert.Empty(viewport.Drawing!.Entities);

        var edge = new Point(332, 116);
        window.MouseMove(edge);
        Assert.Equal("X: 25   Y: 75", viewport.CursorPositionText);
        Assert.Equal("Radius  125 in", viewport.ToolHint);
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Click(window, edge);
        var circle = Assert.Single(viewport.Drawing.Entities);
        Assert.Equal([new CadPoint(-50, -25), new CadPoint(25, 75)], circle.Points);
        Assert.Equal(125, circle.Radius);
        Assert.Null(viewport.ReferenceText);
        Assert.Equal("Pick center", viewport.ToolHint);
        Assert.Equal("Grid", viewport.SnapModeText);
    });

    [Fact]
    public Task CircleCenterCommitsAtPreviewedIntersection() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Circle,
            Points = [new(0, 0)],
            Radius = 100
        });
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(-150, 60), new(150, 60)]
        });
        var mouse = new Point(385, 143);
        window.MouseMove(mouse);
        Assert.Equal("Intersection", viewport.SnapModeText);
        Assert.Equal("X: 80   Y: 60", viewport.CursorPositionText);
        viewport.Layout!.ObjectSnaps &= ~ObjectSnapMode.Intersection;
        viewport.LayoutRevision++;
        Assert.Equal("Grid", viewport.SnapModeText);
        viewport.Layout.ObjectSnaps |= ObjectSnapMode.Intersection;
        viewport.LayoutRevision++;
        Assert.Equal("Intersection", viewport.SnapModeText);
        Click(window, mouse);
        Assert.Equal("Center  (80,60)", viewport.ReferenceText);
        Assert.True(viewport.SubmitCoordinate("@10,0").Completed);
        Assert.Equal(new CadPoint(80, 60), drawing.Entities[^1].Points[0]);
    });

    [Fact]
    public Task SnapsAndTrackingRecomputeWithStationaryPointer() => InViewport((window, viewport) =>
    {
        var layout = viewport.Layout!;
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(101, 48), new(250, 120)]
        });
        var mouse = new Point(404, 146);
        window.MouseMove(mouse);
        viewport.SubmitCoordinate("1,2");
        layout.OrthographicTracking = true;
        viewport.LayoutRevision++;
        Assert.Equal("Endpoint", viewport.SnapModeText);
        Assert.Equal("X: 101   Y: 48", viewport.CursorPositionText);
        layout.SnappingAidsEnabled = false;
        viewport.LayoutRevision++;
        Assert.Equal("Free", viewport.SnapModeText);
        Assert.Equal("X: 104   Y: 54", viewport.CursorPositionText);
        layout.SnappingAidsEnabled = true;
        viewport.LayoutRevision++;
        Assert.Equal("Endpoint", viewport.SnapModeText);
        layout.SnapToObjects = false;
        viewport.LayoutRevision++;
        Assert.Equal("Grid + Ortho", viewport.SnapModeText);
        Assert.Equal("X: 100   Y: 2", viewport.CursorPositionText);
        Assert.Equal("Radius  99 in", viewport.ToolHint);
        layout.OrthographicTracking = false;
        layout.PolarTracking = true;
        viewport.LayoutRevision++;
        Assert.Equal("Grid + Polar", viewport.SnapModeText);
        Assert.Equal("Radius  110.023 in", viewport.ToolHint);
        Assert.True(viewport.HandleEscape());
        Assert.Null(viewport.ReferenceText);
        Assert.Equal("Grid", viewport.SnapModeText);
        viewport.ActiveTool = "Select";
        Assert.Null(viewport.ToolHint);
        Assert.False(viewport.HasPointTarget);
        Assert.Equal("X: 104   Y: 54", viewport.CursorPositionText);
    });

    [Fact]
    public Task RectangleTabPreservesBothSidesAndAllowsRepeatedEdits() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Rectangle";
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(407, 127));
        window.KeyTextInput("82,5");
        Assert.Equal("X: 82.5   Y: 75", viewport.CursorPositionText);
        Press(window, PhysicalKey.Tab);
        Assert.True(viewport.IsFocused);
        Assert.Equal("W  82.5 in    H  75 in", viewport.ToolHint);
        window.KeyTextInput("34.25");
        Assert.Equal("W  82.5 in    H  34.25 in", viewport.ToolHint);
        using (var pixels = CapturePixels(window))
            Assert.True(pixels.GetPixel(382, 166) is { Red: < 150, Green: > 190, Blue: > 150 },
                "The preview crosshair should mark the typed opposite corner.");
        Press(window, PhysicalKey.Tab);
        Assert.Equal("82.5x34.25", viewport.CommandText);
        window.KeyTextInput("61");
        Assert.Equal("61x34.25", viewport.CommandText);
        Press(window, PhysicalKey.Tab);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal("61x34.2", viewport.CommandText);
        window.MouseMove(new Point(215, 260));
        Assert.Equal("X: -61   Y: -34.2", viewport.CursorPositionText);
        Press(window, PhysicalKey.Enter);
        var rectangle = Assert.Single(viewport.Drawing!.Entities);
        Assert.Equal(EntityKind.Rectangle, rectangle.Kind);
        Assert.Equal(RectangleGeometry.FromOppositeCorners(new(0, 0), new(-61, -34.2)), rectangle.Points);
        Assert.Empty(viewport.CommandText!);

        Click(window, new Point(300, 200));
        window.KeyTextInput("42");
        Assert.Equal("42", viewport.CommandText);
    });

    [Fact]
    public Task RectangleHeightFirstSnapsOnlyTheFreeAxisAndClickConfirms() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Rectangle";
        viewport.Layout!.OrthographicTracking = true;
        Click(window, new Point(300, 200));
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("17.125");
        window.MouseMove(new Point(242, 120));
        Assert.Equal("X: -50   Y: 17.125", viewport.CursorPositionText);
        window.MouseMove(new Point(415, 260));
        Assert.Equal("X: 125   Y: -17.125", viewport.CursorPositionText);
        Click(window, new Point(415, 260));
        var rectangle = Assert.Single(viewport.Drawing!.Entities);
        Assert.Equal(RectangleGeometry.FromOppositeCorners(new(0, 0), new(125, -17.125)), rectangle.Points);
        Assert.True(viewport.Layout.OrthographicTracking);
    });

    [Fact]
    public Task RectangleFixedWidthUsesTheObjectSnapHeightOnly() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(117, 62), new(195, 62)]
        });
        viewport.ActiveTool = "Rectangle";
        Click(window, new Point(300, 200));
        window.MouseMove(new Point(420, 136));
        window.KeyTextInput("80");
        Press(window, PhysicalKey.Tab);
        Assert.Equal("X: 80   Y: 62", viewport.CursorPositionText);
        window.KeyTextInput("25");
        Assert.Equal("X: 80   Y: 25", viewport.CursorPositionText);
        Press(window, PhysicalKey.Backspace);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal("X: 80   Y: 62", viewport.CursorPositionText);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(80, 62), drawing.Entities[1].Points[2]);
    });

    [Fact]
    public Task RectangleInvalidEntryKeepsTheCornerAndOtherDimension() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Rectangle";
        Click(window, new Point(300, 200));
        window.KeyTextInput("20");
        Press(window, PhysicalKey.Enter);
        Assert.Empty(viewport.Drawing!.Entities);
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("0");
        window.MouseMove(new Point(410, 145));
        Assert.Equal("X: 20   Y: 50", viewport.CursorPositionText);
        Press(window, PhysicalKey.Enter);
        Assert.Empty(viewport.Drawing.Entities);
        Press(window, PhysicalKey.Escape);
        Assert.Equal("Corner  (0,0)", viewport.ReferenceText);
        Assert.Empty(viewport.CommandText!);
        window.KeyTextInput("40");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("35");
        viewport.ActiveTool = "Line";
        Assert.Empty(viewport.CommandText!);
        Assert.Null(viewport.ReferenceText);
    });

    [Fact]
    public void RectangleSizeAndCoordinateInputRemainDistinct()
    {
        var viewport = new DrawingViewport
        {
            Drawing = new DrawingDocument { Layers = [new DrawingLayer()] },
            ActiveTool = "Rectangle"
        };
        Assert.False(viewport.SubmitCoordinate("12x5").Success);
        Assert.True(viewport.SubmitCoordinate("3,7").Success);
        foreach (var invalid in new[] { "0x12", "8x-5", "23x.", "3xx1", "3x1e999", "1e308x2", "5x", "x6" })
            Assert.False(viewport.SubmitCoordinate(invalid).Success);
        Assert.True(viewport.SubmitCoordinate("12.5×5").Completed);
        Assert.Equal(RectangleGeometry.FromOppositeCorners(new(3, 7), new(15.5, 12)), Assert.Single(viewport.Drawing.Entities).Points);
        Assert.True(viewport.SubmitCoordinate("3,7").Success);
        Assert.True(viewport.SubmitCoordinate("@-2,10").Completed);
        Assert.Equal(RectangleGeometry.FromOppositeCorners(new(3, 7), new(1, 17)), viewport.Drawing.Entities[1].Points);
    }

    [Fact]
    public Task RectanglePreviewFollowsTheSnappedCornerInAllDirections() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Rectangle";
        Click(window, new Point(300, 200));
        foreach (var (dx, dy) in new[] { (150, 100), (150, -100), (-150, -100), (-150, 100), (-150, 0), (0, 100) })
        {
            window.MouseMove(new Point(300 + dx + 3, 200 + dy + 4));
            Assert.Equal($"W  {Math.Abs(dx)} in    H  {Math.Abs(dy)} in", viewport.ToolHint);
            using var pixels = CapturePixels(window);
            // Look for a bright preview dash, not the dim full-width alignment guide.
            bool IsDash(int x, int y) => pixels.GetPixel(x, y) is { Green: > 125, Red: < 115 };
            if (dx != 0)
            {
                foreach (var y in new[] { 200, 200 + dy })
                    Assert.True(Enumerable.Range(300 + dx / 2 - 12, 24).Any(x => IsDash(x, y)),
                        $"Missing horizontal edge at y={y} for offset ({dx}, {dy})");
            }
            if (dy != 0)
            {
                foreach (var x in new[] { 300, 300 + dx })
                    Assert.True(Enumerable.Range(200 + dy / 2 - 12, 24).Any(y => IsDash(x, y)),
                        $"Missing vertical edge at x={x} for offset ({dx}, {dy})");
            }
        }
    });

    [Fact]
    public Task MeasurementsFollowTheCurrentToolAndReference() => InViewport((window, viewport) =>
    {
        viewport.Layout!.SnapToGrid = false;
        window.MouseMove(new Point(270, 160));
        Assert.Equal("Free", viewport.SnapModeText);
        viewport.ActiveTool = "Rectangle";
        viewport.SubmitCoordinate("0,0");
        Assert.Equal("W  30 in    H  40 in", viewport.ToolHint);
        viewport.ActiveTool = "Polyline";
        Assert.Null(viewport.ReferenceText);
        viewport.SubmitCoordinate("0,0");
        Assert.Equal("Length  50 in    126.87°", viewport.ToolHint);
        viewport.SubmitCoordinate("-30,0");
        Assert.Equal("Vertex 2  (-30,0)", viewport.ReferenceText);
        Assert.Equal("Length  40 in    90°", viewport.ToolHint);
        viewport.ActiveTool = "Arc";
        viewport.ArcOrder = ArcPointOrder.StartMidEnd;
        viewport.SubmitCoordinate("-50,0");
        viewport.SubmitCoordinate("0,50");
        window.MouseMove(new Point(350, 200));
        Assert.Equal("Radius  50 in    -180°", viewport.ToolHint);
        viewport.Drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        Assert.Null(viewport.ReferenceText);
        Assert.Equal("Pick start point", viewport.ToolHint);
    });

    [Fact]
    public Task TrackingChangesKeepTheTransformSelectionAndEditablePivot() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var locked = new DrawingLayer { IsLocked = true };
        drawing.Layers.Add(locked);
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(-50, 0), new(50, 0)]
        });
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = locked.Id,
            Kind = EntityKind.Line,
            Points = [new(100, 0), new(150, 0)]
        });
        viewport.ActiveTool = "Select";
        window.MouseDown(new Point(200, 150), MouseButton.Left);
        window.MouseMove(new Point(500, 250));
        window.MouseUp(new Point(500, 250), MouseButton.Left);
        viewport.ActiveTool = "Scale";
        Assert.True(viewport.SubmitCoordinate("50,0").Success);
        window.MouseMove(new Point(300, 100));
        Assert.Equal("Scale  2×", viewport.ToolHint);
        viewport.ActiveTool = "Rotate";
        Assert.True(viewport.SubmitCoordinate("50,0").Success);
        viewport.Layout!.SnapToGrid = false;
        viewport.LayoutRevision++;
        Assert.Equal("Rotation  90°", viewport.ToolHint);
        EntityTransformRequestedEventArgs? request = null;
        viewport.TransformRequested += (_, args) => request = args;
        Click(window, new Point(300, 100));
        Assert.NotNull(request);
        Assert.Equal(2, request.EntityIds.Count);
        Assert.Equal(new CadPoint(0, 100), request.Target);
    });

    [Fact]
    public Task PanSuppressesFeedbackAndZoomResolvesTheTargetAgain() => InViewport((window, viewport) =>
    {
        viewport.SubmitCoordinate("0,0");
        var mouse = new Point(395, 180);
        window.MouseMove(mouse);
        window.MouseDown(mouse, MouseButton.Middle);
        Assert.False(viewport.HasPointTarget);
        Assert.Null(viewport.ToolHint);
        mouse = new Point(415, 150);
        window.MouseMove(mouse, RawInputModifiers.MiddleMouseButton);
        window.MouseUp(mouse, MouseButton.Middle);
        Assert.Equal("X: 100   Y: 25", viewport.CursorPositionText);
        window.MouseWheel(mouse, new Vector(0, 1));
        Assert.Equal("Radius  103.078 in", viewport.ToolHint);
        Assert.Equal("Grid", viewport.SnapModeText);
        window.MouseMove(new Point(598, 398));
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        window.MouseMove(new Point(620, 420));
        Assert.False(viewport.HasPointTarget);
        Assert.Null(viewport.ToolHint);
        Assert.Equal("Center  (0,0)", viewport.ReferenceText);
    });
}
