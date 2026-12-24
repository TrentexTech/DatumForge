using System.Globalization;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class ConstructionExpressionTests
{
    private readonly DrawingCommandEngine _engine =
        new(new DrawingDocument { Layers = [new DrawingLayer()] }) { Layout = new() };

    private CommandResult Run(string input)
    {
        var result = _engine.Execute(input);
        Assert.True(result.Success, $"{input} — {result.Message}");
        return result;
    }

    private double Calculate(string expression) =>
        double.Parse(Run("CALC " + expression).Message, CultureInfo.InvariantCulture);

    [Fact]
    public void CompassConstructionMeasuresTheChordWithoutDrawingExtraPoints()
    {
        var result = _engine.ExecuteScript("""
            POINT O = (0,0)
            POINT A = (0,65)
            POINT B = (65,0)
            POINT M = MIDPOINT(O,B)
            CIRCLE C1 = CENTER(O) THROUGH(A)
            CIRCLE C2 = CENTER(M) THROUGH(A)
            POINT P = INTERSECTION(C2,XAXIS,LEFT)
            LENGTH S = DISTANCE(A,P)
            LINE Chord = A P
            CALC s
            """);
        Assert.True(result.Success, result.Message);
        Assert.Equal(130 * Math.Sin(Math.PI / 5), double.Parse(result.LastOutput!, CultureInfo.InvariantCulture), 10);
        var entities = _engine.Drawing!.Entities;
        Assert.Equal(3, entities.Count);
        Assert.Equal(new CadPoint(0, 65), entities[2].Points[0]);
        Assert.Equal(32.5 * (1 - Math.Sqrt(5)), entities[2].Points[1].X, 10);
        Assert.Equal(0, entities[2].Points[1].Y);
        Run("UNDO");
        Assert.Empty(_engine.Drawing.Entities);
        Assert.False(_engine.CanUndo);
        Run("REDO");
        Assert.Equal(3, _engine.Drawing.Entities.Count);
        Assert.False(_engine.Execute("SELECT Chord").Success);
    }

    [Fact]
    public void PointsWorkInInteractiveToolsAndDoNotCreateUndoSteps()
    {
        Run("POINT A = 1,2");
        Run("point B=offset($a,3,4)");
        Assert.Equal("(2.5,4)", Run("CALC MIDPOINT(A, B)").Message);
        Assert.Contains("B = (4,6)", Run("VARS").Message);
        Assert.False(_engine.CanUndo);
        Run("LINE");
        Run("a");
        Assert.Equal(new CadPoint(1, 2), _engine.Anchor);
        var line = Run("B").CreatedEntity!;
        Assert.Equal(new CadPoint(4, 6), line.Points[1]);
        Run("POINT A = ROTATE(B,A,90)");
        Assert.Equal("(-3,5)", Run("CALC A").Message);
        Assert.Equal(new CadPoint(1, 2), line.Points[0]);
        Assert.False(_engine.ExecuteScript("LINE A B").Success);
        _engine.SetDrawing(new DrawingDocument { Layers = [new DrawingLayer()] });
        Assert.False(_engine.Execute("CALC A").Success);
    }

    [Fact]
    public void NestedFunctionsUseDegreesAndSignedDistances()
    {
        Run("LINE Axis = 0,0 3,4");
        Run("POINT Q = PERPENDICULAR(END(Axis),Axis,5)");
        Assert.Equal(-1, Calculate("X(Q)"), 12);
        Assert.Equal(7, Calculate("Y(Q)"), 12);
        Assert.Equal(90, Calculate("ANGLE(START(Axis),END(Axis),Q)"), 10);
        Assert.Equal(-90, Calculate("ANGLE((0,5),(0,-5))"), 10);
        Assert.Equal(0, Calculate("DISTANCE(PROJECTION(Q,Axis),END(Axis))"), 12);
        Assert.Equal(0, Calculate("DISTANCE(PARALLEL(END(Axis),Axis,-5),START(Axis))"), 12);
        Assert.Equal(2.5, Calculate("DISTANCE(MIDPOINT(Axis),START(Axis))"), 12);
        Assert.Equal("(2,3)", Run("CALC INTERSECTION(PARALLEL((0,3),XAXIS), PERPENDICULAR((2,0),XAXIS))").Message);
    }

    [Fact]
    public void IntersectionsRespectSegmentBoundsAndArcSweeps()
    {
        Run("LINE Edge = 1,0 2,0");
        Run("ARC Bow = CENTER 0,0 START 5,0 END -5,0 CCW");
        Assert.False(_engine.Execute("CALC INTERSECTION(Edge,YAXIS)").Success);
        Assert.False(_engine.Execute("CALC INTERSECTION(Edge,Bow)").Success);
        Assert.Equal(5, Calculate("Y(INTERSECTION(Bow,YAXIS))"), 10);
        Assert.Equal(5, Calculate("Y(MIDPOINT(Bow))"), 10);
        Assert.Equal(5, Calculate("X(INTERSECTION(LINE(START(Edge),END(Edge)),Bow,RIGHT))"), 10);
        Assert.Equal(10, Calculate("DISTANCE(START(Bow),END(Bow))"), 10);
        Assert.Equal(5, Calculate("Y(INTERSECTION(Bow,CIRCLE((0,10),5)))"), 10);
    }

    [Fact]
    public void TangentPicksAContactOnTheCurve()
    {
        Run("CIRCLE Rim = 0,0 5");
        Run("POINT Q = (10,0)");
        Run("POINT T = TANGENT(Q,Rim,TOP)");
        Assert.Equal(2.5, Calculate("X(T)"), 10);
        Assert.Equal(5 * Math.Sqrt(3) / 2, Calculate("Y(T)"), 10);
        Assert.Equal(90, Calculate("ANGLE(CENTER(Rim),T,Q)"), 10);
        Assert.Equal(-Calculate("Y(T)"), Calculate("Y(TANGENT(Q,Rim,bottom))"), 10);
    }

    [Theory]
    [InlineData("INTERSECTION(XAXIS,CIRCLE((0,0),1))", "Choose")]
    [InlineData("INTERSECTION(YAXIS,CIRCLE((0,0),1),LEFT)", "tie")]
    [InlineData("INTERSECTION(XAXIS,YAXIS,NEAR)", "Choose")]
    [InlineData("INTERSECTION(XAXIS,PARALLEL((0,1),XAXIS))", "No unique")]
    [InlineData("INTERSECTION(CIRCLE((0,0),1),CIRCLE((0,0),1))", "No unique")]
    [InlineData("TANGENT((0,0),CIRCLE((0,0),3))", "No unique")]
    [InlineData("TANGENT((6,0),CIRCLE((0,0),3))", "Choose")]
    [InlineData("LINE(P,P)", "distinct")]
    [InlineData("ANGLE(P,P)", "distinct")]
    [InlineData("CIRCLE(P,-1)", "positive")]
    [InlineData("OFFSET((1e308,0),1e308,0)", "range")]
    [InlineData("P + 1", "number")]
    [InlineData("MIDPOINT(P,missing)", "Unknown")]
    [InlineData("DISTANCE(P,P)", "point")]
    public void FailedPointAssignmentsKeepTheEarlierValue(string expression, string diagnostic)
    {
        Run("POINT P = (1,2)");
        var result = _engine.Execute("POINT P = " + expression);
        Assert.False(result.Success);
        Assert.Contains(diagnostic, result.Message);
        Assert.Equal("(1,2)", Run("CALC P").Message);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void NamesTrackEntityIdentityAcrossTransformsEraseAndHistory()
    {
        var id = Run("CIRCLE Rim = 0,0 2").CreatedEntity!.Id;
        Run("LINE 0,0 4,0");
        Assert.Contains("Rim = Circle", Run("VARS").Message);
        Run("SELECT rim");
        Assert.Equal(id, Assert.Single(_engine.Selection));
        Run("MOVE @4,0");
        Assert.Equal(6, Calculate("X(CENTER(Rim))+RADIUS(Rim)"));
        Run("SELECT Rim");
        Run("ERASE");
        Assert.False(_engine.Execute("SELECT Rim").Success);
        Assert.False(_engine.Execute("CALC RADIUS(Rim)").Success);
        Run("UNDO");
        Assert.Equal(4, Calculate("X(CENTER(Rim))"));
        Run("UNDO");
        Assert.Equal(0, Calculate("X(CENTER(Rim))"));
        Run("REDO");
        Assert.Equal(4, Calculate("X(CENTER(Rim))"));
        var layer = _engine.Drawing!.Layers[0];
        layer.IsLocked = true;
        Run("SELECT Rim");
        Assert.False(_engine.Execute("ERASE").Success);
        layer.IsVisible = false;
        Assert.False(_engine.Execute("SELECT Rim").Success);
    }

    [Fact]
    public void NamesAreCheckedBeforeDrawingAndOnlyBoundOnSuccess()
    {
        Run("POINT A=(3,4)");
        Run("LET width=3");
        Assert.False(_engine.Execute("CIRCLE Ring = A -1").Success);
        Run("CIRCLE Ring = A width");
        foreach (var input in new[] { "LINE ring = A 0,0", "LET Ring=5", "POINT RING=A", "POINT width=A",
                     "LET a=5", "LINE 1b=A 0,0", "LINE last=A 0,0", "POINT XAXIS=A", "LINE Empty =" })
            Assert.False(_engine.Execute(input).Success, input);
        Assert.Single(_engine.Drawing!.Entities);
        Assert.Equal(3, Calculate("RADIUS(Ring)"));
        Run("UNDO");
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void NamedAnnotationsAndShapesSupportSelectionAndLiteralText()
    {
        Run("POINT A = (1,2)");
        Run("POINT B = (4,6)");
        Run("RECT Frame = A B");
        Run("PL Path = A B 7,2 CLOSE");
        Run("DIM Size = A B");
        Run("TEXT Caption = MIDPOINT(A,B) \"A = B\"");
        Assert.Equal("A = B", _engine.Drawing!.Entities[3].Text);
        foreach (var (index, name) in new[] { "Frame", "Path", "Size", "Caption" }.Index())
        {
            Run("SELECT " + name);
            Assert.Equal(_engine.Drawing.Entities[index].Id, Assert.Single(_engine.Selection));
        }
    }

    [Fact]
    public void FailedAtomicRunKeepsHistoryAndInteractiveNames()
    {
        Run("POINT O = (9,0)");
        Run("LINE 0,0 2,0");
        Run("UNDO");
        var result = _engine.ExecuteScript("POINT O=(0,0)\nCIRCLE Rim=O 2\nPOINT P=INTERSECTION(Rim,XAXIS)");
        Assert.Equal(3, result.Error!.LineNumber);
        Assert.True(result.RolledBack);
        Assert.Empty(_engine.Drawing!.Entities);
        Assert.True(_engine.CanRedo);
        Assert.Equal("(9,0)", Run("CALC O").Message);
        Assert.False(_engine.Execute("SELECT Rim").Success);
    }

    [Fact]
    public void ResumeKeepsTheOriginalPointAndTheMovedCircle()
    {
        const string prefix = "CIRCLE Rim = 1,2 4\nPOINT Frozen=CENTER(Rim)\nSELECT Rim\nMOVE @3,0\n";
        var first = _engine.ExecuteScript(prefix + "BAD", mode: ScriptExecutionMode.LineByLine);
        Assert.Equal(5, first.Error!.LineNumber);
        var retry = _engine.ExecuteScript(prefix + "LINE Frozen CENTER(Rim)", 5, ScriptExecutionMode.LineByLine);
        Assert.True(retry.Success, retry.Message);
        Assert.Equal(1, retry.CommandsCompleted);
        Assert.Equal(2, _engine.Drawing!.Entities.Count);
        var line = _engine.Drawing.Entities[1];
        Assert.Equal(new CadPoint(1, 2), line.Points[0]);
        Assert.Equal(new CadPoint(4, 2), line.Points[1]);
    }
}
