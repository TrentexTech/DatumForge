using System.Globalization;
using System.Xml.Linq;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using DatumForge.Infrastructure.Import;

namespace DatumForge.Tests;

public sealed class SvgExportTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    private static DrawingDocument Drawing(params DrawingEntity[] entities)
    {
        var layer = new DrawingLayer { Color = "#126F89" };
        foreach (var e in entities) e.LayerId = layer.Id;
        return new DrawingDocument { Layers = [layer], Entities = [.. entities] };
    }

    private static XElement Export(DrawingDocument drawing) =>
        XDocument.Parse(SvgDrawingExporter.Create(drawing).ToString()).Root!;

    private static double[] ViewBox(XElement root) =>
        root.Attribute("viewBox")!.Value.Split(' ').Select(n => double.Parse(n, CultureInfo.InvariantCulture)).ToArray();

    [Theory]
    [InlineData(DrawingUnits.Millimeters, 1)]
    [InlineData(DrawingUnits.Centimeters, 10)]
    [InlineData(DrawingUnits.Meters, 1000)]
    [InlineData(DrawingUnits.Inches, 25.4)]
    [InlineData(DrawingUnits.Feet, 304.8)]
    public void PhysicalScaleAndStrokeAreIndependentOfDrawingUnits(DrawingUnits units, double mm)
    {
        var drawing = Drawing(new DrawingEntity { Points = [new(-3, 5), new(7, 5)] });
        drawing.Units = units;
        var root = Export(drawing);
        Assert.Equal(Svg + "svg", root.Name);
        var box = ViewBox(root);
        Assert.Equal(10 * mm + 2.25, box[2] * mm, 8);
        Assert.Equal(2.25, box[3] * mm, 8);
        Assert.Equal(-5, box[1] + box[3] / 2, 8);
        Assert.Equal(-3 - 1.125 / mm, box[0], 8);
        Assert.Equal(.25, (double)root.Element(Svg + "g")!.Attribute("stroke-width")! * mm, 8);
        foreach (var (name, extent) in new[] { ("width", box[2]), ("height", box[3]) })
        {
            var value = root.Attribute(name)!.Value;
            Assert.EndsWith("mm", value);
            Assert.Equal(extent * mm, double.Parse(value[..^2], CultureInfo.InvariantCulture), 8);
        }
        var line = Assert.Single(root.Descendants(Svg + "line"));
        Assert.Equal("-3", (string?)line.Attribute("x1"));
        Assert.Equal("-5", (string?)line.Attribute("y1"));
        Assert.Equal("7", (string?)line.Attribute("x2"));
    }

    [Fact]
    public void PathsKeepRotatedCornersClosureAndTrueCircles()
    {
        var drawing = Drawing(
            new() { Kind = EntityKind.Rectangle, Points = [new(5, 6), new(1, 2)] },
            new() { Kind = EntityKind.Rectangle, Points = [new(0, 0), new(3, 4), new(-1, 7), new(-4, 3)] },
            new() { Kind = EntityKind.Polyline, Points = [new(0, 0), new(1, 2), new(2, 0)] },
            new() { Kind = EntityKind.Polyline, Points = [new(0, 0), new(1, 2), new(2, 0), new(0, 0)] },
            new() { Kind = EntityKind.Circle, Points = [new(15, -3)], Radius = 2.25 });
        var root = Export(drawing);
        var polygons = root.Descendants(Svg + "polygon").Select(e => e.Attribute("points")!.Value).ToArray();
        Assert.Equal(["1,-2 5,-2 5,-6 1,-6", "0,0 3,-4 -1,-7 -4,-3", "0,0 1,-2 2,0"], polygons);
        Assert.Equal("0,0 1,-2 2,0", (string?)root.Descendants(Svg + "polyline").Single().Attribute("points"));
        var circle = Assert.Single(root.Descendants(Svg + "circle"));
        Assert.Equal("3", (string?)circle.Attribute("cy"));
        Assert.Equal("2.25", (string?)circle.Attribute("r"));
        Assert.Equal([-5.125, -8.125, 23.5, 14.5], ViewBox(root));
        Assert.Empty(root.Descendants(Svg + "image"));
    }

    [Theory]
    [InlineData(3, 4, 5, "0 0", 5)]
    [InlineData(3, -4, -5, "0 1", 5)]
    [InlineData(-5, 0, 5, "1 1", 10)]
    [InlineData(-5, 0, -5, "1 0", 10)]
    public void ArcFlagsAndExtentsIncludeEverySweptQuadrant(int x, int y, int endY, string flags, double width)
    {
        var root = Export(Drawing(new DrawingEntity
        {
            Kind = EntityKind.Arc,
            Points = [new(5, 0), new(x, y), new(0, endY)]
        }));
        var path = Assert.Single(root.Descendants(Svg + "path"));
        Assert.Equal($"M 5 0 A 5 5 0 {flags} 0 {-endY}", (string?)path.Attribute("d"));
        var box = ViewBox(root);
        Assert.Equal(width + 2.25, box[2], 8);
        Assert.Equal(width + 2.25, box[3], 8);
    }

    [Fact]
    public void InterleavedLayersRespectPaintOrderAndIgnoreNonprintingExtents()
    {
        var drawing = Drawing(new DrawingEntity { Points = [new(0, 0), new(10, 0)] });
        var layer = drawing.Layers[0];
        layer.Name = "A & B";
        layer.IsLocked = true;
        layer.LineWeightMm = .5;
        layer.LineType = CadLineType.DashDot;
        layer.Opacity = .4;
        var other = new DrawingLayer { Name = "Other", Color = "url(https://example.invalid)" };
        drawing.Layers.Add(other);
        drawing.Entities.Add(new() { LayerId = other.Id, Points = [new(0, 1), new(10, 1)] });
        drawing.Entities.Add(new() { LayerId = layer.Id, Points = [new(0, 2), new(10, 2)] });
        foreach (var skip in new DrawingLayer[] { new() { IsVisible = false }, new() { IsPrintable = false }, new() { Opacity = 0 } })
        {
            drawing.Layers.Add(skip);
            drawing.Entities.Add(new() { LayerId = skip.Id, Points = [new(-200, 300), new(200, 500)] });
        }
        var root = Export(drawing);
        var groups = root.Elements(Svg + "g").ToArray();
        Assert.Equal(["A & B", "Other", "A & B"], groups.Select(g => (string?)g.Attribute("data-layer")));
        Assert.Equal("#126F89", (string?)groups[0].Attribute("stroke"));
        Assert.Equal("0.4", (string?)groups[0].Attribute("stroke-opacity"));
        Assert.Equal("4 2 0.5 2", (string?)groups[0].Attribute("stroke-dasharray"));
        Assert.DoesNotContain("url(", root.ToString());
        Assert.Equal(3, root.Descendants(Svg + "line").Count());
        Assert.Equal([-1.25, -3.25, 12.5, 4.5], ViewBox(root));
    }

    [Fact]
    public void TextRemainsEditableEscapedAndUprightWithInvariantCoordinates()
    {
        var drawing = Drawing(new DrawingEntity
        {
            Kind = EntityKind.Text,
            Text = "B <script> & Ø",
            TextHeight = 5,
            TextRotationDegrees = 90,
            Points = [new(3.5, -12)]
        });
        drawing.Name = "Plan <A> & B";
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var root = Export(drawing);
            Assert.Equal(drawing.Name, root.Element(Svg + "title")!.Value);
            var text = Assert.Single(root.Descendants(Svg + "text"));
            Assert.Empty(text.Elements());
            Assert.Equal(drawing.Entities[0].Text, text.Value);
            Assert.Equal("rotate(-90 3.5 12)", (string?)text.Attribute("transform"));
            Assert.Equal("5", (string?)text.Attribute("font-size"));
            Assert.Equal("none", (string?)text.Attribute("stroke"));
            var box = ViewBox(root);
            Assert.True(box[1] < -30);
            Assert.True(box[1] + box[3] > 12);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void DimensionLeadersArrowsAndLabelsAreIncludedInThePage()
    {
        var drawing = Drawing(
            new() { Kind = EntityKind.Dimension, Points = [new(0, 0), new(40, 4)], DimensionAxisDegrees = 0, DimensionOffset = 12 },
            new() { Kind = EntityKind.Dimension, DimensionKind = DimensionKind.Radius, Points = [new(60, 0), new(80, 0)], Radius = 8 },
            new() { Kind = EntityKind.Dimension, DimensionKind = DimensionKind.Diameter, Points = [new(0, 0), new(-30, 0)], Radius = 5 },
            new() { Kind = EntityKind.Dimension, DimensionKind = DimensionKind.Angular, Points = [new(10, 0), new(0, 0), new(0, -10)], Radius = 6 },
            new() { Kind = EntityKind.Dimension, Points = [new(0, 0), new(3, 4)], Text = "Custom <5>" });
        var root = Export(drawing);
        Assert.Equal(["40 mm", "R8 mm", "Ø10 mm", "270°", "Custom <5>"], root.Descendants(Svg + "text").Select(t => t.Value));
        Assert.Equal(9, root.Descendants(Svg + "polyline").Count());
        Assert.Contains(" 0 1 0 ", root.Descendants(Svg + "path").Single().Attribute("d")!.Value);
        var box = ViewBox(root);
        Assert.True(box[0] < -44 && box[0] + box[2] > 93);
        Assert.True(box[1] < -16 && box[1] + box[3] > 10);
    }

    [Fact]
    public void ModifiedCornersExportAsEditablePathsAndArcs()
    {
        var drawing = Drawing();
        var engine = new DrawingCommandEngine(drawing);
        var result = engine.ExecuteScript("RECT Frame = 0,0 40,30\nCHAMFER Frame 5x3 0,0\nFILLET Frame 4 40,30");
        Assert.True(result.Success, result.Message);
        var root = Export(drawing);
        Assert.Single(root.Descendants(Svg + "path"));
        var points = root.Descendants(Svg + "polyline").Single().Attribute("points")!.Value;
        Assert.Contains("0,-5 3,0", points);
    }

    [Fact]
    public async Task DrawingFontSurvivesSvgSnapshotAndNativeImport()
    {
        var layer = new DrawingLayer();
        var drawing = new DrawingDocument
        {
            LetteringFont = "Local Sans",
            Layers = [layer],
            Entities = [new() { Kind = EntityKind.Text, LayerId = layer.Id, Points = [default], Text = "Plate" }]
        };
        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.svg");
        try
        {
            await SvgDrawingExporter.SaveAsync(file, drawing);
            var root = XDocument.Load(file).Root!;
            Assert.Equal("\"Local Sans\", osifont, Inter, sans-serif", (string?)root.Attribute("font-family"));
            Assert.Equal("Local Sans", SvgDrawingImporter.Parse(root.ToString()).Drawing.LetteringFont);
            root.SetAttributeValue("data-lettering-font", "file:///tmp/font.ttf#Bad");
            Assert.Equal("osifont", SvgDrawingImporter.Parse(root.ToString()).Drawing.LetteringFont);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void AnnotationTextUsesNaturalAdvancesAndKeepsItsAnchors()
    {
        var root = Export(Drawing(
            new() { Kind = EntityKind.Dimension, Points = [new(0, 0), new(40, 0)], Text = "iiii" },
            new() { Kind = EntityKind.Leader, Points = [new(0, 0), new(-10, 5)], Text = "WWWW" },
            new() { Kind = EntityKind.Leader, Points = [new(0, 0), new(10, 5)], Text = "Note" },
            new() { Kind = EntityKind.Dimension, Points = [new(0, 0), new(40, 0)], Text = "Top\nBottom" },
            new() { Kind = EntityKind.Text, Points = [new(0, 0)], Text = "Caption", TextHeight = 5 }));
        var labels = root.Descendants(Svg + "g").Where(g => g.Attribute("data-dimension") != null)
            .Select(g => g.Element(Svg + "text")!).ToArray();
        Assert.Equal(4, labels.Length);
        Assert.Equal("osifont, Inter, sans-serif", (string?)root.Attribute("font-family"));
        Assert.All(labels, label => Assert.Null(label.Attribute("font-weight")));
        Assert.All(labels.SelectMany(label => label.DescendantsAndSelf()), run =>
        {
            Assert.Null(run.Attribute("textLength"));
            Assert.Null(run.Attribute("lengthAdjust"));
        });
        Assert.Equal("middle", (string?)labels[0].Attribute("text-anchor"));
        Assert.Equal(20, (double)labels[0].Attribute("x")!);
        Assert.Equal("end", (string?)labels[1].Attribute("text-anchor"));
        Assert.Equal(-14, (double)labels[1].Attribute("x")!);
        Assert.Equal("start", (string?)labels[2].Attribute("text-anchor"));
        Assert.Equal(14, (double)labels[2].Attribute("x")!);
        Assert.Equal(2, labels[3].Elements(Svg + "tspan").Count());
        var caption = root.Descendants(Svg + "text").Single(t => t.Value == "Caption");
        Assert.Null(caption.Attribute("font-weight"));
        Assert.NotNull(caption.Attribute("textLength"));
        Assert.Equal("spacingAndGlyphs", (string?)caption.Attribute("lengthAdjust"));
    }

    [Fact]
    public async Task LeadersAndDimensionsShareAnnotationMeasurements()
    {
        var directory = Directory.CreateTempSubdirectory("DatumForge.Svg.");
        try
        {
            var file = Path.Combine(directory.FullName, "annotations.svg");
            var drawing = Drawing(
                new() { Kind = EntityKind.Dimension, Points = [new(0, 0), new(40, 0)], Text = "Note" },
                new() { Kind = EntityKind.Leader, Points = [new(0, 0), new(-10, 5)], Text = "Note" },
                new() { Kind = EntityKind.Leader, Points = [new(0, 0), new(10, 5)], Text = "Leader only" });
            var measured = new List<string>();
            await SvgDrawingExporter.SaveAsync(file, drawing, _ => throw new InvalidOperationException("Unexpected regular text"),
                line => { measured.Add(line); return 2.25; });
            Assert.Equal(["Note", "Leader only"], measured);
            var labels = XDocument.Load(file).Descendants(Svg + "text").ToArray();
            Assert.Equal(3, labels.Length);
            Assert.All(labels, label => Assert.Null(label.Attribute("font-weight")));
            Assert.Equal(-14, (double)labels[1].Attribute("x")!);
            Assert.Equal(14, (double)labels[2].Attribute("x")!);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task InlineDimensionsUseMeasuredWidthsAndKeepOneMillimeterOfPadding()
    {
        var directory = Directory.CreateTempSubdirectory("DatumForge.Svg.");
        try
        {
            var file = Path.Combine(directory.FullName, "dimensions.svg");
            var drawing = Drawing(
                new() { Kind = EntityKind.Dimension, Points = [new(0, 0), new(18, 0)], Text = "iiii" },
                new() { Kind = EntityKind.Dimension, Points = [new(0, 8), new(18, 8)], Text = "WWWW" },
                new() { Kind = EntityKind.Dimension, Points = [new(0, 16), new(18, 16)], Text = "iiii" });
            drawing.DimensionStyle = DimensionStyle.Technical;
            var measured = new List<string>();
            await SvgDrawingExporter.SaveAsync(file, drawing, measureDimensionInEms: line =>
            {
                measured.Add(line);
                return line == "iiii" ? 1 : 4;
            });
            Assert.Equal(["iiii", "WWWW"], measured);
            var groups = XDocument.Load(file).Descendants(Svg + "g").Where(g => g.Attribute("data-dimension") != null).ToArray();
            var narrow = groups[0].Elements(Svg + "line").ToArray();
            Assert.Equal(4, narrow.Length);
            Assert.Equal(9 - 3.5 / 2 - 1, (double)narrow[0].Attribute("x2")!, 8);
            Assert.Equal(9 + 3.5 / 2 + 1, (double)narrow[1].Attribute("x1")!, 8);
            Assert.Equal(3, groups[1].Elements(Svg + "line").Count());
            Assert.All(groups, g => Assert.Null(g.Element(Svg + "text")!.Attribute("textLength")));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task ExportMeasuresModelTextOncePerLineAndWritesAnIndependentSnapshot()
    {
        var directory = Directory.CreateTempSubdirectory("DatumForge.Svg.");
        try
        {
            var file = Path.Combine(directory.FullName, "captions.svg");
            await File.WriteAllTextAsync(file, "previous");
            var drawing = Drawing(new DrawingEntity
            {
                Kind = EntityKind.Text,
                Points = [new(0, 0)],
                Text = "WWW\nWWW",
                TextHeight = 10
            });
            var measurements = new List<string>();
            var save = SvgDrawingExporter.SaveAsync(file, drawing, line =>
            {
                measurements.Add(line);
                return 2.85;
            });
            drawing.Entities[0].Text = "edited";
            await save;
            Assert.Equal(["WWW"], measurements);
            var xml = XDocument.Load(file);
            var spans = xml.Descendants(Svg + "tspan").ToArray();
            Assert.Equal(2, spans.Length);
            Assert.All(spans, span =>
            {
                Assert.Equal("WWW", span.Value);
                Assert.Equal(28.5, (double)span.Attribute("textLength")!, 8);
            });
            Assert.Equal(12, (double)spans[1].Attribute("y")! - (double)spans[0].Attribute("y")!, 8);
            Assert.Single(directory.GetFiles());
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task FailedExportDoesNotReplaceExistingFilesOrLeaveTemporaryFiles()
    {
        var directory = Directory.CreateTempSubdirectory("DatumForge.Svg.");
        try
        {
            var file = Path.Combine(directory.FullName, "existing.svg");
            await File.WriteAllTextAsync(file, "previous");
            var drawing = Drawing();
            await Assert.ThrowsAsync<InvalidOperationException>(() => SvgDrawingExporter.SaveAsync(file, drawing));
            drawing.Entities.Add(new() { LayerId = drawing.Layers[0].Id, Points = [new(0, 0), new(double.NaN, 1)] });
            await Assert.ThrowsAsync<InvalidDataException>(() => SvgDrawingExporter.SaveAsync(file, drawing));
            drawing.Entities[0].Points[1] = new(1, 1);
            drawing.Name = "bad\0name";
            await Assert.ThrowsAsync<ArgumentException>(() => SvgDrawingExporter.SaveAsync(file, drawing));
            await Assert.ThrowsAsync<ArgumentException>(() => SvgDrawingExporter.SaveAsync(file + ".dfdraw", drawing));
            Assert.Equal("previous", await File.ReadAllTextAsync(file));
            Assert.Single(directory.GetFiles());
        }
        finally { directory.Delete(recursive: true); }
    }
}
