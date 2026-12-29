using System.Text.Json;
using System.Text.Json.Nodes;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;

namespace DatumForge.Tests;

public sealed class DrawingViewTests
{
    private readonly DrawingCommandEngine _engine = new(new DrawingDocument { Layers = [new DrawingLayer()] });
    private DrawingDocument Drawing => _engine.Drawing!;

    private void Run(params string[] commands)
    {
        foreach (var command in commands)
        {
            var result = _engine.Execute(command);
            Assert.True(result.Success, $"{command} — {result.Message}");
        }
    }

    [Fact]
    public void ReferenceDimensionsRetainTheirLiveValueAndTolerance()
    {
        Run("C 0,0 6", "SELECT ALL", "DRAFT VIEW Lug 3", "DDI #001 12,12", "SELECT LAST",
            "DRAFT TOLERANCE H7", "DRAFT REFERENCE On", "SELECT #001", "SET RADIUS 9");
        var dim = Drawing.Entities.Last();
        Assert.Equal(6, EntityProperties.Measurements(dim).Single().Value);
        Assert.Contains("Ø6 H7 REF", _engine.Execute("INSPECT #002").Message);
        Assert.True(JsonSerializer.Deserialize<DrawingDocument>(JsonSerializer.Serialize(Drawing))!.Entities.Last().IsReference);
        var imported = SvgDrawingImporter.Parse(SvgDrawingExporter.Create(Drawing).ToString()).Drawing;
        Assert.Equal("<> H7 REF", imported.Entities.Single(e => e.Kind == EntityKind.Dimension).DimensionLabel);
        Run("SELECT LAST", "SET REFERENCE Off");
        Assert.Equal("<> H7", dim.DimensionLabel);
        Run("UNDO");
        Assert.True(dim.IsReference);
        Assert.NotNull(dim.Attachment);
    }

    [Fact]
    public void RatiosAndIllustrationsSurviveCaptionInspectionUndoAndSvg()
    {
        Run("C 0,0 6", "SELECT ALL", "DRAFT VIEW Oblique 3:4", "DRAFT CAPTION Auto 3", "DDI #001 12,12");
        Assert.Equal("3:4", Drawing.Views.Single().DisplayScale);
        Assert.Contains("True diameter 16", _engine.Execute("INSPECT #001").Message);
        Assert.Contains("Ø16", _engine.Execute("INSPECT #003").Message);
        Run("SELECT VIEW Oblique", "DRAFT CALIBRATEVIEW NTS");
        Assert.Equal("Oblique  NTS", Drawing.Entities[1].Text);
        Assert.Equal("NTS", Drawing.Entities[2].DimensionLabel);
        Assert.DoesNotContain("True diameter", _engine.Execute("INSPECT #001").Message);
        Assert.True(SvgDrawingImporter.Parse(SvgDrawingExporter.Create(Drawing).ToString()).Drawing.Views.Single().NotToScale);
        Run("UNDO");
        Assert.Equal("3:4", Drawing.Views.Single().DisplayScale);
        Run("REDO", "SELECT VIEW Oblique", "DRAFT CALIBRATEVIEW 2:3");
        Assert.Equal("2:3", Drawing.Views.Single().DisplayScale);
        Assert.Equal("Oblique", Drawing.Entities[1].Text);
    }

    [Fact]
    public void SectionMarkerAndCaptionRelabelAsOneEdit()
    {
        Run("RECT 0,0 40,20", "SELECT LAST", "DRAFT VIEW Body", "DRAFT SECTION Mid 8 10 2 B", "SELECT MARKER");
        Assert.Equal(9, _engine.Selection.Count);
        Run("DRAFT RELABEL C");
        Assert.Contains(Drawing.Views, v => v.Name == "Section C");
        Assert.Contains(Drawing.Entities, e => e.Text == "SECTION C–C");
        Assert.Equal(2, Drawing.Entities.Count(e => e.Text == "C" && e.View?.Name == "Body"));
        Run("UNDO");
        Assert.Contains(Drawing.Entities, e => e.Text == "SECTION B–B");
        Assert.Contains(Drawing.Views, v => v.Name == "Section B");
    }

