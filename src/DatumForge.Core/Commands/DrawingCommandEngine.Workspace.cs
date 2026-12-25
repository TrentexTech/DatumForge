using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private const string LayerUsage =
        "Use LAYER CREATE name [COLOR #RRGGBB] [WEIGHT mm] [TYPE lineType], LAYER CURRENT name or LAYER MOVE name.";

    private CommandResult SetAid(DrawingCommand command, string[] args)
    {
        if (Layout is not { } layout) return CommandResult.Failure("Select a layout first.");
        if (args.Length != 1 || !Is(args[0], "on") && !Is(args[0], "off"))
            return CommandResult.Failure($"Use {command.ToString().ToUpperInvariant()} ON or OFF.");
        var enabled = command switch
        {
            DrawingCommand.Grid => layout.ShowGrid,
            DrawingCommand.Snap => layout.SnapToGrid,
            DrawingCommand.Osnap => layout.SnapToObjects,
            DrawingCommand.Ortho => layout.OrthographicTracking,
            DrawingCommand.Polar => layout.PolarTracking,
            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };
        return enabled == Is(args[0], "on")
            ? new(true, true, $"{command} already {(enabled ? "on" : "off")}")
            : Toggle(command);
    }

    private CommandResult SelectEntities(string[] args, CommandExpressions expressions)
    {
        const string usage = "Use SELECT ALL, SELECT LAST, SELECT NONE, SELECT name or SELECT #001.";
        if (args.Length != 1) return CommandResult.Failure(usage);
        var visible = Drawing!.Layers.Where(layer => layer.IsVisible).Select(layer => layer.Id).ToHashSet();
        var ids = Drawing.Entities.Where(entity => visible.Contains(entity.LayerId) &&
            (!IsSelectingTargets || CanPickTarget(entity))).Select(entity => entity.Id);
        IEnumerable<Guid> selected;
        switch (args[0].ToUpperInvariant())
        {
            case "ALL": selected = ids; break;
            case "LAST": selected = ids.TakeLast(1); break;
            case "NONE": selected = []; break;
            default:
                var entity = expressions.Entity(args[0]);
                if (!visible.Contains(entity.LayerId)) return CommandResult.Failure("The named entity is hidden.");
                selected = [entity.Id];
                break;
        }
        if (IsSelectingTargets) return UpdateTargets(selected, toggle: false, replace: true);
        SetSelection(selected);
        ReturnToSelect();
        return new(true, true, Selection.Count == 0 ? "No selection" : $"{Selection.Count} selected", CommandEffect.Selection);
    }

    private CommandResult LayerCommand(string[] args, CommandExpressions expressions)
    {
        if (args.Length < 2 || args.Length % 2 != 0 || string.IsNullOrWhiteSpace(args[1]))
            return CommandResult.Failure(LayerUsage);
        var name = args[1].Trim();
        if (Is(args[0], "create"))
        {
            var layer = new DrawingLayer { Name = name };
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 2; i < args.Length; i += 2)
            {
                if (!used.Add(args[i])) return CommandResult.Failure(LayerUsage);
                var value = args[i + 1];
                switch (args[i].ToUpperInvariant())
                {
                    case "COLOR":
                        if (value.Length != 7 || value[0] != '#' || !value.Skip(1).All(char.IsAsciiHexDigit))
                            return CommandResult.Failure("Use a six-digit color such as #46D9F0.");
                        layer.Color = value.ToUpperInvariant();
                        break;
                    case "WEIGHT":
                        var weight = expressions.Evaluate(value);
                        if (weight <= 0 ||
                            !float.IsFinite((float)(weight * 3 * ViewportNavigation.MaximumZoom)))
                            return CommandResult.Failure("Enter a positive line weight in millimeters.");
                        layer.LineWeightMm = weight;
                        break;
                    case "TYPE":
                        if (!Enum.GetNames<CadLineType>().Contains(value, StringComparer.OrdinalIgnoreCase))
                            return CommandResult.Failure("Choose Continuous, Dashed, Dotted, DashDot or Center.");
                        layer.LineType = Enum.Parse<CadLineType>(value, true);
                        break;
                    default: return CommandResult.Failure(LayerUsage);
                }
            }
            return AddLayer(layer);
        }

        if (args.Length != 2 || !Is(args[0], "current") && !Is(args[0], "move"))
            return CommandResult.Failure(LayerUsage);
        var destination = Drawing!.Layers.Find(layer => Is(layer.Name.Trim(), name));
        if (destination is null) return CommandResult.Failure($"Layer '{name}' does not exist.");
        return Is(args[0], "move") ? MoveToLayer(destination.Id) : ActivateLayer(destination);
    }

    public CommandResult CreateLayer(string name) => Publish(AddLayer(new DrawingLayer { Name = name.Trim() }));

    public CommandResult SetCurrentLayer(Guid id) =>
        Publish(ActivateLayer(Drawing?.Layers.Find(layer => layer.Id == id)));

    private CommandResult AddLayer(DrawingLayer layer)
    {
        if (Drawing is null) return CommandResult.Failure("Open a drawing first.");
        if (layer.Name.Length == 0) return CommandResult.Failure("Enter a layer name.");
        if (Drawing.Layers.Any(existing => Is(existing.Name.Trim(), layer.Name)))
            return CommandResult.Failure("Another layer already has that name.");
        Drawing.Layers.Add(layer);
        return ActivateLayer(layer);
    }

    private CommandResult ActivateLayer(DrawingLayer? layer)
    {
        if (Drawing is null || layer is not { IsVisible: true, IsLocked: false })
            return CommandResult.Failure("Choose a visible, unlocked destination layer.");
        var changed = Drawing.ActiveLayerId != layer.Id;
        Drawing.ActiveLayerId = layer.Id;
        return new(true, true, $"Drawing on {layer.Name}", changed ? CommandEffect.Layers : CommandEffect.None);
    }
}
