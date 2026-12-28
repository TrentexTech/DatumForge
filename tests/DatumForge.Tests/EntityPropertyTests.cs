using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class EntityPropertyTests
{
    private static DrawingCommandEngine Create(string script)
    {
        var engine = new DrawingCommandEngine(new DrawingDocument { Layers = [new DrawingLayer()] });
        var result = engine.ExecuteScript(script + "\nSELECT ALL");
        Assert.True(result.Success, result.Message);
        return engine;
    }

    [Fact]
    public void LegacyTextCanBeReanchoredAndSnappedWithoutMovingItsInsertion()
    {
        var engine = Create("TEXT 40,30 DISPLAY HEIGHT 10");
        var label = Assert.Single(engine.Drawing!.Entities);
        label.TextPlacement = null;
        engine.MeasureTextInEms = _ => 4;
        engine.LineHeightInEms = 1.2;
        Assert.Equal("Bottom Left", EntityProperties.Common([label]).Single(p => p.Key == "ALIGNMENT").Value);
        Assert.False(engine.Execute("SET ALIGNMENT 1 1").Success);
        Assert.True(engine.Execute("SET ALIGNMENT middle center").Success);
        Assert.Equal(new CadPoint(20, 24), label.Points[0]);
        var handle = Assert.Single(EntityGrip.Handles(label));
        Assert.Equal(new CadPoint(40, 30), handle.Position);
        foreach (var mode in new[] { ObjectSnapMode.Endpoint, ObjectSnapMode.Nearest })
            Assert.Equal(handle.Position, ObjectSnapper.FindNearest(engine.Drawing, handle.Position, .1, mode)!.Point);
        Assert.True(engine.ApplyGrip(engine.BeginGrip(handle)!, new(100, 50)).Success);
        Assert.Equal(new CadPoint(80, 44), label.Points[0]);
        engine.Execute("UNDO");
        engine.Execute("UNDO");
        Assert.Null(label.TextPlacement);
        Assert.Equal(new CadPoint(40, 30), label.Points[0]);
    }

    [Fact]
    public void CircleEditsPreserveGripDirectionSelectionAndJournal()
    {
        var engine = Create("CIRCLE 2,3 2,8");
        var circle = Assert.Single(engine.Drawing!.Entities);
        Assert.True(engine.Execute("LET pitch = 10").Success);
        Assert.True(engine.Execute("SET DIAMETER 2 * pitch").Success);
        Assert.Equal(10, circle.Radius);
        Assert.Equal(new CadPoint(2, 13), circle.Points[1]);
        Assert.Equal(circle.Id, Assert.Single(engine.Selection));
        Assert.True(engine.Execute("SET CenterX -4").Success);
        Assert.Equal(new CadPoint(-4, 13), circle.Points[1]);
        var measures = EntityProperties.Measurements(circle);
        Assert.Equal(20 * Math.PI, measures[0].Value, 10);
        Assert.Equal(100 * Math.PI, measures[1].Value, 10);
        engine.Execute("UNDO");
        engine.Execute("SELECT LAST");
        Assert.Equal(CommandEffect.None, engine.Execute("SET RADIUS 10").Effect);
        Assert.False(engine.Execute("SET RADIUS -1").Success);
        Assert.False(engine.Execute("SET AREA 3").Success);
        Assert.True(engine.CanRedo);
        engine.Execute("REDO");
        Assert.Equal(-4, circle.Points[0].X);
    }

    [Fact]
    public void CommonPropertiesAreAtomicEvenWhenOnlyOneObjectWouldCollapse()
    {
        var engine = Create("LINE 1,0 2,0\nDIM 3,0 4,0");
        var objects = engine.Drawing!.Entities;
        var fields = EntityProperties.Common(objects);
        Assert.Null(fields.Single(f => f.Key == "STARTX").Value);
        Assert.Equal("1", fields.Single(f => f.Key == "LENGTH").Value);
        Assert.False(engine.Execute("SET ENDX 3").Success);
        Assert.Equal(2, objects[0].Points[1].X);
        Assert.True(engine.Execute("SET ANGLE 90").Success);
        Assert.True(engine.Execute("SET LENGTH 5").Success);
        Assert.Equal(new CadPoint(1, 5), objects[0].Points[1]);
        Assert.Equal(new CadPoint(3, 5), objects[1].Points[1]);
        engine.Execute("UNDO");
        Assert.Equal(new CadPoint(1, 1), objects[0].Points[1]);
        Assert.Equal(new CadPoint(3, 1), objects[1].Points[1]);
    }

    [Fact]
    public void MixedLayersAreAllOrNothing()
    {
        var engine = Create("CIRCLE 0,0 4\nLAYER CREATE Other\nARC 0,1 1,0 0,-1");
        var drawing = engine.Drawing!;
        Assert.Contains(EntityProperties.Common(drawing.Entities), p => p.Key == "RADIUS");
        drawing.Layers[1].IsLocked = true;
        Assert.False(engine.Execute("SET RADIUS 20").Success);
        Assert.Equal(4, drawing.Entities[0].Radius);
        Assert.False(engine.Execute("SET LAYER \"Layer 0\"").Success);
        drawing.Layers[1].IsLocked = false;
        Assert.True(engine.Execute("SET LAYER \"Layer 0\"").Success);
        Assert.All(drawing.Entities, e => Assert.Equal(drawing.Layers[0].Id, e.LayerId));
        engine.Execute("UNDO");
        Assert.Equal(drawing.Layers[1].Id, drawing.Entities[1].LayerId);
    }

    [Fact]
    public void ScriptNamesReflectEditsAndFailureRollsBack()
    {
        var engine = Create("TEXT 0,0 \"initial\"");
        var text = engine.Drawing!.Entities[0];
        var failed = engine.ExecuteScript("SET TEXT \"new text\"\nSET HEIGHT 0");
        Assert.True(failed.RolledBack);
        Assert.Equal("initial", text.Text);
        var result = engine.ExecuteScript(""""
            SET TEXT "a ""quote"""
            SET ROTATION -30
            SET INSERTIONY 10
            LET size = 5
            CIRCLE Ring = 0,0 3
            SELECT Ring
            SET RADIUS size * 2
            LINE CENTER(Ring) INTERSECTION(Ring,XAXIS,RIGHT)
            """");
        Assert.True(result.Success, result.Message);
        Assert.Equal("a \"quote\"", text.Text);
        Assert.Equal(330, text.TextRotationDegrees);
        Assert.Equal(10, text.Points[0].Y);
        Assert.Equal(10, engine.Drawing.Entities[^1].Points[1].X);
        engine.Execute("UNDO");
        Assert.Equal("initial", Assert.Single(engine.Drawing.Entities).Text);
        engine.Execute("REDO");
        Assert.Equal(10, engine.Drawing.Entities[1].Radius);
    }

    [Fact]
    public void ArcEditsPreserveSignedSweepAndRejectAmbiguousTurns()
    {
        var engine = Create("ARC 0,1 1,0 0,-1");
        Assert.True(engine.Execute("SET RADIUS 4").Success);
        Assert.True(engine.Execute("SET CENTERX 6").Success);
        Assert.True(engine.Execute("SET STARTANGLE 0").Success);
        Assert.True(engine.Execute("SET SWEEP -270").Success);
        Assert.False(engine.Execute("SET SWEEP 360").Success);
        Assert.False(engine.Execute("SET SWEEP 0").Success);
        var entity = Assert.Single(engine.Drawing!.Entities);
        var p = entity.Points;
        Assert.True(ArcGeometry.TryCreate(p[0], p[1], p[2], out var arc));
        Assert.Equal(6, arc.Center.X, 9);
        Assert.Equal(4, arc.Radius, 9);
        Assert.Equal(arc.Radius, entity.Radius);
        Assert.Equal(-1.5 * Math.PI, arc.SweepAngle, 9);
    }

    [Fact]
    public void RectangleEditsPreserveMirroredOrientationAndOrthogonality()
    {
        var engine = Create("RECT 0,0 10,5\nSELECT LAST\nMIRROR 0,0 10,0");
        Assert.True(engine.Execute("SET ANGLE 90").Success);
        Assert.True(engine.Execute("SET WIDTH 20").Success);
        Assert.True(engine.Execute("SET HEIGHT 8").Success);
        Assert.True(engine.Execute("SET ORIGINX 3").Success);
        var rectangle = Assert.Single(engine.Drawing!.Entities);
        Assert.Equal(new CadPoint(11, 20), rectangle.Points[2]);
        Assert.Equal(160, EntityProperties.Measurements(rectangle)[1].Value, 9);
    }

    [Fact]
    public void VertexEditsPreserveClosureAndRejectCollapsedSegments()
    {
        var engine = Create("PL 0,0 5,0 0,5 CLOSE");
        var polygon = Assert.Single(engine.Drawing!.Entities);
        Assert.Equal(3, EntityProperties.VertexCount(polygon));
        Assert.False(engine.Execute("SET V4X 2").Success);
        Assert.False(engine.Execute("SET V1X 5").Success);
        Assert.True(engine.Execute("SET V1X -2").Success);
        Assert.Equal(polygon.Points[0], polygon.Points[^1]);
        Assert.Equal(-2, polygon.Points[^1].X);
        Assert.True(engine.Execute("SET V2Y -1").Success);
        Assert.Equal(-1, polygon.Points[1].Y);
    }
}
