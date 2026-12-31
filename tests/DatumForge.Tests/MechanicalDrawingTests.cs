using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class MechanicalDrawingTests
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
    public void GuideLayerAndStationsUndoTogether()
    {
        Run("RECT 0,0 40,20", "C 10,10 3", "SELECT ALL", "DRAFT GUIDES Down 8 15");
        Assert.False(Drawing.Layers.Last().IsPrintable);
        Assert.Equal([0d, 7, 10, 13, 40], Drawing.Entities.Skip(2).Select(e => e.Points[0].X));
        Assert.All(Drawing.Entities.Skip(2), e => Assert.Equal(-23, e.Points[1].Y));
        Run("UNDO");
        Assert.Single(Drawing.Layers);
        Assert.Equal(2, Drawing.Entities.Count);
        Run("REDO");
        Assert.Equal(7, Drawing.Entities.Count);
    }

    [Fact]
    public void RefreshAfterUnlockMovesTheProjectionAndItsDimensionsTogether()
    {
        Run("LINE 0,0 20,0", "SELECT ALL", "DRAFT VIEW Body 2", "DRAFT PROJECT Up 5 10", "DHO 0,5 20,5 3");
        Assert.Equal(2, Drawing.Entities[3].MeasurementScale);
        var layer = new DrawingLayer { Name = "Projected", IsLocked = true };
        Drawing.Layers.Add(layer);
        Drawing.Entities[1].LayerId = Drawing.Entities[2].LayerId = layer.Id;
        Run("SELECT #001", "MOVE 0,0 4,0", "SELECT #001");
        Assert.False(_engine.Execute("DRAFT SYNC").Success);
        layer.IsLocked = false;
        Run("SELECT #001", "DRAFT SYNC");
        Assert.Equal(4, Drawing.Entities[1].Points[0].X);
        Assert.Equal(4, Drawing.Entities[3].Points[0].X);
        Run("UNDO");
        Assert.Equal(0, Drawing.Entities[3].Points[0].X);
        Assert.NotNull(Drawing.Entities[1].Attachment);
    }

    [Fact]
    public void ProjectionTracksSourceThroughUndoAndCopiesAreIndependent()
    {
        Run("C 5,10 3", "SELECT ALL", "DRAFT PROJECT right 2 12", "SELECT #001", "MOVE 0,0 2,4");
        Assert.Equal(new CadPoint(10, 11), Drawing.Entities[1].Points[0]);
        Run("UNDO");
        Assert.Equal(7, Drawing.Entities[1].Points[0].Y);
        Run("REDO", "SELECT #002", "COPY 0,0 0,15");
        Assert.Null(Drawing.Entities.Last().Attachment);
        Assert.NotNull(Drawing.Entities[1].Attachment);
    }

    [Fact]
    public void HatchExcludesTrueCircleAndRejectsExcessiveRows()
    {
        Run("RECT 0,0 20,10", "C 10,5 3", "SELECT ALL");
        Assert.False(_engine.Execute("DRAFT HATCH 1e-10 45").Success);
        Run("DRAFT HATCH 2 0");
        var hatch = Assert.Single(Drawing.Entities, e => e.Kind == EntityKind.Hatch);
        var middle = HatchGeometry.Strokes(hatch).Where(e => e.Start.Y == 5).ToArray();
        Assert.Equal(2, middle.Length);
        Assert.Equal(7, middle[0].End.X);
        Assert.Equal(13, middle[1].Start.X);
        Run("UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }

    [Fact]
    public void SectionCutsThroughMaterialAtSpecifiedOrdinate()
    {
        Run("PL 0,0 40,0 40,20 0,20 CLOSE", "C 12,10 5", "SELECT ALL");
        Assert.False(_engine.Execute("DRAFT SECTION 25 8 10 2 B").Success);
        Run("DRAFT SECTION 13 8 10 2 B");
        Assert.Equal(new CadPoint(8, -10), Drawing.Entities[2].Points[2]);
        Assert.Equal(new CadPoint(16, -18), Drawing.Entities[3].Points[0]);
        Assert.Contains(Drawing.Entities, e => e.Text == "SECTION B–B");
        Run("UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }

    [Theory]
    [InlineData("", "Ø8 THRU", 3)]
    [InlineData(" COUNTERBORE 14 6", "Ø8 THRU  ⌴ Ø14 ↧6", 4)]
    [InlineData(" COUNTERSINK 16 90", "Ø8 THRU  ⌵ Ø16 × 90°", 4)]
    [InlineData(" TAP 10 1.5", "M10 × 1.5 THRU", 4)]
    public void NewHolePlacesOpeningAndAttachedNoteTogether(string feature, string note, int count)
    {
        Assert.True(_engine.BeginHolePlacement("DRAFT HOLE 8 1 2 Left" + feature).Success);
        var preview = _engine.PreviewHole(new(30, 40), out var error);
        Assert.Null(error);
        Assert.Equal(count, preview.Length);
        Assert.Equal(new CadPoint(30, 40), preview[0].Points[0]);
        Assert.Empty(Drawing.Entities);
        Assert.False(_engine.SubmitPoint(new(1e100, 1)).Success);
        var result = _engine.Execute("@29,38");
        Assert.True(result.Success, result.Message);
        Assert.Equal("DRAFT HOLE 8 30 40 Left" + feature, result.ReplayCommand);
        Assert.False(_engine.IsPlacingDraft);
        Assert.Equal(count, _engine.Selection.Count);
        Assert.Equal(preview[0].Points, Drawing.Entities[0].Points);
        var leader = Drawing.Entities[^1];
        Assert.Equal(note, leader.Text);
        Assert.True(leader.Points[1].X < 30);
        Assert.NotNull(leader.Attachment);
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
        Run(result.ReplayCommand!);
        Assert.Equal(count, Drawing.Entities.Count);
    }

    [Fact]
    public void OnlyHoleToolsAcceptNoneAsANoteSide()
    {
        Run("L 0,0 20,0", "SELECT ALL");
        Assert.False(_engine.Execute("DRAFT DATUM A None").Success);
        Assert.False(_engine.Execute("DRAFT HOLE 8 0 0 Other").Success);
        Assert.False(_engine.Execute("DRAFT HOLE 8 0 0 None COUNTERBORE 6 2").Success);
        Assert.Single(Drawing.Entities);
    }

    [Theory]
    [InlineData("", 2)]
    [InlineData(" COUNTERBORE 14 6", 3)]
    [InlineData(" COUNTERSINK 16 90", 3)]
    [InlineData(" TAP 10 1.5", 3)]
    public void HoleWithoutSizeNoteKeepsGeometryDuringPlacementAndReplay(string feature, int count)
    {
        Assert.True(_engine.BeginHolePlacement("DRAFT HOLE 8 0 0 none" + feature).Success);
        var preview = _engine.PreviewHole(new(30, 40), out var error);
        Assert.Null(error);
        Assert.Equal(count, preview.Length);
        Assert.Equal(EntityKind.CenterMark, preview[^1].Kind);
        Assert.DoesNotContain(preview, e => e.Kind == EntityKind.Leader);
        var result = _engine.SubmitPoint(new(30, 40));
        Assert.True(result.Success, result.Message);
        Assert.Equal("DRAFT HOLE 8 30 40 None" + feature, result.ReplayCommand);
        Assert.Equal(preview.Select(e => e.Kind), Drawing.Entities.Select(e => e.Kind));
        Run("UNDO");
        Assert.Empty(Drawing.Entities);
        Run(result.ReplayCommand!);
        Assert.Equal(preview.Select(e => e.Kind), Drawing.Entities.Select(e => e.Kind));
    }

    [Fact]
    public void ExistingThroughHolesNeedAtLeastOneAnnotation()
    {
        Run("C 0,0 4", "C 30,0 4", "SELECT ALL");
        var empty = _engine.Execute("DRAFT THROUGH None NOMARK");
        Assert.False(empty.Success);
        Assert.Contains("center marks", empty.Message);
        Assert.Equal(2, Drawing.Entities.Count);
        Run("DRAFT THROUGH Right NOMARK");
        Assert.Equal(3, Drawing.Entities.Count);
        Assert.Equal("2 × Ø8 THRU", Drawing.Entities[^1].Text);
        Assert.NotNull(Drawing.Entities[^1].Attachment);
        Run("UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData(" COUNTERBORE 14 6", 2)]
    [InlineData(" COUNTERSINK 16 90", 2)]
    [InlineData(" TAP 10 1.5", 2)]
    public void HolePlacementWithoutCenterMarksKeepsOptionalLeaderAndReplay(string feature, int geometryCount)
    {
        foreach (var side in new[] { "None", "Left" })
        {
            Assert.True(_engine.BeginHolePlacement($"DRAFT HOLE 8 0 0 {side}{feature} nomark").Success);
            var preview = _engine.PreviewHole(new(30, 40), out var error);
            Assert.Null(error);
            Assert.DoesNotContain(preview, e => e.Kind == EntityKind.CenterMark);
            Assert.Equal(geometryCount + (side == "None" ? 0 : 1), preview.Length);
            if (side == "Left")
                Assert.NotNull(Assert.Single(preview, e => e.Kind == EntityKind.Leader).Attachment);
            var result = _engine.SubmitPoint(new(30, 40));
            Assert.True(result.Success, result.Message);
            Assert.Equal($"DRAFT HOLE 8 30 40 {side}{feature} NOMARK", result.ReplayCommand);
            Assert.Equal(preview.Select(e => e.Kind), Drawing.Entities.Select(e => e.Kind));
            Run("UNDO", result.ReplayCommand!);
            Assert.Equal(preview.Select(e => e.Kind), Drawing.Entities.Select(e => e.Kind));
            Run("UNDO");
            Assert.Empty(Drawing.Entities);
        }
    }

    [Fact]
    public void HoleSelectionAndSizeErrorsIdentifyHowToRecover()
    {
        Run("C 0,0 4", "C 30,0 5", "SELECT ALL");
        Assert.Contains("different diameters", _engine.Execute("DRAFT THROUGH Left").Message);
        Run("SELECT #001");
        Assert.Contains("8 mm", _engine.Execute("DRAFT COUNTERBORE 8 2 Left").Message);
        Assert.Contains("depth", _engine.Execute("DRAFT COUNTERBORE 12 0 Left").Message);
        Assert.Contains("180", _engine.Execute("DRAFT COUNTERSINK 12 195 Right").Message);
        Assert.False(_engine.BeginHolePlacement("DRAFT HOLE -4 0 0 Right").Success);
        Assert.True(_engine.BeginHolePlacement("DRAFT HOLE 10 0 0 Right").Success);
        Drawing.Layers[0].IsLocked = true;
        Assert.False(_engine.Execute("").Success);
        _engine.Cancel();
        Assert.False(_engine.IsPlacingDraft);
        Drawing.Layers[0].IsLocked = false;
        Run("DRAFT THROUGH Right");
        Assert.Equal(2, Drawing.Entities.Count(e => e.Kind == EntityKind.Circle));
        Assert.Equal("Ø8 THRU", Drawing.Entities[^1].Text);
    }

    [Fact]
    public void MetricThreadUsesMillimetersForAnInchOpening()
    {
        Drawing.Units = DrawingUnits.Inches;
        Assert.Contains("12.7 mm", _engine.Execute("DRAFT HOLE 0.5 0 0 Right TAP 10 1.5").Message);
        Run("DRAFT HOLE 0.5 0 0 Right TAP 14 2");
        Assert.Equal(7 / 25.4, Drawing.Entities[1].Radius, 9);
        Assert.Equal("M14 × 2 THRU", Drawing.Entities[^1].Text);
    }

    [Theory]
    [InlineData("COUNTERBORE 14 6", EntityKind.Circle, "⌴ Ø14 ↧6")]
    [InlineData("COUNTERSINK 16 90", EntityKind.Circle, "⌵ Ø16 × 90°")]
    [InlineData("TAP 10 1.5", EntityKind.Arc, "M10 × 1.5 THRU")]
    public void PatternsShareACountedLeader(string tool, EntityKind rim, string note)
    {
        Run("C 0,0 4", "C 30,0 4", "SELECT ALL");
        Assert.False(_engine.Execute("DRAFT COUNTERSINK 16 180 Left").Success);
        Run($"DRAFT {tool} Right");
        Assert.Equal(2, Drawing.Entities.Skip(2).Count(e => e.Kind == rim));
        Assert.Equal(2, Drawing.Entities.Count(e => e.Kind == EntityKind.CenterMark));
        var leader = Assert.Single(Drawing.Entities, e => e.Kind == EntityKind.Leader);
        Assert.StartsWith("2 × ", leader.Text);
        Assert.Contains(note, leader.Text);
        Run("UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }

    [Fact]
    public void SymbolsUseTheSelectedEdge()
    {
        Run("LINE 3,4 13,14", "SELECT ALL", "DRAFT DATUM B Left");
        Assert.Equal("B", Drawing.Entities.Last().Text);
        Run("UNDO", "SELECT ALL", "DRAFT FINISH 1.6 Left");
        Assert.Equal(new CadPoint(8, 9), Drawing.Entities[1].Points[1]);
        Assert.Equal("Ra 1.6", Drawing.Entities.Last().Text);
    }

    [Fact]
    public void DimensionsLinkOnCreationAndDetachOnEraseInOneUndoStep()
    {
        Run("C 0,0 2", "C 20,0 2", "DHO 0,0 20,0 6", "DDI #002 30,10", "SELECT #002", "MOVE 0,0 4,3");
        Assert.Equal(24, Drawing.Entities[2].Radius);
        Assert.Equal(new CadPoint(24, 3), Drawing.Entities[3].Points[0]);
        Run("SELECT #002", "ERASE");
        Assert.All(Drawing.Entities, e => Assert.Null(e.Attachment));
        Run("UNDO");
        Assert.All(Drawing.Entities.Skip(2), e => Assert.NotNull(e.Attachment));
        Run("REDO");
        Assert.All(Drawing.Entities, e => Assert.Null(e.Attachment));
    }

    [Fact]
    public void SharedEndpointsDoNotSilentlyChooseASource()
    {
        Run("LINE 0,0 10,0", "LINE 0,0 0,5", "SELECT ALL", "DRAFT VIEW Lug 2", "DHO 0,0 10,0 5");
        Assert.Null(Drawing.Entities.Last().Attachment);
        Assert.Equal(2, Drawing.Entities.Last().MeasurementScale);
        Run("SELECT #001 #003", "DRAFT LINK", "SELECT #001", "MOVE 0,0 8,0");
        Assert.Equal(new CadPoint(8, 0), Drawing.Entities.Last().Points[0]);
    }

    [Fact]
    public void DetailsAssociateWithTheirOwnCopiedGeometry()
    {
        Run("C 0,0 5", "DDI #001 20,10", "SELECT ALL", "DRAFT DETAIL A 3:1 100 0");
        var copy = Drawing.Entities[4];
        var annotation = Drawing.Entities[5];
        Assert.Equal(copy.Id, annotation.Attachment!.First.Source);
        Run("SELECT #005", "SET RADIUS 21");
        Assert.Equal(7, annotation.Radius / annotation.MeasurementScale);
        Assert.Equal(5, Drawing.Entities[1].Radius);
        Run("SELECT #006", "COPY 0,0 30,0");
        Assert.Null(Drawing.Entities.Last().Attachment);
    }

    [Fact]
    public void ArcRadiusFollowsItsCurveAndSupportsRelinking()
    {
        Run("ARC 5,0 0,5 -5,0", "DRA #001", "SELECT LAST", "DRAFT UNLINK", "SELECT ALL", "DRAFT LINK",
            "SELECT #001", "MOVE 0,0 6,4");
        Assert.Equal(6, Drawing.Entities[1].Points[0].X, 8);
        Assert.Equal(4, Drawing.Entities[1].Points[0].Y, 8);
    }

    [Fact]
    public void LinkedBoreKeepsItsFitInSvgWhenResized()
    {
        Run("C 0,0 5", "DDI #001 20,10", "SELECT ALL", "DRAFT LINK", "SELECT #002", "DRAFT TOLERANCE H7",
            "SELECT #001", "SET RADIUS 8");
        Assert.Equal(8, Drawing.Entities[1].Radius);
        Assert.Contains("Ø16 H7 mm", SvgDrawingExporter.Create(Drawing).ToString());
        Run("UNDO");
        Assert.Equal(5, Drawing.Entities[1].Radius);
        Run("REDO", "SELECT #002", "DRAFT UNLINK", "SELECT #001", "SET RADIUS 9");
        Assert.Equal(8, Drawing.Entities[1].Radius);
    }

    [Fact]
    public void CountedHoleLeaderFollowsRimAndDetachesWhenSizesDiverge()
    {
        Run("C 0,0 2", "C 20,0 2", "SELECT ALL", "LEADER 40,0", "SELECT #001 #002", "SET RADIUS 3");
        var leader = Drawing.Entities.Last();
        Assert.Equal(3, leader.Radius);
        Assert.Equal(new CadPoint(23, 0), leader.Points[0]);
        Assert.Equal(2, leader.Attachment!.Sources().Count());
        Run("SELECT #001", "SET RADIUS 4");
        Assert.Null(leader.Attachment);
        Run("UNDO", "SELECT #001", "ERASE");
        Assert.Null(leader.Attachment);
        Run("UNDO");
        Assert.NotNull(leader.Attachment);
    }

    [Fact]
    public void LeaderFollowsEndpointAndCopiesOnlyKeepInternalLinks()
    {
        Run("LINE 0,0 20,0", "LEADER 0,0 30,10 Deburr", "SELECT #001", "MOVE 0,0 3,4");
        Assert.Equal(new CadPoint(3, 4), Drawing.Entities[1].Points[0]);
        Assert.Equal(new CadPoint(30, 10), Drawing.Entities[1].Points[1]);
        Run("SELECT ALL", "COPY 0,0 0,20");
        Assert.Equal(Drawing.Entities[2].Id, Drawing.Entities[3].Attachment!.First.Source);
        Run("SELECT #002", "COPY 0,0 0,40");
        Assert.Null(Drawing.Entities.Last().Attachment);
    }

    [Fact]
    public void BatchRepairStaysInViewAndHasOneUndoStep()
    {
        Run("C 0,0 5", "C 20,0 2", "SELECT ALL", "DRAFT VIEW Lug", "DHO 0,0 20,0 5",
            "DDI #001 10,10", "SELECT #003 #004", "DRAFT UNLINK", "C 0,0 5", "SELECT #003 #004", "DRAFT LINK");
        Assert.All(Drawing.Entities.Skip(2).Take(2), d => Assert.Equal(Drawing.Entities[0].Id, d.Attachment!.First.Source));
        Run("UNDO");
        Assert.All(Drawing.Entities.Skip(2).Take(2), d => Assert.Null(d.Attachment));
        Run("SELECT #005", "DRAFT ADDVIEW Lug", "SELECT #003 #004");
        Assert.False(_engine.Execute("DRAFT LINK").Success);
        Assert.All(Drawing.Entities.Skip(2).Take(2), d => Assert.Null(d.Attachment));
    }

    [Fact]
    public void LinkedSpanTracksOneMovedEndpointAndRejectsAmbiguousSources()
    {
        Run("C 0,0 2", "C 20,0 2", "DHO 0,0 20,0 4", "C 20,0 4", "SELECT ALL");
        Assert.False(_engine.Execute("DRAFT LINK").Success);
        Run("SELECT #001 #002 #003", "DRAFT LINK", "SELECT #002", "MOVE 0,0 3,4");
        Assert.Equal(23, Drawing.Entities[2].Radius);
        Assert.Equal(new CadPoint(23, 4), Drawing.Entities[2].Points[1]);
        Run("UNDO");
        Assert.Equal(20, Drawing.Entities[2].Radius);
    }

    [Fact]
    public void SpacingSharesChainRowsAndAlignsLeaderLandings()
    {
        Run("DHO 0,0 20,0 1", "DHO 20,0 40,0 3", "DHO 0,0 40,0 2",
            "LEADER 1,3 30,5 A", "LEADER 4,0 40,6 B", "SELECT ALL", "DRAFT SPACE Positive 8");
        Assert.Equal([8d, 8, 16], Drawing.Entities.Take(3).Select(e => e.DimensionOffset));
        Assert.Equal(new CadPoint(40, 9.5), Drawing.Entities[3].Points[1]);
        Assert.Equal(new CadPoint(40, 1.5), Drawing.Entities[4].Points[1]);
        Run("UNDO");
        Assert.Equal(1, Drawing.Entities[0].DimensionOffset);
    }

    [Fact]
    public async Task NativeLinksSurviveSaveAndReopen()
    {
        Run("C 0,0 5", "DDI #001 20,10", "SELECT ALL", "DRAFT LINK", "SELECT #001", "DRAFT PROJECT Up 1 5");
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "Links.dfdraw");
            var store = new ProjectStore();
            await store.SaveNewDrawingAsync(path, Drawing);
            _engine.SetDrawing(await store.LoadDrawingAsync(path));
            Run("SELECT #001", "SET RADIUS 9");
            Assert.Equal(9, Drawing.Entities[1].Radius);
            Assert.Equal(-9, Drawing.Entities[2].Points[0].X);
        }
        finally { directory.Delete(true); }
    }

    [Theory]
    [InlineData("Top")]
    [InlineData("Right")]
    [InlineData("Left")]
    [InlineData("Cabinet")]
    public void AxonometricBlockHasOnlyVisibleDepthEdges(string plane)
    {
        Run("RECT 0,0 40,20", "C 20,10 4", "SELECT ALL", $"DRAFT ISO {plane} 60 0 10");
        Assert.Equal(9, Drawing.Entities.Count);
        Assert.Equal(EntityKind.Polyline, Drawing.Entities[2].Kind);
        Assert.True(CadEllipse.TryCreate(Drawing.Entities[3], out var oval));
        Assert.Equal(new CadPoint(80, 10), oval.Center);
        Assert.Equal(16 * (plane == "Cabinet" ? 1 : Math.Sqrt(3) / 2), oval.RadiusX * oval.RadiusY, 8);
        Run("UNDO");
        Assert.Equal(2, Drawing.Entities.Count);
    }

    [Fact]
    public void RoundExtrusionAndProjectedArcHaveExactEndpoints()
    {
        Run("C 0,0 10", "SELECT ALL", "DRAFT ISO Top 50 0 12");
        Assert.True(CadEllipse.TryCreate(Drawing.Entities.Last(), out var rim));
        Assert.Equal(Math.PI, rim.SweepAngle);
        Assert.Equal(-12, rim.Start.Y, 8);
        Assert.Equal(-12 - 10 / Math.Sqrt(2), rim.Midpoint.Y, 8);
        Run("UNDO", "ARC START -5,0 MID 0,5 END 5,0", "SELECT #002", "DRAFT ISO Right 0 30 0");
        Assert.True(CadEllipse.TryCreate(Drawing.Entities.Last(), out var arc));
        Assert.Equal(-Math.PI, arc.SweepAngle, 8);
        Assert.Equal(5 * Math.Sqrt(3) / 2, arc.End.X, 8);
    }

    [Fact]
    public void SheetFitsPrintableGeometryInDrawingUnitsAndUndoesAsOne()
    {
        Drawing.Units = DrawingUnits.Inches;
        Run("RECT 0,0 16,8", "SELECT ALL", "DRAFT GUIDES Down 0 100");
        Assert.False(_engine.Execute("DRAFT SHEET Letter 1 BH Plate Steel A").Success);
        Run("DRAFT SHEET Letter Auto BH \"Bearing plate\" Steel A");
        var corners = Drawing.Entities[3].Points;
        Assert.Equal(22, corners[1].X - corners[0].X, 8);
        Assert.Equal(17, corners[2].Y - corners[1].Y, 8);
        Assert.Contains(Drawing.Entities, e => e.Text == "1:2");
        Assert.Contains(Drawing.Entities, e => e.Text == "Bearing plate");
        Run("UNDO");
        Assert.Equal(3, Drawing.Entities.Count);
    }

    [Fact]
    public void WholeViewMoveKeepsLinksAndSplitFreezesThemUntilUndo()
    {
        Run("LINE 0,0 30,0", "DHO 0,0 30,0 6", "SELECT ALL", "DRAFT LINK",
            "SELECT #001", "DRAFT PROJECT Up 5 10", "SELECT ALL", "MOVE 0,0 10,10");
        Assert.All(Drawing.Entities.Skip(1), e => Assert.NotNull(e.Attachment));
        Run("SELECT #001", "SPLIT 25,10");
        Assert.All(Drawing.Entities, e => Assert.Null(e.Attachment));
        Run("UNDO");
        Assert.All(Drawing.Entities.Skip(1), e => Assert.NotNull(e.Attachment));
        Run("SELECT #001", "MOVE 0,0 5,0");
        Assert.Equal(15, Drawing.Entities[1].Points[0].X);
        Assert.Equal(15, Drawing.Entities[2].Points[0].X);
    }

    [Fact]
    public void FilterSelectionCombinesLayerAndTypeWithoutLosingSelectionOnMiss()
    {
        Run("C 0,0 3", "C 10,0 4", "RECT 0,0 4,6");
        var rims = new DrawingLayer { Name = "Outer rims" };
        Drawing.Layers.Add(rims);
        Drawing.Entities[0].LayerId = Drawing.Entities[2].LayerId = rims.Id;
        Run("SELECT TYPE circle");
        Assert.Equal(2, _engine.Selection.Count);
        Run("SELECT LAYER \"Outer rims\" TYPE Circle");
        Assert.Equal(Drawing.Entities[0].Id, Assert.Single(_engine.Selection));
        Run("SELECT LAYER \"outer rims\"");
        Assert.Equal(2, _engine.Selection.Count);
        rims.IsVisible = false;
        Assert.False(_engine.Execute("SELECT TYPE rectangle").Success);
        Assert.Equal(2, _engine.Selection.Count);
        Run("SELECT TYPE circle");
        Assert.Equal(Drawing.Entities[1].Id, Assert.Single(_engine.Selection));
    }

    [Fact]
    public async Task NamedViewsAlignWithCaptionsAndKeepIndependentCopies()
    {
        Run("RECT 0,0 40,20", "SELECT LAST", "DRAFT VIEW Front", "RECT 80,50 100,60",
            "SELECT LAST", "DRAFT VIEW Top", "DRAFT CAPTION Auto 3", "DRAFT ALIGN X Front");
        Assert.Equal(2, _engine.Selection.Count);
        Assert.Equal(10, Drawing.Entities[1].Points[0].X);
        Assert.Equal(20, TextGeometry.Anchor(Drawing.Entities[2]).X, 7);
        Run("UNDO");
        Assert.Equal(80, Drawing.Entities[1].Points[0].X);
        Run("REDO", "SELECT VIEW Top", "COPY 0,0 40,0", "SELECT LAST", "SELECT VIEW");
        Assert.Equal(2, _engine.Selection.Count);
        Assert.NotEqual(Drawing.Entities[1].View!.Id, Drawing.Entities[3].View!.Id);
        Run("DRAFT UNGROUP");
        Assert.Null(Drawing.Entities[3].View);
        Run("UNDO");
        var path = Path.GetTempFileName();
        try
        {
            var store = new ProjectStore();
            await store.SaveDrawingAsync(path, Drawing);
            _engine.SetDrawing(await store.LoadDrawingAsync(path));
            Run("SELECT #002", "SELECT VIEW");
            Assert.Equal(2, _engine.Selection.Count);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SectionViewSelectionLeavesCutArrowsOnTheParent()
    {
        Run("RECT 0,0 40,20", "SELECT LAST", "DRAFT SECTION Mid 8 10 2 B", "SELECT VIEW \"Section B\"");
        Assert.Equal(3, _engine.Selection.Count);
        Assert.DoesNotContain(Drawing.Entities.Single(e => e.Kind == EntityKind.Centerline).Id, _engine.Selection);
    }

    [Fact]
    public void DetailEnlargesGeometryAndKeepsRealMeasurementsAndPaperText()
    {
        Run("RECT 0,0 20,10", "C 5,5 2", "DHO 0,0 20,0 -5", "SELECT ALL", "DRAFT DETAIL C 3 80 0");
        var detail = Drawing.Entities.Where(e => e.View?.Name == "Detail C").ToArray();
        Assert.Equal(4, detail.Length);
        Assert.Equal(6, detail[1].Radius);
        Assert.Equal(new CadPoint(75, 5), detail[1].Points[0]);
        Assert.Equal("DETAIL C  3:1", detail.Last().Text);
        Assert.Equal("C", Drawing.Entities[4].Text);
        Assert.Equal(3, detail[2].MeasurementScale);
        var svg = SvgDrawingExporter.Create(Drawing);
        var native = DatumForge.Infrastructure.Import.SvgDrawingImporter.Parse(svg.ToString()).Drawing;
        var dim = native.Entities.Single(e => e.Kind == EntityKind.Dimension && e.View != null);
        Assert.Equal(3, dim.MeasurementScale);
        Assert.True(DimensionGeometry.TryCreate(dim, out var line));
        Assert.Equal("20 mm", DimensionGeometry.DisplayLabel(line, Drawing.Units, null, null, dim.MeasurementScale));
        Run("SELECT VIEW \"Detail C\"");
        Assert.Equal(4, _engine.Selection.Count);
        Run("UNDO");
        Assert.Equal(3, Drawing.Entities.Count);
        Assert.False(_engine.Execute("DRAFT DETAIL C 0 0 0").Success);
    }

    [Fact]
    public void AxialSectionClipsBothBoreStepsAndOilPassageAndKeepsArrowsAtSource()
    {
        Run("RECT -80,-48 80,48", "C 0,0 22", "C 0,0 32", "SELECT ALL");
        Assert.False(_engine.Execute("DRAFT AXIAL 88 90 6 50 20 3 A").Success);
        Assert.False(_engine.Execute("DRAFT AXIAL 88 20 6 86 20 3 A").Success);
        Run("DRAFT AXIAL 88 20 6 50 20 3 A");
        var hatch = Assert.Single(Drawing.Entities, e => e.Kind == EntityKind.Hatch);
        Assert.Equal(3, hatch.Hatch!.Loops.Length);
        Assert.False(HatchGeometry.Contains(hatch, new(110, 30)));
        Assert.True(HatchGeometry.Contains(hatch, new(130, 30)));
        Assert.False(HatchGeometry.Contains(hatch, new(150, 40)));
        Assert.True(HatchGeometry.Contains(hatch, new(150, -40)));
        Assert.False(HatchGeometry.Contains(hatch, new(180, 20)));
        Run("SELECT VIEW \"Section A\"");
        Assert.Equal(7, _engine.Selection.Count);
        Assert.Equal(2, Drawing.Entities.Count(e => e.Text == "A" && e.View == null));
        Run("UNDO");
        Assert.Equal(3, Drawing.Entities.Count);
    }

    [Fact]
    public void PlainAxialSectionAlsoWorksWithCircularStock()
    {
        Run("C 10,10 24", "C 10,10 8", "SELECT ALL", "DRAFT AXIAL 40 0 0 0 12 2 B");
        Assert.Equal(2, Drawing.Entities.Single(e => e.Hatch != null).Hatch!.Loops.Length);
    }

    [Fact]
    public void SpaceLeadersClearsOrdinaryCaptionsInTheSavedGeometry()
    {
        Run("LEADER 0,0 20,10 Oil", "TEXT 24,9 OBLIQUE", "SELECT #001", "DRAFT SPACE Positive 8");
        Assert.True(Drawing.Entities[0].Points[1].Y > 13);
        Run("UNDO");
        Assert.Equal(10, Drawing.Entities[0].Points[1].Y);
    }

    [Fact]
    public void TitleRowsFitAnExistingBlockAndStackWithoutDuplicatingSharedEdges()
    {
        Run("RECT 0,0 180,32", "SELECT LAST", "DRAFT ROW SCALE \"Detail B 3:1\" Auto");
        Assert.Equal(7, Drawing.Entities.Count);
        Assert.Equal(42, Drawing.Entities[2].Points[0].Y);
        Assert.Equal(37, TextGeometry.Anchor(Drawing.Entities[6]).Y, 8);
        Run("DRAFT ROW REV A 8");
        Assert.Equal(50, Drawing.Entities[8].Points[0].Y);
        Run("UNDO");
        Assert.Equal(7, Drawing.Entities.Count);
        Run("DRAFT SHEET A3 Auto BH-160 Body Steel A", "DRAFT ROW CHECKED AB Auto");
        Assert.Equal("Title block", Drawing.Entities.Last().View!.Name);
        Run("SELECT VIEW \"Title block\"");
        Assert.Contains(Drawing.Entities.Last().Id, _engine.Selection);
        Assert.DoesNotContain(Drawing.Entities[7].Id, _engine.Selection);
    }

    [Fact]
    public void DetailMovesIndependentlyAndLinkedDimensionsUseTheParentScale()
    {
        Run("RECT 0,0 20,10", "SELECT LAST", "DRAFT VIEW Front", "DRAFT DETAIL D 3 80 0");
        var marker = Drawing.Entities[1];
        var detail = Drawing.Entities[3];
        Assert.Equal(2, _engine.Selection.Count);
        Run("MOVE 0,0 0,10");
        Assert.Equal(new CadPoint(10, 5), marker.Points[0]);
        Assert.Equal(new CadPoint(60, 0), detail.Points[0]);
        Run("DHO 60,0 120,0 -8", "SELECT #004 #006", "DRAFT LINK");
        var dim = Drawing.Entities.Last();
        Assert.Equal(3, dim.MeasurementScale);
        Assert.Equal(detail.View, dim.View);
        Run("SELECT VIEW Front", "MOVE 0,0 4,5");
        Assert.Equal(new CadPoint(14, 10), marker.Points[0]);
        Assert.Equal(new CadPoint(60, 0), dim.Points[0]);
        Run("SELECT #006", "SET VIEWSCALE 2");
        Assert.Equal(2, dim.MeasurementScale);
        Run("UNDO");
        Assert.Equal(3, dim.MeasurementScale);
    }
}
