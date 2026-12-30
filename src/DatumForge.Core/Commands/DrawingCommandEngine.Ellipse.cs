using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    public CadPoint? EllipseAxis { get; private set; }
    public CadEllipse? ArcEllipse { get; private set; }
    public double? EllipseStart { get; private set; }

    public string EllipsePrompt => Anchor is null ? "Pick the ellipse center" :
        EllipseAxis is null ? "Pick the first axis tip or enter a radius and angle" :
        ArcEllipse is null ? "Pick the perpendicular extent or enter the second radius" :
        EllipseStart is null ? "Pick the start point or enter a start parameter in degrees" :
        "Pick the end counterclockwise or enter a signed sweep in degrees";

    private static double PerpendicularExtent(CadPoint center, CadPoint axis, CadPoint point, out CadPoint normal)
    {
        var first = EntityInspection.Distance(center, axis);
        normal = new((center.Y - axis.Y) / first, (axis.X - center.X) / first);
        return (point.X - center.X) * normal.X + (point.Y - center.Y) * normal.Y;
    }

    public bool TryPendingEllipse(CadPoint point, double? radius, out CadEllipse ellipse)
    {
        ellipse = default;
        if (Tool is not (DrawingCommand.Ellipse or DrawingCommand.EllipticalArc) || Anchor is not { } center || EllipseAxis is not { } axis) return false;
        var ry = radius ?? Math.Abs(PerpendicularExtent(center, axis, point, out _));
        if (radius is null && ry <= 1e-14 * EntityInspection.Distance(center, point)) return false;
        return CadEllipse.TryCreate(center, axis, ry, out ellipse);
    }

    public bool TryPendingEllipticalArc(CadPoint point, double? degrees, out CadEllipse arc)
    {
        arc = default;
        if (ArcEllipse is not { } oval || EllipseStart is not { } start || point == oval.Center) return false;
        var sweep = degrees.HasValue ? degrees.Value * Math.PI / 180 :
            ArcGeometry.NormalizePositive(oval.Parameter(point) - start);
        return oval.TryArc(start, sweep, out arc) && !GeometryTolerance.Near(arc.Start, arc.End, DistanceTolerance);
    }

    private string? EllipseProblem(CadPoint point, double? radius, out CadEllipse ellipse)
    {
        ellipse = default;
        if (Anchor is not { } center) return null;
        if (ArcEllipse is not null)
        {
            if (point == center) return "Choose a direction away from the center.";
            if (EllipseStart is null) return null;
            return TryPendingEllipticalArc(point, radius, out ellipse) ? null : "Choose distinct elliptical arc endpoints.";
        }
        if (EllipseAxis is null)
            return center != point && double.IsFinite(EntityInspection.Distance(center, point))
                ? null : "Choose an axis tip away from the center.";
        return TryPendingEllipse(point, radius, out ellipse) ? null : "Choose a point off the first axis or enter a positive radius.";
    }

    private CommandResult EllipsePoint(CadPoint point, double? radius)
    {
        if (EllipseProblem(point, radius, out var ellipse) is { } problem) return CommandResult.Failure(problem);
        if (Anchor is not { } center) Anchor = point;
        else if (EllipseAxis is not { } axis) EllipseAxis = point;
        else if (Tool == DrawingCommand.Ellipse) return AddEntity(EntityKind.Ellipse, [center, axis], ellipse.RadiusY);
        else if (ArcEllipse is not { } oval) ArcEllipse = ellipse;
        else if (EllipseStart is null) EllipseStart = radius is { } degrees
            ? ArcGeometry.NormalizePositive(degrees % 360 * Math.PI / 180) : oval.Parameter(point);
        else return AddEntity(EntityKind.EllipticalArc, [center, axis], ellipse.RadiusY,
            ellipseStart: ellipse.StartAngle, ellipseSweep: ellipse.SweepAngle);
        return CommandResult.Pending(EllipsePrompt);
    }

    private CommandResult EllipseArguments(string[] args)
    {
        var arc = Tool == DrawingCommand.EllipticalArc;
        if (arc && args.Length is not (5 or 6))
            return CommandResult.Failure("Use ELLIPTICALARC center radiusX radiusY start sweep [rotation].");
        if (!arc && args.Length is not (3 or 4))
            return CommandResult.Failure("Use ELLIPSE center radiusX radiusY [angle] or ELLIPSE center axisTip extent.");
        var result = SubmitInput(args[0], default);
        if (!result.Success) return result;
        var axis = args.Length == (arc ? 6 : 4) ? PolarArgument(args[1], args[^1]) : args[1];
        result = SubmitInput(axis, default);
        if (!result.Success) return result;
        result = SubmitInput(args[2], default);
        if (!arc || !result.Success) return result;
        result = SubmitInput(args[3], default);
        return result.Success ? SubmitInput(args[4], default) : result;
    }
}
