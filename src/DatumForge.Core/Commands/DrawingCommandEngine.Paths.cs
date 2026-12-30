using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private CommandResult ConvertPaths(DrawingCommand command, IReadOnlySet<Guid> ids, CommandExpressions expressions,
        string? entityName = null)
    {
        if (Drawing is null) return CommandResult.Failure("Open a drawing first.");
        var sources = Drawing.Entities.Where(e => ids.Contains(e.Id)).ToArray();
        if (sources.Length != ids.Count || sources.Any(e => !OnEditableLayer(e)))
            return CommandResult.Failure("Choose objects on visible, unlocked layers.");

        if (command == DrawingCommand.Join)
        {
            if (sources.Select(e => e.View?.Id).Distinct().Skip(1).Any())
                return CommandResult.Failure("Join objects in the same view or remove them from their views first.");
            if (sources.Length < 2 || !sources.All(PathAssembly.CanJoin))
                return CommandResult.Failure("Select at least two connected lines, arcs, open polylines, splines or Bézier curves to join.");
            if (PathAssembly.Join(sources, DistanceTolerance, out var error) is not { } joined) return CommandResult.Failure(error);
            var sampled = joined.Kind == EntityKind.Polyline && sources.Any(e => e.Kind is EntityKind.Arc or EntityKind.EllipticalArc or EntityKind.Spline or EntityKind.Bezier);

            var replacements = sources.ToDictionary(e => e.Id, _ => Array.Empty<DrawingEntity>());
            replacements[joined.Id] = [joined];
            Journal.ReplacePaths(Drawing, "Join", replacements);
            if (entityName is not null) expressions.Bind(entityName, joined);
            ReturnToSelect();
            return CommandResult.Edited($"Joined {sources.Length} objects into one {joined.Kind.ToString().ToLowerInvariant()}." +
                (sampled ? " Curved portions use straight segments." : ""));
        }

        if (sources.Length == 0 || !sources.All(PathAssembly.CanExplode))
            return CommandResult.Failure("Choose hatches, polylines, splines, Bézier curves, rectangles, circles, arcs or ellipses to explode.");
        var pieces = new Dictionary<Guid, DrawingEntity[]>();
        var approximate = sources.Any(e => e.Kind is EntityKind.Ellipse or EntityKind.EllipticalArc or EntityKind.Arc or EntityKind.Spline ||
            e.Kind == EntityKind.Bezier && e.Points.Count == 4);
        foreach (var source in sources)
        {
            if (PathAssembly.Explode(source) is not { } parts)
                return CommandResult.Failure("One of the selected objects is too small to explode accurately.");
            pieces.Add(source.Id, parts);
        }
        var count = pieces.Values.Sum(parts => parts.Length);
        Journal.ReplacePaths(Drawing, "Explode", pieces);
        ReturnToSelect();
        return CommandResult.Edited($"Exploded into {count} {(count == 1 ? "piece" : "pieces")}." +
            (approximate ? " Curves use straight segments." : ""));
    }
}
