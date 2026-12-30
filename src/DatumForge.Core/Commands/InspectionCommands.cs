using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using static DatumForge.Core.Editing.EntityInspection;

namespace DatumForge.Core.Commands;

internal sealed class InspectionCommands(DrawingDocument drawing, IReadOnlySet<Guid> selection, CommandExpressions expressions)
{
    private const int ReportLimit = 200;
    private double? _override;
    private double Tolerance => _override ?? GeometryTolerance.Distance(drawing.Units);
    private static string Number(double n) => double.IsFinite(n) ? CommandExpressions.Format(n)
        : throw new ExpressionError("Measurement is outside the finite range.");
    private static string Point(CadPoint p) => $"({CommandExpressions.PointText(p)})";
    private static string Label(int index) => "#" + (index + 1).ToString("D3", CultureInfo.InvariantCulture);
    private static bool Is(string input, string name) => input.Equals(name, StringComparison.OrdinalIgnoreCase);
    private static CommandResult Result(string summary, string? details = null, bool success = true) =>
        new(success, true, summary) { Report = details ?? summary };

    public CommandResult Run(DrawingCommand command, string[] args)
    {
        if (command is DrawingCommand.Check or DrawingCommand.Find && args.Length >= 3 && Is(args[^2], "TOL"))
        {
            _override = expressions.Evaluate(args[^1]);
            if (_override < 0) throw new ExpressionError("Tolerance must be nonnegative.");
            args = args[..^2];
        }
        return command switch
        {
            DrawingCommand.Inspect => Inspect(args),
            DrawingCommand.Measure => Measure(args),
            DrawingCommand.Check => Check(args),
            DrawingCommand.Find when args.Length == 1 => Find(args[0]),
            DrawingCommand.Find => throw new ExpressionError("Use FIND DUPLICATES, OVERLAPS or OPEN_ENDPOINTS."),
            DrawingCommand.Validate when args.Length == 0 => Validate(),
            _ => throw new ExpressionError("VALIDATE takes no arguments.")
        };
    }

    private DrawingEntity Target(string name)
    {
        if (Is(name, "LAST"))
            return drawing.Entities.LastOrDefault() ?? throw new ExpressionError("The drawing is empty.");
        return expressions.Entity(name);
    }

    private DrawingEntity Valid(string name)
    {
        var entity = Target(name);
        if (Problem(entity) is { } problem) throw new ExpressionError($"{name} · {problem}");
        return entity;
    }

    private CommandResult Inspect(string[] args)
    {
        if (args.Length > 1) throw new ExpressionError("Use INSPECT, INSPECT ALL, INSPECT LAST, INSPECT #001 or INSPECT name.");
        if (args.Length == 1 && !Is(args[0], "ALL"))
        {
            var entity = Target(args[0]);
            return Result(Describe(drawing.Entities.IndexOf(entity), entity));
        }

        var targets = drawing.Entities.Index().Where(pair => args.Length != 0 || selection.Contains(pair.Item.Id)).ToList();
        if (targets.Count == 0 && args.Length == 0) throw new ExpressionError("Select an entity or use INSPECT ALL.");
        var lines = targets.Take(ReportLimit).Select(pair => Describe(pair.Index, pair.Item)).ToList();
        if (targets.Count == 1) return Result(lines[0]);
        var summary = $"{targets.Count} entities" + (targets.Count > ReportLimit ? $" · showing first {ReportLimit}" : "");
        return Result(summary, string.Join(Environment.NewLine, lines.Prepend(summary)));
    }

