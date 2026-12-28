using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

internal sealed partial class CommandExpressions
{
    private readonly Dictionary<string, CadPoint> _points = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (Guid Id, EntityKind Kind)> _entities = new(StringComparer.OrdinalIgnoreCase);

    public static string PointText(CadPoint point) => $"{Format(point.X)},{Format(point.Y)}";

    private static void CheckName(string name)
    {
        if (name.Length == 0 || !IsInitial(name[0]) || !name.All(IsIdentifier))
            throw new ExpressionError("Start a name with a letter or underscore, then use letters, digits or underscores.");
        if (Constant(name) is not null || name.ToUpperInvariant() is "XAXIS" or "YAXIS")
            throw new ExpressionError($"Cannot redefine constant '{name}'.");
    }

    public bool IsPoint(string name) => _points.ContainsKey(name.Trim());
    public bool IsEntity(string name) => name.StartsWith('#') || _entities.ContainsKey(name);

    public CadPoint RequirePoint(string input) => Parse($"({input})") is CadPoint p
        ? p : throw new ExpressionError("Expected a point such as (0,0) or MIDPOINT(A,B).");

    public double MeasurePoints(string function, IEnumerable<string> inputs) =>
        NumberValue(GeometryFunction(function.ToUpperInvariant(), inputs.Select(input => (object)RequirePoint(input)).ToList()));

    public void CheckEntityName(string name)
    {
        CheckName(name);
        if (name.ToUpperInvariant() is "ALL" or "LAST" or "NONE" ||
            _points.ContainsKey(name) || _values.ContainsKey(name) || _entities.ContainsKey(name))
            throw new ExpressionError($"Name '{name}' is reserved or already in use.");
    }

    public void Bind(string name, DrawingEntity entity) => _entities.Add(name, (entity.Id, entity.Kind));

    public DrawingEntity Entity(string name)
    {
        if (name.StartsWith('#'))
        {
            if (drawing is null || !int.TryParse(name.AsSpan(1), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var index) || index < 1 || index > drawing.Entities.Count)
                throw new ExpressionError($"Unknown entity '{name}'. Use a drawing number starting at #001.");
            return drawing.Entities[index - 1];
        }
        if (!_entities.TryGetValue(name, out var reference))
            throw new ExpressionError($"Unknown entity '{name}'.");
        return drawing?.Entities.Find(e => e.Id == reference.Id)
            ?? throw new ExpressionError($"Entity '{name}' is no longer in this drawing.");
    }

    private object Lookup(string name)
    {
        if (Constant(name) is { } constant) return constant;
        if (_values.TryGetValue(name, out var number)) return number;
        if (_points.TryGetValue(name, out var point)) return point;
        if (name.Equals("XAXIS", StringComparison.OrdinalIgnoreCase)) return new ConstructionLine(default, new(1, 0));
        if (name.Equals("YAXIS", StringComparison.OrdinalIgnoreCase)) return new ConstructionLine(default, new(0, 1));
        if (!name.StartsWith('#') && !_entities.ContainsKey(name)) throw new ExpressionError($"Unknown variable or geometry '{name}'.");

        // Journal replay can replace instances, so look up the current geometry by ID.
        var entity = Entity(name);
        if (ObjectSnapper.TryGetCurve(entity, out var curve)) return curve;
        if (CadEllipse.TryCreate(entity, out var ellipse)) return ellipse;
        if (entity.Kind == EntityKind.Line && entity.Points.Count == 2)
            return new ConstructionLine(entity.Points[0], entity.Points[1], true);
        if (entity.Points.Count == 0) throw new ExpressionError($"Entity '{name}' has no geometry.");
        return entity;
    }

