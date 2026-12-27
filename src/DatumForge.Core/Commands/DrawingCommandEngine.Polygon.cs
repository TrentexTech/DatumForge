using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    public RegularPolygon Polygon { get; private set; } = new(6);

    public void ConfigurePolygon(RegularPolygon polygon)
    {
        if (Tool == DrawingCommand.Polygon && (Polygon.Mode == PolygonMode.Edge) != (polygon.Mode == PolygonMode.Edge))
            Cancel();
        Polygon = polygon;
    }

    public string PolygonPrompt => Polygon.Problem ?? (Polygon.Mode, Anchor) switch
    {
        (PolygonMode.Edge, null) => "Pick the start of the first edge",
        (PolygonMode.Edge, _) => "Pick the end of the edge or enter its length",
        (_, null) => "Pick the polygon center",
        (PolygonMode.Circumscribed, _) => "Pick a side midpoint or enter the distance to a side",
        _ => "Pick a vertex or enter the radius"
    };

    private CommandResult PolygonPoint(CadPoint point)
    {
        if (Polygon.Problem is { } problem) return CommandResult.Failure(problem);
        if (Anchor is not { } anchor)
        {
            Anchor = point;
            return CommandResult.Pending(PolygonPrompt);
        }
        if (Polygon.Build(anchor, point, out var vertices) is { } error) return CommandResult.Failure(error);
        return AddEntity(EntityKind.Polyline, vertices);
    }

    private CommandResult PolygonArguments(string[] args)
    {
        const string usage = "Use POLYGON sides [INSCRIBED|CIRCUMSCRIBED] center radius [angle] or POLYGON sides EDGE start end.";
        if (args.Length is < 3 or > 5) return CommandResult.Failure(usage);
        var count = Expressions.Evaluate(args[0]);
        var sides = count is >= 3 and <= RegularPolygon.MaxSides && double.IsInteger(count) ? (int)count : 0;
        var mode = args[1].ToUpperInvariant() switch
        {
            "EDGE" => PolygonMode.Edge,
            "INSCRIBED" => PolygonMode.Inscribed,
            "CIRCUMSCRIBED" => PolygonMode.Circumscribed,
            _ => (PolygonMode?)null
        };
        var first = mode.HasValue ? 2 : 1;
        if (args.Length - first is not (2 or 3)) return CommandResult.Failure(usage);
        Polygon = new(sides, mode ?? PolygonMode.Inscribed);
        if (Polygon.Problem is { } problem) return CommandResult.Failure(problem);
        var result = SubmitInput(args[first], default);
        if (!result.Success) return result;
        var target = args[first + 1];
        if (args.Length == first + 3) target = PolarArgument(target, args[^1]);
        return SubmitInput(target, default);
    }
}
