using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class QuickSelectionTests
{
    private readonly DrawingLayer _outline = new() { Name = "Outline" };
    private readonly DrawingLayer _detail = new() { Name = "Detail" };
    private readonly DrawingLayer _locked = new() { Name = "Locked", IsLocked = true };
    private readonly DrawingLayer _hidden = new() { Name = "Hidden", IsVisible = false };
    private readonly DrawingCommandEngine _engine;
    private readonly DrawingDocument _drawing;

    public QuickSelectionTests()
    {
        _drawing = new DrawingDocument { Layers = [_outline, _detail, _locked, _hidden] };
        _engine = new DrawingCommandEngine(_drawing);
    }

    private Guid Add(DrawingLayer layer, EntityKind kind = EntityKind.Line, DimensionKind dimension = default)
    {
        var entity = new DrawingEntity
        {
            LayerId = layer.Id,
            Kind = kind,
            DimensionKind = dimension,
            Points = kind == EntityKind.Circle ? [new(0, 0)] : [new(0, 0), new(10, 0)],
            Radius = kind == EntityKind.Circle ? 3 : 0
        };
        _drawing.Entities.Add(entity);
        return entity.Id;
    }

    private void Select(string option, params Guid[] ids)
    {
        var result = _engine.Execute("SELECT " + option);
        Assert.True(result.Success, result.Message);
        Assert.True(_engine.Selection.SetEquals(ids), result.Message);
    }

    [Fact]
    public void SimilarKeepsTypeAndLayerPairedAcrossExamples()
    {
        var line = Add(_outline);
        var other = Add(_outline);
        var circle = Add(_detail, EntityKind.Circle);
        var match = Add(_detail, EntityKind.Circle);
        var differentType = Add(_outline, EntityKind.Circle);
        var differentLayer = Add(_detail);
        var locked = Add(_locked);
        Add(_hidden);
        Assert.False(_engine.Execute("select similar").Success);
        _engine.SetSelection([line, circle]);
        Select("similar", line, other, circle, match);
        Select("previous", line, circle);
        Select("same layer", line, other, circle, match, differentType, differentLayer);
        Select("#001", line);
        Select("same type", line, other, differentLayer, locked);
        Select("invert", circle, match, differentType);
        Select("editable", line, other, circle, match, differentType, differentLayer);
        Select("all", line, other, circle, match, differentType, differentLayer, locked);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void SameTypeSeparatesDimensionsAndSkipsMissingExamples()
    {
        var first = Add(_outline, EntityKind.Dimension, DimensionKind.Radius);
        var second = Add(_detail, EntityKind.Dimension, DimensionKind.Radius);
        Add(_outline, EntityKind.Dimension, DimensionKind.Diameter);
        _engine.SetSelection([first]);
        Select("same type", first, second);
        _detail.IsVisible = false;
        Select("same type", first);
        _outline.IsVisible = false;
        Assert.False(_engine.Execute("select same layer").Success);
        Assert.Equal(first, Assert.Single(_engine.Selection));
    }

    [Fact]
    public void PreviousRestoresAfterMoveAndFiltersDeletedAndNewlyHiddenObjects()
    {
        var line = Add(_outline);
        var hiddenLater = Add(_detail);
        var deleted = Add(_outline);
        _engine.SetSelection([line, hiddenLater, deleted]);
        Assert.True(_engine.Execute("move @5,0").Success);
        Assert.Empty(_engine.Selection);
        _detail.IsVisible = false;
        _drawing.Entities.RemoveAll(e => e.Id == deleted);
        Select("previous", line);
        Select("none");
        Select("previous", line);
        _engine.SetDrawing(new DrawingDocument { Layers = [_outline] });
        Assert.False(_engine.HasPreviousSelection);
        Assert.False(_engine.Execute("SELECT PREVIOUS").Success);
    }

    [Fact]
    public void TargetSelectionRespectsEligibilityAndWaitsForConfirmation()
    {
        var line = Add(_outline);
        var other = Add(_detail);
        var locked = Add(_locked);
        Add(_hidden);
        _engine.SetSelection([line, locked]);
        Select("none");
        Assert.True(_engine.Execute("erase").Success);
        Select("previous", line);
        Select("invert", other);
        Select("all", line, other);
        Assert.True(_engine.IsSelectingTargets);
        Assert.Equal(4, _drawing.Entities.Count);
        Assert.True(_engine.Execute("").Success);
        Assert.Equal(2, _drawing.Entities.Count);
        Assert.True(_engine.Execute("undo").Success);
        Select("previous", line, other);
    }

    [Fact]
    public void SingleTargetToolRejectsMultiplePreviousObjectsAndCanRetry()
    {
        var line = Add(_outline);
        Add(_detail);
        Assert.True(_engine.Execute("select all").Success);
        Select("none");
        Assert.True(_engine.Execute("split").Success);
        Assert.False(_engine.Execute("select previous").Success);
        Assert.True(_engine.IsSelectingTargets);
        Assert.Empty(_engine.Selection);
        _detail.IsLocked = true;
        Select("previous", line);
        Assert.False(_engine.IsSelectingTargets);
        Assert.Equal(DrawingCommand.Split, _engine.Tool);
    }

    [Fact]
    public void AtomicScriptCommitsOrRollsBackSelectionHistoryWithTheSelection()
    {
        var a = Add(_outline);
        var b = Add(_detail);
        Select("#001", a);
        Select("#002", b);
        Assert.False(_engine.ExecuteScript("SELECT ALL\nSELECT NONE\nINVALID").Success);
        Assert.Equal(b, Assert.Single(_engine.Selection));
        Assert.True(_engine.ExecuteScript("SELECT PREVIOUS\nSELECT SAME LAYER\nSELECT NONE").Success);
        Assert.Empty(_engine.Selection);
        Select("previous", a);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void ExistingNamedObjectsStillTakePrecedenceInTextCommands()
    {
        var first = _engine.Execute("LINE previous = 0,0 1,1").CreatedEntity!;
        var last = Add(_outline);
        Select("last", last);
        Select("previous", first.Id);
        Assert.True(_engine.SelectObjects(SelectionAction.Previous).Success);
        Assert.Equal(last, Assert.Single(_engine.Selection));
    }
}
