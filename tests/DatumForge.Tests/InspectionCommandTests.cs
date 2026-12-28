using System.Globalization;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed class InspectionCommandTests
{
    private readonly DrawingCommandEngine _engine =
        new(new DrawingDocument { Layers = [new DrawingLayer()] }) { Layout = new() };

    private string Run(string input)
    {
        var result = _engine.Execute(input);
        Assert.True(result.Success, $"{input} — {result.Message}");
        return result.Report ?? result.Message;
    }

    private double Measure(string input) => double.Parse(Run("MEASURE " + input), CultureInfo.InvariantCulture);

    [Fact]
    public void AnnotationsDoNotCloseOrOverlapDrawingEdges()
    {
        Run("LINE 0,0 30,0");
        Run("CENTERMARK 0,0 5,0");
        Run("CENTERLINE 10,0 20,0");
        Run("LEADER 30,0 40,10 \"Deburr\"");
        Assert.Contains("2 found", Run("FIND OPEN_ENDPOINTS"));
        Assert.Contains("0 found", Run("FIND OVERLAPS"));
        Run("CENTERMARK 0,0 0,5");
        Assert.Contains("1 found", Run("FIND DUPLICATES"));
    }

    [Fact]
    public void InspectionReadsCurrentDrawingOrderAndKeepsSelectionAndPendingInput()
    {
        Run("LINE Edge = 0,0 3,4");
        Run("CIRCLE Rim = 1,2 2");
        Run("SELECT #001");
        var id = Assert.Single(_engine.Selection);
        var report = Run("INSPECT");
        Assert.Contains("#001 Line", report);
        Assert.Contains("Length 5", report);
        Assert.Contains(id.ToString(), report);
        Assert.Equal(report, Run("INSPECT edge"));
        Assert.Equal(report, Run("INSPECT #1"));
        Assert.Contains("#002 Circle", Run("INSPECT ALL"));
        Assert.Contains("Center (1,2)", Run("INSPECT LAST"));
        Assert.Equal("2", Run("CALC RADIUS(#002)"));
        Assert.Equal(id, Assert.Single(_engine.Selection));
        Run("ERASE");
        Assert.Contains("#001 Circle", Run("INSPECT Rim"));
        Assert.False(_engine.Execute("INSPECT #002").Success);
        Run("UNDO");
        Run("LINE");
        Run("3,4");
        Assert.Equal(report, Run("INSPECT #001"));
        Assert.Equal(DrawingCommand.Line, _engine.Tool);
        Assert.Equal(new CadPoint(3, 4), _engine.Anchor);
        Assert.True(_engine.CanRedo);
    }

    [Fact]
    public void HiddenAndLockedGeometryCanBeDiagnosedWithoutSelectingIt()
    {
        Run("RECT Frame = 0,0 3,4");
        var layer = _engine.Drawing!.Layers[0];
        layer.IsVisible = false;
        layer.IsLocked = true;
        Assert.False(_engine.Execute("SELECT #001").Success);
        var report = Run("INSPECT #001");
        Assert.Contains("(hidden)", report);
        Assert.Contains("(locked)", report);
        Assert.Contains("4 edges", report);
        Assert.Equal(14, Measure("LENGTH Frame"));
        Assert.Equal(12, Measure("AREA Frame"));
        Assert.Empty(_engine.Selection);
        Assert.True(_engine.Execute(DrawingCommand.Validate).Success);
    }

    [Fact]
    public void MeasurementsUseDegreesAndInvariantDrawingUnitsAcrossKinds()
    {
        Run("POINT A = (1,2)");
        Run("POINT B = OFFSET(A,3,4)");
        Assert.Equal(5, Measure("DISTANCE A B"));
        Assert.Equal(2.5, Measure("DISTANCE A MIDPOINT(A, B)"));
        Assert.Equal(90, Measure("ANGLE 1,0 (0,0) (0,1)"));
        Assert.Equal(-90, Measure("ANGLE (0,1) 0,0"));
        Assert.False(_engine.CanUndo);
        Run("CIRCLE Rim = A 3");
        Assert.Equal(3, Measure("RADIUS #001"));
        Assert.Equal(6 * Math.PI, Measure("LENGTH Rim"), 10);
        Assert.Equal(9 * Math.PI, Measure("AREA Rim"), 10);
        Run("ARC Bow = CENTER 0,0 START 3,0 END 0,3 CW");
        Assert.Equal(4.5 * Math.PI, Measure("LENGTH Bow"), 10);
        Assert.Contains("Sweep", Run("INSPECT Bow"));
        Run("DIM Size = A B");
        Assert.Equal(5, Measure("LENGTH Size"));
        Run("TEXT Caption = A \"test\" HEIGHT 3");
        Assert.Contains("\"test\"", Run("INSPECT Caption"));
        Assert.False(_engine.Execute("MEASURE LENGTH Caption").Success);
        Assert.False(_engine.Execute("MEASURE AREA Bow").Success);
        Assert.Contains("0 invalid entities", Run("VALIDATE"));
    }

    [Theory]
    [InlineData("PL Frame = 0,0 0,3 3,3 3,0 CLOSE")]
    [InlineData("PL Frame = 0,0 3,0 3,3 0,3 CLOSE")]
    [InlineData("RECT Frame = 0,0 3,3")]
    public void PolygonChecksIncludeTheClosingEdgeInBothDirections(string input)
    {
        Run(input);
        Run("CIRCLE Rim = 1.5,1.5 SQRT(4.5)");
        Run("CHECK CLOSED Frame");
        Run("CHECK EQUAL_LENGTH #001");
        Run("CHECK ANGLES Frame (180 / 2)");
        Run("CHECK ON_CIRCLE Frame Rim");
        Assert.Equal(9, Measure("AREA Frame"));
        Assert.Equal(12, Measure("LENGTH Frame"));
        Assert.False(_engine.Execute("CHECK ANGLES Frame 108").Success);
        Run("SELECT Rim");
        Run("MOVE @0.1,0");
        Assert.False(_engine.Execute("CHECK ON_CIRCLE Frame Rim").Success);
    }

    [Fact]
    public void ChecksRejectUnequalClosingEdgeAndConcaveOrOpenPaths()
    {
        Run("PL Trapezoid = 0,0 0,5 5,5 8,1 CLOSE");
        Assert.Contains("edge 4", _engine.Execute("CHECK EQUAL_LENGTH Trapezoid").Message);
        Run("PL Elbow = 0,0 2,0 2,1 1,1 1,2 0,2 CLOSE");
        Assert.Contains("270", _engine.Execute("CHECK ANGLES Elbow 90").Message);
        Run("PL Open = 0,0 1,0 1,1");
        Assert.False(_engine.Execute("CHECK CLOSED Open").Success);
        Assert.False(_engine.Execute("CHECK ANGLES Open 90").Success);
        Assert.False(_engine.Execute("MEASURE AREA Open").Success);
        Run("CHECK EQUAL_LENGTH Open");
    }

    [Fact]
    public void ChecksUseAbsoluteToleranceAndDoNotMaskASpreadAcrossSeveralObjects()
    {
        Run("LINE A = 0,0 1,0");
        Run("LINE B = 0,0 1.01,0");
        Run("LINE C = 0,0 0.99,0");
        Run("LET eps = 0.015");
        Run("CHECK EQUAL_LENGTH A B TOL eps");
        Assert.False(_engine.Execute("CHECK EQUAL_LENGTH A B C TOL eps").Success);
        Assert.False(_engine.Execute("CHECK EQUAL_LENGTH A B").Success);
        Assert.Contains("0 found", Run("FIND DUPLICATES"));
        Assert.Contains("2 found", Run("FIND DUPLICATES TOL eps"));
    }

    [Fact]
    public void DuplicateSearchIgnoresTraversalStartDirectionAndLayerButDistinguishesArcsAndLabels()
    {
        Run("RECT 0,0 4,3");
        Run("LINE 1,1 2,2");
        Run("ARC CENTER 0,0 START 3,0 END -3,0 CCW");
        Run("CIRCLE 10,0 2");
        Run("LAYER CREATE Other");
        Run("PL 4,3 4,0 0,0 0,3 CLOSE");
        Run("LINE 2,2 1,1");
        Run("ARC CENTER 0,0 START -3,0 END 3,0 CW");
        Run("CIRCLE 10,0 10,2");
        Run("ARC CENTER 0,0 START 3,0 END -3,0 CW");
        Run("TEXT 0,0 \"a\"");
        Run("TEXT 0,0 \"b\"");
        _engine.Drawing!.Layers[0].IsVisible = false;
        var report = Run("FIND DUPLICATES");
        Assert.Contains("4 found", report);
        for (var i = 1; i <= 4; i++) Assert.Contains($"#00{i} and #00{i + 4}", report);
        Assert.False(_engine.Execute("CHECK NO_DUPLICATES").Success);
        Assert.Empty(_engine.Selection);
    }

    [Fact]
    public void OverlapsRequireSharedLengthAndRespectTheArcSeam()
    {
        Run("LINE 0,0 3,0");
        Run("LINE 3,0 4,0");
        Run("LINE 1,-2 1,2");
        Run("ARC CENTER 10,0 START 10,-2 END 10,2 CCW");
        Run("ARC CENTER 10,0 START 10,2 END 10,-2 CCW");
        Assert.Contains("0 found", Run("FIND OVERLAPS"));
        Run("PL 2,0 1,0 0,2");
        Run("ARC CENTER 10,0 START 10,2 END 12,0 CW");
        var report = Run("FIND OVERLAPS");
        Assert.Contains("2 found", report);
        Assert.Contains("#001 and #006", report);
        Assert.Contains("#004 and #007", report);
        Assert.Contains("0 found", Run("FIND DUPLICATES"));
    }

    [Fact]
    public void EndpointSearchAcceptsTJunctionsAndCircleContactsAndIgnoresAnnotations()
    {
        Run("LINE 0,0 4,0");
        Run("LINE 2,0 2,2");
        Run("CIRCLE 2,3 1");
        Run("TEXT 0,0 \"a\"");
        Run("DIM 0,0 4,0");
        Run("RECT 9,9 10,10");
        var report = Run("FIND OPEN_ENDPOINTS");
        Assert.Contains("2 found", report);
        Assert.Contains("#001 (0,0)", report);
        Assert.Contains("#001 (4,0)", report);
        Run("ARC CENTER 2,0 START 0,0 END 4,0 CCW");
        Assert.Contains("0 found", Run("FIND OPEN_ENDPOINTS"));
    }

    [Fact]
    public void ValidationReportsBrokenObjectsWithoutRepairingOrSkippingThem()
    {
        var drawing = _engine.Drawing!;
        var layer = drawing.Layers[0].Id;
        drawing.Entities.AddRange([
            new() { Kind = EntityKind.Line, LayerId = layer },
            new() { Kind = EntityKind.Circle, LayerId = layer, Points = [default], Radius = -1 },
            new() { Kind = EntityKind.Arc, LayerId = layer, Points = [default, new(1,0), new(2,0)] },
            new() { Kind = EntityKind.Polyline, LayerId = layer, Points = [default, new(double.NaN, 1)] },
            new() { Kind = EntityKind.Text, Points = [default], Text = "missing layer" },
            new() { Kind = EntityKind.Rectangle, LayerId = layer, Points = [default, new(2,3)] }
        ]);
        var result = _engine.Execute("VALIDATE");
        Assert.False(result.Success);
        Assert.Contains("5 invalid entities", result.Message);
        Assert.Contains("#005 · Missing layer", result.Report);
        Assert.Contains("Invalid", Run("INSPECT #001"));
        Assert.False(_engine.Execute("FIND OVERLAPS").Success);
        Assert.Equal(2, drawing.Entities[^1].Points.Count);
        Assert.False(_engine.CanUndo);
        Assert.Equal(6, drawing.Entities.Count);
    }

    [Fact]
    public void LargeSearchResultsAreBoundedAndDoNotAlterSelection()
    {
        for (var i = 0; i < 22; i++) Run("LINE 0,0 1,1");
        Run("SELECT LAST");
        var id = Assert.Single(_engine.Selection);
        var report = Run("FIND DUPLICATES");
        Assert.Contains("more than 200", report);
        Assert.Equal(200, report.Split(Environment.NewLine).Length);
        Assert.Equal(id, Assert.Single(_engine.Selection));
    }

    [Fact]
    public void RepeatedIdentitiesInvalidateBothObjectsAndErrorsKeepScriptLineNumbers()
    {
        Run("LINE 0,0 3,4");
        Run("LINE 5,0 6,1");
        var entities = _engine.Drawing!.Entities;
        entities[1].Id = entities[0].Id;
        var result = _engine.ExecuteScript("# read only\nVALIDATE");
        Assert.True(result.RolledBack);
        Assert.Equal(2, result.Error!.LineNumber);
        Assert.Contains("2 invalid entities", result.Message);
        Assert.Contains("#002", result.Report);
        Assert.Contains("rolled back", result.Report);
    }

    [Fact]
    public void AtomicCheckFailureDropsStagedObjectsAndPreservesHistory()
    {
        Run("LINE 1,1 2,2");
        Run("UNDO");
        var result = _engine.ExecuteScript("PL Path = 0,0 1,0 1,1\nINSPECT #001\nCHECK CLOSED Path\nSELECT ALL");
        Assert.True(result.RolledBack);
        Assert.Equal(3, result.Error!.LineNumber);
        Assert.Contains("Line 2 · #001 Polyline", result.Report);
        Assert.Contains("CHECK CLOSED Path failed", result.Report);
        Assert.Empty(_engine.Drawing!.Entities);
        Assert.True(_engine.CanRedo);
        Assert.False(_engine.CanUndo);
    }

    [Fact]
    public void ReadOnlyScriptsAndResumedChecksKeepExistingHistory()
    {
        const string prefix = "LINE Short = 0,0 1,0\nLINE Long = 0,1 1.01,1\n";
        var first = _engine.ExecuteScript(prefix + "CHECK EQUAL_LENGTH Short Long", mode: ScriptExecutionMode.LineByLine);
        Assert.Equal(3, first.Error!.LineNumber);
        var retry = _engine.ExecuteScript(prefix + "CHECK EQUAL_LENGTH Short Long TOL 0.02", 3, ScriptExecutionMode.LineByLine);
        Assert.True(retry.Success, retry.Message);
        Assert.Contains("passed", retry.LastOutput);
        Run("UNDO");
        var result = _engine.ExecuteScript("INSPECT #001\nFIND DUPLICATES\nVALIDATE");
        Assert.True(result.Success, result.Message);
        Assert.Contains("0 invalid entities", result.LastOutput);
        Assert.Contains("DUPLICATES", result.Report);
        Assert.True(_engine.CanRedo);
        Run("UNDO");
        Assert.Empty(_engine.Drawing!.Entities);
    }

    [Theory]
    [InlineData("INSPECT")]
    [InlineData("INSPECT #000")]
    [InlineData("INSPECT #99999999999999")]
    [InlineData("INSPECT #-1")]
    [InlineData("INSPECT #1 #2")]
    [InlineData("SELECT #1")]
    [InlineData("CALC CENTER(#1)")]
    [InlineData("CHECK")]
    [InlineData("CHECK EQUAL_LENGTH missing")]
    [InlineData("CHECK CLOSED #1 TOL -1")]
    [InlineData("MEASURE DISTANCE 0,0")]
    [InlineData("MEASURE AREA")]
    [InlineData("FIND")]
    [InlineData("FIND OVERLAPS TOL SQRT(-1)")]
    [InlineData("FIND typo")]
    [InlineData("VALIDATE ALL")]
    public void InvalidQueriesAreOrdinaryFailures(string input)
    {
        var result = _engine.Execute(input);
        Assert.False(result.Success);
        Assert.NotEmpty(result.Message);
        Assert.False(_engine.CanUndo);
        Assert.Empty(_engine.Drawing!.Entities);
    }
}
