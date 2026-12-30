using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

/// <summary>One interactive command session. All input is serialized by the caller.</summary>
public sealed partial class DrawingCommandEngine
{
    private HashSet<Guid> _selection = [];
    private CommandExpressions Expressions { get; set; }

    public DrawingCommandEngine(DrawingDocument? drawing = null, DrawingEditJournal? journal = null)
    {
        Drawing = drawing;
        Expressions = new(drawing);
        Journal = journal ?? new DrawingEditJournal();
    }

    private DrawingEditJournal Journal { get; }
    public DrawingDocument? Drawing { get; private set; }
    private double DistanceTolerance => GeometryTolerance.Distance(Drawing!.Units);
    public LayoutDefinition? Layout { get; set; }
    public ArcPointOrder ArcOrder { get; set; }
    public DrawingCommand Tool { get; private set; } = DrawingCommand.Select;
    public IReadOnlySet<Guid> Selection => _selection;
    public CadPoint? Pivot { get; private set; }
    public bool UsesPickedPivot { get; private set; }
    // The pivot is the last accepted point until a distinct reference is picked.
    public bool PickingPivotReference => UsesPickedPivot && Pivot is not null && Anchor == Pivot;
    public bool PickingRotationReference => Tool == DrawingCommand.Rotate && PickingPivotReference;
    public bool CanUndo => Drawing is not null && Journal.CanUndo(Drawing.Id);
    public bool CanRedo => Drawing is not null && Journal.CanRedo(Drawing);
    public bool CanErase => Drawing is not null && _selection.Count != 0;

    public event Action<CommandResult>? Executed;

    public void ClearHistory(Guid drawingId) => Journal.Clear(drawingId);

    public void SetDrawing(DrawingDocument? drawing)
    {
        if (Drawing != drawing)
        {
            Expressions = new(drawing);
            _resume = null;
            _lastTool = null;
        }
        ReturnToSelect();
        _selection = [];
        _previousSelection = [];
        Layout = null;
        Drawing = drawing;
    }

    public void SetSelection(IEnumerable<Guid> ids)
    {
        var next = ids.ToHashSet();
        if (Drawing != null && next.Count > 0)
            foreach (var view in Drawing.Views)
                if (!view.IsVisible) next.ExceptWith(view.MemberIds);
        if (!ReplaceSelection(next)) return;
        if (Tool == DrawingCommand.Stretch) ReturnToSelect();
        _crossingWindow = null;
        _firstChamferLine = null;
        if (DrawingCommands.IsModify(Tool)) Cancel();
        if (!IsSelectingTargets) UpdateTransformSources();
    }

    // Cache the editable geometry so pointer movement never rescans the drawing.
    private DrawingEntity[] _transformSources = [];
    public CadSelectionBounds? TranslationSourceBounds { get; private set; }
    public CadPoint? MirrorSourceCenter { get; private set; }

    private void UpdateTransformSources()
    {
        _transformSources = (DrawingCommands.TransformKind(Tool) is not null || Tool == DrawingCommand.Array) && Drawing is not null
            ? DrawingEditJournal.EditableEntities(Drawing, _selection).ToArray()
            : [];
        TranslationSourceBounds = Tool is DrawingCommand.Move or DrawingCommand.Copy
            ? EntityGeometry.SelectionBounds(_transformSources) : null;
        MirrorSourceCenter = Tool == DrawingCommand.Mirror ? EntityGeometry.SelectionCenter(_transformSources) : null;
        Pivot = !UsesPickedPivot && Tool is DrawingCommand.Rotate or DrawingCommand.Scale
            ? EntityGeometry.SelectionCenter(_transformSources) : null;
    }

    public IReadOnlyList<DrawingEntity> PreviewTranslation(CadPoint target) =>
        Tool is DrawingCommand.Move or DrawingCommand.Copy && Anchor is { } start
            ? DrawingEditJournal.TranslatedCopies(_transformSources, start, target)
            : [];

    public IReadOnlyList<DrawingEntity> PreviewRotation(CadPoint target, double? degrees = null) =>
        Tool == DrawingCommand.Rotate && !PickingRotationReference && Pivot is { } pivot && Anchor is { } reference
            ? DrawingEditJournal.RotatedCopies(_transformSources, pivot, degrees ?? EntityGeometry.RotationDegrees(pivot, reference, target))
            : [];

