using DatumForge.App.Controls;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class ViewportEscapeBehaviorTests
{
    [Theory]
    [InlineData(false, false, "Line", ViewportEscapeAction.SelectTool)]
    [InlineData(false, false, "Select", ViewportEscapeAction.None)]
    [InlineData(true, true, "Line", ViewportEscapeAction.CancelInteraction)]
    [InlineData(true, false, "Line", ViewportEscapeAction.SelectTool)]
    [InlineData(true, false, "Select", ViewportEscapeAction.ClearSelection)]
    public void EscapeActionReflectsDrawingAndInteractionState(
        bool hasDrawing,
        bool hasActiveOperation,
        string activeTool,
        ViewportEscapeAction expected)
    {
        Assert.Equal(expected, ViewportEscapeBehavior.Decide(hasDrawing, hasActiveOperation, activeTool));
    }
}

public sealed class ViewportSelectionBehaviorTests
{
    [Theory]
    [InlineData(100, 160, false)]
    [InlineData(160, 100, true)]
    [InlineData(100, 100, false)]
    public void HorizontalDirectionDeterminesCrossingMode(double startX, double currentX, bool expected)
    {
        Assert.Equal(expected, ViewportSelectionBehavior.IsCrossing(startX, currentX));
    }

    [Theory]
    [InlineData(3, 2, false)]
    [InlineData(4, 0, true)]
    [InlineData(-3, -3, true)]
    public void MinimumMovementDistinguishesClickFromDrag(double deltaX, double deltaY, bool expected)
    {
        Assert.Equal(expected, ViewportSelectionBehavior.IsDrag(deltaX, deltaY));
    }
}

public sealed class ViewportCoordinateDisplayTests
{
    [Fact]
    public void CoordinateReadoutUsesCompactInvariantFormatting()
    {
        Assert.Equal("X: 12.346   Y: -7.5", ViewportCoordinateDisplay.Format(new CadPoint(12.3456, -7.5)));
    }

    [Fact]
    public void CoordinateReadoutShowsPlaceholdersOutsideViewer()
    {
        Assert.Equal("X: —   Y: —", ViewportCoordinateDisplay.Format(null));
    }
}

public sealed class PolylineConstructionTests
{
    [Fact]
    public void ConstructionCollectsMultipleVerticesAndCompletesAsOnePolyline()
    {
        var construction = new PolylineConstruction();

        Assert.True(construction.TryAddVertex(new CadPoint(0, 0)));
        Assert.True(construction.TryAddVertex(new CadPoint(10, 0)));
        Assert.True(construction.TryAddVertex(new CadPoint(10, 5)));
        Assert.True(construction.TryComplete(out var vertices));

        Assert.Equal([new CadPoint(0, 0), new CadPoint(10, 0), new CadPoint(10, 5)], vertices);
        Assert.False(construction.IsActive);
    }

    [Fact]
    public void ConstructionRejectsRepeatedVertexAndCannotFinishWithOneVertex()
    {
        var construction = new PolylineConstruction();
        var vertex = new CadPoint(4, 2);

        Assert.True(construction.TryAddVertex(vertex));
        Assert.False(construction.TryAddVertex(vertex));
        Assert.False(construction.TryComplete(out var vertices));

        Assert.Empty(vertices);
        Assert.Equal([vertex], construction.Vertices);
    }

    [Fact]
    public void ResetDiscardsAnUnfinishedPolyline()
    {
        var construction = new PolylineConstruction();
        construction.TryAddVertex(new CadPoint(1, 1));
        construction.TryAddVertex(new CadPoint(2, 3));

        construction.Reset();

        Assert.Empty(construction.Vertices);
        Assert.False(construction.CanComplete);
    }
}