    [Theory]
    [InlineData("DETAILMARK Lug D", "DETAIL D  Lug  3:1", 2)]
    [InlineData("CUTMARK Lug D Vertical 8", "SECTION D–D  Lug", 9)]
    public void MarkAnExistingViewAndRetainTheConnection(string command, string caption, int count)
    {
        Run("C 90,0 10", "SELECT LAST", "DRAFT VIEW Lug 3", "RECT 0,0 20,10", "SELECT LAST", $"DRAFT {command}");
        Assert.Equal(count, _engine.Selection.Count);
        Assert.Equal(caption, Drawing.Entities.Last().Text);
        var saved = JsonSerializer.Deserialize<DrawingDocument>(JsonSerializer.Serialize(Drawing))!;
        Assert.Equal(count + 1, saved.Entities.Count(e => e.Marker == saved.Entities.Last().Marker));
        Run("SELECT LAST", "DRAFT RELABEL E");
        Assert.Contains(" E", Drawing.Entities.Last().Text);
        Run("UNDO", "UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }

    [Fact]
    public void LegacyMembersBecomeOneOwnedViewAndBadReferencesAreRejected()
    {
        Run("RECT 0,0 30,15", "C 10,10 1");
        var json = JsonSerializer.SerializeToNode(Drawing)!;
        json.AsObject().Remove("Views");
        json["FormatVersion"] = 16;
        var id = Guid.NewGuid();
        foreach (var member in json["Entities"]!.AsArray())
            member!["view"] = JsonSerializer.SerializeToNode(new { Id = id, Name = "Lug", Scale = 3 });
        var drawing = json.Deserialize<DrawingDocument>()!;
        var view = Assert.Single(drawing.Views);
        Assert.Equal(id, view.Id);
        Assert.Equal(3, view.Scale);
        Assert.Equal(drawing.Entities.Select(e => e.Id), view.MemberIds);
        Assert.All(drawing.Entities, e => Assert.Same(view, e.View));
        var saved = JsonSerializer.SerializeToNode(drawing)!;
        Assert.All(saved["Entities"]!.AsArray(), e => Assert.Null(e!["view"]));
        saved["Views"]![0]!["MemberIds"]![0] = Guid.NewGuid();
        Assert.Throws<JsonException>(() => saved.Deserialize<DrawingDocument>());
    }

    [Fact]
    public void AddRemoveAndRenamePreserveIdentityAndIndividualEdits()
    {
        Run("RECT 0,0 30,15", "SELECT LAST", "DRAFT VIEW Lug 3", "LINE 0,1 0,2", "SELECT LAST");
        var id = Assert.Single(Drawing.Views).Id;
        Assert.False(_engine.Execute("DRAFT VIEW lug").Success);
        Run("DRAFT ADDVIEW Lug", "DRAFT RENAMEVIEW Bracket");
        Assert.Equal(id, Drawing.Views.Single().Id);
        Assert.Equal(2, Drawing.Views.Single().MemberIds.Length);
        Run("SELECT LAST", "MOVE 0,0 5,0", "SELECT LAST", "DRAFT REMOVEVIEW");
        Assert.Null(Drawing.Entities[1].View);
        Assert.Equal(0, Drawing.Entities[0].Points[0].X);
        Run("UNDO");
        Assert.Same(Drawing.Views.Single(), Drawing.Entities[1].View);
        Run("UNDO", "UNDO");
        Assert.Equal("Lug", Drawing.Views.Single().Name);
    }

    [Fact]
    public void AutomaticCaptionsFollowTheViewUntilManuallyEdited()
    {
        Run("RECT 0,0 30,12", "SELECT LAST", "DRAFT VIEW Body", "DRAFT CAPTION Auto 4");
        var anchor = TextGeometry.Anchor(Drawing.Entities.Last());
        Run("DRAFT RENAMEVIEW Bracket");
        Assert.Equal("Bracket", Drawing.Entities.Last().Text);
        Assert.Equal(anchor, TextGeometry.Anchor(Drawing.Entities.Last()));
        Run("SELECT LAST", "SET TEXT Custom", "DRAFT RENAMEVIEW Top");
        Assert.Equal("Custom", Drawing.Entities.Last().Text);
        Run("UNDO", "UNDO", "SELECT LAST", "DRAFT RENAMEVIEW Side");
        Assert.Equal("Side", Drawing.Entities.Last().Text);
        Run("SELECT #001", "DRAFT DETAIL A 3 80 0", "DRAFT CALIBRATEVIEW 2");
        Assert.Equal("DETAIL A  2:1", Drawing.Entities.Last().Text);
    }

    [Fact]
    public void MovingAWholeViewNeverLeavesLockedMembersBehind()
    {
        Run("RECT 0,0 30,12", "C 10,5 2", "SELECT ALL", "DRAFT VIEW Body");
        var locked = new DrawingLayer { IsLocked = true };
        Drawing.Layers.Add(locked);
        Drawing.Entities[1].LayerId = locked.Id;
        Run("SELECT VIEW Body");
        Assert.False(_engine.Execute("MOVE 0,0 10,0").Success);
        Assert.Equal(0, Drawing.Entities[0].Points[0].X);
        Run("SELECT #001", "MOVE 0,0 10,0");
        Assert.Equal(10, Drawing.Entities[0].Points[0].X);
    }

    [Fact]
    public void AnnotationsAndHatchesJoinTheirSourceViewAtTrueScale()
    {
        Run("RECT 0,0 30,15", "C 12,9 3", "SELECT ALL", "DRAFT VIEW Lug 3", "HATCH 3 45",
            "DHO 0,0 30,0 -5", "DIMDIAMETER #002", "SELECT #002", "CENTERMARK");
        var view = Assert.Single(Drawing.Views);
        Assert.Equal(6, view.MemberIds.Length);
        Assert.All(Drawing.Entities, e => Assert.Same(view, e.View));
        Assert.All(Drawing.Entities.Where(e => e.Kind == EntityKind.Dimension), e => Assert.Equal(3, e.MeasurementScale));
        Run("LINE 0,0 1,1", "DHO 0,0 30,0 10");
        Assert.Null(Drawing.Entities.Last().View);
    }

    [Fact]
    public void WholeViewTransformsPreserveTrueSizesAndUndoWithGeometry()
    {
        Run("RECT 0,0 30,12", "SELECT LAST", "DRAFT VIEW Body", "HATCH 3 45",
            "DHO 0,0 30,0 -5", "SELECT LAST", "DRAFT CAPTION Auto 4",
            "DRAFT PLACEVIEW 100 50", "DRAFT SCALEVIEW 3", "DRAFT ROTATEVIEW 90");
        var view = Assert.Single(Drawing.Views);
        Assert.Equal(90, view.RotationDegrees, 8);
        Assert.Equal(new CadPoint(100, 50), view.Origin);
        Assert.Equal(3, view.Scale);
        Assert.Equal(4, _engine.Selection.Count);
        Assert.Equal(3, Drawing.Entities[1].Hatch!.Spacing);
        Assert.True(Drawing.Entities[1].Hatch!.Associative);
        Assert.Equal(90, Drawing.Entities[2].Radius, 8);
        Assert.Equal(3, Drawing.Entities[2].MeasurementScale);
        Assert.Equal(4, Drawing.Entities[3].TextHeight);
        var imported = SvgDrawingImporter.Parse(SvgDrawingExporter.Create(Drawing).ToString()).Drawing;
        Assert.Equal(90, Assert.Single(imported.Views).RotationDegrees, 8);
        Run("UNDO", "UNDO");
        Assert.Equal(1, Drawing.Views.Single().Scale);
        Assert.Equal(0, Drawing.Views.Single().RotationDegrees);
        Assert.Equal(30, Drawing.Entities[2].Radius);
        Run("REDO", "REDO", "SELECT VIEW Body", "MOVE 0,0 10,20");
        Assert.Equal(new CadPoint(110, 70), Drawing.Views.Single().Origin);
    }

    [Fact]
    public void DetailRatiosAreAbsoluteAndPreservePaperSpacingOnReducedSources()
    {
        Run("RECT 0,0 20,10", "SELECT LAST", "DRAFT VIEW Body 1:2", "HATCH 2 45",
            "DHO 0,0 20,0 -5", "SELECT VIEW Body");
        Assert.False(_engine.Execute("DRAFT DETAIL B 1:0 100 0").Success);
        Run("DRAFT DETAIL B 2:1 100 0");
        var detail = Drawing.Views.Single(v => v.Name == "Detail B");
        Assert.Equal(2, detail.Scale);
        var dim = detail.Members(Drawing).Single(e => e.Kind == EntityKind.Dimension);
        Assert.Equal(80, dim.Radius);
        Assert.Equal(40, dim.Radius / dim.MeasurementScale);
        Assert.Equal(2, detail.Members(Drawing).Single(e => e.Hatch != null).Hatch!.Spacing);
        Run("DRAFT SCALEVIEW 1:4");
        Assert.Equal("DETAIL B  1:4", Drawing.Entities.Last().Text);
        Assert.Equal(40, dim.Radius / dim.MeasurementScale);
        Run("UNDO", "UNDO", "SELECT VIEW Body", "DRAFT DETAIL C 3 100 0");
        Assert.Equal(1.5, Drawing.Views.Last().Scale);
    }

    [Fact]
    public void ScalingACompleteDetailDiffersFromEditingOneMember()
    {
        Run("RECT 0,0 20,10", "SELECT LAST", "DRAFT DETAIL A 3 80 0", "DRAFT SCALEVIEW 2");
        Assert.Equal("DETAIL A  2:1", Drawing.Entities.Last().Text);
        Run("SELECT #004", "DRAFT ROTATEVIEW 45", "DRAFT ROTATEVIEW 0");
        Assert.Equal(0, Drawing.Views.Single().RotationDegrees, 8);
        Drawing.Layers[0].IsLocked = true;
        Assert.False(_engine.Execute("DRAFT SCALEVIEW 3").Success);
        Assert.Equal(2, Drawing.Views.Single().Scale);
    }

    [Fact]
    public void HiddenViewIsExcludedFromCanvasToolsAndExportWithoutChangingLayers()
    {
        Run("RECT 0,0 30,12", "SELECT LAST", "DRAFT VIEW Body", "DRAFT HIDEVIEW Body");
        Assert.Empty(_engine.Selection);
        Assert.True(Drawing.Layers[0].IsVisible);
        Assert.False(SvgDrawingExporter.HasPrintableGeometry(Drawing));
        Assert.Null(EntityGeometry.VisibleBounds(Drawing));
        Assert.Null(EntityHitTester.HitTest(Drawing, default, .1));
        Assert.Empty(EntityRectangleSelector.Select(Drawing, new(-1, -1), new(50, 50), false));
        Assert.Null(ObjectSnapper.FindNearest(Drawing, default, .1, ObjectSnapMode.Endpoint));
        Assert.False(_engine.Execute("SELECT #001").Success);
        Run("UNDO", "SELECT VIEW Body");
        Assert.Single(_engine.Selection);
        Run("REDO");
        Assert.Empty(_engine.Selection);
        Run("C 80,0 5", "SELECT ALL");
        Assert.Single(_engine.Selection);
        Assert.DoesNotContain("Body", SvgDrawingExporter.Create(Drawing).ToString());
        var saved = JsonSerializer.Deserialize<DrawingDocument>(JsonSerializer.Serialize(Drawing))!;
        Assert.False(Assert.Single(saved.Views).IsVisible);
        Assert.False(saved.Entities[0].IsViewVisible);
        Run("DRAFT SHOWVIEW Body", "SELECT ALL");
        Assert.Equal(2, _engine.Selection.Count);
    }

    [Fact]
    public void CalibratingAnExistingDetailKeepsGeometryAndReportsTrueSizesDuringPlacement()
    {
        Run("RECT 0,0 48,48", "C 24,24 13.5", "DHO 0,0 48,0 -8", "SELECT ALL",
            "DRAFT VIEW Lug", "DRAFT CALIBRATEVIEW 3");
        Assert.Equal(48, Drawing.Entities[2].Radius);
        Assert.Equal(3, Drawing.Entities[2].MeasurementScale);
        Run("DIMHORIZONTAL");
        Assert.True(_engine.SubmitPoint(new(0, 0)).Success);
        var placing = _engine.SubmitPoint(new(48, 0));
        Assert.Contains("16 mm", placing.Message);
        Assert.Equal(3, _engine.PendingMeasurementScale(new(10, -5)));
        Assert.True(_engine.SubmitPoint(new(10, -5)).Success);
        Assert.Equal(3, Drawing.Entities.Last().MeasurementScale);
        Run("SELECT #002", "DRAFT COUNTERBORE 16 9 Right");
        Assert.Equal(24, Drawing.Entities[^3].Radius);
        Assert.Contains("Ø9 THRU", Drawing.Entities.Last().Text);
        Assert.All(Drawing.Entities, e => Assert.Same(Drawing.Views.Single(), e.View));
    }

    [Fact]
    public void ExplodeAndJoinStayInTheView()
    {
        Run("RECT 0,0 30,15", "SELECT LAST", "DRAFT VIEW Body", "EXPLODE", "SELECT VIEW Body");
        Assert.Equal(4, _engine.Selection.Count);
        Run("JOIN", "SELECT VIEW Body");
        Assert.Single(_engine.Selection);
    }

    [Fact]
    public void CopiesAndHistoryKeepIndependentViewsWithoutDanglingMembers()
    {
        Run("RECT 0,0 30,15", "SELECT LAST", "DRAFT VIEW Lug", "COPY 0,0 40,0");
        Assert.Equal(["Lug", "Lug 2"], Drawing.Views.Select(v => v.Name));
        var copy = Drawing.Views[1];
        Run("SELECT VIEW \"Lug 2\"", "ERASE");
        Assert.Single(Drawing.Views);
        Run("UNDO");
        Assert.Equal(copy.Id, Drawing.Views[1].Id);
        Run("REDO");
        Assert.Single(Drawing.Views);
    }
}
