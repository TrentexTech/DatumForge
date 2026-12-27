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
            if (sources.Length < 2 || !sources.All(PathAssembly.CanJoin))
                return CommandResult.Failure("Select at least two lines or open polylines to join.");
            if (PathAssembly.Join(sources, out var error) is not { } joined) return CommandResult.Failure(error);

            var replacements = sources.ToDictionary(e => e.Id, _ => Array.Empty<DrawingEntity>());
            replacements[joined.Id] = [joined];
            Journal.ReplacePaths(Drawing, "Join", replacements);
            if (entityName is not null) expressions.Bind(entityName, joined);
            ReturnToSelect();
            return CommandResult.Edited($"Joined {sources.Length} objects into one polyline.");
        }

        if (sources.Length == 0 || !sources.All(PathAssembly.CanExplode))
            return CommandResult.Failure("Select one or more polylines or rectangles to explode.");
        var pieces = sources.ToDictionary(e => e.Id, PathAssembly.Explode);
        var count = pieces.Values.Sum(lines => lines.Length);
        Journal.ReplacePaths(Drawing, "Explode", pieces);
        ReturnToSelect();
        return CommandResult.Edited($"Exploded into {count} {(count == 1 ? "line" : "lines")}.");
    }
}
