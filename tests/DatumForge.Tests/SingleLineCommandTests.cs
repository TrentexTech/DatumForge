using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class SingleLineCommandTests
{
    private static DrawingCommandEngine CreateEngine() =>
        new(new DrawingDocument { Layers = [new DrawingLayer()] }) { Layout = new() };

    [Theory]
    [InlineData("  L\t1,2   @3,4  ", EntityKind.Line, 2)]
    [InlineData("line 0,0 30<45", EntityKind.Line, 2)]
    [InlineData("CIRCLE 0,0 R65", EntityKind.Circle, 2)]
    [InlineData("c 0,0 65", EntityKind.Circle, 2)]
    [InlineData("C 0,0 radius 65", EntityKind.Circle, 2)]
    [InlineData("c 0,0 0,65", EntityKind.Circle, 2)]
    [InlineData("rectangle 0,0 80x40", EntityKind.Rectangle, 4)]
    [InlineData("rec 1,2 @-3,4", EntityKind.Rectangle, 4)]
    [InlineData("a -5,0 5,0 0,5", EntityKind.Arc, 3)]
    [InlineData("dimension 1,2 @10<45", EntityKind.Dimension, 2)]
    [InlineData("pl 0,0 1,0 @0,1", EntityKind.Polyline, 3)]
    [InlineData("polyline 0,0 1,0 @0,1 close", EntityKind.Polyline, 4)]
    [InlineData("pl 0,0 1,0 @0,1 0,0 CLOSE", EntityKind.Polyline, 4)]
    [InlineData("T 0,0 \"Text with spaces\"", EntityKind.Text, 1)]
    public void CompleteCommandsPublishOnceAndCreateOneUndoEntry(string input, EntityKind kind, int count)
    {
        var engine = CreateEngine();
        var events = new List<CommandResult>();
        engine.Executed += events.Add;
        var result = engine.Execute(input, new(new(-200, -300), new(10, 10)));
        Assert.Same(result, Assert.Single(events));
        Assert.True(result.Success, result.Message);
        Assert.True(result.Completed);
        var entity = Assert.Single(engine.Drawing!.Entities);
        Assert.Same(entity, result.CreatedEntity);
        Assert.Equal(kind, entity.Kind);
        Assert.Equal(count, entity.Points.Count);
        if (kind == EntityKind.Circle) Assert.Equal(65, entity.Radius);
        if (kind == EntityKind.Polyline && count == 4) Assert.Equal(entity.Points[0], entity.Points[^1]);
        if (input.Contains("80x40")) Assert.Equal(new CadPoint(80, 40), entity.Points[2]);
        Assert.Equal(DrawingCommand.Select, engine.Tool);
        Assert.Null(engine.Anchor);
        Assert.True(engine.Execute("undo").Success);
        Assert.False(engine.CanUndo);
        Assert.Empty(engine.Drawing.Entities);
        Assert.Equal(CommandEffect.Drawing, engine.Execute("redo").Effect);
        Assert.Equal(entity.Id, Assert.Single(engine.Drawing.Entities).Id);
    }

    [Theory]
    [InlineData("line 0,0")]
    [InlineData("line 0,0 2,3 extra")]
    [InlineData("line 0,0 0,0")]
    [InlineData("line 0,0 1e308,2")]
    [InlineData("line @1,2 2,3")]
    [InlineData("line 0,0 5")]
    [InlineData("circle 0,0 R-2")]
    [InlineData("circle 0,0 R0")]
    [InlineData("circle 0,0 R1,1")]
    [InlineData("circle 0,0 radius 1,1")]
    [InlineData("circle 0,0 RInfinity")]
    [InlineData("rect 1,2 0x4")]
    [InlineData("rect 0,0 4,0")]
    [InlineData("pl 0,0 10,0 10,0")]
    [InlineData("pl 0,0 10,0 \"\" 1,2")]
    [InlineData("pl 0,0 10,0 close")]
    [InlineData("pl 0,0 10,0 0,0 close")]
    [InlineData("arc 0,0 1,1 2,2")]
    [InlineData("arc center 0,0 start 0,1 end 2,0")]
    [InlineData("arc center 0,0 start 0,1 end 0,1")]
    [InlineData("dim 0,0 0,0")]
    [InlineData("text 0,0 \"\"")]
    [InlineData("text 0,0 \"oops")]
    [InlineData("text 0,0 \"a\"b")]
    [InlineData("text 0,0 \"a\" height -1")]
    [InlineData("text 0,0 \"a\" rotation 10 rotation 20")]
    [InlineData("text 0,0 \"a\" align top")]
    [InlineData("text 0,0 \"a\" height 1e309")]
    [InlineData("layer create New color #123")]
    [InlineData("layer create New type 2")]
    [InlineData("layer create New weight -2")]
    [InlineData("layer create \"Layer 0\"")]
    [InlineData("layer current Missing")]
    [InlineData("grid true")]
    [InlineData("undo now")]
    [InlineData("erase all")]
    [InlineData("move 0,0 0,0")]
    [InlineData("move -1e308,0 1e308,0")]
    [InlineData("copy -1e308,0 1e308,0")]
    [InlineData("mirror -1e308,0 1e308,0")]
    [InlineData("rotate NaN")]
    [InlineData("scale 0")]
    [InlineData("mirror 0,0")]
    [InlineData("select everything")]
    [InlineData("line 0,0 3,4\nundo")]
    public void RejectedLinePreservesPendingPointsSelectionDrawingAndRedo(string input)
    {
        var engine = CreateEngine();
        var first = engine.Execute("l 0,0 5,0").CreatedEntity!;
        engine.Execute("circle 3,3 5");
        engine.Execute("undo");
        engine.SetSelection([first.Id]);
        engine.Execute("pl");
        engine.Execute("1,2");
        engine.Execute("@3,4");
        var notifications = new List<CommandResult>();
        engine.Executed += notifications.Add;
        var failure = engine.Execute(input, new(new(20, 20)));
        Assert.False(failure.Success, input);
        Assert.Same(failure, Assert.Single(notifications));
        Assert.NotEmpty(failure.Message);
        Assert.Equal(CommandEffect.None, failure.Effect);
        Assert.Equal(DrawingCommand.Polyline, engine.Tool);
        Assert.Equal(new CadPoint(4, 6), engine.Anchor);
        Assert.Equal(2, engine.Vertices.Count);
        Assert.Equal(first.Id, Assert.Single(engine.Selection));
        Assert.Same(first, Assert.Single(engine.Drawing!.Entities));
        Assert.Equal([new CadPoint(0, 0), new(5, 0)], first.Points);
        Assert.Single(engine.Drawing.Layers);
        Assert.True(engine.Layout!.ShowGrid);
        Assert.True(engine.CanRedo);
        Assert.True(engine.Execute("").Completed);
        Assert.False(engine.CanRedo);
    }

    [Fact]
    public void MultiSelectionResolvesEveryReferenceBeforeReplacingTheSet()
    {
        var engine = CreateEngine();
        engine.Execute("CIRCLE Pilot = 0,0 4.5");
        engine.Execute("CIRCLE 0,0 8");
        engine.Execute("LINE 1,1 5,6");
        engine.Execute("SELECT LAST");
        var previous = Assert.Single(engine.Selection);
        Assert.False(engine.Execute("SELECT #001 #099").Success);
        Assert.Equal(previous, Assert.Single(engine.Selection));
        Assert.True(engine.Execute("SELECT Pilot #002 #001").Success);
        Assert.Equal(2, engine.Selection.Count);
        Assert.True(engine.Execute("SELECT PREVIOUS").Success);
        Assert.Equal(previous, Assert.Single(engine.Selection));
        Assert.True(engine.Execute("SELECT #001 #002").Success);
        Assert.True(engine.Execute("ARRAY RECTANGULAR 2 2 128 56").Success);
        Assert.Equal(9, engine.Drawing!.Entities.Count);
    }

    [Fact]
    public void TextSupportsQuotedContentOptionsAndLiteralInteractiveInput()
    {
        var engine = CreateEngine();
        var text = engine.Execute("TEXT 10,20 \"A  \"\"B\"\"\" HEIGHT 10 ALIGN CENTER ROTATION -90").CreatedEntity!;
        Assert.Equal("A  \"B\"", text.Text);
        Assert.Equal(10, text.TextHeight);
        Assert.Equal(270, text.TextRotationDegrees);
        Assert.Equal(new CadPoint(10, 38), text.Points[0]);
        engine.Execute("text");
        engine.Execute("0,0");
        var literal = engine.Execute("line 0,0 5,0").CreatedEntity!;
        Assert.Equal(EntityKind.Text, literal.Kind);
        Assert.Equal("line 0,0 5,0", literal.Text);
    }

    [Theory]
    [InlineData("left", "bottom", 0, 40, 30)]
    [InlineData("center", "middle", 0, 20, 24)]
    [InlineData("right", "top", 90, 52, -10)]
    [InlineData("center", "top", -90, 28, 50)]
    public void TextOffsetsFollowTheMeasuredRotatedBox(string horizontal, string vertical, int angle, double x, double y)
    {
        var engine = CreateEngine();
        engine.MeasureTextInEms = _ => 4;
        engine.LineHeightInEms = 1.2;
        var text = engine.Execute($"TEXT 40,30 DISPLAY VALIGN {vertical} HEIGHT 10 ROTATION {angle} ALIGN {horizontal}").CreatedEntity!;
        Assert.Equal(new CadPoint(x, y), text.Points[0]);
        Assert.Equal(new CadPoint(40, 30), TextGeometry.Anchor(text));
        Assert.Equal(TextGeometry.Anchor(text), Assert.Single(EntityGrip.Handles(text)).Position);
        Assert.Equal(40, TextGeometry.Width(text));
        Assert.Equal(12, TextGeometry.LineHeight(text));
    }

    [Fact]
    public void TextAnchorSurvivesPropertyEditsAndReplay()
    {
        var engine = CreateEngine();
        engine.MeasureTextInEms = s => s.Length;
        engine.LineHeightInEms = 1.2;
        var result = engine.ExecuteScript("TEXT 40,30 AB HEIGHT 10 ALIGN CENTER VALIGN MIDDLE");
        Assert.True(result.Success, result.Message);
        var text = Assert.Single(engine.Drawing!.Entities);
        Assert.Equal(new CadPoint(30, 24), text.Points[0]);
        engine.SetSelection([text.Id]);
        Assert.True(engine.PreviewProperty("TEXT", "ABCD", out var preview).Success);
        Assert.Equal(new CadPoint(20, 24), Assert.Single(preview).Points[0]);
        Assert.True(engine.SetProperty("TEXT", "ABCD").Success);
        Assert.Equal(preview[0].Points, text.Points);
        engine.Execute("UNDO");
        Assert.Equal(20, TextGeometry.Width(text));
        engine.Execute("REDO");
        Assert.Equal(40, TextGeometry.Width(text));
        foreach (var command in new[] { "SET HEIGHT 20", "SET ROTATION 90", "SET INSERTIONX 60" })
        {
            engine.SetSelection([text.Id]);
            Assert.True(engine.Execute(command).Success);
        }
        Assert.Equal(new CadPoint(60, 30), TextGeometry.Anchor(text));
        Assert.Equal(new CadPoint(72, -10), text.Points[0]);
    }

    [Theory]
    [InlineData("VALIGN 1")]
    [InlineData("VALIGN right")]
    [InlineData("VALIGN bottom valign top")]
    [InlineData("ALIGN top")]
    public void InvalidAlignmentDoesNotCreateText(string options)
    {
        var engine = CreateEngine();
        Assert.False(engine.Execute($"TEXT 0,0 label {options}").Success);
        Assert.Empty(engine.Drawing!.Entities);
    }

    [Fact]
    public void ArcFormsCanFollowOrOverrideTheInteractiveOrder()
    {
        var engine = CreateEngine();
        engine.ArcOrder = ArcPointOrder.StartMidEnd;
        var points = engine.Execute("ARC -5,0 0,5 5,0").CreatedEntity!.Points;
        Assert.Equal(points, engine.Execute("ARC START -5,0 END 5,0 MID 0,5").CreatedEntity!.Points);
        Assert.Equal(ArcPointOrder.StartMidEnd, engine.ArcOrder);
        var shortArc = engine.Execute("arc center 32.5,0 start 0,65 end -40.17220926874,0").CreatedEntity!;
        Assert.True(ArcGeometry.TryCreate(shortArc.Points[0], shortArc.Points[1], shortArc.Points[2], out var arc));
        Assert.Equal(32.5, arc.Center.X, 8);
        Assert.Equal(0, arc.Center.Y, 8);
        Assert.InRange(arc.SweepAngle, 0, Math.PI);
        var longArc = engine.Execute("arc center 0,0 start 10,0 end 0,10 cw").CreatedEntity!;
        Assert.True(ArcGeometry.TryCreate(longArc.Points[0], longArc.Points[1], longArc.Points[2], out arc));
        Assert.Equal(-1.5 * Math.PI, arc.SweepAngle, 10);
    }

    [Theory]
    [InlineData("move @3,4", 3, 4)]
    [InlineData("m 10,20 13,24", 3, 4)]
    [InlineData("co 0,0 @3,4", 3, 4)]
    [InlineData("rotate 90", 5, -5)]
    [InlineData("ro 10,0 5,5", 5, -5)]
    [InlineData("scale 2", -5, 0)]
    [InlineData("sc 10,0 15,0", -5, 0)]
    [InlineData("mi 5,0 5,1", 10, 0)]
    public void TransformsRespectTheSelectedGeometry(string input, double x, double y)
    {
        var engine = CreateEngine();
        var original = engine.Execute("line 0,0 10,0").CreatedEntity!;
        Assert.False(engine.Execute(input).Success);
        Assert.Equal(CommandEffect.Selection, engine.Execute("sel last").Effect);
        var result = engine.Execute(input);
        Assert.True(result.Success, result.Message);
        Assert.Equal(original.Id, Assert.Single(result.Transform!.EntityIds));
        Assert.Empty(engine.Selection);
        var start = engine.Drawing!.Entities[^1].Points[0];
        Assert.Equal(x, start.X, 10);
        Assert.Equal(y, start.Y, 10);
        Assert.True(engine.Execute("undo").Success);
        Assert.Equal(new CadPoint(0, 0), Assert.Single(engine.Drawing.Entities).Points[0]);
    }

    [Fact]
    public void LayerCommandsAndSelectionRespectVisibilityLocksAndHistory()
    {
        var engine = CreateEngine();
        var first = engine.Execute("line 0,0 10,0").CreatedEntity!;
        Assert.True(engine.Execute("Layer create \"Hidden guides\" color #abcdef weight 0.5 type dashed").Success);
        var hidden = engine.Drawing!.Layers[1];
        Assert.Equal("#ABCDEF", hidden.Color);
        Assert.Equal(0.5, hidden.LineWeightMm);
        Assert.Equal(CadLineType.Dashed, hidden.LineType);
        Assert.Equal(hidden.Id, engine.Execute("circle 0,0 10").CreatedEntity!.LayerId);
        hidden.IsVisible = false;
        Assert.False(engine.Execute("layer current \"hidden guides\"").Success);
        engine.Execute("layer create Outline");
        var outline = engine.Drawing.Layers[^1];
        engine.Execute("select all");
        Assert.Equal(first.Id, Assert.Single(engine.Selection));
        Assert.True(engine.Execute("layer move outline").Success);
        Assert.Equal(outline.Id, first.LayerId);
        engine.Execute("undo");
        Assert.Equal(engine.Drawing.Layers[0].Id, first.LayerId);
        engine.Execute("select last");
        engine.Execute("select none");
        Assert.Empty(engine.Selection);
        outline.IsLocked = true;
        Assert.False(engine.Execute("layer current Outline").Success);
        engine.Drawing.Layers[0].IsLocked = true;
        Assert.False(engine.Execute("circle 0,0 5").Success);
        engine.Execute("select all");
        Assert.False(engine.Execute("move @5,0").Success);
        Assert.False(engine.Execute("erase").Success);
        Assert.Equal(2, engine.Drawing.Entities.Count);
    }

    [Fact]
    public void ExplicitAidsAreIdempotentAndKeepTrackingExclusive()
    {
        var engine = CreateEngine();
        foreach (var command in new[] { "grid off", "snap off", "osnap off", "ortho on", "polar on" })
        {
            Assert.Equal(CommandEffect.Layout, engine.Execute(command).Effect);
            Assert.Equal(CommandEffect.None, engine.Execute(command).Effect);
        }
        Assert.False(engine.Layout!.OrthographicTracking);
        Assert.True(engine.Layout.PolarTracking);
        Assert.False(engine.CanUndo);
    }
}