    private string Describe(int index, DrawingEntity entity)
    {
        var layer = drawing.Layers.Find(l => l.Id == entity.LayerId);
        var text = $"{Label(index)} {entity.Kind} · Layer {layer?.Name ?? "(missing)"}";
        if (layer is { IsVisible: false }) text += " (hidden)";
        if (layer is { IsLocked: true }) text += " (locked)";
        if (entity.View is { } view)
            text += $" · View {view.Name} · {view.DisplayScale} · {Number(view.RotationDegrees)}°" +
                (view.IsVisible ? "" : " (hidden)");
        if (Problem(entity) is { } problem) return $"{text} · Invalid · {problem}";
        if (entity.Attachment != null) text += " · Linked";
        if (entity.Kind == EntityKind.Dimension && DimensionGeometry.TryCreate(entity, out var dimension))
            text += $" · Label {DimensionGeometry.DisplayLabel(dimension, drawing.Units, drawing.DimensionStyle, entity.DimensionLabel, entity.MeasurementScale)}";
        if (entity.Kind == EntityKind.Hatch && entity.Hatch is { } hatch)
        {
            text += $" · {hatch.Pattern} · {hatch.Loops.Length} loops · {(hatch.Associative ? "Associative" : "Detached")}";
            if (hatch.Pattern != HatchPattern.Solid)
                text += $" · Spacing {Number(hatch.Spacing)} · Angle {Number(hatch.Angle)}° · Origin {Point(entity.Points[0])}";
        }
        else if (ObjectSnapper.TryGetCurve(entity, out var arc))
        {
            text += $" · Center {Point(arc.Center)} · Radius {Number(arc.Radius)}";
            if (entity.Kind == EntityKind.Arc)
                text += $" · Start {Point(entity.Points[0])} · End {Point(entity.Points[^1])} · Sweep {Number(arc.SweepAngle * 180 / Math.PI)}°";
        }
        else if (CadEllipse.TryCreate(entity, out var ellipse))
        {
            text += $" · Center {Point(ellipse.Center)} · Radii {Number(ellipse.RadiusX)}, {Number(ellipse.RadiusY)} · Angle {Number(ellipse.Angle * 180 / Math.PI)}°";
            if (ellipse.IsArc)
                text += $" · Start {Point(ellipse.Start)} · End {Point(ellipse.End)} · Sweep {Number(ellipse.SweepAngle * 180 / Math.PI)}°";
        }
        else if (AngularDimension.TryGetArc(entity, out var angle))
        {
            text += $" · Angular · Vertex {Point(angle.Center)} · Angle {Number(angle.SweepAngle * 180 / Math.PI)}° · Arc radius {Number(angle.Radius)}";
        }
        else if (entity.Kind == EntityKind.Dimension && entity.DimensionKind != DimensionKind.Linear)
        {
            text += $" · {DimensionGeometry.Mode(entity)} · Center {Point(entity.Points[0])} · Label {Point(entity.Points[1])}";
        }
        else if (entity.Kind == EntityKind.Leader)
            text += $" · Tip {Point(entity.Points[0])} · Landing {Point(entity.Points[1])} · {LeaderGeometry.Label(entity, drawing.Units, drawing.DimensionStyle)}";
        else if (entity.Kind == EntityKind.Text)
        {
            text += $" · {Point(TextGeometry.Anchor(entity))} · \"{entity.Text}\" · Height {Number(TextGeometry.Height(entity))} · Rotation {Number(entity.TextRotationDegrees)}°";
            if (entity.TextPlacement is { } placement) text += $" · {placement.Vertical} {placement.Horizontal}";
        }
        else
        {
            var path = Path(entity);
            if (entity.Kind == EntityKind.Dimension)
                text += $" · {DimensionGeometry.Mode(entity.DimensionAxisDegrees)} · Offset {Number(entity.DimensionOffset)}";
            if (entity.Kind == EntityKind.Bezier)
                text += $" · {(path.Count - 1) / 3} cubic spans · {(Closed(entity) ? "closed" : "open")}";
            if (entity.Kind == EntityKind.Spline)
                text += $" · {EntityProperties.VertexCount(entity)} fit points · {(Closed(entity) ? "closed" : "open")}";
            if (entity.Kind is EntityKind.Polyline or EntityKind.Rectangle)
                text += $" · {path.Count - 1} edges · {(Closed(entity) ? "closed" : "open")}";
            text += " · " + string.Join(" → ", path.Take(32).Select(Point)) + (path.Count > 32 ? " …" : "");
        }
        if (Length(entity) is { } length) text += $" · Length {Number(length)}";
        if (Area(entity) is { } area) text += $" · Area {Number(area)}";
        if (entity.View is { NotToScale: false, Scale: not 1 } calibrated && entity.Kind != EntityKind.Dimension)
        {
            if (Length(entity) is { } drawn) text += $" · True length {Number(drawn / calibrated.Scale)}";
            if (Area(entity) is { } surface) text += $" · True area {Number(surface / calibrated.Scale / calibrated.Scale)}";
            if (ObjectSnapper.TryGetCurve(entity, out var curve)) text += $" · True diameter {Number(2 * curve.Radius / calibrated.Scale)}";
        }
        return $"{text} · {drawing.Units} · ID {entity.Id}";
    }