public sealed class DrawingViewportLayerTests
{
    [Theory]
    [InlineData("Line", "8,5")]
    [InlineData("Circle", "10")]
    [InlineData("Rectangle", "8,5")]
    [InlineData("Dimension", "8,5", "")]
    [InlineData("DimHorizontal", "8,5", "0,10")]
    [InlineData("DimVertical", "8,5", "-4")]
    [InlineData("Polyline", "8,5", "")]
    [InlineData("Arc", "8,0", "4,4")]
    [InlineData("Text", "Detail")]
    public void AllCreationToolsUseTheActiveLayer(string tool, string second, string? third = null)
    {
        var layer = new DrawingLayer { Name = "Detail" };
        var drawing = new DrawingDocument { Layers = [new DrawingLayer(), layer], ActiveLayerId = layer.Id };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = tool };
        Assert.True(viewport.SubmitCoordinate("0,0").Success);
        var result = viewport.SubmitCoordinate(second);
        if (third is not null) result = viewport.SubmitCoordinate(third);
        Assert.True(result.Completed);
        Assert.Equal(layer.Id, Assert.Single(drawing.Entities).LayerId);
    }

    [Fact]
    public void MissingOrUnavailableLayerFallsBackToTheFirstEditableLayer()
    {
        var layer = new DrawingLayer { Name = "Detail" };
        var drawing = new DrawingDocument
        {
            Layers = [new DrawingLayer { IsVisible = false }, new DrawingLayer { IsLocked = true }, layer]
        };
        Assert.Same(layer, drawing.GetActiveLayer());
        drawing.ActiveLayerId = Guid.NewGuid();
        Assert.Same(layer, drawing.GetActiveLayer());
        drawing.ActiveLayerId = drawing.Layers[1].Id;
        Assert.Same(layer, drawing.GetActiveLayer());
        layer.IsVisible = false;
        Assert.Null(drawing.GetActiveLayer());
    }

    [Fact]
    public void TemporarilyLosingTheLastEditableLayerPreservesAStartedLine()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Line" };
        viewport.SubmitCoordinate("10,25");
        drawing.Layers[0].IsLocked = true;
        Assert.False(viewport.SubmitCoordinate("30,45").Success);
        Assert.Empty(drawing.Entities);
        drawing.Layers[0].IsLocked = false;
        Assert.True(viewport.SubmitCoordinate("30,45").Completed);
        Assert.Equal(new CadPoint(10, 25), Assert.Single(drawing.Entities).Points[0]);
    }
}

public sealed class DrawingViewportPolylineTests
{
    [Fact]
    public void CoordinateInputCreatesOneMultiVertexPolylineWhenFinished()
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument { Layers = [layer] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Polyline" };

        Assert.False(viewport.SubmitCoordinate("0,0").Completed);
        Assert.False(viewport.SubmitCoordinate("10,0").Completed);
        Assert.False(viewport.SubmitCoordinate("@0,5").Completed);
        Assert.Empty(drawing.Entities);

        var result = viewport.SubmitCoordinate(string.Empty);

        Assert.True(result.Success);
        Assert.True(result.Completed);
        var polyline = Assert.Single(drawing.Entities);
        Assert.Equal(EntityKind.Polyline, polyline.Kind);
        Assert.Equal([new CadPoint(0, 0), new CadPoint(10, 0), new CadPoint(10, 5)], polyline.Points);
    }
}

public sealed class DrawingViewportRectangleTests
{
    [Fact]
    public void CoordinateInputCreatesRectangleWithFourOrderedCorners()
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument { Layers = [layer] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Rectangle" };

        Assert.False(viewport.SubmitCoordinate("0,0").Completed);
        Assert.True(viewport.SubmitCoordinate("4,2").Completed);

        var rectangle = Assert.Single(drawing.Entities);
        Assert.Equal(EntityKind.Rectangle, rectangle.Kind);
        Assert.Equal(
            [new CadPoint(0, 0), new CadPoint(4, 0), new CadPoint(4, 2), new CadPoint(0, 2)],
            rectangle.Points);
    }
}

public sealed class DrawingViewportBasicEntityTests
{
    [Theory]
    [InlineData("Line", EntityKind.Line)]
    [InlineData("Circle", EntityKind.Circle)]
    public void CoordinateInputCreatesTwoPointEntities(string tool, EntityKind expectedKind)
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument { Layers = [layer] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = tool };

        Assert.False(viewport.SubmitCoordinate("1,2").Completed);
        var completed = viewport.SubmitCoordinate("4,6");