    public IReadOnlyList<DrawingEntity> PreviewScale(CadPoint target, double? factor = null) =>
        Tool == DrawingCommand.Scale && !PickingPivotReference && Pivot is { } pivot && Anchor is { } reference
            ? DrawingEditJournal.ScaledCopies(_transformSources, pivot, factor ?? EntityGeometry.ScaleBetween(pivot, reference, target))
            : [];

    public IReadOnlyList<DrawingEntity> PreviewMirror(CadPoint target) =>
        Tool == DrawingCommand.Mirror && Anchor is { } start
            ? DrawingEditJournal.MirroredCopies(_transformSources, start, target)
            : [];

    private void ReturnToSelect()
    {
        Cancel();
        _stretchPlan = null;
        _stretchGrips.Clear();
        _crossingWindow = null;
        _firstChamferLine = null;
        IsSelectingTargets = false;
        Tool = DrawingCommand.Select;
        UsesPickedPivot = false;
        Pivot = null;
        MirrorSourceCenter = null;
        TranslationSourceBounds = null;
        _transformSources = [];
    }

    /// <summary>Literal text takes precedence over command names after an insertion point.</summary>
    public CommandResult Execute(string? input, MeasurementContext context = default)
    {
        if (input is not null && input.AsSpan().IndexOfAny('\r', '\n') >= 0)
            return Publish(CommandResult.Failure("Enter one command per line."));
        if (CollectingVertices && input?.Trim() is { } option && !Expressions.IsPoint(option))
        {
            if (Is(option, "BACK")) return RemoveLastPolylineVertex();
            if (Is(option, "CLOSE")) return ClosePolyline();
        }
        if (!IsAwaitingText && DrawingCommands.TrySplit(input, out var command, out var arguments) &&
            (Tool == DrawingCommand.Select || !Expressions.IsPoint(input!)))
            return ExecuteCommand(command, arguments, Expressions);
        CommandResult result;
        try { result = SubmitInput(input, context); }
        catch (ExpressionError error) { result = CommandResult.Failure(error.Message); }
        return Publish(result);
    }

    public CommandResult Execute(DrawingCommand command) => ExecuteCommand(command, "", Expressions);

    /// <summary>Append a prepared drawing without sharing IDs, layers or history with its source.</summary>
    public CommandResult ImportGeometry(DrawingDocument source)
    {
        if (Drawing is null || Drawing.Units != source.Units || source.Entities.Count == 0)
            return CommandResult.Failure("Import needs geometry in the active drawing's units.");
        var layers = new Dictionary<Guid, DrawingLayer>();
        foreach (var original in source.Layers)
        {
            var layer = original.Clone();
            layer.Id = Guid.NewGuid();
            if (!layers.TryAdd(original.Id, layer)) return CommandResult.Failure("Duplicate imported layer.");
        }
        var entities = new DrawingEntity[source.Entities.Count];
        for (var i = 0; i < entities.Length; i++)
        {
            var entity = source.Entities[i].Clone();
            if (!layers.TryGetValue(entity.LayerId, out var layer) || EntityInspection.Problem(entity) is not null)
                return CommandResult.Failure($"Invalid imported entity {i + 1}.");
            entity.LayerId = layer.Id;
            entities[i] = entity;
        }
        HatchLinks.AssignCopyIds(entities, entities.Length);
        Journal.Import(Drawing, layers.Values.ToArray(), entities);
        ReturnToSelect();
        SetSelection(entities.Select(e => e.Id));
        return Publish(new(true, true, $"Imported {entities.Length} entities", CommandEffect.Script));
    }

    public CommandResult BeginRotationAroundPoint() => Publish(StartTool(DrawingCommand.Rotate, pickPivot: true));

    public CommandResult BeginScaleAroundPoint() => Publish(StartTool(DrawingCommand.Scale, pickPivot: true));

    private CommandResult ExecuteCommand(DrawingCommand command, string arguments, CommandExpressions expressions)
    {
        var inspection = DrawingCommands.IsInspection(command);
        if (command == DrawingCommand.Hatch && arguments.Length == 0) arguments = "3 45";
        if (arguments.Length == 0 && command != DrawingCommand.Vars && !inspection)
            return Publish(ExecuteBare(command));
        CommandResult result;
        try { result = ExecuteLine(command, arguments, expressions); }
        catch (ExpressionError error) { result = CommandResult.Failure(error.Message); }
        if (inspection && result.Report is null) result = result with { Report = result.Message };
        return Publish(result);
    }

