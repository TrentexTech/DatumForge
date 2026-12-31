using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private readonly record struct HoleSpec(double Opening, CadPoint Center, HoleFeature Feature)
    {
        internal string[] Arguments()
        {
            var side = Feature.Side switch { 1 => "Right", -1 => "Left", _ => "None" };
            static string Number(double n) => n.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            List<string> args = ["HOLE", Number(Opening), Number(Center.X), Number(Center.Y), side];
            if (Feature.Type != "THROUGH")
                args.AddRange([Feature.Type, Number(Feature.Diameter), Number(Feature.Detail)]);
            if (!Feature.CenterMarks) args.Add("NOMARK");
            return [.. args];
        }
    }

    private static HoleSpec ReadHole(string[] arguments)
    {
        var (args, centerMarks) = ReadHoleOptions(arguments);
        if (args.Length is not (5 or 8))
            throw new ExpressionError("Use DRAFT HOLE diameter centerX centerY (Left|Right|None), optionally followed by a feature and its two sizes. Append NOMARK to omit center marks.");
        var opening = HoleSize(args[1], "opening diameter");
        CadPoint center;
        try { center = new(DraftNumber(args[2]), DraftNumber(args[3])); }
        catch (ExpressionError) { throw new ExpressionError("Enter numbers for both center coordinates, X and Y."); }
        return new(opening, center, ReadHoleFeature(args.Length == 5 ? "THROUGH" : args[5].ToUpperInvariant(),
            args[4], args.Length == 5 ? [] : args[6..], centerMarks));
    }

    private DrawingEntity[] BuildHole(HoleSpec spec)
    {
        var c = spec.Center;
        var r = spec.Opening / 2;
        var opening = new DrawingEntity { Kind = EntityKind.Circle, Radius = r, Points = [c, new(c.X + r, c.Y)] };
        if (r <= DistanceTolerance || c.X + r == c.X || c.Y + r == c.Y || EntityProperties.ValidateEdit(opening) != null)
            throw new ExpressionError("The opening is too small or out of range at this center.");
        return [opening, .. Holes([opening], spec.Feature)];
    }

    private HoleSpec? _pendingHole;
    public bool IsPlacingHole => _pendingHole.HasValue;
    public bool IsPlacingDraft => IsPlacingGear || IsPlacingHole;
    public CadPoint? PlacementCenter => _pendingHole?.Center ?? _gear?.Spec.Center;
    public const string HolePrompt = "Click the hole center or enter X,Y · Esc cancels";

    public CommandResult BeginHolePlacement(string command)
    {
        if (Drawing == null) return Publish(CommandResult.Failure("Open a drawing first."));
        if (Drawing.GetActiveLayer() == null) return Publish(CommandResult.Failure(NoLayerMessage));
        if (!DrawingCommands.TrySplit(command, out var draft, out var arguments) || draft != DrawingCommand.Draft ||
            !CommandArguments.TryRead(draft, arguments, out var args, out _) || args.Length == 0 || !Is(args[0], "HOLE"))
            return Publish(CommandResult.Failure("Provide a DRAFT HOLE command."));
        try
        {
            var spec = ReadHole(args);
            foreach (var item in BuildHole(spec))
                if (EntityProperties.ValidateEdit(item) is { } problem) return Publish(CommandResult.Failure(problem));
            ReturnToSelect();
            _pendingHole = spec;
            Tool = DrawingCommand.Draft;
            return Publish(new(true, false, HolePrompt, CommandEffect.Tool));
        }
        catch (ExpressionError error) { return Publish(CommandResult.Failure(error.Message)); }
    }

    public DrawingEntity[] PreviewHole(CadPoint? point, out string? problem)
    {
        problem = null;
        if (_pendingHole is not { } spec || NeedsEditableLayer) return [];
        try { return BuildHole(spec with { Center = point ?? spec.Center }); }
        catch (ExpressionError error)
        {
            problem = error.Message;
            return [];
        }
    }

    private CommandResult HolePoint(CadPoint center)
    {
        var args = (_pendingHole!.Value with { Center = center }).Arguments();
        try
        {
            var result = Draft(args);
            return result.Success ? result with { ReplayCommand = "DRAFT " + string.Join(' ', args) } : result;
        }
        catch (ExpressionError error) { return CommandResult.Failure(error.Message); }
    }
}