        Assert.True(completed.Completed);
        var entity = Assert.Single(drawing.Entities);
        Assert.Equal(expectedKind, entity.Kind);
        Assert.Equal([new CadPoint(1, 2), new CadPoint(4, 6)], entity.Points);
        Assert.Equal(5, entity.Radius);
    }

    [Theory]
    [InlineData(ArcPointOrder.StartEndMid, "5,0", "0,5")]
    [InlineData(ArcPointOrder.StartMidEnd, "0,5", "5,0")]
    public void CoordinateInputCreatesThreePointArc(ArcPointOrder order, string second, string third)
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument { Layers = [layer] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Arc", ArcOrder = order };

        Assert.False(viewport.SubmitCoordinate("-5,0").Completed);
        Assert.False(viewport.SubmitCoordinate(second).Completed);
        var completed = viewport.SubmitCoordinate(third);

        Assert.True(completed.Completed);
        var arc = Assert.Single(drawing.Entities);
        Assert.Equal(EntityKind.Arc, arc.Kind);
        Assert.Equal([new CadPoint(-5, 0), new CadPoint(0, 5), new CadPoint(5, 0)], arc.Points);
        Assert.Equal(5, arc.Radius);
    }

    [Fact]
    public void ArcDefaultsToEndpointsAndRetriesInvalidRelativePicksFromLastAcceptedPoint()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Arc" };

        Assert.Contains("Pick end point", viewport.SubmitCoordinate("1,2").Message);
        Assert.False(viewport.SubmitCoordinate("@0,0").Success);
        Assert.Contains("Pick a point on the arc", viewport.SubmitCoordinate("@10,0").Message);
        Assert.False(viewport.SubmitCoordinate("@-5,0").Success);
        Assert.Empty(drawing.Entities);
        Assert.True(viewport.SubmitCoordinate("@-8,-4").Completed);
        Assert.Equal([new CadPoint(1, 2), new CadPoint(3, -2), new CadPoint(11, 2)], Assert.Single(drawing.Entities).Points);
        Assert.Null(viewport.ReferenceText);
    }

    [Fact]
    public void CoordinateInputRequiresDrawingToolAndEditableLayer()
    {
        var viewport = new DrawingViewport();
        Assert.False(viewport.SubmitCoordinate("1,2").Success);

        var drawing = new DrawingDocument { Layers = [new DrawingLayer { IsLocked = true }] };
        viewport.Drawing = drawing;
        viewport.ActiveTool = "Line";
        viewport.SubmitCoordinate("0,0");
        var result = viewport.SubmitCoordinate("1,1");

        Assert.False(result.Success);
        Assert.Contains("unlocked layer", result.Message, StringComparison.Ordinal);
        Assert.Empty(drawing.Entities);
    }
}

public sealed class DrawingViewportDimensionTests
{
    [Fact]
    public void CoordinateInputCreatesDimensionFromTwoDistinctPoints()
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument { Layers = [layer], Units = DrawingUnits.Millimeters };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Dimension" };

        Assert.False(viewport.SubmitCoordinate("0,0").Completed);
        Assert.False(viewport.SubmitCoordinate("3,4").Completed);
        var result = viewport.SubmitCoordinate("");

        Assert.True(result.Success);
        Assert.True(result.Completed);
        var dimension = Assert.Single(drawing.Entities);
        Assert.Equal(EntityKind.Dimension, dimension.Kind);
        Assert.Equal([new CadPoint(0, 0), new CadPoint(3, 4)], dimension.Points);
    }

    [Fact]
    public void CoordinateInputRejectsZeroLengthDimensionAndKeepsFirstPoint()
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument { Layers = [layer] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Dimension" };

        viewport.SubmitCoordinate("2,2");
        var rejected = viewport.SubmitCoordinate("2,2");
        Assert.False(viewport.SubmitCoordinate("5,6").Completed);
        var completed = viewport.SubmitCoordinate("1,7");

        Assert.False(rejected.Success);
        Assert.Contains("distinct", rejected.Message, StringComparison.Ordinal);
        Assert.True(completed.Completed);
        Assert.Equal([new CadPoint(2, 2), new CadPoint(5, 6)], Assert.Single(drawing.Entities).Points);
    }
}

public sealed class DrawingViewportTextTests
{
    [Fact]
    public void CoordinateInputSetsInsertionPointThenCreatesLiteralText()
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument { Layers = [layer] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Text" };
        var textRequests = 0;
        viewport.TextEntryRequested += (_, _) => textRequests++;

        var insertion = viewport.SubmitCoordinate("10,20");
        var completed = viewport.SubmitCoordinate("line");

        Assert.True(insertion.Success);
        Assert.False(insertion.Completed);
        Assert.Equal(1, textRequests);
        Assert.False(viewport.IsAwaitingTextEntry);
        Assert.True(completed.Completed);
        var text = Assert.Single(drawing.Entities);
        Assert.Equal(EntityKind.Text, text.Kind);
        Assert.Equal("line", text.Text);
        Assert.Equal(TextGeometry.DefaultHeight, text.TextHeight);
        Assert.Equal(new CadPoint(10, 20), Assert.Single(text.Points));
    }

    [Fact]
    public void BlankTextIsRejectedWithoutLosingInsertionPoint()
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument { Layers = [layer] };
        var viewport = new DrawingViewport { Drawing = drawing, ActiveTool = "Text" };

        viewport.SubmitCoordinate("2,3");
        var rejected = viewport.SubmitCoordinate("  ");

        Assert.False(rejected.Success);
        Assert.True(viewport.IsAwaitingTextEntry);
        Assert.Empty(drawing.Entities);
        Assert.True(viewport.HandleEscape());
        Assert.False(viewport.IsAwaitingTextEntry);
    }
}