    private static object GeometryFunction(string name, List<object> args)
    {
        object value = (name, args) switch
        {
            ("X", [CadPoint p]) => p.X,
            ("Y", [CadPoint p]) => p.Y,
            ("DISTANCE", [CadPoint a, CadPoint b]) => Distance(a, b),
            ("ANGLE", [CadPoint a, CadPoint b]) => Heading(a, b),
            ("ANGLE", [CadPoint a, CadPoint vertex, CadPoint b]) =>
                Math.Abs(Math.IEEERemainder(Heading(vertex, b) - Heading(vertex, a), 360)),
            ("MIDPOINT", [CadPoint a, CadPoint b]) => Midpoint(a, b),
            ("MIDPOINT", [DrawingEntity { Kind: EntityKind.Bezier, Points.Count: 4 } bezier]) =>
                BezierGeometry.Spans(bezier.Points).Single().PointAt(.5),
            ("MIDPOINT", [ConstructionLine line]) => Midpoint(line.Start, line.End),
            ("MIDPOINT", [CadArc arc]) when Math.Abs(arc.SweepAngle) < Math.Tau => arc.PointAt(.5),
            ("ROTATE", [CadPoint p, CadPoint center, double angle]) => Rotate(p, center, angle),
            ("OFFSET", [CadPoint p, double dx, double dy]) => new CadPoint(p.X + dx, p.Y + dy),
            ("LINE", [CadPoint a, CadPoint b]) => Line(a, b),
            ("CIRCLE", [CadPoint center, CadPoint through]) => Circle(center, Distance(center, through)),
            ("CIRCLE", [CadPoint center, double radius]) => Circle(center, radius),
            ("CENTER", [CadArc arc]) => arc.Center,
            ("CENTER", [CadEllipse ellipse]) => ellipse.Center,
            ("START", [CadEllipse { IsArc: true } oval]) => oval.Start,
            ("END", [CadEllipse { IsArc: true } oval]) => oval.End,
            ("MIDPOINT", [CadEllipse { IsArc: true } oval]) => oval.Midpoint,
            ("RADIUS", [CadArc arc]) => arc.Radius,
            ("START", [ConstructionLine line]) => line.Start,
            ("END", [ConstructionLine line]) => line.End,
            ("START", [CadArc arc]) when Math.Abs(arc.SweepAngle) < Math.Tau => arc.Start,
            ("END", [CadArc arc]) when Math.Abs(arc.SweepAngle) < Math.Tau => arc.End,
            ("START" or "END", [DrawingEntity { Kind: EntityKind.Text } label]) => TextGeometry.Anchor(label),
            ("START", [DrawingEntity entity]) => entity.Points[0],
            ("END", [DrawingEntity entity]) => entity.Points[^1],
            ("PROJECTION", [CadPoint p, ConstructionLine line]) => Project(p, line),
            ("PARALLEL" or "PERPENDICULAR", [CadPoint p, ConstructionLine line]) =>
                Line(p, Along(p, line, 1, name == "PERPENDICULAR")),
            ("PARALLEL" or "PERPENDICULAR", [CadPoint p, ConstructionLine line, double distance]) =>
                Along(p, line, distance, name == "PERPENDICULAR"),
            ("INTERSECTION", [var first, var second, ..]) =>
                Choose(Intersections(first, second), args, "intersection"),
            ("TANGENT", [CadPoint p, CadArc curve, ..]) =>
                Choose(DirectionalSnaps.OnCurve(curve, p, ObjectSnapMode.Tangent).Select(hit => hit.Point), args, "tangent"),
            ("TANGENT", [CadPoint p, DrawingEntity { Kind: EntityKind.Spline or EntityKind.Bezier } path, ..]) =>
                Choose(CubicPath.Spans(path).SelectMany(span => span.ContactPoints(p, tangent: true)).Distinct(), args, "tangent"),
            ("TANGENT", [CadPoint p, CadEllipse ellipse, ..]) =>
                Choose(ellipse.Tangencies(p), args, "tangent"),
            _ => throw new ExpressionError($"Unknown function or invalid arguments for '{name}'.")
        };
        if (value is double scalar && !double.IsFinite(scalar) ||
            value is CadPoint point && (!double.IsFinite(point.X) || !double.IsFinite(point.Y)))
            throw new ExpressionError($"{name} produced a result outside the drawing range.");
        return value;
    }

    private static double Distance(CadPoint a, CadPoint b) => double.Hypot(b.X - a.X, b.Y - a.Y);
    private static CadPoint Midpoint(CadPoint a, CadPoint b) => new(a.X / 2 + b.X / 2, a.Y / 2 + b.Y / 2);

    private static double Heading(CadPoint a, CadPoint b)
    {
        if (a == b) throw new ExpressionError("ANGLE needs distinct points on each ray.");
        return double.Atan2Pi(b.Y - a.Y, b.X - a.X) * 180;
    }

    private static CadPoint Rotate(CadPoint p, CadPoint center, double angle)
    {
        var (sin, cos) = double.SinCosPi((angle % 360) / 180);
        var x = p.X - center.X;
        var y = p.Y - center.Y;
        return new(center.X + x * cos - y * sin, center.Y + x * sin + y * cos);
    }

