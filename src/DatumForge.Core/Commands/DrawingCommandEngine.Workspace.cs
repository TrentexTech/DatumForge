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
        Journal.ActivateLayer(Drawing, layer, create: true);
        return new(true, true, $"Drawing on {layer.Name}", CommandEffect.Layers);
    }

    private CommandResult ActivateLayer(DrawingLayer? layer)
    {
        if (Drawing is null || layer is not { IsVisible: true, IsLocked: false })
            return CommandResult.Failure("Choose a visible, unlocked destination layer.");
        var changed = Drawing.ActiveLayerId != layer.Id;
        if (changed) Journal.ActivateLayer(Drawing, layer, create: false);
        return new(true, true, $"Drawing on {layer.Name}", changed ? CommandEffect.Layers : CommandEffect.None);
    }

    public void RecordLayerChange(DrawingLayer before)
    {
        if (Drawing?.Layers.Find(l => l.Id == before.Id) is { } layer)
            Journal.RecordLayerChange(Drawing, before, layer);
    }
}
