using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Import;

public sealed partial class SvgDrawingImporter
{
    private double CurveTolerance => .02 / _drawing.Units.MillimetersPerUnit();

    // Preserve editable fit points only if they reproduce the actual transformed SVG cubics.
    // Other editors can change the curve or apply a nonuniform scale while retaining data-kind.
    private static DrawingEntity? ReadSpline(string data, Matrix matrix)
    {
        var input = new Scanner(data);
        CadPoint ReadPoint() => matrix.Map(new(input.Number(), input.Number()));
        if (input.Command() != 'M') return null;
        var points = new List<CadPoint> { ReadPoint() };
        var controls = new List<(CadPoint First, CadPoint Second)>();
        var closed = false;
        while (input.More)
        {
            var command = input.Command();
            if (command == 'Z')
            {
                closed = true;
                break;
            }
            if (command != 'C') return null;
            if (points.Count >= MaxPoints) throw new InvalidDataException("SVG exceeds the geometry limit.");
            controls.Add((ReadPoint(), ReadPoint()));
            points.Add(ReadPoint());
        }
        if (input.More || closed != SplineGeometry.Closed(points)) return null;
        var spline = new DrawingEntity { Kind = EntityKind.Spline, Points = points };
        if (EntityGeometry.ValidationProblem(spline) is not null) return null;
        var index = 0;
        foreach (var span in SplineGeometry.Spans(points))
        {
            var pair = controls[index++];
            var tolerance = 1e-9 * EntityGeometry.Distance(span.Start, span.End);
            if (EntityGeometry.Distance(pair.First, span.First) > tolerance ||
                EntityGeometry.Distance(pair.Second, span.Second) > tolerance) return null;
        }
        return spline;
    }

    private void PathData(string data, Matrix matrix, DrawingLayer layer)
    {
        var input = new Scanner(data);
        var points = new List<CadPoint>();
        var current = new CadPoint();
        var start = current;
        var control = current;
        var command = '\0';
        var previous = '\0';
        var relative = false;

        CadPoint ReadPoint()
        {
            var x = input.Number();
            var y = input.Number();
            return relative ? new(current.X + x, current.Y + y) : new(x, y);
        }

        void Flush()
        {
            if (points.Count == 2) Line(layer, points[0], points[1]);
            else if (points.Count > 2) Polyline(layer, points, false);
            points = [];
        }

        while (input.More)
        {
            command = input.Command() ?? command;
            relative = char.IsLower(command);
            var op = char.ToUpperInvariant(command);
            if (previous == '\0' && op != 'M') throw new InvalidDataException("A path must start with moveto.");
            if (op == 'M')
            {
                Flush();
                current = start = ReadPoint();
                command = relative ? 'l' : 'L';
            }
            else
            {
                Append(points, matrix.Map(current));
                var reflected = new CadPoint(2 * current.X - control.X, 2 * current.Y - control.Y);
                switch (op)
                {
                    case 'Z':
                        current = start;
                        command = '\0';
                        break;
                    case 'L':
                        current = ReadPoint();
                        break;
                    case 'H':
                        current = new(input.Number() + (relative ? current.X : 0), current.Y);
                        break;
                    case 'V':
                        current = new(current.X, input.Number() + (relative ? current.Y : 0));
                        break;
                    case 'C':
                    case 'S':
                        var first = op == 'C' ? ReadPoint() : previous is 'C' or 'S' ? reflected : current;
                        control = ReadPoint();
                        var end = ReadPoint();
                        Bezier(points, matrix.Map(current), matrix.Map(first), matrix.Map(control), matrix.Map(end), 0);
                        current = end;
                        break;
                    case 'Q':
                    case 'T':
                        control = op == 'Q' ? ReadPoint() : previous is 'Q' or 'T' ? reflected : current;
                        var to = ReadPoint();
                        Bezier(points, matrix.Map(current), matrix.Map(Third(current, control)),
                            matrix.Map(Third(to, control)), matrix.Map(to), 0);
                        current = to;
                        break;
                    case 'A':
                        var rx = Math.Abs(input.Number());
                        var ry = Math.Abs(input.Number());
                        var phi = input.Number() * Math.PI / 180;
                        var large = input.Flag();
                        var sweep = input.Flag();
                        var target = ReadPoint();
                        if (current != target && rx > 0 && ry > 0)
                        {
                            var ellipse = Ellipse.FromEndpoints(current, target, rx, ry, phi, large, sweep);
                            var arc = ellipse.Rx == ellipse.Ry && matrix.Uniform
                                ? CircularArc(ellipse, matrix, current, target)
                                : EllipticalArc(ellipse, matrix, current);
                            if (arc is not null)
                            {
                                Flush();
                                Add(layer, arc);
                            }
                            else
                                SampleEllipse(points, matrix, ellipse.Center, ellipse.Rx, ellipse.Ry, phi,
                                    ellipse.Start, ellipse.Sweep, includeEndpoints: false);
                        }
                        current = target;
                        break;
                    default:
                        throw new InvalidDataException("Unknown SVG path command.");
                }
                Append(points, matrix.Map(current));
                if (op == 'Z') Flush();
            }
            previous = op;
        }
        Flush();
    }