    private static CadArc Circle(CadPoint center, double radius) => radius > 0 && double.IsFinite(radius)
        ? new(center, radius, 0, Math.Tau) : throw new ExpressionError("A circle needs a positive finite radius.");

    private static ConstructionLine Line(CadPoint start, CadPoint end)
    {
        var line = new ConstructionLine(start, end);
        _ = Direction(line);
        return line;
    }

    private static CadPoint Direction(ConstructionLine line) =>
        line.Direction() ?? throw new ExpressionError("A line needs two distinct points within range.");

    private static CadPoint Along(CadPoint p, ConstructionLine line, double distance, bool normal)
    {
        var direction = Direction(line);
        if (normal) direction = new(-direction.Y, direction.X);
        return new(p.X + distance * direction.X, p.Y + distance * direction.Y);
    }

    private static CadPoint Project(CadPoint p, ConstructionLine line)
    {
        var u = Direction(line);
        var along = (p.X - line.Start.X) * u.X + (p.Y - line.Start.Y) * u.Y;
        return new(line.Start.X + along * u.X, line.Start.Y + along * u.Y);
    }

    private static IEnumerable<CadPoint> Intersections(object first, object second) => (first, second) switch
    {
        (DrawingEntity { Kind: EntityKind.Spline or EntityKind.Bezier } path, _) => CubicPath.Spans(path)
            .SelectMany(span => second switch
            {
                ConstructionLine line => span.Intersections(line.Start, line.End, line.Bounded),
                CadArc arc => span.Intersections(arc),
                CadEllipse ellipse => span.Intersections(ellipse),
                DrawingEntity { Kind: EntityKind.Spline or EntityKind.Bezier } other =>
                    CubicPath.Spans(other).SelectMany(span.Intersections),
                _ => throw new ExpressionError("Intersect this curve with a line, circle, ellipse, arc, spline or Bézier curve.")
            }).Distinct(),
        (_, DrawingEntity { Kind: EntityKind.Spline or EntityKind.Bezier }) => Intersections(second, first),
        (ConstructionLine a, ConstructionLine b) => a.TryIntersect(b, out var point) ? [point] : [],
        (CadArc a, CadArc b) => CircularIntersections.Between(a, b),
        (CadEllipse a, CadEllipse b) => EllipseIntersections.Between(a, b),
        (CadArc a, CadEllipse b) => EllipseIntersections.Between(b, a),
        (CadEllipse a, CadArc b) => EllipseIntersections.Between(a, b),
        (CadArc arc, ConstructionLine line) => CircularIntersections.WithSegment(arc, line.Start, line.End, line.Bounded),
        (ConstructionLine line, CadArc arc) => CircularIntersections.WithSegment(arc, line.Start, line.End, line.Bounded),
        (CadEllipse ellipse, ConstructionLine line) => ellipse.Intersections(line.Start, line.End, line.Bounded),
        (ConstructionLine line, CadEllipse ellipse) => ellipse.Intersections(line.Start, line.End, line.Bounded),
        _ => throw new ExpressionError("INTERSECTION needs two lines, circles, ellipses or arcs.")
    };

    private static CadPoint Choose(IEnumerable<CadPoint> solutions, List<object> args, string kind)
    {
        var side = args.Count == 3 ? (string)args[2] : null;
        if (side is not (null or "LEFT" or "RIGHT" or "TOP" or "BOTTOM"))
            throw new ExpressionError("Choose LEFT, RIGHT, TOP or BOTTOM.");
        var points = solutions.ToArray();
        if (points.Length == 0) throw new ExpressionError($"No unique {kind} exists.");
        if (points.Length == 1) return points[0];
        if (side is null) throw new ExpressionError($"{points.Length} {kind} points. Choose LEFT, RIGHT, TOP or BOTTOM.");
        double Coordinate(CadPoint point) => side is "LEFT" or "RIGHT" ? point.X : point.Y;
        var ordered = side is "LEFT" or "BOTTOM" ? points.OrderBy(Coordinate) : points.OrderByDescending(Coordinate);
        var best = ordered.Take(2).ToArray();
        if (Math.Abs(Coordinate(best[0]) - Coordinate(best[1])) <= Distance(best[0], best[1]) * 1e-14)
            throw new ExpressionError($"Multiple {kind} points tie for {side}. Choose the other axis.");
        return best[0];
    }
}
