using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public enum DrawingCommand
{
    Select, Line, Polyline, Spline, Bezier, Polygon, Circle, Ellipse, EllipticalArc, Arc, Rectangle, Text, Leader, CenterMark, Centerline, Dimension, DimHorizontal, DimVertical, DimRadius, DimDiameter,
    DimAngular, DimAngular3P,
    Move, Copy, Rotate, Scale, Mirror, Array, Stretch, Split, Trim, Extend, Offset, Fillet, Chamfer, Join, Explode,
    Undo, Redo, Erase, Grid, Snap, Ortho, Polar, Osnap, Layer,
    Let, Calc, Vars, Point,
    Inspect, Measure, Check, Find, Validate, Set, Draft, Hatch
}

public static class DrawingCommands
{
    public static IReadOnlyList<string> DrawingTools { get; } =
        Array.AsReadOnly<string>([nameof(DrawingCommand.Select), .. Enum.GetNames<EntityKind>(),
            nameof(DrawingCommand.Polygon),
            nameof(DrawingCommand.DimHorizontal), nameof(DrawingCommand.DimVertical),
            nameof(DrawingCommand.DimRadius), nameof(DrawingCommand.DimDiameter),
            nameof(DrawingCommand.DimAngular), nameof(DrawingCommand.DimAngular3P)]);

    public static IReadOnlyList<string> ModifyTools { get; } =
        Array.AsReadOnly<string>([.. Enum.GetNames<EntityTransformKind>(), nameof(DrawingCommand.Array),
            nameof(DrawingCommand.Stretch), nameof(DrawingCommand.Split),
            nameof(DrawingCommand.Trim), nameof(DrawingCommand.Extend), nameof(DrawingCommand.Offset),
            nameof(DrawingCommand.Fillet), nameof(DrawingCommand.Chamfer), nameof(DrawingCommand.Join),
            nameof(DrawingCommand.Explode)]);

    private static readonly Dictionary<string, DrawingCommand> Names = BuildNames();

    private static Dictionary<string, DrawingCommand> BuildNames()
    {
        var names = new Dictionary<string, DrawingCommand>(StringComparer.OrdinalIgnoreCase)
        {
            ["sel"] = DrawingCommand.Select,
            ["l"] = DrawingCommand.Line,
            ["pl"] = DrawingCommand.Polyline,
            ["sp"] = DrawingCommand.Spline,
            ["bz"] = DrawingCommand.Bezier,
            ["bézier"] = DrawingCommand.Bezier,
            ["pol"] = DrawingCommand.Polygon,
            ["c"] = DrawingCommand.Circle,
            ["el"] = DrawingCommand.Ellipse,
            ["ea"] = DrawingCommand.EllipticalArc,
            ["ellipticarc"] = DrawingCommand.EllipticalArc,
            ["a"] = DrawingCommand.Arc,
            ["rect"] = DrawingCommand.Rectangle,
            ["rec"] = DrawingCommand.Rectangle,
            ["t"] = DrawingCommand.Text,
            ["dim"] = DrawingCommand.Dimension,
            ["dimaligned"] = DrawingCommand.Dimension,
            ["dal"] = DrawingCommand.Dimension,
            ["dho"] = DrawingCommand.DimHorizontal,
            ["dve"] = DrawingCommand.DimVertical,
            ["dra"] = DrawingCommand.DimRadius,
            ["ddi"] = DrawingCommand.DimDiameter,
            ["dan"] = DrawingCommand.DimAngular,
            ["dan3"] = DrawingCommand.DimAngular3P,
            ["m"] = DrawingCommand.Move,
            ["co"] = DrawingCommand.Copy,
            ["ro"] = DrawingCommand.Rotate,
            ["sc"] = DrawingCommand.Scale,
            ["mi"] = DrawingCommand.Mirror,
            ["ar"] = DrawingCommand.Array,
            ["s"] = DrawingCommand.Stretch,
            ["str"] = DrawingCommand.Stretch,
            ["spl"] = DrawingCommand.Split,
            ["tr"] = DrawingCommand.Trim,
            ["ex"] = DrawingCommand.Extend,
            ["o"] = DrawingCommand.Offset,
            ["f"] = DrawingCommand.Fillet,
            ["cha"] = DrawingCommand.Chamfer,
            ["j"] = DrawingCommand.Join,
            ["x"] = DrawingCommand.Explode,
            ["u"] = DrawingCommand.Undo,
            ["delete"] = DrawingCommand.Erase,
            ["e"] = DrawingCommand.Erase,
            ["length"] = DrawingCommand.Let
        };
        foreach (var command in Enum.GetValues<DrawingCommand>()) names.Add(command.ToString(), command);
        return names;
    }

