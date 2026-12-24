using Avalonia;
using Avalonia.Headless;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    private static void AddDistantLines(DrawingDocument drawing)
    {
        for (var i = 0; i < 2000; i++)
        {
            drawing.Entities.Add(new DrawingEntity
            {
                LayerId = drawing.Layers[0].Id,
                Kind = EntityKind.Line,
                Points = [new(10_000, i), new(10_100, i)]
            });
        }
    }

    [Fact]
    public Task SpatialIndexPreservesRenderedPixelsForGeometryAndAnnotations() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false };
        var drawing = viewport.Drawing!;
        var layer = drawing.Layers[0];
        layer.LineWeightMm = 1;
        void Add(EntityKind kind, params CadPoint[] points) =>
            drawing.Entities.Add(new DrawingEntity { Kind = kind, LayerId = layer.Id, Points = [.. points] });

        Add(EntityKind.Line, new(-1e8, -90), new(1e8, -90));
        Add(EntityKind.Rectangle, new(-360, 15), new(360, 45));
        Add(EntityKind.Arc, new(-500, -420), new(-400, -120), new(500, -420));
        Add(EntityKind.Dimension, new(-210, -208), new(100, -208));
        Add(EntityKind.Circle, new CadPoint(550, 0));
        drawing.Entities[^1].Radius = 300;
        Add(EntityKind.Text, new CadPoint(-310, 120));
        drawing.Entities[^1].Text = "Overlapping the viewport";
        Add(EntityKind.Polyline, new(-150, 100), new(170, 150), new(900, 600));
        var top = new DrawingLayer { Color = "#FF0000", LineWeightMm = 1 };
        drawing.Layers.Add(top);
        Add(EntityKind.Line, new(-200, -90), new(200, -90));
        drawing.Entities[^1].LayerId = top.Id;

        using var direct = CapturePixels(window);
        AddDistantLines(drawing);
        viewport.RevisionToken++;
        using var indexed = CapturePixels(window);
        Assert.True(direct.GetPixelSpan().SequenceEqual(indexed.GetPixelSpan()));

        viewport.Layout = new LayoutDefinition { ShowGrid = false, Pan = new(-10_050, 0), Zoom = 4 };
        using var panned = CapturePixels(window);
        Assert.True(panned.GetPixel(180, 160).Red > 200);
    });

    [Fact]
    public Task SpatialIndexTracksSnapsAfterModelChangesAndDocumentSwitches() => InViewport((window, viewport) =>
    {
        viewport.Layout = new LayoutDefinition { ShowGrid = false, SnapToGrid = false };
        var drawing = viewport.Drawing!;
        AddDistantLines(drawing);
        viewport.ActiveTool = "Line";
        var line = new DrawingEntity
        {
            Kind = EntityKind.Line,
            LayerId = drawing.Layers[0].Id,
            Points = [new(-40, 0), new(40, 0)]
        };
        drawing.Entities.Add(line);
        window.MouseMove(new Point(261, 200));
        Assert.Equal("Endpoint", viewport.SnapModeText);

        line.Points = [new(100, 0), new(120, 0)];
        viewport.RevisionToken++;
        Assert.Equal("Free", viewport.SnapModeText);
        window.MouseMove(new Point(401, 200));
        Assert.Equal("Endpoint", viewport.SnapModeText);
        drawing.Layers[0].IsVisible = false;
        viewport.RevisionToken++;
        Assert.Equal("Free", viewport.SnapModeText);

        var replacement = new DrawingDocument { Layers = [new DrawingLayer()] };
        AddDistantLines(replacement);
        viewport.Drawing = replacement;
        Assert.Equal("Free", viewport.SnapModeText);
        viewport.SubmitCoordinate("100,0");
        Assert.True(viewport.SubmitCoordinate("140,0").Completed);
        Assert.Equal("Endpoint", viewport.SnapModeText);
    });
}
