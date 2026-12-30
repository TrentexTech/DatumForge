using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private CommandResult ExecuteLine(DrawingCommand command, string arguments, CommandExpressions expressions)
    {
        if (command is DrawingCommand.Let or DrawingCommand.Point)
            return new(true, true, expressions.Assign(arguments, command == DrawingCommand.Point));
        if (command == DrawingCommand.Calc) return new(true, true, expressions.Calculate(arguments));
        if (command == DrawingCommand.Vars)
            return arguments.Length == 0 ? new(true, true, expressions.Describe()) : CommandResult.Failure("VARS takes no arguments.");
        string? entityName = null;
        if (command is DrawingCommand.Line or DrawingCommand.Centerline or DrawingCommand.CenterMark or DrawingCommand.Circle or DrawingCommand.Ellipse or DrawingCommand.EllipticalArc or DrawingCommand.Arc or DrawingCommand.Rectangle
            or DrawingCommand.Polyline or DrawingCommand.Spline or DrawingCommand.Bezier or DrawingCommand.Polygon or DrawingCommand.Text or DrawingCommand.Leader or DrawingCommand.Offset or DrawingCommand.Join ||
            DrawingCommands.IsCornerTool(command) ||
            DrawingCommands.IsDimension(command))
        {
            var split = arguments.IndexOf('=');
            if (split >= 0 && !arguments[..split].Trim().Any(char.IsWhiteSpace))
            {
                entityName = arguments[..split].Trim();
                expressions.CheckEntityName(entityName);
                arguments = arguments[(split + 1)..].Trim();
                if (arguments.Length == 0) return CommandResult.Failure("Supply geometry after '='.");
            }
        }
        if (!CommandArguments.TryRead(command, arguments, out var args, out var error))
            return CommandResult.Failure(error);
        if (command is DrawingCommand.Grid or DrawingCommand.Snap or DrawingCommand.Osnap
            or DrawingCommand.Ortho or DrawingCommand.Polar)
            return SetAid(command, args);
        if (Drawing is null) return CommandResult.Failure("Open a drawing first.");
        if (DrawingCommands.IsInspection(command))
            return new InspectionCommands(Drawing, Selection, expressions).Run(command, args);
        if (command == DrawingCommand.Select) return SelectEntities(args, expressions);
        if (command == DrawingCommand.Draft) return Draft(args);
        if (command == DrawingCommand.Hatch) return Draft(["HATCH", .. args]);
        if (command == DrawingCommand.Stretch) return StretchArguments(args, expressions);
        if (DrawingCommands.IsPathConversion(command))
        {
            var ids = args.Select(name => expressions.Entity(name).Id).ToHashSet();
            if (ids.Count != args.Length) return CommandResult.Failure("Specify each object only once.");
            return ConvertPaths(command, ids, expressions, entityName);
        }
        if (command == DrawingCommand.Layer) return LayerCommand(args, expressions);
        if (command == DrawingCommand.Set)
        {
            if (args.Length < 2 || args.Length > 2 && (Is(args[0], "TEXT") || Is(args[0], "LAYER")))
                return CommandResult.Failure(PropertyUsage);
            return ChangeProperty(args[0], string.Join(' ', args.Skip(1)), expressions, true, out _);
        }
        if (!DrawingCommands.IsTool(command))
            return CommandResult.Failure($"{command} takes no arguments.");

        // Keep partially entered interactive points intact on a bad line. Each form checks
        // its full argument count before the last input can commit to the shared journal.
        var operation = new DrawingCommandEngine(Drawing, Journal)
        {
            ArcOrder = ArcOrder,
            Expressions = expressions,
            MeasureTextInEms = MeasureTextInEms,
            LineHeightInEms = LineHeightInEms
        };
        if (DrawingCommands.IsCornerTool(command) && args.Length is 3 or 4)
        {
            var targets = args[..^2].Select(name => expressions.Entity(name).Id).ToArray();
            if (targets.Length == 2 && targets[0] == targets[1]) return CommandResult.Failure(CornerTargetsPrompt);
            operation.SetSelection(targets);
            if (command == DrawingCommand.Chamfer && targets.Length == 2) operation._firstChamferLine = targets[0];
            args = args[^2..];
        }
        else if (DrawingCommands.IsModify(command) || command == DrawingCommand.Leader && args.Length == 1 ||
            (DrawingCommands.IsRadialDimension(command) || command == DrawingCommand.DimAngular) && args.Length == 1)
        {
            operation.SetSelection(Selection);
            if (command == DrawingCommand.Chamfer) operation._firstChamferLine = _firstChamferLine;
        }
        var activation = operation.Activate(command);
        if (!activation.Success) return activation;
        var namedPath = command == DrawingCommand.Chamfer && entityName is not null ? operation.SelectedPath : null;
        var result = operation.RunArguments(args);
        if (result.Success && entityName is not null && (result.CreatedEntity ?? namedPath) is { } entity)
            expressions.Bind(entityName, entity);
        if (result.Success) ReturnToSelect();
        return result;
    }

    private CommandResult RunArguments(string[] args)
    {
        if (Tool == DrawingCommand.Array) return ArrayArguments(args);
        if (Tool == DrawingCommand.Split) return SplitArguments(args);
        if (Tool == DrawingCommand.Trim) return TrimArguments(args);
        if (Tool == DrawingCommand.Extend) return ExtendArguments(args);
        if (Tool == DrawingCommand.Offset) return OffsetArguments(args);
        if (Tool == DrawingCommand.Fillet) return FilletArguments(args);
        if (Tool == DrawingCommand.Chamfer) return ChamferArguments(args);
        if (DrawingCommands.IsRadialDimension(Tool)) return RadialDimensionArguments(args);
        if (DrawingCommands.IsAngularDimension(Tool)) return AngularDimensionArguments(args);
        if (DrawingCommands.IsDimension(Tool)) return DimensionArguments(args);
        if (Tool == DrawingCommand.Leader)
        {
            if (args.Length == 1 && _holes.Length > 0) return SubmitInput(args[0], default);
            if (args.Length != 3) return CommandResult.Failure("Use LEADER tip landing \"note\" or select equal circles and enter LEADER landing.");
            var start = SubmitInput(args[0], default);
            if (!start.Success) return start;
            var elbow = SubmitInput(args[1], default);
            return elbow.Success ? SubmitInput(args[2], default) : elbow;
        }
        if (Tool == DrawingCommand.Text) return TextCommand(args);
        if (Tool == DrawingCommand.Arc) return ArcCommand(args);
        if (Tool is DrawingCommand.Ellipse or DrawingCommand.EllipticalArc) return EllipseArguments(args);
        if (Tool == DrawingCommand.Polygon) return PolygonArguments(args);
        if (Tool == DrawingCommand.Bezier)
        {
            if (args.Length != 4) return CommandResult.Failure("Use BEZIER start firstHandle secondHandle end.");
            for (var i = 0; i < 3; i++)
            {
                var result = SubmitInput(args[i], default);
                if (!result.Success) return result;
            }
            return SubmitInput(args[3], default);
        }
        if (CollectingVertices) return VertexPathCommand(args);
        if (Tool == DrawingCommand.Circle)
        {
            if (args.Length == 2 && Wrapped(args[0], "CENTER", out var center) && Wrapped(args[1], "THROUGH", out var through))
            {
                args = [CommandExpressions.PointText(Expressions.RequirePoint(center)),
                    CommandExpressions.PointText(Expressions.RequirePoint(through))];
            }
            if (args.Length == 3 && (Is(args[1], "radius") || Is(args[1], "r")))
            {
                args = [args[0], CommandExpressions.Format(Expressions.Evaluate(args[2]))];
            }
            else if (args.Length == 2 && Expressions.HasRadiusPrefix(args[1]))
            {
                args[1] = CommandExpressions.Format(Expressions.Evaluate(args[1][1..]));
            }
        }

        if (args.Length == 1 && Tool is DrawingCommand.Move or DrawingCommand.Copy)
            args = ["0,0", args[0]];
        if (args.Length == 1 && Tool is DrawingCommand.Scale or DrawingCommand.Rotate)
            return TransformAboutCenter(args[0]);

        if (args.Length != 2)
            return CommandResult.Failure(Tool switch
            {
                DrawingCommand.Circle => "Use CIRCLE center radius or CIRCLE center point.",
                DrawingCommand.Rectangle => "Use RECT corner opposite or RECT corner widthxheight.",
                DrawingCommand.Scale => "Use SCALE factor or SCALE reference target.",
                DrawingCommand.Rotate => "Use ROTATE degrees or ROTATE reference target.",
                _ => $"Use {Tool.ToString().ToUpperInvariant()} start end."
            });

        var first = SubmitInput(args[0], default);
        if (!first.Success) return first;
        return SubmitInput(args[1], default);
    }

    private string PolarArgument(string length, string degrees) =>
        $"{CommandExpressions.Format(Expressions.Evaluate(length))}<{CommandExpressions.Format(Expressions.Evaluate(degrees.TrimEnd('°')))}";

    private static bool Wrapped(string input, string keyword, out string value)
    {
        value = "";
        if (!input.StartsWith(keyword + "(", StringComparison.OrdinalIgnoreCase) || !input.EndsWith(')')) return false;
        value = input[(keyword.Length + 1)..^1];
        return true;
    }

    private CommandResult TransformAboutCenter(string input)
    {
        if (Pivot is not { } center) return CommandResult.Failure("Select editable geometry first.");
        var reference = new CadPoint(center.X + 1, center.Y);
        if (Tool == DrawingCommand.Rotate)
        {
            var degrees = Expressions.Evaluate(input.TrimEnd('°'));
            var start = ProcessPoint(reference);
            return start.Success ? SubmitInput(CommandExpressions.Format(degrees), default) : start;
        }
        var factor = Expressions.Evaluate(input);
        if (factor <= 0)
            return CommandResult.Failure("Use SCALE with a positive factor.");
        return Transform(EntityTransformKind.Scale, Selection, reference, new(center.X + factor, center.Y), value: factor);
    }

    private CommandResult VertexPathCommand(string[] args)
    {
        var close = Is(args[^1], "close");
        var count = args.Length - (close ? 1 : 0);
        if (Tool == DrawingCommand.Spline && count < 3)
            return CommandResult.Failure("Use SPLINE p1 p2 p3 ... [CLOSE].");
        if (count < (close ? 3 : 2))
            return CommandResult.Failure("Use POLYLINE p1 p2 ... [CLOSE] with at least three vertices for CLOSE.");
        for (var i = 0; i < count; i++)
        {
            if (string.IsNullOrWhiteSpace(args[i])) return CommandResult.Failure("Enter a nonempty vertex.");
            var result = SubmitInput(args[i], default);
            if (!result.Success) return CommandResult.Failure($"Vertex {i + 1}: {result.Message}");
        }
        return close ? FinishClosedPath() : SubmitInput("", default);
    }

    private CommandResult ArcCommand(string[] args)
    {
        if (Is(args[0], "center")) return CenterArc(args);
        if (args.Length == 6 && Is(args[0], "start"))
        {
            if (Is(args[2], "mid") && Is(args[4], "end")) ArcOrder = ArcPointOrder.StartMidEnd;
            else if (Is(args[2], "end") && Is(args[4], "mid")) ArcOrder = ArcPointOrder.StartEndMid;
            else return CommandResult.Failure("Use ARC START point MID point END point.");
            args = [args[1], args[3], args[5]];
        }
        if (args.Length != 3) return CommandResult.Failure($"Enter three points in this order: {ArcPrompt}.");
        var first = SubmitInput(args[0], default);
        if (!first.Success) return first;
        var second = SubmitInput(args[1], default);
        return second.Success ? SubmitInput(args[2], default) : second;
    }

    private CommandResult CenterArc(string[] args)
    {
        if (args.Length is not (6 or 7) || !Is(args[2], "start") || !Is(args[4], "end")
            || args.Length == 7 && !Is(args[6], "cw") && !Is(args[6], "ccw"))
            return CommandResult.Failure("Use ARC CENTER point START point END point [CW|CCW].");
        if (!CoordinateParser.TryResolve(Expressions.ResolveInput(args[1]), null, out var center, out var error)
            || !CoordinateParser.TryResolve(Expressions.ResolveInput(args[3]), center, out var start, out error)
            || !CoordinateParser.TryResolve(Expressions.ResolveInput(args[5]), start, out var end, out error))
            return CommandResult.Failure(error);

        var radius = EntityGeometry.Distance(center, start);
        var other = EntityGeometry.Distance(center, end);
        if (!double.IsFinite(radius) || !double.IsFinite(other) || radius <= 0 || Math.Abs(radius - other) > radius * 1e-8)
            return CommandResult.Failure("Arc endpoints must lie at the same positive radius from the center.");
        var angle = Math.Atan2(start.Y - center.Y, start.X - center.X);
        var sweep = ArcGeometry.NormalizePositive(Math.Atan2(end.Y - center.Y, end.X - center.X) - angle);
        if (args.Length == 7 ? Is(args[6], "cw") : sweep > Math.PI) sweep -= Math.Tau;
        var mid = new CadArc(center, radius, angle, sweep).PointAt(0.5);
        if (!ArcGeometry.TryCreate(start, mid, end, out var arc))
            return CommandResult.Failure("Choose distinct arc endpoints.");
        return AddEntity(EntityKind.Arc, [start, mid, end], arc.Radius);
    }

    private CommandResult TextCommand(string[] args)
    {
        const string usage = "Use TEXT point \"content\" [HEIGHT size] [ROTATION degrees] [ALIGN left|center|right] [VALIGN bottom|middle|top].";
        if (args.Length < 2 || args.Length % 2 != 0 || string.IsNullOrWhiteSpace(args[1]))
            return CommandResult.Failure(usage);
        if (!CoordinateParser.TryResolve(Expressions.ResolveInput(args[0]), null, out var point, out var error))
            return CommandResult.Failure(error);
        var height = TextGeometry.DefaultHeight;
        var rotation = 0d;
        var horizontal = TextJustification.Left;
        var vertical = TextVerticalAlignment.Bottom;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 2; i < args.Length; i += 2)
        {
            var value = args[i + 1];
            if (!used.Add(args[i])) return CommandResult.Failure(usage);
            switch (args[i].ToUpperInvariant())
            {
                case "HEIGHT":
                    height = Expressions.Evaluate(value);
                    if (height <= 0) return CommandResult.Failure("Enter a positive text height.");
                    break;
                case "ROTATION":
                    rotation = Expressions.Evaluate(value);
                    break;
                case "ALIGN":
                    if (!TryAlignment(value, out horizontal)) return CommandResult.Failure(usage);
                    break;
                case "VALIGN":
                    if (!TryAlignment(value, out vertical)) return CommandResult.Failure(usage);
                    break;
                default:
                    return CommandResult.Failure(usage);
            }
        }
        return CreateText(point, args[1], height, TextGeometry.NormalizeDegrees(rotation), horizontal, vertical) is { } entity
            ? AddEntity(entity) : CommandResult.Failure("Text bounds out of range.");
    }

    private static bool TryAlignment<T>(string value, out T result) where T : struct, Enum =>
        Enum.TryParse(value, true, out result) && Is(Enum.GetName(result) ?? "", value);

    private static bool Is(string value, string expected) => value.Equals(expected, StringComparison.OrdinalIgnoreCase);
}
