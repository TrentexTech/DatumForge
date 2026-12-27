using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class DrawingCommandEngineTests
{
    private static DrawingDocument NewDrawing() => new() { Layers = [new DrawingLayer()] };

    [Fact]
    public void RotationAroundAnExternalPivotPreviewsAndCommitsOnlyEditableObjects()
    {
        var drawing = NewDrawing();
        var locked = new DrawingLayer { IsLocked = true };
        drawing.Layers.Add(locked);
        var edge = new DrawingEntity { LayerId = drawing.Layers[0].Id, Points = [new(10, 0), new(20, 0)] };
        var circle = new DrawingEntity { LayerId = edge.LayerId, Kind = EntityKind.Circle, Points = [new(30, 0)], Radius = 2 };
        var fixedEdge = new DrawingEntity { LayerId = locked.Id, Points = [new(40, 0), new(50, 0)] };
        drawing.Entities.AddRange([edge, circle, fixedEdge]);
        var engine = new DrawingCommandEngine(drawing);
        Assert.True(engine.BeginRotationAroundPoint().Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.True(engine.CancelTargetSelection().Success);
        engine.SetSelection([fixedEdge.Id]);
        Assert.False(engine.BeginRotationAroundPoint().Success);
        engine.SetSelection([edge.Id, circle.Id, fixedEdge.Id]);
        Assert.True(engine.BeginRotationAroundPoint().Success);
        var pivot = new CadPoint(5, 5);
        Assert.False(engine.SubmitPoint(pivot).Completed);
        Assert.False(engine.SubmitPoint(pivot).Success);
        Assert.True(engine.PickingRotationReference);
        Assert.False(engine.ExecuteScript("LINE 1,1 2,2").Success);
        Assert.True(engine.Execute("@10,0").Success);
        Assert.Equal(new CadPoint(15, 5), engine.Anchor);
        Assert.False(engine.SubmitPoint(pivot).Success);
        Assert.Empty(engine.PreviewRotation(pivot));
        var preview = engine.PreviewRotation(new(5, -5));
        Assert.Equal(2, preview.Count);
        Assert.False(engine.CanUndo);
        Assert.Equal(new CadPoint(10, 0), edge.Points[0]);
        var result = engine.Execute("-90");
        Assert.True(result.Success);
        Assert.Equal(pivot, result.Transform!.RotationPivot);
        Assert.Equal(preview[0].Points, edge.Points);
        Assert.Equal(preview[1].Points, circle.Points);
        Assert.Equal(0, edge.Points[0].X, 8);
        Assert.Equal(0, edge.Points[0].Y, 8);
        Assert.Equal(-20, circle.Points[0].Y, 8);
        Assert.Equal(2, circle.Radius);
        Assert.Equal(new CadPoint(40, 0), fixedEdge.Points[0]);
        Assert.Null(engine.Pivot);
        Assert.True(engine.Execute(DrawingCommand.Undo).Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(new CadPoint(10, 0), edge.Points[0]);
        Assert.Equal(new CadPoint(30, 0), circle.Points[0]);
    }

    [Fact]
    public void ScaleAroundAnExternalPivotUsesOneFactorForAllEditableObjects()
    {
        var drawing = NewDrawing();
        var locked = new DrawingLayer { IsLocked = true };
        drawing.Layers.Add(locked);
        var edge = new DrawingEntity { LayerId = drawing.Layers[0].Id, Points = [new(10, 0), new(20, 0)] };
        var circle = new DrawingEntity { LayerId = edge.LayerId, Kind = EntityKind.Circle, Points = [new(30, 0)], Radius = 2 };
        var fixedEdge = new DrawingEntity { LayerId = locked.Id, Points = [new(40, 0), new(50, 0)] };
        drawing.Entities.AddRange([edge, circle, fixedEdge]);
        var engine = new DrawingCommandEngine(drawing);
        Assert.True(engine.BeginScaleAroundPoint().Success);
        Assert.True(engine.IsSelectingTargets);
        Assert.True(engine.CancelTargetSelection().Success);
        engine.SetSelection([fixedEdge.Id]);
        Assert.False(engine.BeginScaleAroundPoint().Success);
        engine.SetSelection([edge.Id, circle.Id, fixedEdge.Id]);
        Assert.True(engine.BeginScaleAroundPoint().Success);
        var pivot = new CadPoint(5, 5);
        Assert.False(engine.SubmitPoint(pivot).Completed);
        Assert.False(engine.SubmitPoint(pivot).Success);
        Assert.True(engine.PickingPivotReference);
        Assert.Empty(engine.PreviewScale(new(15, 5)));
        Assert.True(engine.Execute("@10,0").Success);
        Assert.Equal(new CadPoint(15, 5), engine.Anchor);
        Assert.False(engine.SubmitPoint(pivot).Success);
        Assert.Empty(engine.PreviewScale(pivot));
        foreach (var factor in new[] { "0", "-2", "1" })
            Assert.False(engine.Execute(factor).Success);

        var preview = engine.PreviewScale(new(5, 25));
        Assert.Equal(2, preview.Count);
        Assert.False(engine.CanUndo);
        Assert.Equal(new CadPoint(10, 0), edge.Points[0]);
        var result = engine.Execute("2");
        Assert.True(result.Success);
        Assert.Equal(pivot, result.Transform!.Pivot);
        Assert.Null(result.Transform.RotationPivot);
        Assert.Equal(preview[0].Points, edge.Points);
        Assert.Equal(preview[1].Points, circle.Points);
        Assert.Equal(new CadPoint(15, -5), edge.Points[0]);
        Assert.Equal(new CadPoint(55, -5), circle.Points[0]);
        Assert.Equal(4, circle.Radius);
        Assert.Equal(new CadPoint(40, 0), fixedEdge.Points[0]);
        Assert.Null(engine.Pivot);
        Assert.True(engine.Execute(DrawingCommand.Undo).Success);
        Assert.False(engine.CanUndo);
        Assert.Equal(new CadPoint(10, 0), edge.Points[0]);
        Assert.Equal(new CadPoint(30, 0), circle.Points[0]);
        Assert.Equal(2, circle.Radius);
    }

    [Fact]
    public void NamesAndAliasesResolveWithoutAcceptingEnumNumbers()
    {
        foreach (var command in Enum.GetValues<DrawingCommand>())
        {
            Assert.True(DrawingCommands.TryResolve($" {command.ToString().ToUpperInvariant()} ", out var resolved));
            Assert.Equal(command, resolved);
        }
        foreach (var input in new[] { null, "", "2", "Line,Arc", "line 1,2" })
            Assert.False(DrawingCommands.TryResolve(input, out _));

        Assert.Equal(Enum.GetNames<EntityTransformKind>().Append("Array").Append("Stretch").Append("Split").Append("Trim").Append("Extend").Append("Offset")
            .Append("Fillet").Append("Chamfer").Append("Join").Append("Explode"), DrawingCommands.ModifyTools);
        Assert.Equal(Enum.GetNames<EntityKind>().Concat(["Polygon", "DimHorizontal", "DimVertical", "DimRadius", "DimDiameter", "DimAngular", "DimAngular3P"]),
            DrawingCommands.DrawingTools.Skip(1));
    }

    [Theory]
    [InlineData("L", "3,4", EntityKind.Line)]
    [InlineData("c", "5", EntityKind.Circle)]
    [InlineData("rect", "3x4", EntityKind.Rectangle)]
    [InlineData("rec", "@3,4", EntityKind.Rectangle)]
    [InlineData("dim", "@5<0", EntityKind.Dimension)]
    [InlineData("t", "erase", EntityKind.Text)]
    public void MixedTypedAndPointInputCreatesOneUndoableEntity(string alias, string input, EntityKind kind)
    {
        var drawing = NewDrawing();
        var engine = new DrawingCommandEngine(drawing);
        var results = new List<CommandResult>();
        engine.Executed += results.Add;
        Assert.Equal(CommandEffect.Tool, engine.Execute(alias).Effect);
        Assert.False(engine.SubmitPoint(new(1, 2)).Completed);
        Assert.False(engine.CanUndo);
        var result = engine.Execute(input);
        if (kind == EntityKind.Dimension)
        {
            Assert.False(result.Completed);
            Assert.False(engine.CanUndo);
            result = engine.Execute("");
        }
        Assert.True(result.Completed);
        Assert.Equal(CommandEffect.Drawing, result.Effect);
        var entity = Assert.Single(drawing.Entities);
        Assert.Same(entity, result.CreatedEntity);
        Assert.Equal(kind, entity.Kind);
        Assert.Equal(kind == EntityKind.Dimension ? 4 : 3, results.Count);
        Assert.Null(engine.Anchor);
        Assert.True(engine.Execute("u").Success);
        Assert.Empty(drawing.Entities);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute(DrawingCommand.Redo).Success);
        Assert.Equal(entity.Id, Assert.Single(drawing.Entities).Id);
        Assert.False(engine.CanRedo);
    }

    [Fact]
    public void ATextInsertionAlwaysTreatsTheNextStringAsContent()
    {
        var drawing = NewDrawing();
        var engine = new DrawingCommandEngine(drawing);
        engine.Execute("text");
        engine.Execute("1,2");
        Assert.False(engine.Execute("  ").Success);
        Assert.True(engine.IsAwaitingText);
        Assert.Equal("undo", engine.Execute("undo").CreatedEntity!.Text);
        Assert.False(engine.IsAwaitingText);
        Assert.True(engine.Execute("undo").Success);
        Assert.Empty(drawing.Entities);
    }

    [Theory]
    [InlineData(ArcPointOrder.StartEndMid, "5,0", "@-5,5")]
    [InlineData(ArcPointOrder.StartMidEnd, "0,5", "@5,-5")]
    public void ArcPreviewAndCommitUseTheSamePicksAfterRetry(ArcPointOrder order, string second, string last)
    {
        var engine = new DrawingCommandEngine(NewDrawing()) { ArcOrder = order };
        engine.Execute("a");
        engine.Execute("-5,0");
        engine.Execute(second);
        var reference = engine.Anchor;
        Assert.False(engine.Execute("@0,0").Success);
        Assert.Equal(reference, engine.Anchor);
        var candidate = order == ArcPointOrder.StartEndMid ? new CadPoint(0, 5) : new CadPoint(5, 0);
        Assert.True(engine.TryPendingArc(candidate, out var preview, out var points));
        var arc = engine.Execute(last).CreatedEntity!;
        Assert.Equal(preview.Radius, arc.Radius);
        Assert.Equal([points.Start, points.Mid, points.End], arc.Points);
        Assert.Null(engine.ArcStart);
    }

    [Fact]
    public void FailedInputDoesNotConsumeVerticesOrDiscardRedo()
    {
        var drawing = NewDrawing();
        var engine = new DrawingCommandEngine(drawing);
        engine.Execute("pl");
        engine.Execute("0,0");
        Assert.False(engine.Execute("").Success);
        engine.Execute("10<90");
        Assert.True(engine.Execute("").Success);
        engine.Execute("undo");
        engine.Execute("2,1");
        Assert.False(engine.Execute("bogus").Success);
        Assert.False(engine.SubmitPoint(new(double.NaN, 0)).Success);
        Assert.False(engine.Execute("@0,0").Success);
        engine.Execute("@2,4");
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.Execute("").Success);
        Assert.True(engine.CanRedo);
        Assert.Empty(drawing.Entities);
        var next = new DrawingLayer();
        drawing.Layers.Add(next);
        var line = engine.Execute("").CreatedEntity!;
        Assert.Equal(next.Id, line.LayerId);
        Assert.Equal([new CadPoint(2, 1), new(4, 5)], line.Points);
        Assert.False(engine.CanRedo);
        Assert.Empty(engine.Vertices);
    }

    [Fact]
    public void MeasurementUsesSnappedAimForLengthAndRawPointerForAngle()
    {
        var engine = new DrawingCommandEngine(NewDrawing());
        var context = new MeasurementContext(new(3, 4), new(0, 10));
        engine.Execute("line");
        engine.Execute("0,0");
        Assert.False(engine.Execute("8").Success);
        Assert.Equal(new CadPoint(0, 8), engine.Execute("8", context).CreatedEntity!.Points[1]);
        engine.Execute("0,0");
        Assert.Equal(new CadPoint(5, 0), engine.Execute("<0", context).CreatedEntity!.Points[1]);
        engine.Execute("rect");
        engine.Execute("0,0");
        var rectangle = engine.Execute("2x", new(new(-3, 4), new(-4, 10))).CreatedEntity!;
        Assert.Equal([new CadPoint(-2, 0), new(0, 0), new(0, 10), new(-2, 10)], rectangle.Points);
    }

    [Theory]
    [InlineData("m", "0,0", "@1,2", EntityTransformKind.Move)]
    [InlineData("co", "0,0", "1,2", EntityTransformKind.Copy)]
    [InlineData("ro", "10,0", "90", EntityTransformKind.Rotate)]
    [InlineData("sc", "10,0", "15,0", EntityTransformKind.Scale)]
    [InlineData("mi", "0,0", "0,1", EntityTransformKind.Mirror)]
    public void TransformUsesSelectionAndReturnsToSelect(string alias, string start, string end, EntityTransformKind kind)
    {
        var drawing = NewDrawing();
        var engine = new DrawingCommandEngine(drawing);
        Assert.True(engine.Execute(alias).Success);
        Assert.True(engine.IsSelectingTargets);
        engine.Execute("l");
        Assert.False(engine.IsSelectingTargets);
        engine.Execute("0,0");
        var line = engine.Execute("10,0").CreatedEntity!;
        engine.SetSelection([line.Id]);
        engine.Execute(alias);
        engine.Execute(start);
        var result = engine.Execute(end);
        Assert.Equal(kind, result.Transform!.Kind);
        Assert.Equal(line.Id, Assert.Single(result.Transform.EntityIds));
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Empty(engine.Selection);
        Assert.True(engine.Execute("undo").Success);
        Assert.Equal([new CadPoint(0, 0), new(10, 0)], Assert.Single(drawing.Entities).Points);
    }

    [Fact]
    public void FailedTransformCanBeRetriedAndLockedEntitiesStayProtected()
    {
        var drawing = NewDrawing();
        var engine = new DrawingCommandEngine(drawing);
        engine.Execute("l");
        engine.Execute("0,0");
        var entity = engine.Execute("1,1").CreatedEntity!;
        engine.SetSelection([entity.Id]);
        engine.Execute("move");
        engine.Execute("0,0");
        drawing.Layers[0].IsLocked = true;
        Assert.False(engine.Execute("1,2").Success);
        Assert.False(engine.Execute("delete").Success);
        drawing.Layers[0].IsLocked = false;
        Assert.False(engine.Execute("0,0").Success);
        Assert.True(engine.Execute("@1,2").Success);
        Assert.Equal(new CadPoint(1, 2), entity.Points[0]);
        engine.SetSelection([entity.Id]);
        Assert.True(engine.Execute("e").Success);
        Assert.Empty(drawing.Entities);
        engine.Execute("undo");
        engine.Execute("undo");
        engine.Execute("undo");
        Assert.False(engine.CanUndo);
    }

    [Fact]
    public void LayoutCommandsPreservePendingInputAndDoNotCreateDrawingHistory()
    {
        var engine = new DrawingCommandEngine(NewDrawing());
        Assert.False(engine.Execute("grid").Success);
        var layout = engine.Layout = new LayoutDefinition();
        engine.Execute("line");
        engine.Execute("0,0");
        foreach (var name in new[] { "grid", "snap", "osnap", "ortho", "polar" })
            Assert.Equal(CommandEffect.Layout, engine.Execute(name).Effect);
        Assert.False(layout.ShowGrid);
        Assert.False(layout.SnapToGrid);
        Assert.False(layout.SnapToObjects);
        Assert.False(layout.OrthographicTracking);
        Assert.True(layout.PolarTracking);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("@10,0").Completed);
    }

    [Fact]
    public void ChangingDrawingResetsInteractionAndKeepsSeparateHistories()
    {
        var first = NewDrawing();
        var second = NewDrawing();
        var engine = new DrawingCommandEngine(first);
        engine.Execute("pl");
        engine.Execute("1,1");
        engine.Cancel();
        Assert.Empty(engine.Vertices);
        engine.Execute("0,0");
        engine.Execute("@2,2");
        var entity = engine.Execute("").CreatedEntity!;
        engine.SetSelection([entity.Id]);
        engine.Execute("3,4");
        engine.SetDrawing(second);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Null(engine.Anchor);
        Assert.Empty(engine.Vertices);
        Assert.Empty(engine.Selection);
        Assert.False(engine.CanUndo);
        Assert.False(engine.Execute("@1,1").Success);
        engine.SetDrawing(first);
        Assert.True(engine.Execute("undo").Success);
        Assert.Empty(first.Entities);
        Assert.Empty(second.Entities);
    }
}
