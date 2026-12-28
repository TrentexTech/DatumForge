using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class DraftingStyleTests
{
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