    private CommandResult ExecuteBare(DrawingCommand command) => command switch
    {
        DrawingCommand.Undo or DrawingCommand.Redo => Edit(command),
        DrawingCommand.Erase => StartTool(command),
        DrawingCommand.Layer => CommandResult.Failure(LayerUsage),
        DrawingCommand.Set => CommandResult.Failure(PropertyUsage),
        DrawingCommand.Draft => CommandResult.Failure(DraftUsage),
        DrawingCommand.Let => CommandResult.Failure("Use LET name = expression."),
        DrawingCommand.Point => CommandResult.Failure("Use POINT name = (x,y)."),
        DrawingCommand.Calc => CommandResult.Failure("Use CALC expression."),
        DrawingCommand.Grid or DrawingCommand.Ortho or DrawingCommand.Polar or DrawingCommand.Snap
            or DrawingCommand.Osnap => Toggle(command),
        _ when DrawingCommands.IsTool(command) => StartTool(command),
        _ => CommandResult.Failure("Unknown command.")
    };

    public CommandResult SubmitPoint(CadPoint point) => Publish(ProcessPoint(point));

    private DrawingEntity? EditableGripSource(Guid id)
    {
        if (Drawing is null || Tool != DrawingCommand.Select || !_selection.Contains(id)) return null;
        var entity = Drawing.Entities.Find(e => e.Id == id);
        return entity is not null && Drawing.Layers.Any(l => l.Id == entity.LayerId && l.IsVisible && !l.IsLocked)
            ? entity : null;
    }

    public GripEdit? BeginGrip(EntityGrip grip) =>
        EditableGripSource(grip.EntityId) is { } source && EntityInspection.Problem(source) is null &&
        EntityGrip.Handles(source).Contains(grip) ? new(source, grip, DistanceTolerance) : null;

    public CommandResult ApplyGrip(GripEdit edit, CadPoint target, double? radius = null)
    {
        if (EditableGripSource(edit.Grip.EntityId) is not { } source || !edit.Matches(source))
            return Publish(CommandResult.Failure("The selected object changed or is no longer editable."));
        var change = edit.Preview(target, out var error, radius);
        if (error is not null) return Publish(CommandResult.Failure(error));
        if (change is null) return Publish(new(true, true, "Grip unchanged."));
        Journal.ApplyProperties(Drawing!, [source], [change]);
        return Publish(new(true, true, $"Edited {source.Kind} grip", CommandEffect.Properties));
    }

    public CommandResult ApplyTransform(EntityTransformKind kind, IEnumerable<Guid> ids, CadPoint reference, CadPoint target) =>
        Publish(Transform(kind, ids, reference, target));

    /// <summary>For hosts that already appended an entity outside this session.</summary>
    public CommandResult RecordEntityAdded(DrawingEntity entity)
    {
        if (Drawing is null || !Drawing.Entities.Contains(entity))
            return Publish(CommandResult.Failure("The entity does not belong to this drawing."));
        Journal.RecordEntityAdded(Drawing, entity);
        return Publish(CommandResult.Edited($"Created {entity.Kind}", entity));
    }

    public CommandResult DeleteLayer(Guid layerId, Guid? destination = null, bool deleteObjects = false)
    {
        var layer = Drawing?.Layers.Find(item => item.Id == layerId);
        if (Drawing is null || layer is null || !Journal.DeleteLayer(Drawing, layerId, destination, deleteObjects))
            return Publish(CommandResult.Failure("Cannot delete the layer with the chosen options."));
        ReturnToSelect();
        return Publish(CommandResult.Edited($"Deleted layer {layer.Name}"));
    }

    public CommandResult MoveSelectionToLayer(Guid destination) => Publish(MoveToLayer(destination));

    private CommandResult MoveToLayer(Guid destination)
    {
        var layer = Drawing?.Layers.Find(item => item.Id == destination);
        if (Drawing is null || layer is not { IsVisible: true, IsLocked: false })
            return CommandResult.Failure("Choose a visible, unlocked destination layer");
        var moved = Journal.MoveToLayer(Drawing, _selection, destination);
        if (moved == 0) return CommandResult.Failure($"Selection is locked or already on {layer.Name}");

        var unchanged = _selection.Count - moved;
        var status = $"Moved {moved} {(moved == 1 ? "object" : "objects")} to {layer.Name}";
        ReturnToSelect();
        return CommandResult.Edited(unchanged == 0 ? status : $"{status} · {unchanged} unchanged");
    }

