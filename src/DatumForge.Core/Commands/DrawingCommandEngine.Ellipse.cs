using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    public CadPoint? EllipseAxis { get; private set; }

    public string EllipsePrompt => Anchor is null ? "Pick the ellipse center" :
        EllipseAxis is null ? "Pick the first axis tip or enter a radius and angle" :
        "Pick the perpendicular extent or enter the second radius";

    private static double PerpendicularExtent(CadPoint center, CadPoint axis, CadPoint point, out CadPoint normal)
    {
        var first = EntityInspection.Distance(center, axis);
        normal = new((center.Y - axis.Y) / first, (axis.X - center.X) / first);
        return (point.X - center.X) * normal.X + (point.Y - center.Y) * normal.Y;
    }

    public bool TryPendingEllipse(CadPoint point, double? radius, out CadEllipse ellipse)
    {
        ellipse = default;
        if (Tool != DrawingCommand.Ellipse || Anchor is not { } center || EllipseAxis is not { } axis) return false;
        var ry = radius ?? Math.Abs(PerpendicularExtent(center, axis, point, out _));
        if (radius is null && ry <= 1e-14 * EntityInspection.Distance(center, point)) return false;
        return CadEllipse.TryCreate(center, axis, ry, out ellipse);
    }

    private string? EllipseProblem(CadPoint point, double? radius, out CadEllipse ellipse)
    {
        ellipse = default;
        if (Anchor is not { } center) return null;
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
        else return AddEntity(EntityKind.Ellipse, [center, axis], ellipse.RadiusY);
        return CommandResult.Pending(EllipsePrompt);
    }

    private CommandResult EllipseArguments(string[] args)
    {
        if (args.Length is not (3 or 4))
            return CommandResult.Failure("Use ELLIPSE center radiusX radiusY [angle] or ELLIPSE center axisTip extent.");
        var result = SubmitInput(args[0], default);
        if (!result.Success) return result;
        var axis = args.Length == 4
            ? $"{CommandExpressions.Format(Expressions.Evaluate(args[1]))}<{CommandExpressions.Format(Expressions.Evaluate(args[3].TrimEnd('°')))}"
            : args[1];
        result = SubmitInput(axis, default);
        return result.Success ? SubmitInput(args[2], default) : result;
    }
}
