using System.Globalization;
using DatumForge.App.ViewModels;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class SvgImportTests
{
    private static SvgImportResult Read(string body) => SvgDrawingImporter.Parse(
        $"<svg xmlns='http://www.w3.org/2000/svg' width='100mm' height='80mm' viewBox='0 0 100 80'>{body}</svg>");

    private static void Near(CadPoint expected, CadPoint actual) =>
        Assert.True(EntityGeometry.Distance(expected, actual) < 1e-8, $"Expected {expected}, found {actual}");

    [Fact]
    public void ViewBoxLayersAndNestedTransformsRespectSvgOrder()
    {
        var result = Read("""
            <g id="Framework" stroke="#38c" stroke-dasharray="4,2" opacity=".8" fill="none" transform="translate(2 5)">
              <g transform="scale(2)" style="stroke-width:.5; stroke-opacity:50%">
                <line x1="1" y1="2" x2="10" y2="15" />
                <polyline points="0,0 1,1 2,1" />
              </g>
              <rect x="1" y="2" width="10" height="4" transform="rotate(90 1 2)" />
              <polygon points="1,2 3,4 5,0"/>
              <circle cx="10" cy="12" r="4" transform="matrix(1 0 0 1 3 4)" />
              <path style="display:none" d="M1 1L4 4"/>
            </g>
            """);
        var entities = result.Drawing.Entities;
        Assert.Empty(result.Warnings);
        Assert.Equal(5, entities.Count);
        Assert.Equal([new CadPoint(4, 71), new(22, 45)], entities[0].Points);
        Assert.Equal(EntityKind.Polyline, entities[1].Kind);
        Assert.Equal(3, entities[1].Points.Count);
        Assert.Equal(EntityKind.Rectangle, entities[2].Kind);
        Near(new(3, 73), entities[2].Points[0]);
        Near(new(3, 63), entities[2].Points[1]);
        Assert.Equal(entities[3].Points[0], entities[3].Points[^1]);
        Assert.Equal(EntityKind.Circle, entities[4].Kind);
        Near(new(15, 59), entities[4].Points[0]);
        Assert.Equal(4, entities[4].Radius);
        var layer = result.Drawing.Layers[0];
        Assert.Equal("Framework", layer.Name);
        Assert.Equal("#3388CC", layer.Color);
        Assert.Equal(.4, layer.Opacity, 10);
        Assert.Equal(CadLineType.Dashed, layer.LineType);
        Assert.Equal(1, layer.LineWeightMm);
        Assert.Equal(layer.Id, entities[1].LayerId);
        Assert.NotEqual(layer.Id, entities[2].LayerId);
    }

    [Theory]
    [InlineData("96px", 1)]
    [InlineData("96", 1)]
    [InlineData("2.54cm", 1)]
    [InlineData("25.4mm", 1)]
    [InlineData("72pt", 1)]
    [InlineData("2in", 2)]
    public void PhysicalPagesConvertToTargetUnits(string width, double expected)
    {
        var result = SvgDrawingImporter.Parse($"""
            <svg width="{width}" viewBox="-20 5 100 50"><line x1="-20" y1="55" x2="80" y2="5"/></svg>
            """, DrawingUnits.Inches);
        var line = Assert.Single(result.Drawing.Entities);
        Near(new(0, 0), line.Points[0]);
        Near(new(expected, expected / 2), line.Points[1]);
        Assert.Equal(DrawingUnits.Inches, result.Drawing.Units);
    }

    [Fact]
    public void ViewportHandlesAspectRatioAndNonUniformScaling()
    {
        const string svg = """
            <svg width="200mm" height="100mm" viewBox="0 0 100 100">
              <circle cx="20" cy="30" r="10"/>
            </svg>
            """;
        var circle = Assert.Single(SvgDrawingImporter.Parse(svg).Drawing.Entities);
        Near(new(70, 70), circle.Points[0]);
        var outline = Assert.Single(SvgDrawingImporter.Parse(svg.Replace("<svg ", "<svg preserveAspectRatio='none' ")).Drawing.Entities);
        Assert.True(CadEllipse.TryCreate(outline, out var ellipse));
        Near(new(40, 70), ellipse.Center);
        Near(new(60, 70), ellipse.Quadrant(0));
        Assert.Equal(10, ellipse.RadiusY);
    }

    [Fact]
    public void RotatedEllipseRetainsBothAxesAndCenterAcrossSvgRoundTrip()
    {
        var result = Read("<ellipse cx='20' cy='30' rx='4' ry='9' transform='rotate(30 20 30)'/>");
        Assert.Empty(result.Warnings);
        Assert.True(CadEllipse.TryCreate(Assert.Single(result.Drawing.Entities), out var ellipse));
        Near(new(20, 50), ellipse.Center);
        Near(new(20 + 2 * Math.Sqrt(3), 48), ellipse.Quadrant(0));
        Assert.Equal(9, ellipse.RadiusY, 10);
        var svg = SvgDrawingExporter.Create(result.Drawing).ToString();
        Assert.Contains("<ellipse", svg);
        var imported = SvgDrawingImporter.Parse(svg);
        Assert.Empty(imported.Warnings);
        Assert.True(CadEllipse.TryCreate(Assert.Single(imported.Drawing.Entities), out var copy));
        Near(ellipse.Center, copy.Center);
        Near(ellipse.Quadrant(0), copy.Quadrant(0));
        Near(ellipse.Quadrant(1), copy.Quadrant(1));
    }

    [Fact]
    public void ShearedReflectedEllipticalArcKeepsItsEndpointsAndDirection()
    {
        var result = Read("<path transform='matrix(-1 0 .5 1 0 0)' d='M4 0 A4 2 0 0 1 0 2'/>");
        Assert.Empty(result.Warnings);
        Assert.True(CadEllipse.TryCreate(Assert.Single(result.Drawing.Entities), out var arc));
        Assert.True(arc.IsArc);
        Near(new(-4, 80), arc.Start);
        Near(new(1, 78), arc.End);
        Near(new(-3 / Math.Sqrt(2), 80 - Math.Sqrt(2)), arc.Midpoint);
        Assert.Equal(Math.PI / 2, arc.SweepAngle, 9);
    }

    [Fact]
    public void ShearedCircleBecomesAnEditableEllipseThroughTheTransformedExtrema()
    {
        var result = Read("<circle r='4' transform='matrix(1 0 .5 1 0 0)'/>");
        Assert.True(CadEllipse.TryCreate(Assert.Single(result.Drawing.Entities), out var ellipse));
        Near(new(0, 80), ellipse.Center);
        Near(new(4, 80), ellipse.Nearest(new(4, 80)));
        Near(new(2, 76), ellipse.Nearest(new(2, 76)));
        Assert.Equal(16 * Math.PI, ellipse.Area, 9);
    }

    [Fact]
    public void LocalReferencesResolveWithInheritedStyleAndPagePlacement()
    {
        var result = Read("""
            <defs><g id="unit"><rect width="5" height="4"/><circle cx="2" cy="3" r="1"/></g></defs>
            <use href="#unit" x="20%" y="50%" fill="#123"/>
            <use href="#unit" x="40%" transform="translate(3,5)" fill="#456"/>
            <use href="https://example.invalid/icon.svg#unit"/>
            """);
        Assert.Equal(4, result.Drawing.Entities.Count);
        Near(new(20, 40), result.Drawing.Entities[0].Points[0]);
        Near(new(45, 72), result.Drawing.Entities[3].Points[0]);
        Assert.Equal(["#112233", "#445566"], result.Drawing.Layers.Select(l => l.Color));
        Assert.Contains(result.Warnings, w => w.Contains("references"));
        Assert.Throws<InvalidDataException>(() => Read("<g id='a'><use href='#a'/></g>"));
    }

    [Fact]
    public void RelativeCommandsRepeatedArgumentsAndCloseProduceSeparateEditablePaths()
    {
        var result = Read("<path d='m10,10 5 0 v5 h-5z m30 0L45 25 50 30 M.5 2e1l5-3'/>");
        var paths = result.Drawing.Entities;
        Assert.Equal(3, paths.Count);
        Assert.Equal([new CadPoint(10, 70), new(15, 70), new(15, 65), new(10, 65), new(10, 70)], paths[0].Points);
        Assert.Equal([new CadPoint(40, 70), new(45, 55), new(50, 50)], paths[1].Points);
        Assert.Equal(EntityKind.Line, paths[2].Kind);
        Assert.Equal([new CadPoint(.5, 60), new(5.5, 63)], paths[2].Points);
    }

    [Theory]
    [InlineData(0, 0, 90)]
    [InlineData(0, 1, -90)]
    [InlineData(1, 0, 270)]
    [InlineData(1, 1, -270)]
    public void CircularArcsPreserveSweepAndSplitOnlyTheStraightRuns(int large, int sweep, int degrees)
    {
        var result = Read($"<path d='M0 10 H10 a10 10 0 {large}{sweep}10 10 v10'/>");
        var items = result.Drawing.Entities;
        Assert.Equal([EntityKind.Line, EntityKind.Arc, EntityKind.Line], items.Select(e => e.Kind));
        var p = items[1].Points;
        Assert.Equal(items[0].Points[^1], p[0]);
        Assert.Equal(items[2].Points[0], p[2]);
        Assert.True(ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc));
        Assert.Equal(degrees, arc.SweepAngle * 180 / Math.PI, 7);
        Assert.Equal(10, arc.Radius, 8);
    }

    [Fact]
    public void BezierRunsMeetNativeEllipticalArcsAndRoundedRectsRemainPolylines()
    {
        var result = Read("""
            <path d="M0 0 c10 20 20 20 30 0 s20 -20 30 0 Q65 10 70 0 t10 0 A10 6 30 0 0 90 10"/>
            <rect x="10" y="10" width="30" height="15" rx="4"/>
            """);
        Assert.Contains(result.Warnings, w => w.Contains("polylines"));
        var resultPaths = result.Drawing.Entities;
        Assert.Equal(3, resultPaths.Count);
        Assert.Equal(EntityKind.Polyline, resultPaths[2].Kind);
        Assert.True(resultPaths[2].Points.Count > 10);
        Assert.All(resultPaths, p => Assert.Null(EntityGeometry.ValidationProblem(p)));
        Assert.Equal(EntityKind.Bezier, resultPaths[0].Kind);
        var spans = BezierGeometry.Spans(resultPaths[0].Points).ToArray();
        Assert.Equal(4, spans.Length);
        Near(new(0, 80), spans[0].Start);
        Near(new(10, 60), spans[0].First);
        Near(new(30, 80), spans[0].End);
        Near(new(40, 100), spans[1].First);
        Near(new(60, 80), spans[1].End);
        Near(new(65, 75), spans[2].PointAt(.5));
        Near(new(75, 85), spans[3].PointAt(.5));
        Assert.Equal(EntityKind.EllipticalArc, resultPaths[1].Kind);
        Assert.True(CadEllipse.TryCreate(resultPaths[1], out var arc));
        Near(resultPaths[0].Points[^1], arc.Start);
        Near(new(90, 70), arc.End);
        Assert.Equal(resultPaths[2].Points[0], resultPaths[2].Points[^1]);
    }

    [Fact]
    public void TextInlineStyleAndHiddenContentAreHandledWithoutExecutingExternalContent()
    {
        var result = Read("""
            <defs><rect width="15" height="10"/></defs>
            <script>throw "never run";</script><image href="https://example.invalid/ignore.png"/>
            <foreignObject><rect width="1" height="2"/></foreignObject>
            <g display="none"><path d="not geometry"/></g>
            <circle r="50" style="visibility:hidden"/>
            <text x="10" y="20" font-size="5" transform="rotate(-30 10 20)" fill="blue"
                  style="fill:rgb(128, 16, 255);opacity:.5">A &amp; B</text>
            """);
        var text = Assert.Single(result.Drawing.Entities);
        Assert.Equal("A & B", text.Text);
        Assert.Equal(30, text.TextRotationDegrees, 9);
        Assert.Equal(5, text.TextHeight, 9);
        Assert.Equal("#8010FF", result.Drawing.Layers[0].Color);
        Assert.Equal(.5, result.Drawing.Layers[0].Opacity);
        Assert.NotEmpty(result.Warnings);
    }

    [Theory]
    [InlineData("<html/>")]
    [InlineData("<svg/>")]
    [InlineData("<svg><path d='M0,0 L20'/></svg>")]
    [InlineData("<svg><path d='M0,0 Z 3'/></svg>")]
    [InlineData("<svg><circle r='1e999'/></svg>")]
    [InlineData("<svg><rect transform='matrix(1)' width='4' height='8'/></svg>")]
    [InlineData("<svg viewBox='0 0 0 50'><circle r='4'/></svg>")]
    [InlineData("<svg><line x2='10'/><path d='M0 1 A2 3 0 5 0 4 5'/></svg>")]
    [InlineData("<!DOCTYPE svg [<!ENTITY x SYSTEM 'file:///does-not-exist'>]><svg><text>&x;</text></svg>")]
    public void InvalidOrEmptyDocumentsAreRejected(string source) =>
        Assert.Throws<InvalidDataException>(() => SvgDrawingImporter.Parse(source));

    [Fact]
    public void NativeExportRestoresEditableAnnotationsAndOriginalOriginInOtherUnits()
    {
        var layer = new DrawingLayer { Name = "Plan", Color = "#FFA100", LineType = CadLineType.Center, Opacity = .7 };
        var source = new DrawingDocument
        {
            Units = DrawingUnits.Centimeters,
            Layers = [layer],
            Entities =
            [
                new() { Kind = EntityKind.Rectangle, Points = [new(-10, -5), new(-4, 1)] },
                new() { Kind = EntityKind.Polyline, Points = [new(0, 0), new(1, 0), new(1, 2), new(0, 2), new(0, 0)] },
                new() { Kind = EntityKind.Text, Text = "A<1", Points = [new(-4, 7)], TextHeight = 2, TextRotationDegrees = 37 },
                new() { Kind = EntityKind.Dimension, Points = [new(0, 0), new(4, 2)], DimensionAxisDegrees = 0, DimensionOffset = 5, Text = "Note" },
                new() { Kind = EntityKind.Dimension, Points = [new(-4, 0), new(5, 0)], DimensionKind = DimensionKind.Radius, Radius = 2 },
                new() { Kind = EntityKind.Dimension, Points = [new(0, 0), new(-3, 4)], DimensionKind = DimensionKind.Diameter, Radius = 2 },
                new() { Kind = EntityKind.Dimension, Points = [new(1, 0), new(0, 0), new(0, -1)], DimensionKind = DimensionKind.Angular, Radius = 3 }
            ]
        };
        foreach (var e in source.Entities) e.LayerId = layer.Id;
        var svg = SvgDrawingExporter.Create(source).ToString();
        Assert.Equal(DrawingUnits.Centimeters, SvgDrawingImporter.Parse(svg).Drawing.Units);
        var result = SvgDrawingImporter.Parse(svg, DrawingUnits.Millimeters);
        Assert.Empty(result.Warnings);
        var entities = result.Drawing.Entities;
        Assert.Equal(source.Entities.Select(e => e.Kind), entities.Select(e => e.Kind));
        Assert.Equal(source.Entities.Select(e => e.DimensionKind), entities.Select(e => e.DimensionKind));
        Near(new(-100, -50), entities[0].Points[0]);
        Near(new(-40, 70), entities[2].Points[0]);
        Assert.Equal(20, entities[2].TextHeight, 8);
        Assert.Equal(37, entities[2].TextRotationDegrees, 8);
        Assert.Equal("Note", entities[3].Text);
        Assert.Equal(50, entities[3].DimensionOffset);
        Assert.Equal(0, entities[3].DimensionAxisDegrees);
        Assert.Equal(20, entities[4].Radius);
        Assert.Equal(30, entities[6].Radius);
        var imported = Assert.Single(result.Drawing.Layers);
        Assert.Equal(layer.LineWeightMm, imported.LineWeightMm);
        Assert.Equal(layer.LineType, imported.LineType);
        Assert.Equal(layer.Opacity, imported.Opacity);
        Assert.Equal(layer.Color, imported.Color);
    }

    [Fact]
    public async Task DrawingAndSvgRetainRotatedTextAnchorsAndLineMetrics()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var engine = new DrawingCommandEngine(drawing) { MeasureTextInEms = _ => 3.75, LineHeightInEms = 1.2 };
        foreach (var vertical in Enum.GetValues<TextVerticalAlignment>())
            foreach (var horizontal in Enum.GetValues<TextJustification>())
                Assert.True(engine.Execute($"TEXT 40,30 DISPLAY HEIGHT 10 ROTATION 37 ALIGN {horizontal} VALIGN {vertical}").Success);

        var directory = Directory.CreateTempSubdirectory("DatumForge.Text.");
        try
        {
            var file = Path.Combine(directory.FullName, "Labels.dfdraw");
            var store = new ProjectStore();
            await store.SaveDrawingAsync(file, drawing);
            var reopened = await store.LoadDrawingAsync(file);
            var svg = SvgDrawingExporter.Create(reopened);
            var result = SvgDrawingImporter.Parse(svg.ToString());
            Assert.Empty(result.Warnings);
            Assert.Equal(9, result.Drawing.Entities.Count);
            foreach (var (before, after) in drawing.Entities.Zip(result.Drawing.Entities))
            {
                Assert.Equal(before.TextPlacement, after.TextPlacement);
                Near(before.Points[0], after.Points[0]);
                Near(new(40, 30), TextGeometry.Anchor(after));
            }
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("middle", TextJustification.Center, 30)]
    [InlineData("end", TextJustification.Right, 20)]
    public void SvgTextAnchorStaysEditable(string anchor, TextJustification alignment, double left)
    {
        var result = Read($"<text x='40' y='20' font-size='10' textLength='20' text-anchor='{anchor}'>AB</text>");
        var text = Assert.Single(result.Drawing.Entities);
        Assert.Equal(alignment, text.TextPlacement!.Horizontal);
        Near(new(left, 58), text.Points[0]);
        Near(new(40, 58), TextGeometry.Anchor(text));
    }

    [Fact]
    public void SampleRoundTripsWithoutChangingEntityOrderOrLanguageSettings()
    {
        var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
        var engine = new DrawingCommandEngine(drawing);
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "regular-pentagon.dfscript"));
        Assert.True(engine.ExecuteScript(script).Success);
        var svg = SvgDrawingExporter.Create(drawing).ToString();
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var result = SvgDrawingImporter.Parse(svg);
            Assert.Empty(result.Warnings);
            Assert.Equal(drawing.Entities.Select(e => e.Kind), result.Drawing.Entities.Select(e => e.Kind));
            foreach (var (before, after) in drawing.Entities.Zip(result.Drawing.Entities))
            {
                Near(before.Points[0], after.Points[0]);
                if (before.Kind is EntityKind.Arc or EntityKind.Circle) Assert.Equal(before.Radius, after.Radius, 7);
                if (before.Kind == EntityKind.Arc) Near(before.Points[^1], after.Points[^1]);
                if (before.Kind == EntityKind.Text) Assert.Equal(before.Text, after.Text);
            }
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public async Task FileImportMakesOneUndoableEditAndFailedFilesLeaveRedoIntact()
    {
        var directory = Directory.CreateTempSubdirectory("DatumForge.SvgImport.");
        try
        {
            using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(directory.FullName));
            var path = Path.Combine(directory.FullName, "Floor Plan.svg");
            await File.WriteAllTextAsync(path, "<svg/>");
            Assert.False(await owner.ImportSvgAsync(path));
            Assert.Null(owner.ActiveDrawing);
            await File.WriteAllTextAsync(path, """
                <svg><g id="Layer 0" stroke="#33aaff"><line x2="96"/><circle r="10"/></g></svg>
                """);
            Assert.True(await owner.ImportSvgAsync(path), owner.StatusText);
            var drawing = owner.ActiveDrawing!;
            var firstIds = drawing.Entities.Select(e => e.Id).ToArray();
            Assert.True(owner.SelectedDrawingTab!.IsTemporary);
            Assert.True(owner.HasUnsavedWork);
            Assert.Equal("Floor Plan", drawing.Name);
            Assert.Equal(2, owner.SelectedEntityCount);
            Assert.Equal(25.4, drawing.Entities[0].Radius, 8);
            Assert.Equal(["Layer 0", "Layer 0 (2)"], owner.Layers.Select(l => l.Name));
            Assert.True(await owner.ImportSvgAsync(path));
            Assert.Equal(4, drawing.Entities.Select(e => e.Id).Distinct().Count());
            Assert.Equal(3, owner.Layers.Count);
            owner.UndoCommand.Execute(null);
            Assert.Equal(firstIds, drawing.Entities.Select(e => e.Id));
            Assert.Equal(2, owner.Layers.Count);
            await File.WriteAllTextAsync(path, "<svg><circle r='10'/><path d='M1'/></svg>");
            Assert.False(await owner.ImportSvgAsync(path));
            Assert.Equal(firstIds, drawing.Entities.Select(e => e.Id));
            owner.RedoCommand.Execute(null);
            Assert.Equal(4, owner.EntityCount);
            owner.UndoCommand.Execute(null);
            owner.UndoCommand.Execute(null);
            Assert.Empty(drawing.Entities);
            Assert.Single(owner.Layers);
            Assert.False(owner.Commands.CanUndo);
        }
        finally { directory.Delete(recursive: true); }
    }
}
