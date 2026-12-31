using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

// The tooth profile stays in local coordinates for the entire interaction.
public readonly record struct GearPreview(IReadOnlyList<CadPoint> Profile, CadPoint Center, double Degrees,
    double TipRadius, double BoreRadius)
{
    public CadPoint FirstTooth
    {
        get
        {
            var (sin, cos) = double.SinCosPi((Degrees % 360) / 180);
            return new(Center.X + TipRadius * cos, Center.Y + TipRadius * sin);
        }
    }
}

public sealed partial class DrawingCommandEngine
{
    private sealed record GearPlacement(GearSpec Spec, IReadOnlyList<CadPoint> Profile, double Clearance);
    private GearPlacement? _gear;
    public bool IsPlacingGear => _gear != null;
    public string GearPrompt => Anchor == null ? "Pick the gear center or enter X,Y" :
        $"Aim the first tooth or type degrees · Enter keeps {_gear?.Spec.Degrees:G8}°";

    // A prepared DRAFT GEAR remains transient until both placement inputs are accepted.
    public CommandResult BeginGearPlacement(string command)
    {
        if (Drawing == null) return Publish(CommandResult.Failure("Open a drawing first."));
        if (Drawing.GetActiveLayer() == null) return Publish(CommandResult.Failure(NoLayerMessage));
        if (!DrawingCommands.TrySplit(command, out var draft, out var arguments) || draft != DrawingCommand.Draft ||
            !CommandArguments.TryRead(draft, arguments, out var args, out _) || args.Length == 0 || !Is(args[0], "GEAR"))
            return Publish(CommandResult.Failure("Provide a DRAFT GEAR command."));
        try
        {
            var spec = ReadGear(args);
            var local = BuildGear(spec with { Center = default, Degrees = 0 }, out _, out var clearance);
            if (spec.PlacementProblem(spec.Center, clearance, DistanceTolerance) is { } error)
                return Publish(CommandResult.Failure(error));
            ReturnToSelect();
            _gear = new(spec, local[0].Points.AsReadOnly(), clearance);
            Tool = DrawingCommand.Draft;
            return Publish(new(true, false, GearPrompt, CommandEffect.Tool));
        }
        catch (ExpressionError error) { return Publish(CommandResult.Failure(error.Message)); }
    }

    public GearPreview? PreviewGear(CadPoint? target, double? degrees = null)
    {
        if (_gear is not { } gear || NeedsEditableLayer) return null;
        var center = Anchor ?? target ?? gear.Spec.Center;
        var rotation = degrees ?? (Anchor != null && target is { } aim && aim != center
            ? double.RadiansToDegrees(Math.Atan2(aim.Y - center.Y, aim.X - center.X))
            : gear.Spec.Degrees);
        return new(gear.Profile, center, rotation, gear.Spec.TipRadius, gear.Spec.Bore / 2);
    }

    private CommandResult GearPoint(CadPoint point, double? degrees)
    {
        var gear = _gear!;
        if (Anchor == null)
        {
            if (gear.Spec.PlacementProblem(point, gear.Clearance, DistanceTolerance) is { } error)
                return CommandResult.Failure(error);
            Anchor = point;
            return CommandResult.Pending(GearPrompt);
        }

        var pose = PreviewGear(point, degrees)!.Value;
        var spec = gear.Spec;
        var args = FormattableString.Invariant(
            $"GEAR {spec.Teeth} {spec.Module:R} {spec.Pressure:R} {spec.Bore:R} {pose.Center.X:R} {pose.Center.Y:R} {pose.Degrees:R}");
        // Use the ordinary draft transaction, including active layer checks, selection and undo.
        var result = Draft(args.Split(' '));
        return result.Success ? result with { ReplayCommand = "DRAFT " + args } : result;
    }
}