    private CommandResult Measure(string[] args)
    {
        if (args.Length is 3 or 4 && Is(args[0], "ANGLE") || args.Length == 3 && Is(args[0], "DISTANCE"))
            return Result(Number(expressions.MeasurePoints(args[0], args.Skip(1))));
        if (args.Length == 2)
        {
            var entity = Valid(args[1]);
            var value = args[0].ToUpperInvariant() switch
            {
                "LENGTH" => Length(entity),
                "AREA" => Area(entity),
                "RADIUS" when ObjectSnapper.TryGetCurve(entity, out var curve) => curve.Radius,
                "DIAMETER" when ObjectSnapper.TryGetCurve(entity, out var circle) => 2 * circle.Radius,
                "RADIUS" when entity.Kind == EntityKind.Dimension && entity.DimensionKind != DimensionKind.Linear => entity.Radius,
                "DIAMETER" when entity.Kind == EntityKind.Dimension && entity.DimensionKind is DimensionKind.Radius or DimensionKind.Diameter => 2 * entity.Radius,
                "ANGLE" when AngularDimension.TryGetArc(entity, out var angle) => angle.SweepAngle * 180 / Math.PI,
                _ => null
            };
            if (value is { } n && double.IsFinite(n)) return Result(Number(n));
            throw new ExpressionError($"Cannot measure {args[0]} on this {entity.Kind}.");
        }
        throw new ExpressionError("Use MEASURE DISTANCE A B, ANGLE A [O] B, ANGLE dimension, LENGTH object, AREA object, RADIUS object or DIAMETER object.");
    }

    private CommandResult Check(string[] args)
    {
        if (args.Length == 1 && Is(args[0], "NO_DUPLICATES")) return Find("DUPLICATES", assertNone: true);
        if (args.Length < 2) throw new ExpressionError("Use CHECK CLOSED, EQUAL_LENGTH, ANGLES, ON_CIRCLE or NO_DUPLICATES.");
        var entity = Valid(args[1]);
        var label = $"CHECK {args[0].ToUpperInvariant()} {args[1]}";
        switch (args[0].ToUpperInvariant())
        {
            case "CLOSED" when args.Length == 2:
                if (!Closed(entity, _override)) return Failed("Path is open or has fewer than three edges.");
                break;
            case "EQUAL_LENGTH":
                if (args.Length > 2)
                {
                    return Compare(args.Skip(1).Select(MeasureObject), null, "object");
                }
                if (entity.Kind is not (EntityKind.Rectangle or EntityKind.Polyline))
                    throw new ExpressionError("Supply a path with multiple edges or two or more objects.");
                var path = Path(entity);
                return Compare(path.Zip(path.Skip(1), MeasureEdge), null, "edge");
            case "ANGLES" when args.Length == 3:
                if (entity.Kind is not (EntityKind.Rectangle or EntityKind.Polyline) || !Closed(entity, _override))
                    return Failed("Use a closed polygon.");
                var angle = expressions.Evaluate(args[2]);
                if (angle <= 0 || angle >= 360) return Failed("Specify an interior angle between 0 and 360 degrees.");
                return Compare(InteriorAngles(Path(entity)).Select(value => (value, 0d)), angle, "vertex",
                    _override ?? GeometryTolerance.AngleDegrees);
            case "ON_CIRCLE" when args.Length == 3:
                var circle = Valid(args[2]);
                if (circle.Kind != EntityKind.Circle || entity.Kind is not (EntityKind.Line or EntityKind.Polyline or EntityKind.Rectangle))
                    throw new ExpressionError("Use CHECK ON_CIRCLE path circle.");
                return Compare(Path(entity).Select(p => MeasureEdge(circle.Points[0], p)), circle.Radius, "vertex");
            default:
                throw new ExpressionError("Use CHECK CLOSED path, EQUAL_LENGTH path, ANGLES path degrees, ON_CIRCLE path circle or NO_DUPLICATES.");
        }
        return Result($"{label} passed");

        CommandResult Failed(string reason) => Result($"{label} failed · {reason}", success: false);

        (double, double) MeasureEdge(CadPoint a, CadPoint b) =>
            (Distance(a, b), _override.HasValue ? 0 : GeometryTolerance.LengthNoise(a, b));

        (double, double) MeasureObject(string name)
        {
            var source = Valid(name);
            if (source.Kind is EntityKind.Line or EntityKind.Centerline)
                return MeasureEdge(source.Points[0], source.Points[1]);
            return (Length(source) ?? throw new ExpressionError($"Cannot measure length of {name}."), 0);
        }

        CommandResult Compare(IEnumerable<(double Value, double Noise)> values, double? expected, string item,
            double? limit = null)
        {
            var count = 0;
            var min = double.PositiveInfinity;
            var max = double.NegativeInfinity;
            var lower = double.NegativeInfinity;
            var upper = double.PositiveInfinity;
            var tolerance = limit ?? Tolerance;
            foreach (var (value, noise) in values)
            {
                count++;
                if (!double.IsFinite(value)) return Failed($"Invalid measurement at {item} {count}.");
                min = Math.Min(min, value);
                max = Math.Max(max, value);
                lower = Math.Max(lower, value - noise);
                upper = Math.Min(upper, value + noise);
                if (expected is { } target && Math.Abs(value - target) > tolerance + noise)
                    return Failed($"{item} {count} measured {Number(value)}, expected {Number(target)}.");
                if (expected is null && lower - upper > tolerance)
                    return Failed($"{item} {count} · lengths range from {Number(min)} to {Number(max)}.");
            }
            return count < 2 ? Failed("Insufficient or degenerate geometry.") : Result($"{label} passed");
        }
    }

