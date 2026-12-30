using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class ViewportNavigationTests
{
    [Theory]
    [InlineData(-5, 0, 5, 0, 54)]
    [InlineData(0, -5, 0, 5, 36)]
    [InlineData(1, 2, 1, 2, ViewportNavigation.MaximumZoom)]
    [InlineData(0, 0, 0.1, 0.05, 5400)]
    [InlineData(10000, 20000, 110000, 85000, .0054)]
    public void FitCentersAndHandlesFlatAndLargeBounds(double left, double bottom, double right, double top, double zoom)
    {
        var view = ViewportNavigation.Fit(new(left, bottom, right, top), 600, 400)!.Value;
        Assert.Equal(zoom, view.Zoom, 10);
        Assert.Equal(new CadPoint(-(left + right) / 2, -(top + bottom) / 2), view.Pan);
    }

    [Fact]
    public void FitRejectsOverflowAndImpossibleViewports()
    {
        Assert.Null(ViewportNavigation.Fit(new(-1e308, 0, 1e308, 0), 600, 400));
        Assert.Null(ViewportNavigation.Fit(new(0, 0, 10, 10), 0, 100));
        Assert.Null(ViewportNavigation.Fit(new(0, 0, 1e20, 1), 600, 400));
    }

    [Fact]
    public void WheelBurstsFormOneStepAndBranchingDropsForwardHistory()
    {
        var history = new ViewportHistory();
        history.Record((1, default), 10);
        history.Record((2, default), 120);
        history.Record((3, default), 700);
        Assert.Equal(3, history.Step((4, default), false)!.Value.Zoom);
        Assert.Equal(1, history.Step((3, default), false)!.Value.Zoom);
        Assert.Null(history.Step((1, default), false));
        Assert.Equal(3, history.Step((1, default), true)!.Value.Zoom);
        history.Record((3, default));
        Assert.Null(history.Step((5, default), true));
    }

    [Fact]
    public void PanConvertsScreenMovementIntoWorldOffset()
    {
        var pan = ViewportNavigation.PanByPixels(new CadPoint(10, 20), 40, -20, 2);

        Assert.Equal(new CadPoint(30, 30), pan);
    }

    [Fact]
    public void ZoomKeepsWorldPointUnderPointerStationary()
    {
        var originalPan = new CadPoint(12, -8);
        const double originalZoom = 2;
        const double pointerX = 760;
        const double pointerY = 240;
        const double width = 1000;
        const double height = 700;
        var worldBefore = ScreenToWorld(pointerX, pointerY, width, height, originalZoom, originalPan);

        var view = ViewportNavigation.ZoomAt(originalPan, originalZoom, 1, pointerX, pointerY, width, height);
        var worldAfter = ScreenToWorld(pointerX, pointerY, width, height, view.Zoom, view.Pan);

        Assert.True(view.Zoom > originalZoom);
        Assert.Equal(worldBefore.X, worldAfter.X, 10);
        Assert.Equal(worldBefore.Y, worldAfter.Y, 10);
    }

    [Fact]
    public void ZoomIsClampedToSupportedRange()
    {
        var zoomedIn = ViewportNavigation.ZoomAt(default, 99, 100, 0, 0, 100, 100);
        var zoomedOut = ViewportNavigation.ZoomAt(default, 0.051, -100, 0, 0, 100, 100);

        Assert.Equal(ViewportNavigation.MaximumZoom, zoomedIn.Zoom);
        Assert.Equal(ViewportNavigation.MinimumZoom, zoomedOut.Zoom);
    }

    [Fact]
    public void PanUsesMinimumZoomWhenStoredZoomIsInvalidlySmall()
    {
        var pan = ViewportNavigation.PanByPixels(default, 5, -5, 0);

        Assert.Equal(new CadPoint(5 / ViewportNavigation.MinimumZoom, 5 / ViewportNavigation.MinimumZoom), pan);
    }

    [Fact]
    public void ZeroWheelDeltaLeavesViewUnchanged()
    {
        var originalPan = new CadPoint(4, -7);

        var view = ViewportNavigation.ZoomAt(originalPan, 2, 0, 700, 200, 1000, 600);

        Assert.Equal(2, view.Zoom);
        Assert.Equal(originalPan.X, view.Pan.X, 10);
        Assert.Equal(originalPan.Y, view.Pan.Y, 10);
    }

    private static CadPoint ScreenToWorld(
        double x,
        double y,
        double width,
        double height,
        double zoom,
        CadPoint pan) =>
        new((x - width / 2) / zoom - pan.X, -(y - height / 2) / zoom - pan.Y);
}
