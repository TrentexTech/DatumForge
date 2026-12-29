using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private CommandResult AnnotateCenters(DrawingCommand command)
    {
        if (Drawing?.GetActiveLayer() is not { } layer) return CommandResult.Failure(NoLayerMessage);
        var selected = Drawing.Entities.Where(e => Selection.Contains(e.Id)).ToArray();
        if (selected.Length != Selection.Count || selected.Any(e => EntityInspection.Problem(e) is not null))
            return CommandResult.Failure("Select valid geometry in this drawing.");
        List<DrawingEntity> annotations = [];
        if (command == DrawingCommand.CenterMark)
        {
            foreach (var source in selected)
            {
                if (CenterGeometry.Mark(source) is not { } mark)
                    return CommandResult.Failure("Select circles or arcs for center marks.");
                mark.View = source.View;
                annotations.Add(mark);
            }
        }
        else
        {
            if (selected.Length != 2 || CenterGeometry.Between(selected[0], selected[1]) is not { } line)
                return CommandResult.Failure("Select two parallel lines or two circles or arcs with distinct centers.");
            line.View = CommonView(selected);
            annotations.Add(line);
        }
        if (annotations.Any(e => EntityInspection.Problem(e) is not null))
            return CommandResult.Failure("Center geometry is out of range.");
        foreach (var annotation in annotations) annotation.LayerId = layer.Id;
        Journal.Import(Drawing, [], [.. annotations], command.ToString());
        ReturnToSelect();
        return CommandResult.Edited(command == DrawingCommand.Centerline ? "Created centerline" : $"Center marks added: {annotations.Count}");
    }
}