    private CommandResult Publish(CommandResult result)
    {
        if (result.Effect == CommandEffect.Drawing)
        {
            ReplaceSelection([]);
            if (DrawingCommands.IsModify(Tool) || IsSelectingTargets) ReturnToSelect();
        }
        Executed?.Invoke(result);
        return result;
    }

    public string ArcPrompt => ArcOrder == ArcPointOrder.StartEndMid ? "Arc · Start → End → Mid" : "Arc · Start → Mid → End";

    private CommandResult Activate(DrawingCommand command, bool pickPivot = false)
    {
        if (command is DrawingCommand.CenterMark or DrawingCommand.Centerline && Selection.Count > 0)
            return AnnotateCenters(command);
        if (command == DrawingCommand.Leader) return BeginLeader();
        if (command == DrawingCommand.Stretch) return BeginStretch();
        if (command == DrawingCommand.Array && ArraySelectionProblem() is { } arrayError)
            return CommandResult.Failure(arrayError);
        if (DrawingCommands.IsCornerTool(command) && !CornerTargetsValid(out var problem))
            return CommandResult.Failure(problem);
        if (DrawingCommands.IsPathTool(command) &&
            PathProblem(SelectedPath, command) is { } error)
            return CommandResult.Failure(error);
        if (Tool != command || pickPivot || UsesPickedPivot ||
            DrawingCommands.IsRadialDimension(command) || DrawingCommands.IsAngularDimension(command)) Cancel();
        if (DrawingCommands.TransformKind(command) is not null && _selection.Count == 0)
        {
            ReturnToSelect();
            return CommandResult.Failure($"Select one or more editable entities before choosing {command}");
        }

        if (Tool == DrawingCommand.Stretch) ReturnToSelect();
        IsSelectingTargets = false;
        if (command != DrawingCommand.Chamfer) _firstChamferLine = null;
        Tool = command;
        UsesPickedPivot = pickPivot;
        UpdateTransformSources();
        if (pickPivot && _transformSources.Length == 0)
        {
            ReturnToSelect();
            return CommandResult.Failure($"Select geometry on an unlocked layer before choosing {command}.");
        }
        if (DrawingCommands.IsAngularDimension(command)) return ActivateAngle();
        if (DrawingCommands.IsRadialDimension(command))
        {
            if (SelectedPath is { } source && CanDimensionCurve(source)) BeginRadialDimension(source);
            return new(true, true, RadialPrompt, CommandEffect.Tool);
        }
        var message = Tool switch
        {
            DrawingCommand.Select when LastTool is { } last => $"Select entities · Space to repeat {last}",
            DrawingCommand.Select => "Select entities",
            DrawingCommand.Move or DrawingCommand.Copy => $"{Tool}: choose a base point, then a target point",
            DrawingCommand.Rotate or DrawingCommand.Scale when UsesPickedPivot => $"{Tool} around point · Pick the pivot",
            DrawingCommand.Rotate => "Rotate: choose a reference point, then type degrees or pick a target",
            DrawingCommand.Scale => "Scale: choose reference and target points around the selection center",
            DrawingCommand.Mirror => "Mirror: choose two distinct points on the reflection axis",
            DrawingCommand.Array => ArrayPrompt,
            DrawingCommand.Split => SplitPrompt,
            DrawingCommand.Trim => "Pick the portion to trim between visible intersections.",
            DrawingCommand.Extend => "Pick near the end to extend, or enter START or END.",
            DrawingCommand.Offset => OffsetPrompt,
            DrawingCommand.Fillet => FilletPrompt,
            DrawingCommand.Chamfer => ChamferPrompt,
            DrawingCommand.Rectangle => "Rectangle: pick the first corner, then type width and press Tab for height",
            DrawingCommand.Arc => ArcPrompt,
            DrawingCommand.Ellipse or DrawingCommand.EllipticalArc => EllipsePrompt,
            DrawingCommand.Polygon => PolygonPrompt,
            _ when DrawingCommands.IsDimension(Tool) => $"{DimensionGeometry.Mode(DimensionAxis)} dimension · Pick two points, then place the dimension line.",
            DrawingCommand.CenterMark => "Pick the center, then the end of one arm.",
            DrawingCommand.Centerline => "Pick the start and end of the centerline.",
            DrawingCommand.Text => "Text · Pick an insertion point, then type the label",
            _ => $"{Tool}: choose the first point"
        };
        return new(true, true, message, CommandEffect.Tool);
    }