    private CommandResult Find(string kind, bool assertNone = false)
    {
        foreach (var (index, entity) in drawing.Entities.Index())
            if (Problem(entity) is { } problem) throw new ExpressionError($"{Label(index)} · {problem}. Run VALIDATE.");
        var search = new GeometrySearch(drawing, Tolerance, _override);
        var category = kind.ToUpperInvariant();
        IEnumerable<string> matches = category switch
        {
            "DUPLICATES" or "OVERLAPS" => search.Pairs(category == "DUPLICATES")
                .Select(pair => $"{Label(pair.First)} and {Label(pair.Second)}"),
            "OPEN_ENDPOINTS" => search.OpenEndpoints().Select(hit => $"{Label(hit.Index)} {Point(hit.Point)}"),
            _ => throw new ExpressionError("Use FIND DUPLICATES, OVERLAPS or OPEN_ENDPOINTS.")
        };
        var hits = matches.Take(ReportLimit + 1).ToList();
        var summary = assertNone ? $"CHECK NO_DUPLICATES {(hits.Count == 0 ? "passed" : "failed")}"
            : $"{category} · {(hits.Count > ReportLimit ? $"more than {ReportLimit}" : hits.Count.ToString(CultureInfo.InvariantCulture))} found";
        if (hits.Count > 0) summary += $" · {hits[0]}";
        return Result(summary, string.Join(Environment.NewLine, hits.Skip(1).Take(ReportLimit - 1).Prepend(summary)),
            !assertNone || hits.Count == 0);
    }

    private CommandResult Validate()
    {
        var layers = drawing.Layers.Select(layer => layer.Id).ToHashSet();
        var repeated = drawing.Entities.GroupBy(e => e.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var issues = new List<string>();
        var invalid = 0;
        foreach (var (index, entity) in drawing.Entities.Index())
        {
            var reason = entity.Id == Guid.Empty || repeated.Contains(entity.Id) ? "Empty or repeated entity ID"
                : !layers.Contains(entity.LayerId) ? "Missing layer" : Problem(entity);
            if (reason is null) continue;
            invalid++;
            if (issues.Count < ReportLimit) issues.Add($"{Label(index)} · {reason}");
        }
        var summary = $"{drawing.Entities.Count} entities · {drawing.Layers.Count} layers · {invalid} invalid entities";
        if (invalid > 0) summary += $" · {issues[0]}";
        return Result(summary, string.Join(Environment.NewLine, issues.Skip(1).Prepend(summary)), invalid == 0);
    }
}
