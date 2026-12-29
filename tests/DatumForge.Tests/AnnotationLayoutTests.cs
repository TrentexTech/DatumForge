using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using DatumForge.App.Controls;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using Xunit.Abstractions;

namespace DatumForge.Tests;

[Collection("Viewport input")]
public sealed class AnnotationLayoutTests(ITestOutputHelper output)
{
    [Fact]
    public void FixedCaptionDisplacesALabelWithoutMovingTheCaption()
    {
        var layout = new AnnotationLayout();
        layout.Reset(new Rect(0, 0, 600, 400));
        var caption = new Rect(170, 90, 130, 19);
        var requested = new Rect(160, 92, 75, 15);
        layout.Reserve(caption);
        Assert.False(layout.Place(requested, new(1, 0)).Intersects(caption));
        layout.Reset(new Rect(0, 0, 600, 400));
        Assert.Equal(requested, layout.Place(requested, new(1, 0)));
    }
    [Fact]
    public async Task RedrawAnnotatedSheet()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch(() =>
        {
            var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
            var engine = new DrawingCommandEngine(drawing);
            for (var i = 0; i < 30; i++)
            {
                var x = i % 6 * 80;
                var y = i / 6 * 60;
                Assert.True(engine.Execute($"RECT {x},{y} 40x20").Success);
                Assert.True(engine.Execute($"C {x + 10},{y + 10} 4").Success);
                Assert.True(engine.Execute($"DHO {x},{y} {x + 40},{y} -8").Success);
                Assert.True(engine.Execute($"LEADER {x + 14},{y + 10} {x + 24},{y + 22} Ø8").Success);
            }
            var canvas = new DrawingViewport { Drawing = drawing, Layout = new() { ShowGrid = false } };
            var window = new Window { Width = 1040, Height = 720, Content = canvas };
            window.Show();
            try
            {
                window.UpdateLayout();
                canvas.Navigate("ZoomAll");
                void Frame()
                {
                    using var context = new DrawingGroup().Open();
                    canvas.Render(context);
                }
                for (var i = 0; i < 5; i++) Frame();
                var start = GC.GetAllocatedBytesForCurrentThread();
                var timer = Stopwatch.StartNew();
                for (var i = 0; i < 50; i++) Frame();
                timer.Stop();
                var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                output.WriteLine($"120 objects, 50 recorded frames: {timer.Elapsed.TotalMilliseconds / 50:F2} ms and {bytes / 50} bytes per frame.");
                Assert.Equal(120, drawing.Entities.Count);
                Assert.Equal(60, canvas.PaintedLabels.Count);
                Assert.True(engine.Execute("LEADER 100,100 120,120 FIRST").Success);
                Assert.True(engine.Execute("LEADER 100,110 120,120 SECOND").Success);
                Frame();
                var a = canvas.PaintedLabels.Single(item => item.Entity.Text == "FIRST");
                var b = canvas.PaintedLabels.Single(item => item.Entity.Text == "SECOND");
                Assert.False(a.Bounds.Intersects(b.Bounds));
                Assert.Equal(a.Entity.Points[1], b.Entity.Points[1]);
                Frame();
                Assert.Contains(b, canvas.PaintedLabels);
            }
            finally { window.Close(); }
        }, CancellationToken.None);
    }
}
