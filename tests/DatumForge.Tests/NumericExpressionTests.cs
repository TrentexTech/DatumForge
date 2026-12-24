using System.Globalization;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class NumericExpressionTests
{
    private static DrawingCommandEngine CreateEngine() =>
        new(new DrawingDocument { Layers = [new DrawingLayer()] }) { Layout = new() };

    [Theory]
    [InlineData("2 + 3 * 4", 14)]
    [InlineData("(2 + 3) * 4", 20)]
    [InlineData("2^3^2", 512)]
    [InlineData("-2^2", -4)]
    [InlineData("(-2)^2", 4)]
    [InlineData("2^-3", .125)]
    [InlineData("1.2e-2 * 1E3 + .5", 12.5)]
    [InlineData("sqrt(3^2 + 4^2)", 5)]
    [InlineData("Sin(30)+cos(60)", 1)]
    [InlineData("TAN(-45)", -1)]
    [InlineData("atan2(-1, -1)", -135)]
    [InlineData("ASIN(0.5) + Acos(0.5) + atan(1)", 135)]
    [InlineData("MIN(9, max(hypot(3, 4), 2))", 5)]
    [InlineData("ABS(-2) + CEIL(.9) + floor(1.9) + round(3.6)", 8)]
    [InlineData("POW(2, 3) + TAU / PI", 10)]
    public void CalculatorUsesDegreesAndConventionalPrecedence(string expression, double expected)
    {
        var engine = CreateEngine();
        var result = engine.Execute("CALC " + expression);
        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, double.Parse(result.Message, CultureInfo.InvariantCulture), 10);
        Assert.False(engine.CanUndo);
        Assert.Empty(engine.Drawing!.Entities);
    }

    [Theory]
    [InlineData("LET 3x = 2")]
    [InlineData("LET variable")]
    [InlineData("LET x =")]
    [InlineData("LET x y = 8")]
    [InlineData("LET PI = 0")]
    [InlineData("LET tau = 1")]
    [InlineData("LET x = undefined")]
    [InlineData("LET x = 1/0")]
    [InlineData("LET x = SQRT(-1)")]
    [InlineData("LET x = 10^400")]
    [InlineData("LET x = 1E309")]
    [InlineData("LET x = (1E308 * 2)^0")]
    [InlineData("LET x = (2+3")]
    [InlineData("LET x = 1 2")]
    [InlineData("LET x = max(2)")]
    [InlineData("LET x = sin(1,2)")]
    [InlineData("LET x = tan(270)")]
    [InlineData("LET x = asin(2)")]
    [InlineData("LET x = sqrt(9) +")]
    [InlineData("LET x = 3; ERASE")]
    [InlineData("LET x = System.Math.Sqrt(4)")]
    [InlineData("LET x = unknown(4)")]
    [InlineData("VARS x")]
    [InlineData("CALC")]
    public void InvalidExpressionsLeavePreviousBindingsAndHistoryIntact(string input)
    {
        var engine = CreateEngine();
        engine.Execute("C 0,0 R10");
        engine.Execute("U");
        Assert.True(engine.Execute("LET x = 4").Success);
        var result = engine.Execute(input);
        Assert.False(result.Success, input);
        Assert.NotEmpty(result.Message);
        Assert.Equal("4", engine.Execute("CALC X").Message);
        Assert.True(engine.CanRedo);
        Assert.False(engine.CanUndo);
        Assert.Empty(engine.Drawing!.Entities);
    }

    [Fact]
    public void ExcessiveNestingAndLongInputsFailNormally()
    {
        var engine = CreateEngine();
        foreach (var input in new[] { new string('-', 500) + "1", new string('(', 200) + "1" + new string(')', 200),
                     string.Concat(Enumerable.Repeat("1^", 200)) + "1", new string('1', 5000) })
            Assert.False(engine.Execute("CALC " + input).Success);
        Assert.Equal("2", engine.Execute("CALC 1+1").Message);
    }

    [Fact]
    public void InteractiveVariablesAreCaseInsensitiveAndResetWithTheDrawing()
    {
        var engine = CreateEngine();
        Assert.True(engine.Execute("LET Spacing_1=5").Success);
        Assert.True(engine.Execute("let spacing_1 = Spacing_1 * 2").Success);
        Assert.Contains("Spacing_1 = 10", engine.Execute("vars").Message);
        Assert.True(engine.Execute("LET r = Spacing_1").Success);
        Assert.Equal(15, engine.Execute("C 0,0 r+5").CreatedEntity!.Radius);
        Assert.Equal(5, engine.Execute("C 0,0 R(r/2)").CreatedEntity!.Radius);
        Assert.Equal(65, engine.Execute("C 0,0 R65").CreatedEntity!.Radius);
        Assert.Equal(10, engine.Execute("C 0,0 RADIUS r").CreatedEntity!.Radius);
        Assert.Equal(10, engine.Execute("C 0,0 round(r)").CreatedEntity!.Radius);
        Assert.True(engine.Execute("LET r1 = 7").Success);
        Assert.Equal(14, engine.Execute("C 0,0 r1*2").CreatedEntity!.Radius);
        Assert.True(engine.Execute("LET x1 = 8").Success);
        Assert.Equal(new CadPoint(8, 7), engine.Execute("RECT 0,0 x1×r1").CreatedEntity!.Points[2]);
        engine.SetDrawing(new DrawingDocument { Layers = [new DrawingLayer()] });
        Assert.False(engine.Execute("CALC r").Success);
        Assert.False(engine.CanUndo);
    }

    [Fact]
    public void InteractivePointsAndMeasurementsPreservePendingInputOnFailure()
    {
        var engine = CreateEngine();
        engine.Execute("LET a = 5");
        engine.Execute("LINE");
        Assert.False(engine.Execute("a,2*a").Completed);
        Assert.False(engine.Execute("a/0").Success);
        Assert.Equal(new CadPoint(5, 10), engine.Anchor);
        var line = engine.Execute("$a", new(new(15, 10))).CreatedEntity!;
        Assert.Equal(new CadPoint(10, 10), line.Points[1]);
        engine.Execute("TEXT");
        engine.Execute("0,0");
        var text = engine.Execute("LET a = 99").CreatedEntity!;
        Assert.Equal("LET a = 99", text.Text);
        Assert.Equal("5", engine.Execute("CALC a").Message);
    }

    [Theory]
    [InlineData("w×h")]
    [InlineData("wxh")]
    [InlineData("(w)x(h)")]
    [InlineData("(w + 1 - 1)xmax(1, h)")]
    public void RectangleDimensionsAndCoordinatePairsDisambiguateFunctionArguments(string dimensions)
    {
        var engine = CreateEngine();
        var result = engine.ExecuteScript($"LET w=10\nLET h=w/2\nRECT max(1, 3),min(5, 2) {dimensions}");
        Assert.True(result.Success, result.Message);
        Assert.Equal(new CadPoint(13, 7), Assert.Single(engine.Drawing!.Entities).Points[2]);
    }

    [Fact]
    public void NumericFieldsEvaluateWithoutRewritingLabelsColorsOrLayerNames()
    {
        var engine = CreateEngine();
        var result = engine.ExecuteScript("""
            LET radius = 10
            LET turn = 360 / 4
            LAYER CREATE "radius + 2" COLOR #123ABC WEIGHT (radius / 40)
            ARC CENTER 0,0 START radius,0 END 0,radius
            PL -radius,0 @radius<turn @radius,-radius CLOSE
            TEXT (radius / 2),0 "radius $radius (2+3)" HEIGHT radius/2 ROTATION -turn
            LINE 0,0 (radius * 2)<(turn / 3)
            SELECT LAST
            ROTATE turn/2
            SELECT LAST
            SCALE SQRT(4)
            SELECT LAST
            COPY @radius*3,0
            """);
        Assert.True(result.Success, result.Message);
        var layer = engine.Drawing!.GetActiveLayer()!;
        Assert.Equal("radius + 2", layer.Name);
        Assert.Equal("#123ABC", layer.Color);
        Assert.Equal(.25, layer.LineWeightMm);
        var entities = engine.Drawing.Entities;
        Assert.Equal(5, entities.Count);
        Assert.Equal(10, entities[0].Radius, 10);
        Assert.Equal(10, entities[1].Points[1].Y, 10);
        Assert.Equal("radius $radius (2+3)", entities[2].Text);
        Assert.Equal(5, entities[2].TextHeight);
        Assert.Equal(270, entities[2].TextRotationDegrees);
        Assert.Equal(30, entities[4].Points[0].X - entities[3].Points[0].X, 10);
        Assert.True(engine.Execute("UNDO").Success);
        Assert.Empty(entities);
        Assert.Single(engine.Drawing.Layers);
        Assert.True(engine.Execute("REDO").Success);
        Assert.Equal(5, entities.Count);
    }

    [Theory]
    [InlineData(ScriptExecutionMode.Atomic)]
    [InlineData(ScriptExecutionMode.LineByLine)]
    public void ScriptCalculationsUseInvariantDecimalsAndExposeLastOutput(ScriptExecutionMode mode)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var engine = CreateEngine();
            var result = engine.ExecuteScript("LET span = 2.5\nVARS\nCALC max(0.5, span / 2)", mode: mode);
            Assert.True(result.Success, result.Message);
            Assert.Equal("1.25", result.LastOutput);
            Assert.Contains("1.25", result.Message);
            Assert.False(engine.CanUndo);
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Theory]
    [InlineData(ScriptExecutionMode.Atomic)]
    [InlineData(ScriptExecutionMode.LineByLine)]
    public void ScriptScopeDoesNotReadOrOverwriteCommandBarValues(ScriptExecutionMode mode)
    {
        var engine = CreateEngine();
        engine.Execute("LET d = 100");
        Assert.False(engine.ExecuteScript("C 0,0 d", mode: mode).Success);
        var result = engine.ExecuteScript("LET d = 12\nC 0,0 d", mode: mode);
        Assert.True(result.Success, result.Message);
        Assert.Equal(12, Assert.Single(engine.Drawing!.Entities).Radius);
        Assert.Equal("100", engine.Execute("CALC d").Message);
        Assert.False(engine.ExecuteScript("C 0,0 d", mode: mode).Success);
    }

    [Fact]
    public void AtomicFailureGivesPhysicalLineAndKeepsRedo()
    {
        var engine = CreateEngine();
        engine.Execute("C 0,0 R1");
        engine.Execute("UNDO");
        var result = engine.ExecuteScript("# note\r\nLET r = 2\r\nC 0,0 r\r\nL 0,0 (r / 0),0");
        Assert.True(result.RolledBack);
        Assert.Equal(4, result.Error!.LineNumber);
        Assert.Contains("Division by zero", result.Message);
        Assert.Empty(engine.Drawing!.Entities);
        Assert.True(engine.CanRedo);
    }

    [Fact]
    public void ResumeRestoresAssignmentsWithoutRepeatingDrawingCommandsOrEvents()
    {
        var engine = CreateEngine();
        const string prefix = "LET r = 3\nC 0,0 r\nLET r = r + 2\n";
        var first = engine.ExecuteScript(prefix + "C 0,0 missing", mode: ScriptExecutionMode.LineByLine);
        Assert.Equal(4, first.Error!.LineNumber);
        var events = new List<CommandResult>();
        engine.Executed += events.Add;
        var retry = engine.ExecuteScript(prefix + "C 10,0 r", first.Error.LineNumber, ScriptExecutionMode.LineByLine);
        Assert.True(retry.Success, retry.Message);
        Assert.Equal(1, retry.CommandsCompleted);
        Assert.Single(events);
        Assert.Equal([3d, 5d], engine.Drawing!.Entities.Select(e => e.Radius));
    }
}