    private CommandResult Edit(DrawingCommand command)
    {
        if (DrawingCommands.IsPathConversion(command)) return ConvertPaths(command, Selection, Expressions);
        if (command == DrawingCommand.Erase)
        {
            if (Drawing is null || !CanErase) return CommandResult.Failure("Select editable entities before erasing");
            var count = Journal.Erase(Drawing, _selection);
            if (count == 0) return CommandResult.Failure("Selection is on a locked layer");
            return CommandResult.Edited($"Erased {count} {(count == 1 ? "entity" : "entities")}");
        }

        var undo = command == DrawingCommand.Undo;
        if (Drawing is null || Journal.Replay(Drawing, undo, out var kind) is not { } description)
            return CommandResult.Failure(undo ? "Nothing to undo" : "Nothing to redo");
        var message = $"{(undo ? "Undid" : "Redid")}: {description}";
        if (kind == DrawingEditJournal.ReplayKind.Geometry) return CommandResult.Edited(message);
        ReturnToSelect();
        if (kind == DrawingEditJournal.ReplayKind.LayerSettings)
        {
            ReplaceSelection([]);
            return new(true, true, message, CommandEffect.LayerSettings);
        }
        if (kind == DrawingEditJournal.ReplayKind.Properties)
        {
            SetSelection(Selection);
            return new(true, true, message, CommandEffect.Properties);
        }
        ReplaceSelection([]);
        return new(true, true, message, CommandEffect.Script);
    }

    private CommandResult Transform(EntityTransformKind kind, IEnumerable<Guid> ids, CadPoint reference, CadPoint target,
        CadPoint? pivot = null, double? value = null)
    {
        if (Drawing is null) return CommandResult.Failure("Open a drawing first.");
        if (!IsFinite(reference) || !IsFinite(target)) return CommandResult.Failure("Point out of range.");
        var selected = ids.ToArray();
        if (Drawing.Views.Count > 0 && Drawing.Layers.Any(l => l.IsLocked))
        {
            var locked = Drawing.Layers.Where(l => l.IsLocked).Select(l => l.Id).ToHashSet();
            var requested = selected.ToHashSet();
            if (Drawing.Entities.Any(e => e.View is { } view && locked.Contains(e.LayerId) &&
                requested.Contains(e.Id) && view.MemberIds.All(requested.Contains)))
                return CommandResult.Failure("Unlock all member layers to transform a complete view.");
        }
        var (count, action) = kind switch
        {
            EntityTransformKind.Move => (Journal.Move(Drawing, selected, reference, target), "Moved"),
            EntityTransformKind.Copy => (Journal.Copy(Drawing, selected, reference, target), "Copied"),
            EntityTransformKind.Rotate => (Journal.Rotate(Drawing, selected, reference, target, pivot, value), "Rotated"),
            EntityTransformKind.Scale => (Journal.Scale(Drawing, selected, reference, target, pivot, value), "Scaled"),
            EntityTransformKind.Mirror => (Journal.Mirror(Drawing, selected, reference, target), "Mirrored"),
            _ => (0, "")
        };
        if (count == 0) return CommandResult.Failure("Transform needs editable entities and two distinct reference points");
        ReturnToSelect();
        return CommandResult.Edited($"{action} {count} {(count == 1 ? "entity" : "entities")}",
            transform: new(kind, selected, reference, target) { Pivot = pivot });
    }

    private CommandResult Toggle(DrawingCommand command)
    {
        if (Layout is not { } layout) return CommandResult.Failure("Select a layout first.");
        (string name, bool enabled) = command switch
        {
            DrawingCommand.Grid => ("Grid", layout.ShowGrid = !layout.ShowGrid),
            DrawingCommand.Snap => ("Grid snap", layout.SnapToGrid = !layout.SnapToGrid),
            DrawingCommand.Osnap => ("Object snap", layout.SnapToObjects = !layout.SnapToObjects),
            DrawingCommand.Ortho => ("Ortho", layout.OrthographicTracking = !layout.OrthographicTracking),
            DrawingCommand.Polar => ("Polar", layout.PolarTracking = !layout.PolarTracking),
            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };
        if (command == DrawingCommand.Ortho && enabled) layout.PolarTracking = false;
        if (command == DrawingCommand.Polar && enabled) layout.OrthographicTracking = false;
        return new(true, true, $"{name} {(enabled ? "on" : "off")}", CommandEffect.Layout);
    }
}
