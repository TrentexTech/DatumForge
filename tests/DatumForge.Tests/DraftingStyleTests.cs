using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class DraftingStyleTests
{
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
        var style = DimensionStyle.Technical with { Precision = 2 };
        Assert.True(engine.SetDimensionStyle(style).Success);
        Assert.False(engine.SetDimensionStyle(style with { Precision = 7 }).Success);
        engine.Execute("UNDO");
        Assert.Equal(DimensionStyle.Classic, drawing.DimensionStyle);
        engine.Execute("REDO");
        Assert.Equal(style, drawing.DimensionStyle);
        var svg = SvgDrawingExporter.Create(drawing);
        Assert.Equal("120.00", svg.Descendants().Single(e => e.Name.LocalName == "text").Value);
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
        }
        finally { directory.Delete(true); }
    }
}
