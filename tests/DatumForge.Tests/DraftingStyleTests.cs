using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class DraftingStyleTests
{
    [Fact]
    public void ScriptAppliesMarksAndCalloutsTogetherOrRollsBack()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var engine = new DrawingCommandEngine(drawing);
        const string script = "CIRCLE 0,0 R4\nCIRCLE 30,0 R4\nSELECT #001\nSELECT SAME TYPE\nCENTERMARK\nSELECT #001\nSELECT SAME TYPE\nCENTERLINE\nSELECT #001\nSELECT SAME TYPE\nLEADER 45,10";
        Assert.False(engine.ExecuteScript(script + "\nCENTERMARK 1,1 1,1").Success);
        Assert.Empty(drawing.Entities);
        var result = engine.ExecuteScript(script);
        Assert.True(result.Success, result.Message);
        Assert.Equal(6, drawing.Entities.Count);
        Assert.Equal(2, drawing.Entities.Last().HoleCount);
        engine.Execute("UNDO");
        Assert.Empty(drawing.Entities);
    }

    [Fact]
    public void CenterMarkUsesBothArmsForSnappingSelectionAndBounds()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var engine = new DrawingCommandEngine(drawing);
        Assert.True(engine.Execute("CENTERMARK 2,3 7,3").Success);
        var mark = Assert.Single(drawing.Entities);
        Assert.Equal(EntityKind.CenterMark, mark.Kind);
        Assert.Equal(new CadSelectionBounds(-3, -2, 7, 8), EntityGeometry.VisibleBounds(drawing));
        Assert.Same(mark, EntityHitTester.HitTest(drawing, new(2, 7), .1));
        Assert.Null(EntityHitTester.HitTest(drawing, new(4, 5), .1));
        Assert.Contains(mark.Id, EntityRectangleSelector.Select(drawing, new(1, 6), new(3, 7), true));
        Assert.Empty(EntityRectangleSelector.Select(drawing, new(1, 2), new(8, 4), false));
        Assert.Equal(new CadPoint(2, -2), ObjectSnapper.FindNearest(drawing, new(2, -2), .1, ObjectSnapMode.Endpoint)!.Point);
        engine.SetSelection([mark.Id]);
        var grip = engine.BeginGrip(EntityGrip.Handles(mark).First())!;
        Assert.True(engine.ApplyGrip(grip, new(0, 0)).Success);
        Assert.Equal(new CadPoint(5, 0), mark.Points[1]);
        Assert.True(engine.Execute("SET LENGTH 3").Success);
        Assert.Equal(new CadPoint(3, 0), mark.Points[1]);
        Assert.False(engine.Execute("CENTERMARK 0,0 0,0").Success);
    }

    [Fact]
    public void SelectedCirclesAndOppositeEdgesProduceEditableCenterGeometry()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var engine = new DrawingCommandEngine(drawing);
        engine.Execute("CIRCLE 0,0 R5");
        engine.Execute("CIRCLE 30,0 R5");
        var ids = drawing.Entities.Select(e => e.Id).ToArray();
        engine.SetSelection(ids);
        Assert.True(engine.Execute("CENTERMARK").Success);
        Assert.Equal(2, drawing.Entities.Count(e => e.Kind == EntityKind.CenterMark));
        engine.Execute("UNDO");
        Assert.Equal(2, drawing.Entities.Count);
        engine.Execute("REDO");
        engine.SetSelection(ids);
        Assert.True(engine.Execute("CENTERLINE").Success);
        Assert.Equal([new CadPoint(-6, 0), new CadPoint(36, 0)], drawing.Entities.Last().Points);
        engine.Execute("LINE 0,4 10,4");
        engine.Execute("LINE 10,8 0,8");
        engine.SetSelection(drawing.Entities.TakeLast(2).Select(e => e.Id));
        Assert.True(engine.Execute("CENTERLINE").Success);
        Assert.Equal([new CadPoint(0, 6), new CadPoint(10, 6)], drawing.Entities.Last().Points);
        var svg = SvgDrawingExporter.Create(drawing);
        var restored = SvgDrawingImporter.Parse(svg.ToString()).Drawing;
        Assert.Equal(drawing.Entities.Select(e => e.Kind), restored.Entities.Select(e => e.Kind));
        Assert.Single(restored.Layers);
    }

    [Fact]
    public void LeadersSupportLiteralNotesAndSelectedHoleCounts()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()], DimensionStyle = DimensionStyle.Technical };
        var engine = new DrawingCommandEngine(drawing);
        Assert.True(engine.Execute("LEADER 1,2 10,20 \"Finish edge\"").Success);
        Assert.Equal("Finish edge", Assert.Single(drawing.Entities).Text);
        engine.Execute("LEADER");
        engine.SubmitPoint(new(1, 2));
        Assert.False(engine.SubmitPoint(new(1, 2)).Success);
        engine.SubmitPoint(new(2, 4));
        Assert.True(engine.IsAwaitingText);
        engine.Execute("UNDO");
        Assert.Equal("UNDO", drawing.Entities.Last().Text);
        engine.Execute("CIRCLE 0,0 R2.5");
        engine.Execute("CIRCLE 10,0 R2.5");
        engine.SetSelection(drawing.Entities.TakeLast(2).Select(e => e.Id));
        Assert.False(engine.Execute("LEADER 10,0").Success);
        Assert.True(engine.Execute("LEADER 20,0").Success);
        var leader = drawing.Entities.Last();
        Assert.Equal(2, leader.HoleCount);
        Assert.Equal(new CadPoint(12.5, 0), leader.Points[0]);
        engine.SetSelection([leader.Id]);
        Assert.False(engine.Execute("SET COUNT 2.5").Success);
        Assert.True(engine.Execute("SET COUNT 6").Success);
        var svg = SvgDrawingExporter.Create(drawing);
        Assert.Contains("6 × Ø5", svg.ToString());
        var restored = SvgDrawingImporter.Parse(svg.ToString()).Drawing;
        Assert.Equal(3, restored.Entities.Count(e => e.Kind == EntityKind.Leader));
        Assert.Equal(6, restored.Entities.Last().HoleCount);
        engine.Execute("UNDO");
        Assert.Equal(2, drawing.Entities.Last().HoleCount);
    }

    [Fact]
    public async Task DrawingStyleIsUndoableAndSurvivesFirstSaveAndSvg()
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument
        {
            Layers = [layer],
            Entities = [new DrawingEntity { Kind = EntityKind.Dimension, LayerId = layer.Id, Points = [new(0, 0), new(120, 0)] }]
        };
        var engine = new DrawingCommandEngine(drawing);
        var style = DimensionStyle.Technical with { Precision = 2, LabelHeightMm = 5 };
        Assert.False(engine.SetDimensionStyle(style with { LabelHeightMm = double.NaN }).Success);
        Assert.True(engine.SetDimensionStyle(style).Success);
        Assert.False(engine.SetDimensionStyle(style with { Precision = DimensionStyle.MaximumPrecision + 1 }).Success);
        engine.Execute("UNDO");
        Assert.Equal(DimensionStyle.Classic, drawing.DimensionStyle);
        engine.Execute("REDO");
        Assert.Equal(style, drawing.DimensionStyle);
        var svg = SvgDrawingExporter.Create(drawing);
        Assert.Equal("120.00", svg.Descendants().Single(e => e.Name.LocalName == "text").Value);
        Assert.Equal("5", (string?)svg.Descendants().Single(e => e.Name.LocalName == "text").Attribute("font-size"));
        Assert.Equal(2, svg.Descendants().Count(e => e.Name.LocalName == "polygon"));
        Assert.Equal(4, svg.Descendants().Count(e => e.Name.LocalName == "line"));
        Assert.Equal(style, SvgDrawingImporter.Parse(svg.ToString()).Drawing.DimensionStyle);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "Style.dfdraw");
            var store = new ProjectStore();
            await store.SaveNewDrawingAsync(path, drawing);
            Assert.Equal(style, (await store.LoadDrawingAsync(path)).DimensionStyle);
            Assert.DoesNotContain("isValid", await File.ReadAllTextAsync(path));
        }
        finally { directory.Delete(true); }
    }
}