    private static CadPoint Third(CadPoint a, CadPoint b) => new((a.X + 2 * b.X) / 3, (a.Y + 2 * b.Y) / 3);
    private static CadPoint Half(CadPoint a, CadPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private void Bezier(List<CadPoint> points, CadPoint a, CadPoint b, CadPoint c, CadPoint d, int depth)
    {
        if (depth == 0) Warn("Curves approximated with polylines.");
        // The chord is itself a cubic with controls at one and two thirds.
        if (depth == 14 || EntityGeometry.Distance(b, Third(d, a)) <= CurveTolerance &&
            EntityGeometry.Distance(c, Third(a, d)) <= CurveTolerance)
        {
            Append(points, d);
            return;
        }
        var ab = Half(a, b);
        var bc = Half(b, c);
        var cd = Half(c, d);
        var left = Half(ab, bc);
        var right = Half(bc, cd);
        var mid = Half(left, right);
        Bezier(points, a, ab, left, mid, depth + 1);
        Bezier(points, mid, right, cd, d, depth + 1);
    }

    private readonly record struct Ellipse(CadPoint Center, double Rx, double Ry, double Phi, double Start, double Sweep)
    {
        public CadPoint Point(double angle)
        {
            var (sin, cos) = Math.SinCos(Phi);
            var x = Rx * Math.Cos(angle);
            var y = Ry * Math.Sin(angle);
            return new(Center.X + cos * x - sin * y, Center.Y + sin * x + cos * y);
        }

        // SVG 2 Appendix B.2.4. Rotate and scale to a unit circle before choosing the center.
        public static Ellipse FromEndpoints(CadPoint a, CadPoint b, double rx, double ry, double phi, bool large, bool sweep)
        {
            var (sin, cos) = Math.SinCos(phi);
            var dx = (a.X - b.X) / 2;
            var dy = (a.Y - b.Y) / 2;
            var x = (cos * dx + sin * dy) / rx;
            var y = (-sin * dx + cos * dy) / ry;
            var distance = double.Hypot(x, y);
            if (!double.IsFinite(distance) || distance == 0) throw new InvalidDataException("Arc is out of range.");
            if (distance > 1)
            {
                rx *= distance;
                ry *= distance;
                x /= distance;
                y /= distance;
                distance = 1;
            }
            // Rotating antipodal endpoints can move the normalized half-chord a few ulps
            // below one. Avoid magnifying that error into a spurious center displacement.
            if (1 - distance <= 1e-15) distance = 1;
            var factor = (large == sweep ? -1 : 1) * Math.Sqrt(1 - distance * distance) / distance;
            var cx = y * factor;
            var cy = -x * factor;
            var center = new CadPoint((a.X + b.X) / 2 + cos * rx * cx - sin * ry * cy,
                (a.Y + b.Y) / 2 + sin * rx * cx + cos * ry * cy);
            var start = Math.Atan2(y - cy, x - cx);
            var angle = 2 * Math.Asin(distance);
            if (large) angle = Math.Tau - angle;
            return new(center, rx, ry, phi, start, sweep ? angle : -angle);
        }
    }

    private static DrawingEntity? EllipticalArc(Ellipse source, Matrix matrix, CadPoint from)
    {
        var entity = MappedEllipse(matrix, source.Center, source.Rx, source.Ry, source.Phi);
        if (!CadEllipse.TryCreate(entity, out var oval)) return null;
        // Principal-axis recovery can shift the parameter origin. An affine reflection
        // reverses the traversal, while the magnitude of the parameter span stays fixed.
        entity.Kind = EntityKind.EllipticalArc;
        entity.EllipseStart = oval.Parameter(matrix.Map(from));
        entity.EllipseSweep = matrix.A * matrix.D < matrix.B * matrix.C ? -source.Sweep : source.Sweep;
        return CadEllipse.TryCreate(entity, out _) ? entity : null;
    }

    private static DrawingEntity? CircularArc(Ellipse ellipse, Matrix matrix, CadPoint from, CadPoint to)
    {
        var a = matrix.Map(from);
        var b = matrix.Map(ellipse.Point(ellipse.Start + ellipse.Sweep / 2));
        var c = matrix.Map(to);
        return ArcGeometry.TryCreate(a, b, c, out var arc)
            ? new() { Kind = EntityKind.Arc, Points = [a, b, c], Radius = arc.Radius } : null;
    }

    private void SampleEllipse(List<CadPoint> points, Matrix matrix, CadPoint center, double rx, double ry,
        double angle, double start, double sweep, bool includeEndpoints = true)
    {
        Warn("Curves approximated with polylines.");
        var ellipse = new Ellipse(center, rx, ry, angle, start, sweep);
        var radius = Math.Max(rx, ry) * Math.Max(matrix.ScaleX, matrix.ScaleY);
        var step = 2 * Math.Acos(Math.Clamp(1 - CurveTolerance / radius, 0, 1));
        var count = (int)Math.Clamp(Math.Ceiling(Math.Abs(sweep) / step), 4, 16384);
        for (var i = includeEndpoints ? 0 : 1; i < (includeEndpoints ? count + 1 : count); i++)
            Append(points, matrix.Map(ellipse.Point(start + sweep * i / count)));
    }
}
