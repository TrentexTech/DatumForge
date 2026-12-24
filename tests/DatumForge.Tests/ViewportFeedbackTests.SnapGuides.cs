using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class ViewportFeedbackTests
{
    [Fact]
    public Task ExtensionCanStartALineAndClearsAfterThePickAndOnModelChanges() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(-150, 43), new(-70, 43)]
        });
        viewport.Layout!.ObjectSnaps |= ObjectSnapMode.Extension;
        viewport.ActiveTool = "Line";
        var source = new Point(205, 157);
        var mouse = new Point(391, 152);
        window.MouseMove(mouse);
        Assert.Equal("Grid", viewport.SnapModeText);
        window.MouseMove(source);
        window.MouseMove(mouse);
        Assert.Equal("Extension", viewport.SnapModeText);
        Assert.Equal("X: 91   Y: 43", viewport.CursorPositionText);
        using (var pixels = CapturePixels(window))
            Assert.True(pixels.GetPixel(199, 157) is { Red: > 200, Green: > 150, Blue: < 160 });
        Click(window, mouse);
        Assert.Equal("Start  (91,43)", viewport.ReferenceText);
        Assert.Equal("Grid", viewport.SnapModeText);
        window.MouseMove(source);
        window.MouseMove(mouse);
        Assert.Equal("Grid", viewport.SnapModeText);
        window.MouseMove(new Point(310, 161));
        Assert.Equal("Extension", viewport.SnapModeText);
        drawing.Entities.Clear();
        viewport.RevisionToken++;
        Assert.Equal("Grid", viewport.SnapModeText);
    });

    [Fact]
    public Task ParallelOverridesTrackingAndAimsTypedLengthWithoutChangingTheSource() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Line,
            Points = [new(-120, 10), new(-60, 90)]
        });
        viewport.Layout!.ObjectSnaps |= ObjectSnapMode.Parallel;
        viewport.Layout.OrthographicTracking = true;
        viewport.ActiveTool = "Line";
        var mouse = new Point(368, 126);
        var source = new Point(210, 150);
        Click(window, new Point(300, 200));
        window.MouseMove(mouse);
        Assert.Equal("Grid + Ortho", viewport.SnapModeText);
        window.MouseMove(source);
        window.MouseMove(mouse);
        Assert.Equal("Parallel", viewport.SnapModeText);
        Assert.Equal("X: 60   Y: 80", viewport.CursorPositionText);
        window.KeyTextInput("50");
        Assert.Equal("Aim  ·  Parallel  (60,80)", viewport.DirectionText);
        AssertDirectionMarkers(window, new(360, 120), new(330, 160), new(368, 126));
        viewport.CommandText = "50<90";
        Assert.Null(viewport.DirectionText);
        Assert.Equal("X: 0   Y: 50", viewport.CursorPositionText);
        viewport.CommandText = "50";
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(30, 40), drawing.Entities[^1].Points[1]);
        Assert.Equal(new CadPoint(-60, 90), drawing.Entities[0].Points[1]);
    });

    [Fact]
    public Task ArcExtensionRespectsTheSnapSwitchAndCommitsOnTheMissingSweep() => InViewport((window, viewport) =>
    {
        var drawing = viewport.Drawing!;
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Arc,
            Points = [new(-80, 0), new(0, 80), new(80, 0)]
        });
        viewport.Layout!.ObjectSnaps = ObjectSnapMode.Extension;
        viewport.ActiveTool = "Line";
        Click(window, new Point(300, 200));
        var source = new Point(300, 120);
        var mouse = new Point(300, 285);
        window.MouseMove(source);
        window.MouseMove(mouse);
        Assert.Equal("Extension", viewport.SnapModeText);
        viewport.Layout.SnappingAidsEnabled = false;
        viewport.LayoutRevision++;
        Assert.Equal("Free", viewport.SnapModeText);
        viewport.Layout.SnappingAidsEnabled = true;
        viewport.LayoutRevision++;
        Assert.Equal("Grid", viewport.SnapModeText);
        window.MouseMove(source);
        window.MouseMove(mouse);
        Click(window, mouse);
        Assert.Equal(new CadPoint(0, -80), drawing.Entities[^1].Points[1]);
    });
}