    public static bool TryResolve(string? input, out DrawingCommand command) =>
        Names.TryGetValue(input?.Trim() ?? "", out command);

    public static bool TrySplit(string? input, out DrawingCommand command, out string arguments)
    {
        var line = input?.Trim() ?? "";
        var separator = 0;
        while (separator < line.Length && !char.IsWhiteSpace(line[separator])) separator++;
        arguments = line[separator..].TrimStart();
        return Names.TryGetValue(line[..separator], out command);
    }

    public static bool TryResolveTool(string? input, out DrawingCommand tool) =>
        TryResolve(input, out tool) && IsTool(tool);

    internal static bool IsTool(DrawingCommand command) =>
        command is DrawingCommand.Select or DrawingCommand.Line or DrawingCommand.Polyline or DrawingCommand.Spline or DrawingCommand.Bezier or DrawingCommand.Circle or DrawingCommand.Ellipse
            or DrawingCommand.EllipticalArc
            or DrawingCommand.Arc or DrawingCommand.Rectangle or DrawingCommand.Polygon or DrawingCommand.Text or DrawingCommand.Leader
            or DrawingCommand.CenterMark or DrawingCommand.Centerline
            || IsDimension(command) || IsModify(command);

    public static bool IsDimension(DrawingCommand command) =>
        command is DrawingCommand.Dimension or DrawingCommand.DimHorizontal or DrawingCommand.DimVertical ||
        IsRadialDimension(command) || IsAngularDimension(command);

    public static bool IsAngularDimension(DrawingCommand command) =>
        command is DrawingCommand.DimAngular or DrawingCommand.DimAngular3P;

    public static bool IsRadialDimension(DrawingCommand command) =>
        command is DrawingCommand.DimRadius or DrawingCommand.DimDiameter;

    internal static bool IsPathTool(DrawingCommand command) =>
        command is DrawingCommand.Split or DrawingCommand.Trim or DrawingCommand.Extend or DrawingCommand.Offset;

    internal static bool IsCornerTool(DrawingCommand command) => command is DrawingCommand.Fillet or DrawingCommand.Chamfer;

    internal static bool IsPathConversion(DrawingCommand command) => command is DrawingCommand.Join or DrawingCommand.Explode;

    internal static bool UsesSelectionOnly(DrawingCommand command) => command == DrawingCommand.Erase || IsPathConversion(command);

    internal static bool IsModify(DrawingCommand command) =>
        command is DrawingCommand.Array or DrawingCommand.Stretch || IsCornerTool(command) || IsPathTool(command) || IsPathConversion(command) ||
        TransformKind(command) is not null;

    internal static bool IsInspection(DrawingCommand command) =>
        command is DrawingCommand.Inspect or DrawingCommand.Measure or DrawingCommand.Check
            or DrawingCommand.Find or DrawingCommand.Validate;

    internal static EntityTransformKind? TransformKind(DrawingCommand tool) => tool switch
    {
        DrawingCommand.Move => EntityTransformKind.Move,
        DrawingCommand.Copy => EntityTransformKind.Copy,
        DrawingCommand.Rotate => EntityTransformKind.Rotate,
        DrawingCommand.Scale => EntityTransformKind.Scale,
        DrawingCommand.Mirror => EntityTransformKind.Mirror,
        _ => null
    };
}

public enum CommandEffect { None, Tool, Drawing, Layout, Selection, Layers, Script, Properties, LayerSettings }

public sealed record TransformOperation(EntityTransformKind Kind, IReadOnlyCollection<Guid> EntityIds,
    CadPoint Reference, CadPoint Target)
{
    public CadPoint? Pivot { get; init; }
    public CadPoint? RotationPivot
    {
        get => Kind == EntityTransformKind.Rotate ? Pivot : null;
        init => Pivot = value;
    }
}

public sealed record CommandResult(bool Success, bool Completed, string Message,
    CommandEffect Effect = CommandEffect.None, DrawingEntity? CreatedEntity = null, TransformOperation? Transform = null)
{
    public string? Report { get; init; }
    public string? ReplayCommand { get; init; }
    public static CommandResult Failure(string message) => new(false, false, message);
    internal static CommandResult Pending(string message) => new(true, false, message);
    internal static CommandResult Edited(string message, DrawingEntity? entity = null, TransformOperation? transform = null) =>
        new(true, true, message, CommandEffect.Drawing, entity, transform);
}
