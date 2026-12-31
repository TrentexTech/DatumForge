using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private bool CollectingVertices => Tool is DrawingCommand.Polyline or DrawingCommand.Spline or DrawingCommand.Bezier;
    private readonly PolylineConstruction _polyline = new();
    public const string NoLayerMessage = "Drawing needs a visible, unlocked layer.";
    public bool NeedsEditableLayer => !IsSelectingTargets && Tool != DrawingCommand.Select && !DrawingCommands.IsModify(Tool)
        && Drawing is not null && Drawing.GetActiveLayer() is null;
    public CadPoint? Anchor { get; private set; }
    public bool HasPendingInput => IsPlacingDraft || Anchor is not null || OffsetDistance is not null ||
        FilletRadius is not null || ChamferSize is not null;
    public CadPoint? ArcStart { get; private set; }
    public IReadOnlyList<CadPoint> Vertices => _polyline.Vertices;
    public bool IsAwaitingText => Tool == DrawingCommand.Text && Anchor is not null || _leaderLanding is not null;
    public TextJustification Justification { get; set; }
    public TextVerticalAlignment VerticalAlignment { get; set; }
    public double LetterHeight { get; set; } = TextGeometry.DefaultHeight;
    public Func<string, double>? MeasureTextInEms { get; set; }
    public double LineHeightInEms { get; set; } = 1;

    public DrawingEntity? PreviewText(string? input)
    {
        if (Tool != DrawingCommand.Text || Anchor is not { } anchor || string.IsNullOrWhiteSpace(input)
            || !double.IsFinite(LetterHeight) || LetterHeight <= 0) return null;
        return CreateText(anchor, input.Trim(), LetterHeight, 0, Justification, VerticalAlignment);
    }

    private TextPlacement MeasurePlacement(string content, TextJustification horizontal, TextVerticalAlignment vertical) =>
        new(horizontal, vertical, MeasureTextInEms?.Invoke(content) ?? TextGeometry.Width(content, 1), LineHeightInEms);

    private DrawingEntity? CreateText(CadPoint anchor, string content, double height, double rotation,
        TextJustification horizontal, TextVerticalAlignment vertical)
    {
        var entity = new DrawingEntity
        {
            Kind = EntityKind.Text,
            Text = content,
            TextHeight = height,
            TextRotationDegrees = rotation,
            TextPlacement = MeasurePlacement(content, horizontal, vertical),
            Points = [anchor]
        };
        TextGeometry.SetAnchor(entity, anchor);
        return EntityProperties.ValidateEdit(entity) is null ? entity : null;
    }

    public void Cancel()
    {
        if (IsPlacingDraft)
        {
            _pendingHole = null;
            _gear = null;
            Tool = DrawingCommand.Select;
        }
        if (UsesPickedPivot) Pivot = null;
        Anchor = null;
        ArcStart = null;
        EllipseAxis = null;
        ArcEllipse = null;
        EllipseStart = null;
        DimensionEnd = null;
        _previousSpan = null;
        _leaderLanding = null;
        _holes = [];
        _dimensionCurve = null;
        FirstAngleLine = _secondAngleLine = null;
        FirstAnglePoint = null;
        _angleRays = null;
        _polyline.Reset();
        _trimCache = null;
        _extendCache = null;
        OffsetDistance = null;
        FilletRadius = null;
        ChamferSize = null;
        _offsetCache = null;
    }

    public CommandResult RemoveLastPolylineVertex()
    {
        if (!CollectingVertices || !_polyline.TryRemoveLast())
            return Publish(CommandResult.Failure("No pending point to remove."));
        Anchor = _polyline.IsActive ? Vertices[^1] : null;
        return Publish(CommandResult.Pending(VertexPathPrompt));
    }

    public string BezierPrompt => Vertices.Count switch
    {
        0 => "Pick start point",
        1 => "Pick first handle · Sets the direction from the start",
        2 => "Pick second handle · Shapes the end",
        _ => "Pick endpoint to finish"
    };

    private string VertexPathPrompt
    {
        get
        {
            if (Tool == DrawingCommand.Bezier) return BezierPrompt;
            var spline = Tool == DrawingCommand.Spline;
            if (Anchor is not { } point) return spline ? "Spline · Pick the first fit point" : "Polyline · Pick the first vertex";
            var label = spline ? "Fit point" : "Vertex";
            return $"{label} {Vertices.Count} at {FormatPoint(point)} · Backspace to remove" +
                (Vertices.Count >= (spline ? 3 : 2) ? " · Enter to finish" : spline ? " · Pick the next fit point" : " · Pick the next vertex") +
                (Vertices.Count >= 3 ? " · Ctrl+Enter to close" : "");
        }
    }

    public CommandResult ClosePolyline() => Publish(FinishClosedPath());

    private CommandResult FinishClosedPath()
    {
        if (Tool == DrawingCommand.Bezier) return CommandResult.Failure(BezierPrompt);
        if (Tool == DrawingCommand.Spline && SplineGeometry.Problem(Vertices) is { } problem)
            return CommandResult.Failure(problem);
        if (!CollectingVertices || Vertices.Distinct().Take(3).Count() < 3)
            return CommandResult.Failure("A closed polyline needs three distinct vertices.");
        if (NeedsEditableLayer) return CommandResult.Failure(NoLayerMessage);
        _polyline.TryAddVertex(Vertices[0]);
        return SubmitInput("", default);
    }

    private CommandResult SubmitInput(string? input, MeasurementContext context)
    {
        if (IsSelectingTargets)
            return string.IsNullOrWhiteSpace(input) ? ConfirmTargets() : CommandResult.Failure(TargetPrompt);
        if (Drawing is null) return CommandResult.Failure("Open a drawing before entering coordinates.");
        if (NeedsEditableLayer) return CommandResult.Failure(NoLayerMessage);
        if (IsAwaitingText)
        {
            var content = input?.Trim();
            return string.IsNullOrEmpty(content)
                ? CommandResult.Failure("Enter text content, or press Escape to cancel.")
                : _leaderLanding is { } landing ? FinishLeader(Anchor!.Value, landing, content)
                : PreviewText(content) is { } preview
                    ? AddEntity(preview)
                    : CommandResult.Failure("Check the text height and insertion point.");
        }
        if (Tool == DrawingCommand.Select)
            return CommandResult.Failure("Choose a drawing or modify tool before entering coordinates.");
        if (_pendingHole is { } hole && string.IsNullOrWhiteSpace(input)) return HolePoint(hole.Center);
        if (_gear is { } gear && string.IsNullOrWhiteSpace(input))
            return Anchor is { } center ? GearPoint(center, gear.Spec.Degrees) : GearPoint(gear.Spec.Center, null);
        if (Tool == DrawingCommand.Extend && ParseExtendEnd(input) is { } atStart)
            return ExtendAt(null, atStart);
        if (ContinuingDimension && string.IsNullOrWhiteSpace(input))
        {
            Cancel();
            return new(true, true, "Dimension chain finished");
        }
        if (DimensionEnd is not null && string.IsNullOrWhiteSpace(input)) return FinishDimension(null);
        if (PlacingAngle && string.IsNullOrWhiteSpace(input)) return FinishAngle(null);
        if (PickingAngleLine && input?.Trim() is { } line && Expressions.IsEntity(line))
            return BeginAngleLine(Expressions.Entity(line));
        if (DrawingCommands.IsRadialDimension(Tool))
        {
            if (_dimensionCurve is not null && string.IsNullOrWhiteSpace(input)) return FinishRadialDimension(null);
            if (_dimensionCurve is null && input?.Trim() is { } name && Expressions.IsEntity(name))
                return BeginRadialDimension(Expressions.Entity(name));
        }
        if (Tool == DrawingCommand.Bezier && string.IsNullOrWhiteSpace(input))
            return CommandResult.Failure(BezierPrompt);
        if (Tool == DrawingCommand.Spline && string.IsNullOrWhiteSpace(input))
            return SplineGeometry.Problem(Vertices) is { } problem
                ? CommandResult.Failure(problem)
                : AddEntity(EntityKind.Spline, [.. Vertices]);
        if (Tool == DrawingCommand.Polyline && string.IsNullOrWhiteSpace(input))
            return _polyline.TryComplete(out var vertices)
                ? AddEntity(EntityKind.Polyline, vertices)
                : CommandResult.Failure("A polyline needs at least two distinct vertices.");

        if (!string.IsNullOrWhiteSpace(input))
            input = Expressions.ResolveInput(input, Tool == DrawingCommand.Chamfer || Tool == DrawingCommand.Rectangle && CanMeasure);
        if (Tool == DrawingCommand.Chamfer && IsMeasurementText(input, true))
        {
            if (ParseChamferDistances(input!) is not { } distances) return CommandResult.Failure(ChamferDistancePrompt);
            ChamferSize = distances;
            return CommandResult.Pending(ChamferPrompt);
        }
        if (Tool == DrawingCommand.Fillet && TryNumber(input!, out var filletRadius))
        {
            if (filletRadius <= 0) return CommandResult.Failure(FilletRadiusPrompt);
            FilletRadius = filletRadius;
            return CommandResult.Pending(FilletPrompt);
        }
        if (Tool == DrawingCommand.Offset && TryNumber(input!, out var spacing))
        {
            if (spacing <= 0) return CommandResult.Failure(OffsetDistancePrompt);
            OffsetDistance = spacing;
            return CommandResult.Pending(OffsetPrompt);
        }
        if (PlacingAngle && TryNumber(input!, out var radius)) return FinishAngle(context.Pointer, radius);
        if (CanMeasure && IsMeasurementText(input, Tool == DrawingCommand.Rectangle))
        {
            if (DimensionEnd is not null)
                return TryNumber(input!, out var offset) ? FinishDimension(null, offset)
                    : CommandResult.Failure("Enter a signed offset or a placement point.");
            var target = ResolveMeasurement(input!, context, out var message);
            return target is null ? CommandResult.Failure(message!) :
                ProcessPoint(target.Value.Point, target.Value.Distance, target.Value.TransformValue);
        }

        return CoordinateParser.TryResolve(input, Anchor ?? PlacementCenter, out var point, out var error)
            ? ProcessPoint(point)
            : CommandResult.Failure(error);
    }

    private static bool IsFinite(CadPoint point) => double.IsFinite(point.X) && double.IsFinite(point.Y);

    private CommandResult ProcessPoint(CadPoint point, double? distance = null, double? transformValue = null)
    {
        if (IsSelectingTargets) return CommandResult.Failure(TargetPrompt);
        if (Drawing is null) return CommandResult.Failure("Open a drawing before entering coordinates.");
        if (NeedsEditableLayer) return CommandResult.Failure(NoLayerMessage);
        if (!IsFinite(point)) return CommandResult.Failure("Point out of range.");
        if (Tool == DrawingCommand.Select) return CommandResult.Failure("Choose a drawing or modify tool before entering coordinates.");
        if (IsPlacingHole) return HolePoint(point);
        if (IsPlacingGear) return GearPoint(point, transformValue);
        if (Tool == DrawingCommand.Leader) return LeaderPoint(point);
        if (Tool == DrawingCommand.Split) return SplitAt(point);
        if (Tool == DrawingCommand.Trim) return TrimAt(point);
        if (Tool == DrawingCommand.Extend) return ExtendAt(point);
        if (Tool == DrawingCommand.Offset) return OffsetAt(point, OffsetDistance);
        if (Tool == DrawingCommand.Fillet) return FilletAt(point, FilletRadius);
        if (Tool == DrawingCommand.Chamfer) return ChamferAt(point, ChamferSize);
        if (Tool == DrawingCommand.Array) return ArrayPoint(point);
        if (Tool == DrawingCommand.Stretch) return StretchPoint(point);
        if (DrawingCommands.IsAngularDimension(Tool)) return ProcessAnglePoint(point);
        if (DrawingCommands.IsRadialDimension(Tool))
        {
            if (_dimensionCurve is not null) return FinishRadialDimension(point);
            return FindDimensionCurve(point, DistanceTolerance) is { } pick
                ? BeginRadialDimension(pick.Source) : CommandResult.Failure(RadialPrompt);
        }
        if (DrawingCommands.TransformKind(Tool) is { } transform)
        {
            if (_selection.Count == 0) return CommandResult.Failure("Select entities before entering transform coordinates.");
            if (UsesPickedPivot)
            {
                if (Pivot is not { } pivot)
                {
                    Pivot = Anchor = point;
                    return CommandResult.Pending($"Pivot set to {FormatPoint(point)} · Pick a reference away from the pivot");
                }
                if (EntityGeometry.Distance(pivot, point) < 1e-9)
                    return CommandResult.Failure(PickingPivotReference
                        ? "Choose a reference away from the pivot."
                        : "Choose a target away from the pivot.");
                if (PickingPivotReference)
                {
                    Anchor = point;
                    return CommandResult.Pending(Tool == DrawingCommand.Scale
                        ? "Pick a target or type a positive scale factor and press Enter."
                        : "Pick a target or type a signed angle and press Enter.");
                }
            }
            if (Anchor is not { } reference)
            {
                Anchor = point;
                if (Tool is DrawingCommand.Move or DrawingCommand.Copy)
                    return CommandResult.Pending($"{Tool} from {FormatPoint(point)} · Pick a target or enter a distance.");
                if (Tool == DrawingCommand.Mirror)
                    return CommandResult.Pending($"Axis start set to {FormatPoint(point)} · Pick a second point to reflect the selection.");
                return CommandResult.Pending($"Reference point set to {FormatPoint(point)}; enter the target point.");
            }
            if (Tool == DrawingCommand.Mirror && EntityGeometry.Distance(reference, point) < 1e-9)
                return CommandResult.Failure("Pick a second point away from the axis start.");
            return Transform(transform, _selection, reference, point, UsesPickedPivot ? Pivot : null, transformValue);
        }

        if (Tool == DrawingCommand.Text)
        {
            Anchor = point;
            return CommandResult.Pending($"Text insertion point set to {FormatPoint(point)}; enter the text content.");
        }
        if (Tool == DrawingCommand.Arc) return ProcessArcPoint(point);
        if (Tool is DrawingCommand.Ellipse or DrawingCommand.EllipticalArc) return EllipsePoint(point, distance);
        if (Tool == DrawingCommand.Polygon) return PolygonPoint(point);
        if (Tool == DrawingCommand.Bezier && Vertices.Count == 3)
        {
            List<CadPoint> controls = [.. Vertices, point];
            return BezierGeometry.Problem(controls) is { } curveProblem
                ? CommandResult.Failure(curveProblem)
                : AddEntity(EntityKind.Bezier, controls);
        }
        if (CollectingVertices)
        {
            if (!_polyline.TryAddVertex(point, allowRepeated: Tool == DrawingCommand.Bezier))
                return CommandResult.Failure(Tool == DrawingCommand.Spline
                    ? "Choose a point different from the previous fit point."
                    : "Choose a point different from the previous polyline vertex.");
            Anchor = point;
            return CommandResult.Pending(VertexPathPrompt);
        }

        if (Anchor is not { } first)
        {
            Anchor = point;
            return CommandResult.Pending($"First point set to {FormatPoint(point)}; enter the next point.");
        }

        if (DrawingCommands.IsDimension(Tool)) return ProcessDimensionPoint(point);
        var radius = distance ?? EntityGeometry.Distance(first, point);
        if (ShapeProblem(point, radius) is { } problem) return CommandResult.Failure(problem);
        return Tool switch
        {
            DrawingCommand.Circle => AddEntity(EntityKind.Circle, [first, point], radius),
            DrawingCommand.Rectangle => AddEntity(EntityKind.Rectangle, RectangleGeometry.FromOppositeCorners(first, point).ToList(), radius),
            DrawingCommand.CenterMark => AddEntity(EntityKind.CenterMark, [first, point]),
            DrawingCommand.Centerline => AddEntity(EntityKind.Centerline, [first, point]),
            DrawingCommand.Line => AddEntity(EntityKind.Line, [first, point], radius),
            _ => CommandResult.Failure("Choose a drawing tool.")
        };
    }

    private string? ShapeProblem(CadPoint point, double distance)
    {
        // Hypot can return a finite length whose square overflows downstream
        // projection and hit tests. Enforce the same range as typed distances.
        if (!double.IsFinite(distance * distance)) return "Distance out of range.";
        return Tool switch
        {
            DrawingCommand.Circle when distance == 0 => "Choose a point away from the circle center.",
            DrawingCommand.Rectangle when Anchor is { } first && (first.X == point.X || first.Y == point.Y) =>
                "A rectangle needs nonzero width and height.",
            DrawingCommand.CenterMark or DrawingCommand.Centerline when Anchor == point =>
                "Choose two distinct points.",
            DrawingCommand.CenterMark when Anchor is { } center && !CenterGeometry.Tips(center, point).All(IsFinite) =>
                "Center mark is out of range.",
            DrawingCommand.Line when Anchor == point => "A line needs two distinct points.",
            _ => null
        };
    }

    // Validate the resolved pointer target without advancing the command or touching the journal.
    public string? ConstructionPointProblem(CadPoint point, DrawingEntity? dimensionSource, double? distance)
    {
        if (Drawing is null) return "Open a drawing before entering coordinates.";
        if (NeedsEditableLayer) return NoLayerMessage;
        if (!IsFinite(point)) return "Point out of range.";
        if (_gear is { } gear)
            return gear.Spec.PlacementProblem(Anchor ?? point, gear.Clearance, DistanceTolerance);
        if (PickingAngleLine)
            return dimensionSource is null ? AngularPrompt : AngleLineProblem(dimensionSource, out _);
        if (DrawingCommands.IsRadialDimension(Tool) && _dimensionCurve is null)
            return dimensionSource is null || !CanDimensionCurve(dimensionSource) ? RadialPrompt : null;
        if (Tool == DrawingCommand.Polygon)
            return Anchor is { } anchor ? Polygon.Build(anchor, point, out _) : Polygon.Problem;
        if (Anchor is not { } first) return null;
        if (Tool is DrawingCommand.Ellipse or DrawingCommand.EllipticalArc) return EllipseProblem(point, distance, out _);
        if (DrawingCommands.IsAngularDimension(Tool) && !PlacingAngle)
            return AnglePointProblem(point, out _);
        if (DrawingCommands.IsDimension(Tool))
        {
            if (TryPendingDimension(point, out _)) return null;
            if (PlacingAngle) return "Choose a point away from the vertex";
            if (DrawingCommands.IsRadialDimension(Tool)) return "Choose a point away from the center";
            return DimensionEnd is null ? DimensionError : "Dimension placement out of range.";
        }
        return Tool switch
        {
            DrawingCommand.Arc when ArcStart is null && point == first => "Choose a point different from the arc start.",
            DrawingCommand.Arc when ArcStart is not null && !TryPendingArc(point, out _, out _) =>
                "An arc needs three distinct, non-collinear points.",
            DrawingCommand.Bezier when Vertices.Count == 3 => BezierGeometry.Problem([.. Vertices, point]),
            DrawingCommand.Spline when point == first => "Choose a point different from the previous fit point.",
            DrawingCommand.Polyline when point == first => "Choose a point different from the previous polyline vertex.",
            DrawingCommand.Line or DrawingCommand.Circle or DrawingCommand.Rectangle =>
                ShapeProblem(point, distance ?? EntityGeometry.Distance(first, point)),
            _ => null
        };
    }

    public string ArcPointPrompt => (ArcOrder, ArcStart) switch
    {
        (ArcPointOrder.StartEndMid, null) or (ArcPointOrder.StartMidEnd, not null) => "Pick end point",
        _ => "Pick a point on the arc"
    };

    public bool TryPendingArc(CadPoint candidate, out CadArc arc, out (CadPoint Start, CadPoint Mid, CadPoint End) points)
    {
        arc = default;
        points = default;
        if (ArcStart is not { } start || Anchor is not { } second) return false;
        points = ArcOrder == ArcPointOrder.StartEndMid ? (start, candidate, second) : (start, second, candidate);
        return ArcGeometry.TryCreate(points.Start, points.Mid, points.End, out arc);
    }

    private CommandResult ProcessArcPoint(CadPoint point)
    {
        if (Anchor is not { } previous)
        {
            Anchor = point;
            return CommandResult.Pending($"Arc start set to {FormatPoint(point)}. {ArcPointPrompt}.");
        }
        if (ArcStart is null)
        {
            if (point == previous) return CommandResult.Failure("Choose a point different from the arc start.");
            ArcStart = previous;
            Anchor = point;
            return CommandResult.Pending($"Second point set to {FormatPoint(point)}. {ArcPointPrompt}.");
        }
        if (!TryPendingArc(point, out var arc, out var points))
            return CommandResult.Failure("An arc needs three distinct, non-collinear points.");
        return AddEntity(EntityKind.Arc, [points.Start, points.Mid, points.End], arc.Radius);
    }

    private CommandResult AddEntity(EntityKind kind, List<CadPoint> points, double radius = 0, string? text = null,
        double dimensionOffset = 0, DimensionKind dimensionKind = DimensionKind.Linear,
        double ellipseStart = 0, double ellipseSweep = 0, int holeCount = 0)
    {
        return AddEntity(new DrawingEntity
        {
            Kind = kind,
            Points = points,
            Radius = radius,
            EllipseStart = ellipseStart,
            EllipseSweep = ellipseSweep,
            DimensionKind = dimensionKind,
            DimensionAxisDegrees = kind == EntityKind.Dimension ? DimensionAxis : null,
            DimensionOffset = dimensionOffset,
            HoleCount = holeCount,
            Text = text
        });
    }

    private CommandResult AddEntity(DrawingEntity entity)
    {
        var layer = Drawing!.GetActiveLayer();
        if (layer is null) return CommandResult.Failure(NoLayerMessage);
        entity.LayerId = layer.Id;
        InheritView(entity);
        Drawing.Entities.Add(entity);
        Journal.RecordEntityAdded(Drawing, entity);
        Cancel();
        return CommandResult.Edited($"Created {entity.Kind}", entity);
    }

    public static string FormatPoint(CadPoint point) =>
        $"{DraftingNumbers.Compact(point.X)},{DraftingNumbers.Compact(point.Y)}";
}
