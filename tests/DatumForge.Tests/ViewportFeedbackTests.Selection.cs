using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.App.Controls;
using DatumForge.Core.Models;
using SelectionCursor = DatumForge.App.Controls.DrawingViewport.SelectionCursorKind;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task StationaryHoverFollowsLabelThroughZoomAndBack(bool indexed) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        if (indexed) AddDistantLines(drawing);
        drawing.Entities.Add(new DrawingEntity
        {
            Kind = EntityKind.Leader,
            LayerId = drawing.Layers[0].Id,
            Text = "Note",
            Points = [new(-12, 2), new(-4, 2)]
        });
        viewport.RevisionToken++;
        using var initial = CapturePixels(window);
        window.MouseMove(Assert.Single(viewport.PaintedLabels).Bounds.TopRight - new Point(9, -6));
        var highlight = new SkiaSharp.SKColor(0x67, 0xD6, 0xAD);
        using var before = CapturePixels(window);
        Assert.Equal(highlight, before.GetPixel(220, 180));
        Assert.Null(viewport.Navigate("400"));
        using var after = CapturePixels(window);
        Assert.NotEqual(highlight, after.GetPixel(268, 192));
        Assert.Null(viewport.Navigate("PreviousView"));
        using var restored = CapturePixels(window);
        Assert.Equal(highlight, restored.GetPixel(220, 180));
    });

    [Theory]
    [InlineData(DrawingUnits.Millimeters, 4)]
    [InlineData(DrawingUnits.Meters, 10)]
    [InlineData(DrawingUnits.Inches, 20)]
    [InlineData(DrawingUnits.Millimeters, 40)]
    public Task RadiusCrossScalesAndPicksAtItsTip(DrawingUnits units, int pixelsPerMm) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        var drawing = viewport.Drawing!;
        drawing.Units = units;
        var mm = 1 / units.MillimetersPerUnit();
        var zoom = pixelsPerMm / mm;
        viewport.Layout = new LayoutDefinition { ShowGrid = false, ShowLineWeights = false, Zoom = zoom };
        var center = new CadPoint(-100 / zoom, 60 / zoom);
        AddDistantLines(drawing);
        var entity = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            DimensionKind = DimensionKind.Radius,
            Radius = 5 * mm,
            Points = [center, new(center.X + 9 * mm, center.Y)]
        };
        drawing.Entities.Add(entity);
        viewport.RevisionToken++;
        using var frame = CapturePixels(window);
        Assert.Equal(2 * pixelsPerMm, Enumerable.Range(0, 400).Count(y => frame.GetPixel(200, y).Red > 80));
        var tip = new Point(200, 140.5 - pixelsPerMm);
        window.MouseMove(tip);
        using var hover = CapturePixels(window);
        // Sample away from the pointer and the origin axes.
        Assert.Equal(new SkiaSharp.SKColor(0x67, 0xD6, 0xAD), hover.GetPixel(200 + 7 * pixelsPerMm, 140));
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        Click(window, tip);
        Assert.Equal(entity.Id, Assert.Single(selection!));
    });

    [Theory]
    [InlineData(EntityKind.Dimension, DimensionKind.Linear, 0)]
    [InlineData(EntityKind.Dimension, DimensionKind.Angular, 0)]
    [InlineData(EntityKind.Dimension, DimensionKind.Radius, 0)]
    [InlineData(EntityKind.Dimension, DimensionKind.Diameter, 0)]
    [InlineData(EntityKind.Leader, DimensionKind.Linear, 0)]
    [InlineData(EntityKind.Leader, DimensionKind.Linear, 4)]
    [InlineData(EntityKind.Leader, DimensionKind.Linear, 128)]
    public Task SelectionWindowsIncludeAnnotationText(EntityKind kind, DimensionKind dimension, int holes) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        // Leave room to the right of the elbow for callouts with different font metrics.
        var leader = kind == EntityKind.Leader;
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10, Pan = leader ? new(-12, 0) : default };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        AddDistantLines(drawing);
        var entity = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = kind,
            DimensionKind = dimension,
            HoleCount = holes,
            Text = "Note",
            Radius = dimension == DimensionKind.Angular ? 6 : 5,
            Points = dimension == DimensionKind.Angular ? [new(7, 0), default, new(0, 7)] : [new(-5, 0), new(5, 0)]
        };
        drawing.Entities.Add(entity);
        viewport.RevisionToken++;
        using var frame = CapturePixels(window);
        var label = Assert.Single(viewport.PaintedLabels).Bounds;
        var center = label.Center;
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        void Drag(Point start, Point end)
        {
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end);
            window.MouseUp(end, MouseButton.Left);
        }
        Drag(center + new Point(7, 6), center - new Point(7, 6));
        Assert.Equal(entity.Id, Assert.Single(selection!));
        var fullWindow = new Rect(viewport.Bounds.Size).Deflate(20);
        Assert.True(fullWindow.Contains(label), $"Selection window {fullWindow} must contain label {label}.");
        if (leader)
            Drag(fullWindow.TopLeft, new(label.Right - 5, fullWindow.Bottom));
        else
            Drag(new(180, dimension == DimensionKind.Angular ? 110 : 180), new(392, 225));
        Assert.Empty(selection!);
        Drag(fullWindow.TopLeft, fullWindow.BottomRight);
        Assert.Equal(entity.Id, Assert.Single(selection!));
    });

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(true, 90)]
    public Task UnmeasuredLetteringUsesPaintedWidthsForPickingAndFit(bool indexed, int angle) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        if (indexed) AddDistantLines(drawing);
        var wide = new DrawingEntity
        {
            Kind = EntityKind.Text,
            LayerId = drawing.Layers[0].Id,
            Text = "WWWW",
            TextHeight = 3.5,
            TextRotationDegrees = angle,
            Points = [default]
        };
        var narrow = new DrawingEntity
        {
            Kind = EntityKind.Text,
            LayerId = wide.LayerId,
            Text = "iiiiiiii",
            TextHeight = 3.5,
            Points = [new(0, -8)]
        };
        drawing.Entities.AddRange([wide, narrow]);
        viewport.RevisionToken++;
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        // Probe the last glyph and the whitespace beyond the narrow line using the actual font.
        var width = DrawingViewport.MeasureLetteringInEms(wide.Text) * wide.TextHeight;
        var widePixels = width * viewport.Layout.Zoom;
        var narrowPixels = DrawingViewport.MeasureLetteringInEms(narrow.Text) * narrow.TextHeight * viewport.Layout.Zoom;
        var lastLetter = angle == 0 ? new Point(300 + widePixels - 5, 180) : new Point(280, 200 - widePixels + 5);
        Click(window, lastLetter);
        Assert.Equal(wide.Id, Assert.Single(selection!));
        Click(window, new(300 + narrowPixels + 12, 260));
        Assert.Empty(selection!);
        window.MouseDown(lastLetter + new Point(6, 6), MouseButton.Left);
        window.MouseMove(lastLetter - new Point(6, 6));
        window.MouseUp(lastLetter - new Point(6, 6), MouseButton.Left);
        Assert.Equal(wide.Id, Assert.Single(selection!));
        Assert.Null(viewport.Navigate("ZoomSelection"));
        var available = angle == 0 ? viewport.Bounds.Width : viewport.Bounds.Height;
        Assert.Equal(0.9 * available, width * viewport.Layout.Zoom, 6);
        Assert.Null(wide.TextPlacement);
    });

    [Fact]
    public Task InvisibleTextAndTransparentDimensionsLetClicksThrough() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 40 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        var layer = drawing.Layers[0];
        var transparent = new DrawingLayer { Opacity = 0 };
        drawing.Layers.Add(transparent);
        var line = new DrawingEntity { Kind = EntityKind.Line, LayerId = layer.Id, Points = [new(-5, 0), new(5, 0)] };
        drawing.Entities.AddRange([line,
            new() { Kind = EntityKind.Text, LayerId = layer.Id, Points = [default], Text = "A", TextHeight = .01 },
            new() { Kind = EntityKind.Dimension, LayerId = transparent.Id, Points = [new(-5, 0), new(5, 0)] }]);
        using var frame = CapturePixels(window);
        Assert.Empty(viewport.PaintedLabels);
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        Click(window, new(300, 200));
        Assert.Equal(line.Id, Assert.Single(selection!));
    });

    [Theory]
    [InlineData(EntityKind.Leader, 320, 200)]
    [InlineData(EntityKind.Dimension, 300, 211)]
    public Task TinySpansStillPaintSelectableDecorations(EntityKind kind, int x, int y) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        var entity = new DrawingEntity { Kind = kind, LayerId = drawing.Layers[0].Id, Points = [default, new(.0001, 0)], Text = "A" };
        drawing.Entities.Add(entity);
        using var frame = CapturePixels(window);
        Assert.True(frame.GetPixel(x, y).Green > 80);
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        Click(window, new(x, y));
        Assert.Equal(entity.Id, Assert.Single(selection!));
    });

    [Theory]
    [InlineData(DimensionKind.Linear, 100, 169, false)] // Short mark above the dimension line.
    [InlineData(DimensionKind.Linear, 500, 191, false)] // Long extension past the line.
    [InlineData(DimensionKind.Linear, 120, 172, false)] // Open arrow wing.
    [InlineData(DimensionKind.Linear, 480, 184, true)]  // Inside the opposite arrow.
    [InlineData(DimensionKind.Angular, 460, 200, false)] // Beyond the reference point.
    [InlineData(DimensionKind.Angular, 300, 90, false)]  // Beyond the arc.
    [InlineData(DimensionKind.Angular, 408, 180, false)]
    [InlineData(DimensionKind.Angular, 320, 96, true)]
    public Task HoverAndClickPickDimensionExtensionsAndArrows(DimensionKind kind, int x, int y, bool filled) =>
        InViewport((window, viewport) =>
        {
            viewport.ActiveTool = "Select";
            viewport.Layout = new LayoutDefinition { ShowGrid = false, ShowLineWeights = false, Zoom = 10000 };
            var drawing = viewport.Drawing!;
            drawing.Units = DrawingUnits.Meters;
            drawing.DimensionStyle = new(FilledArrows: filled);
            AddDistantLines(drawing);
            var linear = kind == DimensionKind.Linear;
            var dimension = new DrawingEntity
            {
                LayerId = drawing.Layers[0].Id,
                Kind = EntityKind.Dimension,
                DimensionKind = kind,
                Points = linear ? [new(-.020, 0), new(.020, .012)] : [new(.015, 0), new(0, 0), new(0, .005)],
                DimensionAxisDegrees = linear ? 0 : null,
                DimensionOffset = linear ? .002 : 0,
                Radius = linear ? 0 : .010
            };
            drawing.Entities.Add(dimension);
            IReadOnlyCollection<Guid>? selection = null;
            viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
            var point = new Point(x, y);
            using var initial = CapturePixels(window);
            Assert.False(Assert.Single(viewport.PaintedLabels).Bounds.Contains(point));
            window.MouseMove(point);
            using var hover = CapturePixels(window);
            var highlight = new SkiaSharp.SKColor(0x67, 0xD6, 0xAD);
            Assert.Equal(highlight, linear ? hover.GetPixel(180, 180) : hover.GetPixel(370, 200));
            Click(window, point);
            Assert.Equal(dimension.Id, Assert.Single(selection!));
        });

    [Theory]
    [InlineData(EntityKind.Leader, DimensionKind.Linear, 1, false)]
    [InlineData(EntityKind.Leader, DimensionKind.Linear, -1, true)]
    [InlineData(EntityKind.Dimension, DimensionKind.Radius, -1, false)]
    [InlineData(EntityKind.Dimension, DimensionKind.Radius, 1, true)]
    [InlineData(EntityKind.Dimension, DimensionKind.Diameter, 1, false)]
    [InlineData(EntityKind.Dimension, DimensionKind.Diameter, -1, true)]
    public Task HoverAndClickPickTheHorizontalLeaderExtension(EntityKind kind, DimensionKind dimension, int side, bool indexed) =>
        InViewport((window, viewport) =>
        {
            viewport.ActiveTool = "Select";
            viewport.Layout = new LayoutDefinition { ShowGrid = false, ShowLineWeights = false, Zoom = 10000 };
            var drawing = viewport.Drawing!;
            drawing.Units = DrawingUnits.Meters;
            if (indexed) AddDistantLines(drawing);
            var annotation = new DrawingEntity
            {
                LayerId = drawing.Layers[0].Id,
                Kind = kind,
                DimensionKind = dimension,
                Text = "Note",
                HoleCount = kind == EntityKind.Leader && indexed ? 4 : 0,
                Radius = .0045,
                Points = [new(-side * .006, .009), new(0, .003)]
            };
            drawing.Entities.Add(annotation);
            IReadOnlyCollection<Guid>? selection = null;
            viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
            var point = new Point(300 + side * 15, 170);
            using var initial = CapturePixels(window);
            Assert.False(Assert.Single(viewport.PaintedLabels).Bounds.Contains(point));
            window.MouseMove(point);
            using var hover = CapturePixels(window);
            var highlight = new SkiaSharp.SKColor(0x67, 0xD6, 0xAD);
            Assert.Equal(highlight, hover.GetPixel((int)point.X, 170));
            Assert.Equal(highlight, hover.GetPixel(300 - side * 15, 155));
            Click(window, point);
            Assert.Equal(annotation.Id, Assert.Single(selection!));
        });

    [Theory]
    [InlineData(1, 12)]
    [InlineData(1.25, 15)]
    [InlineData(1.5, 18)]
    [InlineData(2, 24)]
    public Task SelectionCrosshairMarksTheExactHotspotAndLeavesAGap(double scale, int radius) => InViewport((_, _) =>
    {
        using var bitmap = DrawingViewport.CreateSelectionCrosshair(scale, out var hotspot);
        using var stream = new MemoryStream();
        bitmap.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        using var pixels = SkiaSharp.SKBitmap.Decode(stream.ToArray());
        var center = pixels.Width / 2;
        Assert.Equal(new PixelPoint(center, center), hotspot);
        Assert.Equal(SkiaSharp.SKColors.White, pixels.GetPixel(center, center));
        Assert.Equal(0, pixels.GetPixel(0, 0).Alpha);
        foreach (var direction in new[] { -1, 1 })
        {
            Assert.Equal(SkiaSharp.SKColors.Black, pixels.GetPixel(center + direction, center));
            Assert.Equal(0, pixels.GetPixel(center + direction * 3, center).Alpha);
            Assert.Equal(0, pixels.GetPixel(center, center + direction * 3).Alpha);
            var edge = center + direction * radius;
            Assert.Equal(SkiaSharp.SKColors.White, pixels.GetPixel(center, edge));
            Assert.Equal(SkiaSharp.SKColors.White, pixels.GetPixel(edge, center));
            Assert.Equal(SkiaSharp.SKColors.Black, pixels.GetPixel(edge, center + 1));
            Assert.Equal(SkiaSharp.SKColors.Black, pixels.GetPixel(center - 1, edge));
        }
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public Task SelectionCursorVariantsKeepTheSameAimAndDistinctSymbols(double scale) => InViewport((_, _) =>
    {
        var variants = new List<byte[]>();
        using var baseline = DrawingViewport.CreateSelectionCrosshair(scale, out var center);
        foreach (var kind in Enum.GetValues<SelectionCursor>())
        {
            using var bitmap = DrawingViewport.CreateSelectionCrosshair(scale, out var hotspot, kind);
            Assert.Equal(center, hotspot);
            Assert.Equal(baseline.PixelSize, bitmap.PixelSize);
            using var stream = new MemoryStream();
            bitmap.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var pixels = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            Assert.Equal(SkiaSharp.SKColors.White, pixels.GetPixel(center.X, center.Y));
            Assert.Equal(0, pixels.GetPixel(center.X + 2, center.Y + 2).Alpha);
            var data = pixels.Bytes;
            Assert.DoesNotContain(variants, prior => prior.AsSpan().SequenceEqual(data));
            variants.Add(data);

            var x = center.X + (int)(10 * scale);
            var y = center.Y + (int)(6 * scale);
            if (kind == SelectionCursor.Add) Assert.True(pixels.GetPixel(x, y).Green > 150);
            if (kind == SelectionCursor.Remove) Assert.Equal(0, pixels.GetPixel(x, y).Alpha);
        }
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    public Task CrossingBadgeKeepsFourCornersAndBreaksEachSide(double scale) => InViewport((_, _) =>
    {
        using var bitmap = DrawingViewport.CreateSelectionCrosshair(scale, out var center, SelectionCursor.Crossing);
        using var stream = new MemoryStream();
        bitmap.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        using var pixels = SkiaSharp.SKBitmap.Decode(stream.ToArray());
        SkiaSharp.SKColor Badge(double x, double y) =>
            pixels.GetPixel(center.X + (int)(x * scale), center.Y + (int)(y * scale));

        foreach (var x in new[] { 5, 14 })
        {
            Assert.True(Badge(x, 6).Green > 150);
            Assert.True(Badge(x, 14).Green > 150);
            Assert.Equal(SkiaSharp.SKColors.Black, Badge(x, 10));
        }
        Assert.Equal(SkiaSharp.SKColors.Black, Badge(9.5, 6));
        Assert.Equal(SkiaSharp.SKColors.Black, Badge(9.5, 14));
        Assert.Equal(0, Badge(9.5, 10).Alpha);
    });

    [Fact]
    public Task SelectionWindowCursorsFollowDragDirectionAndRestoreTheCrosshair() => InViewport((window, viewport) =>
    {
        AddGripLine(viewport);
        window.MouseMove(new(40, 40));
        var crosshair = viewport.Cursor;
        Assert.NotNull(crosshair);
        Assert.Equal(SelectionCursor.Idle, viewport.ResolveSelectionCursor());
        window.MouseDown(new(40, 40), MouseButton.Left);
        window.MouseMove(new(42, 40));
        Assert.Same(crosshair, viewport.Cursor);
        window.MouseMove(new(120, 120));
        var enclosure = viewport.Cursor;
        Assert.NotSame(crosshair, enclosure);
        Assert.Equal(SelectionCursor.Window, viewport.ResolveSelectionCursor());
        window.MouseMove(new(20, 120));
        Assert.NotSame(enclosure, viewport.Cursor);
        Assert.Equal(SelectionCursor.Crossing, viewport.ResolveSelectionCursor());
        window.MouseMove(new(120, 120));
        Assert.Same(enclosure, viewport.Cursor);
        window.MouseUp(new(120, 120), MouseButton.Left);
        Assert.Same(crosshair, viewport.Cursor);
        Assert.Null(viewport.Navigate("200"));
        Assert.Same(crosshair, viewport.Cursor);
        Assert.Null(viewport.Navigate("100"));
        window.MouseMove(new(250, 200));
        var hover = viewport.Cursor;
        Assert.NotSame(crosshair, hover);
        Assert.Equal(SelectionCursor.Hover, viewport.ResolveSelectionCursor());
        Click(window, new(250, 200));
        window.MouseMove(new(200, 200));
        var grip = viewport.Cursor;
        Assert.Equal(SelectionCursor.GripPoint, viewport.ResolveSelectionCursor());
        Assert.NotSame(hover, grip);
        window.MouseDown(new(200, 200), MouseButton.Middle);
        Assert.NotSame(grip, viewport.Cursor);
        window.MouseUp(new(200, 200), MouseButton.Middle);
        Assert.Same(grip, viewport.Cursor);
        viewport.ClearSelection();
        Assert.Same(hover, viewport.Cursor);
        viewport.ActiveTool = "Move";
        var move = viewport.Cursor;
        Assert.NotSame(hover, move);
        Assert.Equal(SelectionCursor.Hover, viewport.ResolveSelectionCursor());
        Click(window, new(250, 200));
        Assert.Same(move, viewport.Cursor);
        Press(window, PhysicalKey.Enter);
        Assert.True(viewport.HasPointTarget);
        Assert.NotSame(move, viewport.Cursor);
        viewport.ActiveTool = "Select";
        Assert.Same(hover, viewport.Cursor);
        window.MouseMove(new(-10, -10));
        Assert.Null(viewport.Cursor);
    });

    [Theory]
    [InlineData(PhysicalKey.ControlLeft, RawInputModifiers.Control)]
    [InlineData(PhysicalKey.ShiftRight, RawInputModifiers.Shift)]
    public Task ModifierCursorTracksTheNextToggleWithoutMouseMovement(PhysicalKey key, RawInputModifiers modifier)
        => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        viewport.Focus();
        var point = new Point(250, 200);
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        window.MouseMove(point);
        var hover = viewport.Cursor;
        window.KeyPressQwerty(key, modifier);
        var add = viewport.Cursor;
        Assert.Equal(SelectionCursor.Add, viewport.ResolveSelectionCursor());
        Assert.NotSame(hover, add);
        window.MouseDown(point, MouseButton.Left, modifier);
        window.MouseMove(new(251, 200), modifier | RawInputModifiers.LeftMouseButton);
        Assert.Same(add, viewport.Cursor);
        window.MouseUp(point, MouseButton.Left, modifier);
        Assert.Equal(line.Id, Assert.Single(selection!));
        Assert.Equal(SelectionCursor.Remove, viewport.ResolveSelectionCursor());
        Assert.NotSame(add, viewport.Cursor);
        window.MouseDown(point, MouseButton.Left, modifier);
        window.MouseUp(point, MouseButton.Left, modifier);
        Assert.Empty(selection!);
        Assert.Same(add, viewport.Cursor);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Assert.Same(hover, viewport.Cursor);
    });

    [Fact]
    public Task SelectionCursorRestoresTheCurrentModifierAfterCancellingADrag() => InViewport((window, viewport) =>
    {
        AddGripLine(viewport);
        window.MouseMove(new(250, 200));
        var hover = viewport.Cursor;
        window.MouseDown(new(350, 150), MouseButton.Left);
        window.MouseMove(new(250, 200), RawInputModifiers.LeftMouseButton);
        var crossing = viewport.Cursor;
        window.KeyPressQwerty(PhysicalKey.ControlLeft, RawInputModifiers.Control);
        Assert.Same(crossing, viewport.Cursor);
        Assert.True(viewport.HandleEscape());
        Assert.Equal(SelectionCursor.Add, viewport.ResolveSelectionCursor());
        Assert.NotSame(crossing, viewport.Cursor);
        window.MouseUp(new(250, 200), MouseButton.Left, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.ControlLeft, RawInputModifiers.None);
        Assert.Same(hover, viewport.Cursor);
    });

    [Fact]
    public Task SelectionCursorUsesTheSameLockedLayerAndTargetRulesAsPicking() => InViewport((window, viewport) =>
    {
        var line = AddGripLine(viewport);
        var drawing = viewport.Drawing!;
        window.MouseMove(new(250, 200));
        var hover = viewport.Cursor;
        drawing.Layers[0].IsLocked = true;
        viewport.RevisionToken++;
        Assert.Equal(SelectionCursor.Locked, viewport.ResolveSelectionCursor());
        Assert.NotSame(hover, viewport.Cursor);
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        Click(window, new(250, 200));
        Assert.Equal(line.Id, Assert.Single(selection!));
        viewport.ClearSelection();
        viewport.ActiveTool = "Move";
        Assert.Equal(SelectionCursor.Idle, viewport.ResolveSelectionCursor());
        var editable = new DrawingLayer();
        drawing.Layers.Add(editable);
        drawing.Entities.Insert(0, new DrawingEntity { LayerId = editable.Id, Points = [.. line.Points] });
        viewport.RevisionToken++;
        var move = viewport.Cursor;
        Assert.Equal(SelectionCursor.Hover, viewport.ResolveSelectionCursor());
        Assert.NotSame(hover, move);
        viewport.ActiveTool = "Split";
        window.MouseMove(new(250, 200), RawInputModifiers.Control);
        Assert.Equal(SelectionCursor.Hover, viewport.ResolveSelectionCursor());
        Assert.NotSame(move, viewport.Cursor);
        viewport.ActiveTool = "Select";
        window.MouseMove(new(250, 200));
        Assert.Equal(SelectionCursor.Locked, viewport.ResolveSelectionCursor());
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task ZoomedOutHoverAndClickChooseTheNearestLine(bool indexed, bool reverse) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 0.25 };
        var drawing = viewport.Drawing!;
        if (indexed) AddDistantLines(drawing);
        DrawingEntity Line(double y) => new()
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(-800, y), new(800, y)]
        };
        var first = Line(0);
        var second = Line(-24);
        drawing.Entities.AddRange(reverse ? [second, first] : [first, second]);
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;

        void Check(int y, DrawingEntity? expected)
        {
            var point = new Point(400, y);
            window.MouseMove(point);
            using var frame = CapturePixels(window);
            var highlight = new SkiaSharp.SKColor(0x67, 0xD6, 0xAD);
            Assert.Equal(expected == first, frame.GetPixel(400, 200) == highlight);
            var secondRow = 200 - (int)(second.Points[0].Y * viewport.Layout.Zoom);
            Assert.Equal(expected == second, frame.GetPixel(400, secondRow) == highlight);
            Click(window, point);
            if (expected is null) Assert.Empty(selection!);
            else Assert.Equal(expected.Id, Assert.Single(selection!));
            viewport.ClearSelection();
        }

        Check(200, first);
        Check(206, second);
        Check(196, null);
        Check(197, first);
        Check(203, reverse ? first : second);

        // Four pixels apart, both are eligible even one pixel from the nearer line.
        second.Points = [new(-800, -16), new(800, -16)];
        viewport.RevisionToken++;
        Check(201, first);
        Check(203, second);
    });

    [Fact]
    public Task OverlappingLeaderLabelsStayAnchoredAndPickTheTopmostLabel() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 6 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        var layer = drawing.Layers[0].Id;
        drawing.Entities.AddRange([
            new() { LayerId = layer, Kind = EntityKind.Text, Text = "Caption", TextHeight = 5, Points = [new(4, -2)] },
            new() { LayerId = layer, Kind = EntityKind.Leader, Text = "Left", Points = [new(-10, 5), new(0, 0)] },
            new() { LayerId = layer, Kind = EntityKind.Leader, Text = "Last", Points = [new(-10, -5), new(0, 0)] }
        ]);
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        using var frame = CapturePixels(window);
        Assert.Equal(2, viewport.PaintedLabels.Count);
        var box = viewport.PaintedLabels[0].Bounds;
        Assert.Equal(box.Left, viewport.PaintedLabels[1].Bounds.Left, 8);
        Assert.True(viewport.PaintedLabels[1].Bounds.Contains(box.Center));
        Assert.Equal(200, box.Center.Y, 8);
        Click(window, box.Center);
        Assert.Equal(drawing.Entities[^1].Id, Assert.Single(selection!));
    });

    [Fact]
    public Task DirectHitsOnDimensionLabelsRespectPaintOrder() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        drawing.DimensionStyle = new() { LabelHeightMm = 10 };
        AddDistantLines(drawing);
        var label = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            Points = [new(-140, 50), new(60, 50)]
        };
        var line = new DrawingEntity
        {
            LayerId = label.LayerId,
            Kind = EntityKind.Line,
            Points = [new(-140, 62), new(60, 62)]
        };
        drawing.Entities.AddRange([label, line]);
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        using var frame = CapturePixels(window);
        Click(window, new Point(260, 138));
        Assert.Equal(line.Id, Assert.Single(selection!));
        Click(window, new Point(260, 140));
        Assert.Equal(label.Id, Assert.Single(selection!));
        drawing.Entities.Reverse();
        viewport.RevisionToken++;
        using var reversed = CapturePixels(window);
        Click(window, new Point(260, 138));
        Assert.Equal(label.Id, Assert.Single(selection!));
    });

    [Theory]
    [InlineData(EntityKind.Line)]
    [InlineData(EntityKind.Polyline)]
    [InlineData(EntityKind.Rectangle)]
    [InlineData(EntityKind.Circle)]
    [InlineData(EntityKind.Arc)]
    [InlineData(EntityKind.Dimension, DimensionKind.Linear)]
    [InlineData(EntityKind.Dimension, DimensionKind.Radius)]
    [InlineData(EntityKind.Dimension, DimensionKind.Diameter)]
    [InlineData(EntityKind.Dimension, DimensionKind.Angular)]
    public Task PickingCoversThePaintedStrokeOnEachLayer(EntityKind kind, DimensionKind dimension = DimensionKind.Linear)
        => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 40, ScaleLineWeights = true };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        var thick = drawing.Layers[0];
        thick.LineWeightMm = 0.75;
        thick.Color = "#FF0000";
        var thin = new DrawingLayer { LineWeightMm = 0.025 };
        drawing.Layers.Add(thin);

        // Every path runs horizontally through (2, 0), away from labels and grips.
        var entity = new DrawingEntity
        {
            LayerId = thick.Id,
            Kind = kind,
            DimensionKind = dimension,
            Radius = 3,
            Points = kind switch
            {
                EntityKind.Polyline => [new(-4, -2), new(-4, 0), new(6, 0)],
                EntityKind.Rectangle => [new(-4, -2), new(6, 0)],
                EntityKind.Circle => [new(2, -3)],
                EntityKind.Arc => [new(-1, -3), new(2, 0), new(5, -3)],
                EntityKind.Dimension when dimension == DimensionKind.Angular => [new(5, -3), new(2, -3), new(2, -6)],
                _ => [new(-4, 0), new(6, 0)]
            }
        };
        drawing.Entities.Add(entity);
        var top = new DrawingEntity { LayerId = thin.Id, Kind = EntityKind.Line, Points = [new(-4, 0), new(6, 0)] };
        drawing.Entities.Add(top);
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;

        void CheckPicks()
        {
            // The 30-pixel stroke stays selectable right up to its edge.
            using var frame = CapturePixels(window);
            Assert.Equal(SkiaSharp.SKColors.Red, frame.GetPixel(380, 186));
            Click(window, new Point(380, 186));
            Assert.Equal(entity.Id, Assert.Single(selection!));
            Click(window, new Point(380, 184));
            Assert.Empty(selection!);
            Click(window, new Point(380, 192));
            Assert.Equal(entity.Id, Assert.Single(selection!));
            // Start fresh at each point so a circle or arc grip cannot intercept the click.
            viewport.ClearSelection();
            // Two pixels from the center, only the wider stroke covers the pointer.
            Click(window, new Point(380, 198));
            Assert.Equal(entity.Id, Assert.Single(selection!));
            viewport.ClearSelection();
            Click(window, new Point(380, 200));
            Assert.Equal(top.Id, Assert.Single(selection!));
            viewport.ClearSelection();
            window.MouseMove(new Point(20, 380));
        }

        CheckPicks();
        AddDistantLines(drawing);
        viewport.RevisionToken++;
        CheckPicks();
    });

    [Theory]
    [InlineData(DrawingUnits.Millimeters)]
    [InlineData(DrawingUnits.Centimeters)]
    [InlineData(DrawingUnits.Meters)]
    [InlineData(DrawingUnits.Inches)]
    [InlineData(DrawingUnits.Feet)]
    public Task ScaledWeightsUsePhysicalMillimeters(DrawingUnits units) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        var drawing = viewport.Drawing!;
        drawing.Units = units;
        var scale = units.MillimetersPerUnit();
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 40 * scale, ScaleLineWeights = true };
        var layer = drawing.Layers[0];
        layer.Color = "#FF0000";
        layer.LineWeightMm = 0.25;
        var line = new DrawingEntity { LayerId = layer.Id, Kind = EntityKind.Line, Points = [new(-10 / scale, 0), new(10 / scale, 0)] };
        drawing.Entities.Add(line);
        AddDistantLines(drawing);
        viewport.RevisionToken++;
        using var frame = CapturePixels(window);
        Assert.Equal(10, Enumerable.Range(0, 400).Count(y => frame.GetPixel(380, y) == SkiaSharp.SKColors.Red));
        IReadOnlyCollection<Guid>? selection = null;
        viewport.SelectionChanged += (_, args) => selection = args.EntityIds;
        Click(window, new(380, 196));
        Assert.Equal(line.Id, Assert.Single(selection!));
        Click(window, new(380, 194));
        Assert.Empty(selection!);
    });

    [Fact]
    public Task HoverTracksLineWeightChangesUnderAStationaryPointer() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 12, ScaleLineWeights = true };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        var layer = drawing.Layers[0];
        layer.Color = "#FF0000";
        drawing.Entities.Add(new DrawingEntity { LayerId = layer.Id, Kind = EntityKind.Line, Points = [new(-50, 0), new(50, 0)] });
        window.MouseMove(new Point(380, 190));

        SkiaSharp.SKColor StrokeColor()
        {
            using var frame = CapturePixels(window);
            return frame.GetPixel(400, 200);
        }

        Assert.Equal(SkiaSharp.SKColors.Red, StrokeColor());
        layer.LineWeightMm = 2;
        viewport.LayerStyleRevision++;
        Assert.Equal(new SkiaSharp.SKColor(0x67, 0xD6, 0xAD), StrokeColor());
        viewport.Layout.ShowLineWeights = false;
        viewport.LayoutRevision++;
        var unweighted = StrokeColor();
        Assert.True(unweighted.Red > unweighted.Green);
    });

    [Fact]
    public Task ClickAndWindowSelectionShareToggleAndCancellationBehavior() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        var drawing = viewport.Drawing!;
        DrawingEntity Line(double y) => new()
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(-200, y), new(-100, y)]
        };
        var first = Line(100);
        var second = Line(-40);
        drawing.Entities.AddRange([first, second]);

        var changes = new List<IReadOnlyCollection<Guid>>();
        viewport.SelectionChanged += (_, args) => changes.Add(args.EntityIds);
        var top = new Point(150, 100);
        var bottom = new Point(150, 240);
        Click(window, top);
        Assert.Equal(first.Id, Assert.Single(changes[0]));

        window.MouseDown(bottom, MouseButton.Left, RawInputModifiers.Control);
        window.MouseUp(bottom, MouseButton.Left);
        Assert.Equal(2, changes[1].Count);
        Assert.Contains(first.Id, changes[1]);
        Assert.Contains(second.Id, changes[1]);

        // A left-to-right window encloses the first line. Shift toggles it out.
        window.MouseDown(new Point(80, 80), MouseButton.Left, RawInputModifiers.Shift);
        window.MouseMove(new Point(220, 120));
        window.MouseUp(new Point(220, 120), MouseButton.Left);
        Assert.Equal(second.Id, Assert.Single(changes[2]));

        // Cancel a crossing selection without changing the existing selection.
        var start = new Point(160, 70);
        var end = new Point(140, 260);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end);
        Press(window, PhysicalKey.Escape);
        window.MouseUp(end, MouseButton.Left);
        Assert.Equal(3, changes.Count);

        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end);
        window.MouseUp(end, MouseButton.Left);
        Assert.Equal(2, changes[3].Count);
        Click(window, new Point(40, 40));
        Assert.Empty(changes[4]);
    });

    [Fact]
    public Task LayerChangesReachAllEntitiesOnTheNextFrame() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 3, ScaleLineWeights = true };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        var layer = drawing.Layers[0];
        layer.Color = "#FF0000";
        layer.LineWeightMm = 1;
        foreach (var y in new[] { 100, -100 })
            drawing.Entities.Add(new DrawingEntity
            {
                LayerId = layer.Id,
                Kind = EntityKind.Line,
                Points = [new(-200 / 3d, y / 3d), new(-100 / 3d, y / 3d)]
            });

        using var before = CapturePixels(window);
        layer.Color = "#00FF00";
        layer.LineType = CadLineType.Dashed;
        layer.LineWeightMm = 2;
        viewport.LayerStyleRevision++;
        using var after = CapturePixels(window);
        layer.IsVisible = false;
        viewport.RevisionToken++;
        using var hidden = CapturePixels(window);
        foreach (var y in new[] { 100, 300 })
        {
            Assert.Equal(SkiaSharp.SKColors.Red, before.GetPixel(150, y));
            Assert.Equal(SkiaSharp.SKColors.Lime, after.GetPixel(110, y + 2));
            Assert.Equal(hidden.GetPixel(60, y), after.GetPixel(160, y));
            Assert.Equal(hidden.GetPixel(60, y), hidden.GetPixel(150, y));
        }
    });
}
