using System.Text;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed class CommandScriptTests
{
    private static DrawingCommandEngine CreateEngine() =>
        new(new DrawingDocument { Layers = [new DrawingLayer()] }) { Layout = new() };

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void LineByLineUsesPhysicalLinesAndPreservesColorsQuotesAndCommentsInText(string newline)
    {
        var engine = CreateEngine();
        var events = new List<CommandResult>();
        engine.Executed += events.Add;
        var script = string.Join(newline,
            "\uFEFF # Title", "", "  // note", "; grid off", "layer create \"Fine lines\" color #12ab34",
            "T 1,2 \"#1 // a; \"\"B\"\"\"", "select last", "co @10,20", "GRID OFF", "");
        var result = engine.ExecuteScript(script, mode: ScriptExecutionMode.LineByLine);

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, result.CommandsCompleted);
        Assert.Equal(5, events.Count);
        Assert.All(events, e => Assert.True(e.Completed && e.Success));
        Assert.False(engine.Layout!.ShowGrid);
        Assert.Empty(engine.Selection);
        var layer = engine.Drawing!.GetActiveLayer()!;
        Assert.Equal("#12AB34", layer.Color);
        Assert.Equal("Fine lines", layer.Name);
        Assert.Equal(2, engine.Drawing.Entities.Count);
        var copy = engine.Drawing.Entities[1];
        Assert.Equal(layer.Id, copy.LayerId);
        Assert.Equal(new CadPoint(11, 22), copy.Points[0]);
        Assert.Equal("#1 // a; \"B\"", copy.Text);
    }

    [Theory]
    [InlineData("  BROKEN 1,2 ")]
    [InlineData("CIRCLE 0,0 R-10")]
    [InlineData("LINE")]
    [InlineData("pl")]
    [InlineData("move")]
    [InlineData("text 0,0 \"no closing quote")]
    [InlineData("1,2")]
    [InlineData("layer current Missing")]
    [InlineData("LINE 1,2 3,4 ; UNDO")]
    public void LineByLineStopsOnFirstFailureWithoutExecutingTheRest(string invalid)
    {
        var engine = CreateEngine();
        var events = new List<CommandResult>();
        engine.Executed += events.Add;
        const string prefix = "   # note\r\nL 0,0 1,1\n\rSELECT LAST\r";
        var script = prefix + invalid + "\r\nERASE";
        var result = engine.ExecuteScript(script, mode: ScriptExecutionMode.LineByLine);
        Assert.False(result.Success);
        Assert.Equal(2, result.CommandsCompleted);
        Assert.Equal(5, result.Error!.LineNumber);
        Assert.Equal(prefix.Length, result.Error.Offset);
        Assert.Equal(invalid, result.Error.Line);
        Assert.StartsWith("Line 5:", result.Message);
        Assert.Equal(3, events.Count);
        Assert.False(events.Last().Success);
        Assert.Equal(result.Error.Message, events.Last().Message);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Equal(Assert.Single(engine.Drawing!.Entities).Id, Assert.Single(engine.Selection));
        Assert.True(engine.CanUndo);

        var retry = engine.ExecuteScript(prefix + "MOVE @2,0\nBAD", result.Error.LineNumber, ScriptExecutionMode.LineByLine);
        Assert.Equal(6, retry.Error!.LineNumber);
        Assert.Equal(1, retry.CommandsCompleted);
        Assert.Equal(new CadPoint(2, 0), Assert.Single(engine.Drawing.Entities).Points[0]);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("line")]
    [InlineData("polyline")]
    [InlineData("arc")]
    public void ScriptsCannotConsumeInteractivePointsOrPendingText(string command)
    {
        var engine = CreateEngine();
        engine.Execute(command);
        engine.Execute("5,4");
        var result = engine.ExecuteScript("# Notes\nLINE 0,0 1,1\nUNDO");
        Assert.Equal(2, result.Error!.LineNumber);
        Assert.Equal(0, result.CommandsCompleted);
        Assert.Equal(new CadPoint(5, 4), engine.Anchor);
        Assert.Empty(engine.Drawing!.Entities);
        Assert.False(engine.CanUndo);
        if (command == "text") Assert.Equal("UNDO", engine.Execute("UNDO").CreatedEntity!.Text);
    }

    [Fact]
    public void EmptyAndCommentOnlyScriptsLeaveStateAlone()
    {
        var engine = CreateEngine();
        engine.Execute("L 0,0 1,0");
        engine.Execute("u");
        var events = new List<CommandResult>();
        engine.Executed += events.Add;
        Assert.True(engine.ExecuteScript("").Success);
        Assert.Equal(0, engine.ExecuteScript("\r\n # comment\n\t; skip\r// skip").CommandsCompleted);
        Assert.Empty(events);
        Assert.True(engine.CanRedo);
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.ExecuteScript("REDO", 0));
    }

    [Fact]
    public void LineByLineSharesTheInteractiveJournalAndRespectsLayerLocks()
    {
        var engine = CreateEngine();
        Assert.True(engine.ExecuteScript("L 0,0 1,1\nC 0,0 4\nU", mode: ScriptExecutionMode.LineByLine).Success);
        Assert.Single(engine.Drawing!.Entities);
        Assert.True(engine.Execute("redo").Success);
        Assert.Equal(2, engine.Drawing.Entities.Count);
        engine.Drawing.Layers[0].IsLocked = true;
        var result = engine.ExecuteScript("SELECT ALL\nERASE\nLAYER CREATE Other", mode: ScriptExecutionMode.LineByLine);
        Assert.Equal(2, result.Error!.LineNumber);
        Assert.Equal(2, engine.Drawing.Entities.Count);
        Assert.Single(engine.Drawing.Layers);
    }

    [Fact]
    public void MissingDrawingAndMissingLayoutGiveLineDiagnostics()
    {
        var engine = new DrawingCommandEngine();
        Assert.Equal(2, engine.ExecuteScript("\nLINE 1,2 3,4").Error!.LineNumber);
        engine.SetDrawing(new DrawingDocument { Layers = [new DrawingLayer()] });
        Assert.Equal(2, engine.ExecuteScript("LINE 1,2 3,4\nGRID OFF").Error!.LineNumber);
        Assert.Empty(engine.Drawing!.Entities);
        Assert.False(engine.CanUndo);
    }

    [Theory]
    [InlineData(65)]
    [InlineData(130)]
    [InlineData(26)]
    public async Task PentagonSampleBuildsFifteenCumulativeStepsAndClosesWithEqualSides(int radius)
    {
        var engine = CreateEngine();
        var source = await CommandScriptFile.ReadAsync(Path.Combine(AppContext.BaseDirectory, "regular-pentagon.dfscript"));
        source = source.Replace("LET radius = 65", $"LET radius = {radius}");
        var result = engine.ExecuteScript(source);
        Assert.True(result.Success, result.Message);
        foreach (var check in new[] { "CLOSED Pentagon", "EQUAL_LENGTH Pentagon", "ON_CIRCLE Pentagon", "ANGLES Pentagon", "NO_DUPLICATES" })
            Assert.Contains($"CHECK {check} passed", result.Report);
        Assert.Contains("0 invalid entities", result.Report);
        var entities = engine.Drawing!.Entities;
        var unit = radius / 65d;
        var rims = entities.Where(e => e.Kind == EntityKind.Circle && Math.Abs(e.Radius - radius) < 1e-9).ToArray();
        Assert.Equal(15, rims.Length);
        var previous = new HashSet<(EntityKind Kind, CadPoint Start, CadPoint Mid, CadPoint End)>();
        for (var i = 0; i < rims.Length; i++)
        {
            var center = rims[i].Points[0];
            Assert.Equal((-540 + 225 * (i % 5)) * unit, center.X, 9);
            Assert.Equal((245 - 258 * (i / 5)) * unit, center.Y, 9);
            var heading = Assert.Single(entities, e => e.Text?.StartsWith($"{i + 1:00}   ", StringComparison.Ordinal) == true);
            Assert.Equal(14 * unit, heading.TextHeight, 9);
            Assert.Equal(center.Y + 94 * unit, heading.Points[0].Y, 9);

            // Compare construction marks in local coordinates, ignoring captions and row separators.
            CadPoint Local(CadPoint p) => new(Math.Round((p.X - center.X) / unit, 8), Math.Round((p.Y - center.Y) / unit, 8));
            var marks = entities.Where(e => e.Kind != EntityKind.Text &&
                    double.Hypot(e.Points[0].X - center.X, e.Points[0].Y - center.Y) < 85 * unit)
                .Select(e => (e.Kind, Local(e.Points[0]), Local(e.Points[1]), Local(e.Points[^1])))
                .ToHashSet();
            Assert.True(previous.IsProperSubsetOf(marks), $"Step {i + 1} must add to the preceding construction.");
            previous = marks;
        }
        var polygon = Assert.Single(entities, e => e.Kind == EntityKind.Polyline && e.Points.Count == 6).Points;
        Assert.Equal(6, polygon.Count);
        Assert.Equal(polygon[0], polygon[^1]);
        var side = 2 * radius * Math.Sin(Math.PI / 5);
        for (var i = 0; i < 5; i++)
        {
            var a = polygon[i];
            var b = polygon[i + 1];
            var center = rims[^1].Points[0];
            Assert.Equal(radius, double.Hypot(a.X - center.X, a.Y - center.Y), 9);
            Assert.Equal(side, double.Hypot(b.X - a.X, b.Y - a.Y), 9);
        }
        var ids = entities.Select(entity => entity.Id).ToArray();
        var layers = engine.Drawing.Layers.Select(layer => layer.Id).ToArray();
        Assert.True(engine.Execute("undo").Success);
        Assert.Empty(entities);
        Assert.Single(engine.Drawing.Layers);
        Assert.False(engine.CanUndo);
        Assert.True(engine.Execute("redo").Success);
        Assert.Equal(ids, entities.Select(entity => entity.Id));
        Assert.Equal(layers, engine.Drawing.Layers.Select(layer => layer.Id));
        Assert.Equal("Instructions", engine.Drawing.GetActiveLayer()!.Name);
        Assert.False(engine.CanRedo);
    }

    [Fact]
    public async Task ScriptFileRoundTripsUtf8AndRejectsInvalidInputAndWrongSaveExtensions()
    {
        var directory = Directory.CreateTempSubdirectory("DatumForge.Script.");
        try
        {
            var path = Path.Combine(directory.FullName, "example.dfscript");
            const string script = "# Übung\r\nTEXT 1,2 \"∠ 72°\"\n";
            await CommandScriptFile.SaveAsync(path, script);
            Assert.Equal(script, await CommandScriptFile.ReadAsync(path));
            await File.WriteAllTextAsync(path, script, Encoding.UTF8);
            Assert.Equal(script, await CommandScriptFile.ReadAsync(path));
            await CommandScriptFile.SaveAsync(path, "GRID ON");
            Assert.Equal("GRID ON", await CommandScriptFile.ReadAsync(path));
            await Assert.ThrowsAsync<ArgumentException>(() => CommandScriptFile.SaveAsync(path + ".dfdraw", script));
            await File.WriteAllBytesAsync(path, [0xff, 0xfe, 0x41]);
            await Assert.ThrowsAsync<DecoderFallbackException>(() => CommandScriptFile.ReadAsync(path));
            await File.WriteAllTextAsync(path, "UNDO\0");
            await Assert.ThrowsAsync<InvalidDataException>(() => CommandScriptFile.ReadAsync(path));
            Assert.Single(directory.EnumerateFiles());
        }
        finally { directory.Delete(true); }
    }
}
