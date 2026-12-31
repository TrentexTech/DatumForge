using Avalonia;
using Avalonia.Headless;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task OffsetLabelPaddingPreservesBothArrowWingsAndExtensionMarks(bool filled) => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 20 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        drawing.DimensionStyle = new(FilledArrows: filled);
        drawing.Entities.Add(new DrawingEntity
        {
            Kind = EntityKind.Dimension,
            LayerId = drawing.Layers[0].Id,
            Points = [new(-5, 0), new(5, 0)]
        });
        using var frame = CapturePixels(window);
        foreach (var x in new[] { 200, 240, 359, 399 })
        {
            Assert.True(Enumerable.Range(182, 5).Max(y => frame.GetPixel(x, y).Red) > 80);
            Assert.True(Enumerable.Range(213, 5).Max(y => frame.GetPixel(x, y).Red) > 80);
        }
    });

    [Fact]
    public Task InlineLabelStillMasksTheDimensionLine() => InViewport((window, viewport) =>
    {
        viewport.ActiveTool = "Select";
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        drawing.DimensionStyle = new(InlineText: true);
        drawing.Entities.Add(new DrawingEntity
        {
            Kind = EntityKind.Dimension,
            LayerId = drawing.Layers[0].Id,
            Points = [new(-20, 0), new(20, 0)]
        });
        using var frame = CapturePixels(window);
        var box = Assert.Single(viewport.PaintedLabels).Bounds;
        Assert.Equal(200, box.Center.Y, 6);
        Assert.Equal(frame.GetPixel(10, 10), frame.GetPixel((int)box.Left + 4, 200));
        Assert.True(frame.GetPixel((int)box.Left - 4, 200).Red > 80);
    });

    [Fact]
    public Task NearCollinearPreviewAndFinishedDashedArcDrawBothEndsWithoutClosingTheGap() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnapToGrid = false };
        viewport.ActiveTool = "Arc";
        viewport.Drawing!.Layers[0].LineType = CadLineType.Dashed;
        viewport.Drawing.Layers[0].LineWeightMm = 1;
        viewport.SubmitCoordinate("-100,0.001");
        viewport.SubmitCoordinate("100,0.001");
        window.MouseMove(new Point(500, 200));
        using var preview = CapturePixels(window);
        // Only the two ends of this almost complete 15-million-pixel-radius circle are visible.
        static int BrightPixels(SkiaSharp.SKBitmap frame, int from) =>
            Enumerable.Range(from, 110).Count(x => frame.GetPixel(x, 199).Green > 110);
        Assert.InRange(BrightPixels(preview, 30), 25, 95);
        Assert.InRange(BrightPixels(preview, 225), 0, 4);
        Assert.InRange(BrightPixels(preview, 430), 25, 95);

        Click(window, new Point(500, 200));
        Assert.True(Assert.Single(viewport.Drawing.Entities).Radius > 14_000_000);
        viewport.ActiveTool = "Select";
        window.MouseMove(new Point(20, 20));
        using var finished = CapturePixels(window);
        Assert.InRange(BrightPixels(finished, 30), 25, 95);
        Assert.InRange(BrightPixels(finished, 225), 0, 4);
        Assert.InRange(BrightPixels(finished, 430), 25, 95);
    });

    [Fact]
    public Task HugeCircleWithOffscreenCenterKeepsItsVisibleEdgeAndRadialPreview() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnapToGrid = false };
        viewport.Drawing!.Layers[0].LineWeightMm = 1;
        viewport.SubmitCoordinate("1000000100,0");
        window.MouseMove(new Point(400, 200));
        using var preview = CapturePixels(window);
        Assert.InRange(Enumerable.Range(30, 115).Count(y => preview.GetPixel(400, y).Green > 110), 30, 95);
        Assert.Contains(Enumerable.Range(450, 120), x => preview.GetPixel(x, 199).Green > 110);
        Click(window, new Point(400, 200));
        viewport.ActiveTool = "Select";
        window.MouseMove(new Point(20, 20));
        using var finished = CapturePixels(window);
        for (var y = 0; y < 400; y++) Assert.True(finished.GetPixel(400, y).Red > 200);
        Assert.Equal(1e9, Assert.Single(viewport.Drawing.Entities).Radius);
    });

    [Fact]
    public Task ScreenWeightsAndDashesStayStableAcrossZoomAndPolylineVertices() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        var layer = drawing.Layers[0];
        layer.LineWeightMm = .5;
        layer.LineType = CadLineType.Dashed;
        var line = new DrawingEntity { Kind = EntityKind.Polyline, LayerId = layer.Id };
        drawing.Entities.Add(line);
        string? reference = null;
        foreach (var zoom in new[] { 1d, 8d, 64d })
        {
            viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = zoom };
            line.Points = [new(-250 / zoom, 90 / zoom), new(-219 / zoom, 90 / zoom), new(200 / zoom, 90 / zoom)];
            viewport.RevisionToken++;
            using var frame = CapturePixels(window);
            var pattern = new string(Enumerable.Range(50, 180).Select(x => frame.GetPixel(x, 110).Red > 120 ? '#' : '.').ToArray());
            Assert.Equal(new string('#', 24) + new string('.', 15), pattern[..39]);
            reference ??= pattern;
            Assert.Equal(reference, pattern);
            Assert.True(frame.GetPixel(60, 113).Red < 50);
        }
    });

    [Fact]
    public Task ClippingADashedLineKeepsTheOriginalPatternPhase() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        var layer = viewport.Drawing!.Layers[0];
        layer.LineType = CadLineType.Dashed;
        layer.LineWeightMm = .5;
        // A three-pixel pen repeats every (8 + 5) * 3 pixels.
        foreach (var (start, y) in new[] { (-285, 140), (-285 - 39 * 100_000, 110) })
            viewport.Drawing.Entities.Add(new DrawingEntity
            {
                LayerId = layer.Id,
                Kind = EntityKind.Line,
                Points = [new(start, y), new(280, y)]
            });
        using var frame = CapturePixels(window);
        string Pattern(int y) => new(Enumerable.Range(20, 120)
            .Select(x => frame.GetPixel(x, y).Red > 120 ? '#' : '.').ToArray());
        Assert.Equal(Pattern(60), Pattern(90));
    });

    [Theory]
    [InlineData("Line")]
    [InlineData("Rectangle")]
    [InlineData("Polyline")]
    [InlineData("Dimension")]
    public Task PreviewsWithDistantAnchorsKeepVisibleStrokes(string tool) => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnapToGrid = false };
        viewport.ActiveTool = tool;
        Assert.True(viewport.SubmitCoordinate("-1000000000,100").Success);
        window.MouseMove(new Point(450, 300));
        using var frame = CapturePixels(window);
        // The narrow alignment guides alone should not pass this brightness threshold.
        int StrokePixels(int y) => Enumerable.Range(20, 200).Count(x => frame.GetPixel(x, y).Green > 110);
        Assert.InRange(StrokePixels(299), 70, 165);
        if (tool == "Rectangle")
        {
            Assert.InRange(StrokePixels(99), 70, 165);
            Assert.True(frame.GetPixel(0, 170).Green < 50);
        }
        Assert.Empty(viewport.Drawing!.Entities);
    });

    [Fact]
    public Task OffscreenVerticesKeepCrossingSegmentsAndStrokeMargins() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        var layer = viewport.Drawing!.Layers[0];
        layer.LineWeightMm = 4;
        void Add(EntityKind kind, params CadPoint[] points) =>
            viewport.Drawing.Entities.Add(new DrawingEntity { LayerId = layer.Id, Kind = kind, Points = [.. points] });
        Add(EntityKind.Line, new(-1e9, 203), new(1e9, 203));
        Add(EntityKind.Polyline, new(-1e9, 1e9), new(-1e9, 100), new(1e9, 100));
        Add(EntityKind.Rectangle, new(-1e9, -60), new(1e9, -160));
        Add(EntityKind.Rectangle, new(-1e9, -1e9), new(1e9, 1e9));
        using var frame = CapturePixels(window);
        foreach (var x in new[] { 0, 290, 599 })
        {
            foreach (var y in new[] { 1, 100, 260, 360 }) Assert.True(frame.GetPixel(x, y).Red > 200);
            Assert.True(frame.GetPixel(x, 320).Red < 50);
        }
    });

    [Theory]
    [InlineData(4000, 4, 6)]
    [InlineData(10000, 10, 15)]
    public Task ExtensionLinesScaleAcrossTheShortMarkThreshold(int zoom, int gap, int overshoot) =>
        InViewport((window, viewport) =>
        {
            viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = zoom };
            var drawing = viewport.Drawing!;
            drawing.Units = DrawingUnits.Meters;
            drawing.Entities.Add(new DrawingEntity
            {
                LayerId = drawing.Layers[0].Id,
                Kind = EntityKind.Dimension,
                Points = [new(-.020, 0), new(.020, .012)],
                DimensionAxisDegrees = 0,
                DimensionOffset = .002
            });

            using var frame = CapturePixels(window);
            var left = 300 - zoom * 20 / 1000;
            var right = 300 + zoom * 20 / 1000;
            var line = 200 - zoom * 2 / 1000;
            var reference = 200 - zoom * 12 / 1000;
            void CheckExtent(int x, int top, int bottom)
            {
                bool Lit(int y) => frame.GetPixel(x, y).Red > 100;
                Assert.False(Lit(top - 2));
                Assert.True(Lit(top + 1));
                Assert.True(Lit(bottom - 2));
                Assert.False(Lit(bottom + 1));
            }

            // The left reference is exactly 2 mm away. The right reference is 10 mm above the line.
            CheckExtent(left, line - overshoot, line + overshoot);
            CheckExtent(right, reference + gap, line + overshoot);
        });

    [Theory]
    [InlineData(4, 6)]
    [InlineData(10, 15)]
    public Task AngularArmsExtendPastTheFartherOfReferenceAndArc(int zoom, int overshoot) => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = zoom };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            DimensionKind = DimensionKind.Angular,
            Points = [new(15, 0), new(0, 0), new(0, 5)],
            Radius = 10
        });

        using var frame = CapturePixels(window);
        var right = 300 + 15 * zoom + overshoot;
        var top = 200 - 10 * zoom - overshoot;
        Assert.True(frame.GetPixel(right - 2, 200).Red > 100);
        Assert.True(frame.GetPixel(right + 1, 200).Red < 50);
        Assert.True(frame.GetPixel(300, top + 1).Red > 100);
        Assert.True(frame.GetPixel(300, top - 2).Red < 50);
    });

    [Theory]
    [InlineData(EntityKind.Dimension, 4000, .020, 10)]
    [InlineData(EntityKind.Dimension, 10000, .020, 25)]
    [InlineData(EntityKind.Dimension, 10000, .003, 10)]
    [InlineData(EntityKind.Leader, 4000, .020, 10)]
    [InlineData(EntityKind.Leader, 10000, .020, 25)]
    [InlineData(EntityKind.Leader, 10000, .003, 15)]
    public Task ArrowheadsScaleInMetersAndShortenOnSmallSpans(EntityKind kind, double zoom, double span, int length) =>
        InViewport((window, viewport) =>
        {
            viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = zoom };
            var drawing = viewport.Drawing!;
            drawing.Units = DrawingUnits.Meters;
            drawing.DimensionStyle = new(FilledArrows: true);
            drawing.Entities.Add(new DrawingEntity
            {
                LayerId = drawing.Layers[0].Id,
                Kind = kind,
                Text = "Note",
                Points = [new(0, 0), new(span, 0)]
            });

            using var frame = CapturePixels(window);
            // Sample below the shaft, just inside and outside the base of the first arrow.
            var halfWidth = length * 2 / 5;
            Assert.True(frame.GetPixel(300 + length - 1, 200 + halfWidth - 1).Red > 120);
            Assert.True(frame.GetPixel(300 + length - 1, 200 + halfWidth + 1).Red < 50);
            Assert.True(frame.GetPixel(300 + length + 1, 202).Red < 50);
        });

    [Theory]
    [InlineData(DimensionKind.Radius)]
    [InlineData(DimensionKind.Diameter)]
    [InlineData(DimensionKind.Angular)]
    public Task OpenArrowheadsMatchTheScaledSvgProfile(DimensionKind kind) => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        // Each dimension puts a tip at the origin with its base to the right.
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            DimensionKind = kind,
            Radius = 10,
            Points = kind switch
            {
                DimensionKind.Radius => [new(-10, 0), new(10, 0)],
                DimensionKind.Diameter => [new(10, 0), new(25, 0)],
                _ => [new(0, 0), new(0, 10), new(10, 10)]
            }
        });

        using var frame = CapturePixels(window);
        Assert.Contains(Enumerable.Range(208, 3), y => frame.GetPixel(323, y).Red > 100);
        Assert.True(frame.GetPixel(323, 204).Red < 50);
        Assert.True(frame.GetPixel(328, 211).Red < 50);
    });

    [Theory]
    [InlineData(.01, 0)]
    [InlineData(-.01, 3.25)]
    public Task AnchoredLabelInlineFitIsIndependentOfZoom(double margin, double expectedY) => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        drawing.DimensionStyle = DimensionStyle.Technical;
        // Natural text width, 2 mm of padding and two 2.5 mm arrows.
        var span = viewport.Lettering.MeasureInEms("Note") * 3.5 + 2 + 5 + margin;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            Text = "Note",
            Points = [new(-span / 2, 0), new(span / 2, 0)]
        });
        foreach (var zoom in new[] { .25, 1.15, 10 })
        {
            viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = zoom };
            using var frame = CapturePixels(window);
            var box = Assert.Single(viewport.PaintedLabels).Bounds;
            Assert.Equal(expectedY, viewport.ToWorld(box.Center).Y, 8);
        }
    });

    [Theory]
    [InlineData(EntityKind.Leader, DimensionKind.Linear, 4, 0)]
    [InlineData(EntityKind.Dimension, DimensionKind.Linear, 0, 3.25)]
    [InlineData(EntityKind.Dimension, DimensionKind.Radius, 4.5, 0)]
    [InlineData(EntityKind.Dimension, DimensionKind.Diameter, 4.5, 0)]
    [InlineData(EntityKind.Dimension, DimensionKind.Angular, 0, 13.25)]
    public Task AnchoredLabelSpacingAndPaddingFollowDrawingUnits(EntityKind kind, DimensionKind mode, double x, double y) =>
        InViewport((window, viewport) =>
        {
            var drawing = viewport.Drawing!;
            drawing.Units = DrawingUnits.Meters;
            drawing.Entities.Add(new DrawingEntity
            {
                LayerId = drawing.Layers[0].Id,
                Kind = kind,
                DimensionKind = mode,
                Radius = mode == DimensionKind.Linear ? 0 : .010,
                Text = "Note",
                Points = mode switch
                {
                    DimensionKind.Angular => [new(.010, 0), new(0, 0), new(-.010, 0)],
                    DimensionKind.Linear when kind == EntityKind.Dimension => [new(-.020, 0), new(.020, 0)],
                    _ => [new(-.020, 0), new(0, 0)]
                }
            });

            var width = viewport.Lettering.MeasureInEms("Note") * 3.5;
            foreach (var zoom in new[] { 10000, 1000, 250 })
            {
                viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = zoom, Pan = new(.002, -.003) };
                using var frame = CapturePixels(window);
                var box = Assert.Single(viewport.PaintedLabels).Bounds;
                var center = viewport.ToWorld(box.Center);
                Assert.Equal(x == 0 ? 0 : x + width / 2, center.X * 1000, 8);
                Assert.Equal(y, center.Y * 1000, 8);
                Assert.Equal(width + 2, box.Width * 1000 / zoom, 8);
                Assert.Equal(5.5, box.Height * 1000 / zoom, 8);
            }
        });

    [Theory]
    [InlineData(EntityKind.Dimension)]
    [InlineData(EntityKind.Leader)]
    public Task AnnotationInkAndPickingBoundsFollowNaturalGlyphWidths(EntityKind kind) => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10 };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        foreach (var (text, y) in new[] { ("iiii", 7), ("WWWW", -7) })
            drawing.Entities.Add(new DrawingEntity
            {
                LayerId = drawing.Layers[0].Id,
                Kind = kind,
                Text = text,
                Points = [new(-20, y), new(0, y)]
            });

        using var frame = CapturePixels(window);
        Assert.Equal(2, viewport.PaintedLabels.Count);
        int InkWidth(Rect box)
        {
            var rows = Enumerable.Range((int)box.Top, (int)box.Height);
            return Enumerable.Range((int)box.Left, (int)box.Width)
                .Count(x => rows.Any(y => frame.GetPixel(x, y).Red > 120));
        }
        var narrow = viewport.PaintedLabels[0].Bounds;
        var wide = viewport.PaintedLabels[1].Bounds;
        Assert.Equal(narrow.Height, wide.Height);
        Assert.True(wide.Width > 2 * narrow.Width);
        Assert.True(InkWidth(narrow) > 0);
        Assert.True(InkWidth(wide) > 2 * InkWidth(narrow));
    });

    [Theory]
    [InlineData(EntityKind.Dimension)]
    [InlineData(EntityKind.Leader)]
    public Task AnnotationLetteringScalesWithZoomAndDisappearsBelowHalfAPixel(EntityKind kind) => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Centimeters;
        drawing.DimensionStyle = new() { LabelHeightMm = 5 };
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = kind,
            Text = "Note",
            Points = [new(-2, 0), new(0, 0)]
        });

        double LabelWidth(double zoom)
        {
            viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = zoom };
            using var frame = CapturePixels(window);
            return Assert.Single(viewport.PaintedLabels).Bounds.Width;
        }

        var small = LabelWidth(8);
        var medium = LabelWidth(16);
        var large = LabelWidth(32);
        Assert.True(small < medium && medium < large);
        Assert.Equal(0.5, viewport.LabelSizeAt(1));
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 0.9 };
        using var hidden = CapturePixels(window);
        Assert.Empty(viewport.PaintedLabels);
    });

    [Fact]
    public Task DrawingFontSwitchInvalidatesCachedLabelWidths() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10 };
        double LabelWidth(string family)
        {
            var layer = new DrawingLayer();
            viewport.Drawing = new DrawingDocument
            {
                LetteringFont = family,
                Layers = [layer],
                Entities = [new DrawingEntity
                {
                    LayerId = layer.Id, Kind = EntityKind.Leader, Points = [new(-15, 0), new(-8, 3)], Text = "iiiiii"
                }]
            };
            using var frame = CapturePixels(window);
            return Assert.Single(viewport.PaintedLabels).Bounds.Width;
        }
        var original = LabelWidth("osifont");
        Assert.True(LabelWidth("JetBrains Mono") > original);
        Assert.Equal(original, LabelWidth("Missing DatumForge Font"));
        Assert.Equal("Missing DatumForge Font", viewport.Drawing!.LetteringFont);
    });

    [Fact]
    public Task SavedLetteringKeepsItsAdvanceWhenTheFontChanges() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, Zoom = 10 };
        var drawing = viewport.Drawing!;
        var placement = new TextPlacement(TextJustification.Right, TextVerticalAlignment.Bottom, 4, 1.2);
        var entity = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Text,
            Text = "WWWW",
            TextHeight = 4,
            TextPlacement = placement,
            Points = [new(-20, 6)]
        };
        drawing.Entities.Add(entity);
        viewport.RevisionToken++;
        using var frame = CapturePixels(window);
        // The saved 16-unit advance ends at x=260. Natural osifont would stop near x=222.
        var ink = Enumerable.Range(60, 240).Where(x =>
            Enumerable.Range(90, 50).Any(y => frame.GetPixel(x, y).Red > 120)).ToArray();
        Assert.InRange(ink.First(), 100, 110);
        Assert.InRange(ink.Last(), 250, 260);
        Assert.Same(placement, entity.TextPlacement);
    });

    [Fact]
    public Task OffscreenTextInsertionAndDimensionBaselineCanStillHaveVisibleLabels() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        var drawing = viewport.Drawing!;
        drawing.Units = DrawingUnits.Millimeters;
        drawing.DimensionStyle = new() { LabelHeightMm = 10 };
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Text,
            Text = "Rotated",
            TextHeight = 24,
            TextRotationDegrees = 90,
            Points = [new(-150, -210)]
        });
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Dimension,
            Text = "Visible",
            Points = [new(-1e8, -206), new(1e8, -206)]
        });
        using var frame = CapturePixels(window);
        Assert.Contains(Enumerable.Range(120, 30), x => Enumerable.Range(330, 50).Any(y => frame.GetPixel(x, y).Red > 120));
        Assert.Contains(Enumerable.Range(270, 60), x => Enumerable.Range(388, 12).Any(y => frame.GetPixel(x, y).Red > 120));
    });
}
