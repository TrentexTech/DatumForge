using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

public sealed partial class DrawingEditJournal
{
    private readonly Dictionary<Guid, JournalState> _states = [];

    public bool CanUndo(Guid drawingId) => StateFor(drawingId).Undo.Count > 0;
    public bool CanRedo(Guid drawingId) => StateFor(drawingId).Redo.Count > 0;
    public bool CanRedo(DrawingDocument drawing) => StateFor(drawing.Id).Redo.TryPeek(out var edit) &&
        (edit is not DeleteLayerEdit deletion || deletion.CanRedo(drawing));
    public void Clear(Guid drawingId) => _states.Remove(drawingId);

    internal void ChangeStyle(DrawingDocument drawing, DimensionStyle style)
    {
        var edit = new StyleEdit(drawing.DimensionStyle, style);
        edit.Redo(drawing);
        Push(drawing, edit);
    }

    private sealed record StyleEdit(DimensionStyle Before, DimensionStyle After) : IDrawingEdit
    {
        public string Description => "Dimension style";
        public void Undo(DrawingDocument drawing) => drawing.DimensionStyle = Before;
        public void Redo(DrawingDocument drawing) => drawing.DimensionStyle = After;
    }

    public void RecordEntityAdded(DrawingDocument drawing, DrawingEntity entity, string action = "Create")
    {
        Push(drawing, new AddEntityEdit(Clone(entity), action), drawing.Entities.LastOrDefault() == entity ? 1 : 0);
    }

    public int Erase(DrawingDocument drawing, IEnumerable<Guid> entityIds)
    {
        var requestedIds = entityIds.ToHashSet();
        var lockedLayerIds = drawing.Layers.Where(layer => layer.IsLocked).Select(layer => layer.Id).ToHashSet();
        var removed = drawing.Entities
            .Select((entity, index) => new IndexedEntity(index, entity))
            .Where(item => requestedIds.Contains(item.Entity.Id) && item.Entity.IsViewVisible && !lockedLayerIds.Contains(item.Entity.LayerId))
            .Select(item => new IndexedEntity(item.Index, Clone(item.Entity)))
            .ToArray();

        if (removed.Length == 0) return 0;
        var edit = WithHatchChanges(drawing, new EraseEntitiesEdit(removed), removed.Select(r => r.Entity.Id).ToHashSet());
        edit.Redo(drawing);
        Push(drawing, edit);
        return removed.Length;
    }

    public bool DeleteLayer(DrawingDocument drawing, Guid layerId, Guid? moveToLayerId = null, bool deleteObjects = false)
    {
        var index = drawing.Layers.FindIndex(layer => layer.Id == layerId);
        if (index < 0 || drawing.Layers.Count <= 1 || drawing.Layers[index].IsLocked) return false;
        if (moveToLayerId is { } target && (deleteObjects || target == layerId ||
            !drawing.Layers.Any(layer => layer.Id == target && layer.IsVisible && !layer.IsLocked))) return false;

        IDrawingEdit? contents = null;
        if (moveToLayerId is { } destination)
        {
            var original = drawing.Entities.Where(entity => entity.LayerId == layerId)
                .ToDictionary(entity => entity.Id, entity => entity.LayerId);
            contents = new ChangeLayerEdit(original, destination);
        }
        else if (deleteObjects)
        {
            var removed = drawing.Entities.Select((entity, i) => new IndexedEntity(i, entity))
                .Where(item => item.Entity.LayerId == layerId)
                .Select(item => new IndexedEntity(item.Index, Clone(item.Entity))).ToArray();
            contents = WithHatchChanges(drawing, new EraseEntitiesEdit(removed), removed.Select(r => r.Entity.Id).ToHashSet());
        }
        else if (drawing.Entities.Any(entity => entity.LayerId == layerId)) return false;

        var edit = new DeleteLayerEdit(drawing.Layers[index], index, contents);
        edit.Redo(drawing);
        Push(drawing, edit);
        return true;
    }

    public int MoveToLayer(DrawingDocument drawing, IEnumerable<Guid> entityIds, Guid destinationId)
    {
        var editable = drawing.Layers.Where(layer => layer.IsVisible && !layer.IsLocked)
            .Select(layer => layer.Id).ToHashSet();
        if (!editable.Contains(destinationId)) return 0;

        var requested = entityIds.ToHashSet();
        var originalLayers = new Dictionary<Guid, Guid>();
        foreach (var entity in drawing.Entities)
        {
            if (!entity.IsViewVisible || !requested.Contains(entity.Id) || entity.LayerId == destinationId || !editable.Contains(entity.LayerId))
                continue;
            originalLayers.Add(entity.Id, entity.LayerId);
            entity.LayerId = destinationId;
        }

        if (originalLayers.Count > 0) Push(drawing, new ChangeLayerEdit(originalLayers, destinationId));
        return originalLayers.Count;
    }

    public int Move(DrawingDocument drawing, IEnumerable<Guid> entityIds, CadPoint reference, CadPoint target)
    {
        var entities = EditableEntities(drawing, entityIds).ToArray();
        return CommitTransform(drawing, entities, "Move", TranslatedCopies(entities, reference, target));
    }

    internal void Stretch(DrawingDocument drawing, DrawingEntity[] sources, DrawingEntity[] changes) =>
        CommitTransform(drawing, sources, "Stretch", changes);

    public int Copy(DrawingDocument drawing, IEnumerable<Guid> entityIds, CadPoint reference, CadPoint target)
    {
        var copies = TranslatedCopies(EditableEntities(drawing, entityIds).ToArray(), reference, target);
        return AppendCopies(drawing, "Copy", copies);
    }

    internal int AppendCopies(DrawingDocument drawing, string action, DrawingEntity[] copies, int? groupSize = null)
    {
        if (copies.Length == 0) return 0;
        HatchLinks.AssignCopyIds(copies, groupSize ?? copies.Length);
        drawing.Entities.AddRange(copies);
        Push(drawing, new AddEntitiesEdit(action, copies.Select(Clone).ToArray()), copies.Length);
        return copies.Length;
    }

    internal static DrawingEntity[] TranslatedCopies(DrawingEntity[] entities, CadPoint reference, CadPoint target)
    {
        var dx = target.X - reference.X;
        var dy = target.Y - reference.Y;
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return [];
        return TransformedCopies(entities, entity =>
        {
            for (var i = 0; i < entity.Points.Count; i++)
            {
                var point = entity.Points[i];
                entity.Points[i] = new CadPoint(point.X + dx, point.Y + dy);
            }
        }, view => view with { Origin = view.Origin is { } p ? new(p.X + dx, p.Y + dy) : null });
    }

    public int Rotate(DrawingDocument drawing, IEnumerable<Guid> entityIds, CadPoint reference, CadPoint target,
        CadPoint? pivot = null)
    {
        var entities = EditableEntities(drawing, entityIds).ToArray();
        if ((pivot ?? EntityGeometry.SelectionCenter(entities)) is not { } center) return 0;
        var after = RotatedCopies(entities, center, reference, target);
        return CommitTransform(drawing, entities, "Rotate", after);
    }

    internal static DrawingEntity[] RotatedCopies(DrawingEntity[] entities, CadPoint center, CadPoint reference, CadPoint target) =>
        RotatedCopies(entities, center, EntityGeometry.AngleBetween(center, reference, target));

    internal static DrawingEntity[] RotatedCopies(DrawingEntity[] entities, CadPoint center, double angle)
    {
        if (!double.IsFinite(angle) || Math.Abs(angle) < 1e-9) return [];
        var (sine, cosine) = Math.SinCos(angle);
        CadPoint RotatePoint(CadPoint point)
        {
            var x = point.X - center.X;
            var y = point.Y - center.Y;
            return new(center.X + x * cosine - y * sine, center.Y + x * sine + y * cosine);
        }
        return TransformedCopies(entities, entity =>
        {
            for (var i = 0; i < entity.Points.Count; i++)
                entity.Points[i] = RotatePoint(entity.Points[i]);
            if (entity.DimensionAxisDegrees is { } axis)
                DimensionGeometry.SetAxis(entity, axis + angle * 180 / Math.PI);
            if (entity.Hatch is { } hatch)
                entity.Hatch = hatch with { Angle = TextGeometry.NormalizeDegrees(hatch.Angle + angle * 180 / Math.PI) };
            if (entity.Kind == EntityKind.Text)
                entity.TextRotationDegrees = TextGeometry.NormalizeDegrees(
                    entity.TextRotationDegrees + angle * 180 / Math.PI);
        }, view => view with
        {
            Origin = view.Origin is { } p ? RotatePoint(p) : null,
            RotationDegrees = TextGeometry.NormalizeDegrees(view.RotationDegrees + angle * 180 / Math.PI)
        });
    }

    public int Scale(DrawingDocument drawing, IEnumerable<Guid> entityIds, CadPoint reference, CadPoint target,
        CadPoint? pivot = null)
    {
        var entities = EditableEntities(drawing, entityIds).ToArray();
        if ((pivot ?? EntityGeometry.SelectionCenter(entities)) is not { } center) return 0;
        var after = ScaledCopies(entities, center, reference, target);
        return CommitTransform(drawing, entities, "Scale", after);
    }

    internal static DrawingEntity[] ScaledCopies(DrawingEntity[] entities, CadPoint center, CadPoint reference, CadPoint target) =>
        ScaledCopies(entities, center, EntityGeometry.ScaleBetween(center, reference, target));

    internal static DrawingEntity[] ScaledCopies(DrawingEntity[] entities, CadPoint center, double factor, bool detail = false)
    {
        if (!double.IsFinite(factor) || factor <= 0 || Math.Abs(factor - 1) < 1e-9) return [];
        return TransformedCopies(entities, entity =>
        {
            for (var i = 0; i < entity.Points.Count; i++)
                entity.Points[i] = EntityGeometry.ScalePoint(center, entity.Points[i], factor);
            entity.Radius *= factor;
            entity.DimensionOffset *= factor;
            if (entity.Hatch is { } hatch) entity.Hatch = hatch with { Spacing = hatch.Spacing * factor };
            if (entity.Kind == EntityKind.Text)
                entity.TextHeight = TextGeometry.Height(entity) * factor;
        }, detail ? null : view => view with
        {
            Origin = view.Origin is { } p ? EntityGeometry.ScalePoint(center, p, factor) : null,
            Scale = view.Scale * factor
        });
    }

    public int Mirror(DrawingDocument drawing, IEnumerable<Guid> entityIds, CadPoint axisStart, CadPoint axisEnd)
    {
        var entities = EditableEntities(drawing, entityIds).ToArray();
        return CommitTransform(drawing, entities, "Mirror", MirroredCopies(entities, axisStart, axisEnd));
    }

    internal static DrawingEntity[] MirroredCopies(DrawingEntity[] entities, CadPoint axisStart, CadPoint axisEnd)
    {
        var length = EntityGeometry.Distance(axisStart, axisEnd);
        if (!double.IsFinite(length) || length < 1e-9) return [];

        return TransformedCopies(entities, entity =>
        {
            if (entity.Hatch is { } hatch)
                entity.Hatch = hatch with { Angle = TextGeometry.MirroredRotation(hatch.Angle, axisStart, axisEnd) + 180 };
            if (entity.Kind == EntityKind.Dimension)
            {
                // A reflection reverses orientation. Keep the same measured sector.
                if (entity.DimensionKind == DimensionKind.Angular) entity.Points.Reverse();
                entity.DimensionOffset = -entity.DimensionOffset;
                if (entity.DimensionAxisDegrees is { } axis)
                    DimensionGeometry.SetAxis(entity, TextGeometry.MirroredRotation(axis, axisStart, axisEnd));
            }
            if (entity.Kind == EntityKind.EllipticalArc)
            {
                entity.EllipseStart = ArcGeometry.NormalizePositive(-entity.EllipseStart);
                entity.EllipseSweep = -entity.EllipseSweep;
            }
            if (entity.Kind == EntityKind.Text)
            {
                var anchor = TextGeometry.Anchor(entity);
                entity.TextRotationDegrees = TextGeometry.MirroredRotation(
                    entity.TextRotationDegrees, axisStart, axisEnd);
                TextGeometry.SetAnchor(entity, EntityGeometry.ReflectAcrossLine(anchor, axisStart, axisEnd));
                return;
            }
            for (var i = 0; i < entity.Points.Count; i++)
                entity.Points[i] = EntityGeometry.ReflectAcrossLine(entity.Points[i], axisStart, axisEnd);
        }, view => view with
        {
            Origin = view.Origin is { } p ? EntityGeometry.ReflectAcrossLine(p, axisStart, axisEnd) : null,
            RotationDegrees = TextGeometry.MirroredRotation(view.RotationDegrees, axisStart, axisEnd)
        });
    }

    internal DrawingEntity ApplyCorner(DrawingDocument drawing, string action, DrawingEntity first,
        DrawingEntity? second, DrawingEntity join)
    {
        // A pair of lines keeps both IDs. A single path keeps its ID on the first portion.
        var before = drawing.Entities.Where(e => e.Id == first.Id || e.Id == second?.Id).Select(Clone).ToArray();
        var pair = before.Length == 2;
        first.View = before.First(e => e.Id == first.Id).View;
        if (second != null) second.View = pair ? before.First(e => e.Id == second.Id).View : first.View;
        if (before.All(e => e.View?.Id == first.View?.Id)) join.View = first.View;
        var changes = new TransformEntitiesEdit(action, before, pair ? [first, second!] : [first]);
        var additions = new AddEntitiesEdit("Create", !pair && second is not null ? [second, join] : [join]);
        var edit = new CornerEdit(changes, additions, pair ? $"{action} two lines" : $"{action} {before[0].Kind}");
        CommitPathEdit(drawing, edit, before.Select(e => e.Id), second is null ? [first, join] : [first, second, join]);
        return drawing.Entities[^1];
    }

    private sealed record CornerEdit(TransformEntitiesEdit Changes, AddEntitiesEdit Additions, string Description) : IDrawingEdit
    {
        public void Undo(DrawingDocument drawing)
        {
            Additions.Undo(drawing);
            Changes.Undo(drawing);
        }

        public void Redo(DrawingDocument drawing)
        {
            Changes.Redo(drawing);
            Additions.Redo(drawing);
        }
    }

    internal void ReplacePath(DrawingDocument drawing, string action, DrawingEntity source, DrawingEntity first, DrawingEntity? second)
    {
        first.View = source.View;
        if (second != null) second.View = source.View;
        var edit = new PathEdit(action, source.Clone(), first, second);
        CommitPathEdit(drawing, edit, [source.Id], second is null ? [first] : [first, second]);
    }

    private sealed record PathEdit(string Action, DrawingEntity Original, DrawingEntity First, DrawingEntity? Second) : IDrawingEdit
    {
        public string Description => $"{Action} {Original.Kind}";

        public void Undo(DrawingDocument drawing)
        {
            if (Second is not null) drawing.Entities.RemoveAll(e => e.Id == Second.Id);
            ApplySnapshot(drawing.Entities.First(e => e.Id == Original.Id), Original);
        }

        public void Redo(DrawingDocument drawing)
        {
            var index = drawing.Entities.FindIndex(e => e.Id == Original.Id);
            ApplySnapshot(drawing.Entities[index], First);
            if (Second is not null) drawing.Entities.Insert(index + 1, Second.Clone());
        }
    }

    public string? Undo(DrawingDocument drawing) => Replay(drawing, true, out _);
    public string? Redo(DrawingDocument drawing) => Replay(drawing, false, out _);

    internal enum ReplayKind { Geometry, Script, Properties, LayerSettings }

    internal string? Replay(DrawingDocument drawing, bool undo, out ReplayKind kind)
    {
        kind = ReplayKind.Geometry;
        var state = StateFor(drawing.Id);
        var source = undo ? state.Undo : state.Redo;
        if (!source.TryPeek(out var edit) || (!undo && !CanRedo(drawing))) return null;
        if (undo) edit.Undo(drawing);
        else edit.Redo(drawing);
        if (edit is BatchEdit) kind = ReplayKind.Script;
        if (edit is LayerSettingsEdit) kind = ReplayKind.LayerSettings;
        if (edit is StyleEdit or TransformEntitiesEdit { IsPropertyEdit: true }) kind = ReplayKind.Properties;
        drawing.GeometryChanged();
        source.Pop();
        (undo ? state.Redo : state.Undo).Push(edit);
        return edit.Description;
    }

    private void Push(DrawingDocument drawing, IDrawingEdit edit, int appended = 0)
    {
        drawing.GeometryChanged(appended);
        var state = StateFor(drawing.Id);
        state.Undo.Push(edit);
        state.Redo.Clear();
    }

    private static DrawingEntity[] TransformedCopies(DrawingEntity[] entities, Action<DrawingEntity> transform,
        Func<DrawingView, DrawingView>? transformView = null)
    {
        // Validate the entire selection before changing any live geometry or undo state.
        var after = entities.Select(Clone).ToArray();
        var whole = transformView == null ? null : entities.Where(e => e.View != null)
            .GroupBy(e => e.View!).Where(g => g.Count() == g.Key.MemberIds.Length)
            .ToDictionary(g => g.Key.Id, g => transformView(g.Key));
        for (var i = 0; i < after.Length; i++)
        {
            var entity = after[i];
            RectangleGeometry.Normalize(entity);
            transform(entity);
            if (entity.View is { } old && whole != null && whole.TryGetValue(old.Id, out var view))
            {
                if (!double.IsFinite(view.Scale) || view.Scale <= 0 ||
                    view.Origin is { } p && (!double.IsFinite(p.X) || !double.IsFinite(p.Y))) return [];
                entity.View = view;
                if (old.Scale != view.Scale) AdjustPaperSize(entities[i], entity, old.Scale, view.Scale);
            }
            if (!HasFiniteGeometry(entity)) return [];
        }
        return after;
    }

    private static void AdjustPaperSize(DrawingEntity source, DrawingEntity copy, double previous, double scale)
    {
        if (copy.Kind is EntityKind.Dimension or EntityKind.Leader)
            copy.MeasurementScale *= scale / previous;
        if (copy.Kind == EntityKind.Hatch && copy.Hatch != null)
            copy.Hatch = copy.Hatch with { Spacing = source.Hatch!.Spacing };
        if (copy.Kind != EntityKind.Text) return;
        var anchor = TextGeometry.Anchor(copy);
        copy.TextHeight = TextGeometry.Height(source);
        TextGeometry.SetAnchor(copy, anchor);
        copy.View!.RefreshCaption(copy);
    }

    internal int TransformView(DrawingDocument drawing, DrawingEntity[] members, double value, bool rotate)
    {
        var view = members[0].View!;
        var center = view.Origin!.Value;
        var changes = rotate
            ? RotatedCopies(members, center, (TextGeometry.NormalizeDegrees(value) - view.RotationDegrees) * Math.PI / 180)
            : ScaledCopies(members, center, value / view.Scale);
        return CommitTransform(drawing, members, rotate ? "Rotate view" : "Rescale view", changes);
    }

    private int CommitTransform(DrawingDocument drawing, DrawingEntity[] entities, string description, DrawingEntity[] after)
    {
        if (after.Length == 0) return 0;
        var count = entities.Length;
        DraftLinks.Expand(drawing, ref entities, ref after);
        HatchLinks.Expand(drawing, ref entities, ref after);
        var before = entities.Select(Clone).ToArray();
        for (var i = 0; i < entities.Length; i++) ApplySnapshot(entities[i], after[i]);
        Push(drawing, new TransformEntitiesEdit(description, before, after));
        return count;
    }

    internal void ApplyProperties(DrawingDocument drawing, DrawingEntity[] originals, DrawingEntity[] changes)
    {
        DraftLinks.Expand(drawing, ref originals, ref changes);
        HatchLinks.Expand(drawing, ref originals, ref changes);
        var before = originals.Select(Clone).ToArray();
        for (var i = 0; i < changes.Length; i++) ApplySnapshot(originals[i], changes[i]);
        Push(drawing, new TransformEntitiesEdit("Edit properties of", before, changes, IsPropertyEdit: true));
    }

    internal static bool SameEntity(DrawingEntity a, DrawingEntity b) =>
        a.Id == b.Id && a.Kind == b.Kind && a.LayerId == b.LayerId && a.Radius == b.Radius && a.View == b.View &&
        a.MeasurementScale == b.MeasurementScale && a.ViewCaption == b.ViewCaption && a.Marker == b.Marker && a.IsReference == b.IsReference &&
        a.EllipseStart == b.EllipseStart && a.EllipseSweep == b.EllipseSweep &&
        a.Text == b.Text && a.TextHeight == b.TextHeight && a.TextRotationDegrees == b.TextRotationDegrees &&
        a.TextPlacement == b.TextPlacement && a.Attachment == b.Attachment && a.Hatch == b.Hatch &&
        a.HoleCount == b.HoleCount && a.DimensionKind == b.DimensionKind && a.DimensionAxisDegrees == b.DimensionAxisDegrees && a.DimensionOffset == b.DimensionOffset &&
        a.Points.SequenceEqual(b.Points);

    private static bool HasFiniteGeometry(DrawingEntity entity) =>
        entity.MeasurementScale > 0 && double.IsFinite(entity.MeasurementScale) &&
        double.IsFinite(entity.Radius) && double.IsFinite(entity.TextHeight) && double.IsFinite(entity.TextRotationDegrees)
        && entity.Points.All(point => double.IsFinite(point.X) && double.IsFinite(point.Y))
        && (entity.Kind != EntityKind.Bezier || BezierGeometry.Problem(entity.Points) is null)
        && (entity.Kind != EntityKind.Hatch || HatchGeometry.Problem(entity) is null)
        && (entity.Kind != EntityKind.Spline || SplineGeometry.Problem(entity.Points) is null)
        && (entity.Kind != EntityKind.EllipticalArc || CadEllipse.TryCreate(entity, out _))
        && (entity.Kind != EntityKind.Leader || LeaderGeometry.Valid(entity))
        && (entity.Kind != EntityKind.Dimension || DimensionGeometry.TryCreate(entity, out _));

    private static void ApplySnapshot(DrawingEntity entity, DrawingEntity snapshot)
    {
        entity.Kind = snapshot.Kind;
        entity.Attachment = snapshot.Attachment;
        entity.MeasurementScale = snapshot.MeasurementScale;
        entity.Hatch = snapshot.Hatch;
        entity.View = snapshot.View;
        entity.ViewCaption = snapshot.ViewCaption;
        entity.Marker = snapshot.Marker;
        entity.IsReference = snapshot.IsReference;
        entity.LayerId = snapshot.LayerId;
        entity.Points = [.. snapshot.Points];
        entity.Radius = snapshot.Radius;
        entity.EllipseStart = snapshot.EllipseStart;
        entity.EllipseSweep = snapshot.EllipseSweep;
        entity.DimensionKind = snapshot.DimensionKind;
        entity.DimensionAxisDegrees = snapshot.DimensionAxisDegrees;
        entity.DimensionOffset = snapshot.DimensionOffset;
        entity.HoleCount = snapshot.HoleCount;
        entity.Text = snapshot.Text;
        entity.TextHeight = snapshot.TextHeight;
        entity.TextRotationDegrees = snapshot.TextRotationDegrees;
        entity.TextPlacement = snapshot.TextPlacement;
    }

    public static CadPoint? EditableSelectionCenter(DrawingDocument drawing, IEnumerable<Guid> entityIds) =>
        EntityGeometry.SelectionCenter(EditableEntities(drawing, entityIds));

    internal static IEnumerable<DrawingEntity> EditableEntities(DrawingDocument drawing, IEnumerable<Guid> entityIds)
    {
        var requestedIds = entityIds.ToHashSet();
        var lockedLayerIds = drawing.Layers.Where(layer => layer.IsLocked).Select(layer => layer.Id).ToHashSet();
        return drawing.Entities.Where(entity => entity.IsViewVisible && requestedIds.Contains(entity.Id) && !lockedLayerIds.Contains(entity.LayerId));
    }

    private JournalState StateFor(Guid drawingId)
    {
        if (!_states.TryGetValue(drawingId, out var state))
        {
            state = new JournalState();
            _states.Add(drawingId, state);
        }
        return state;
    }

    private static DrawingEntity Clone(DrawingEntity source) => source.Clone();

    private sealed class JournalState
    {
        public Stack<IDrawingEdit> Undo { get; } = [];
        public Stack<IDrawingEdit> Redo { get; } = [];
    }

    private interface IDrawingEdit
    {
        string Description { get; }
        void Undo(DrawingDocument drawing);
        void Redo(DrawingDocument drawing);
    }

    private sealed record IndexedEntity(int Index, DrawingEntity Entity);

    private sealed record AddEntityEdit(DrawingEntity Entity, string Action) : IDrawingEdit
    {
        public string Description => $"{Action} {Entity.Kind}";
        public void Undo(DrawingDocument drawing)
        {
            // A script can unwind thousands of consecutive appends in reverse order.
            if (drawing.Entities.LastOrDefault()?.Id == Entity.Id) drawing.Entities.RemoveAt(drawing.Entities.Count - 1);
            else drawing.Entities.RemoveAll(item => item.Id == Entity.Id);
        }
        public void Redo(DrawingDocument drawing) => drawing.Entities.Add(Clone(Entity));
    }

    private sealed record AddEntitiesEdit(string Action, IReadOnlyList<DrawingEntity> Entities) : IDrawingEdit
    {
        public string Description => $"{Action} {(Entities.Count == 1 ? "entity" : $"{Entities.Count} entities")}";

        public void Undo(DrawingDocument drawing)
        {
            var ids = Entities.Select(entity => entity.Id).ToHashSet();
            drawing.Entities.RemoveAll(entity => ids.Contains(entity.Id));
        }

        public void Redo(DrawingDocument drawing) => drawing.Entities.AddRange(Entities.Select(Clone));
    }

    private static void RestoreLayer(DrawingDocument drawing, DrawingLayer layer, int index)
    {
        // Layer creation and renaming can reuse a removed name outside the edit journal.
        var name = layer.Name;
        for (var suffix = 2; drawing.Layers.Any(other =>
                 string.Equals(other.Name, layer.Name, StringComparison.OrdinalIgnoreCase)); suffix++)
            layer.Name = $"{name} ({suffix})";
        drawing.Layers.Insert(index, layer);
    }

    private sealed record DeleteLayerEdit(DrawingLayer Layer, int Index, IDrawingEdit? Contents) : IDrawingEdit
    {
        private bool _wasActive;
        public string Description => $"Delete layer {Layer.Name}";

        public bool CanRedo(DrawingDocument drawing) =>
            !Layer.IsLocked && drawing.Layers.Count > 1 && drawing.Layers.Contains(Layer) &&
            (Contents is not ChangeLayerEdit move || drawing.Layers.Any(layer =>
                layer.Id == move.DestinationId && layer.IsVisible && !layer.IsLocked));

        public void Undo(DrawingDocument drawing)
        {
            RestoreLayer(drawing, Layer, Index);
            Contents?.Undo(drawing);
            if (_wasActive && Layer.IsVisible && !Layer.IsLocked) drawing.ActiveLayerId = Layer.Id;
        }

        public void Redo(DrawingDocument drawing)
        {
            _wasActive = drawing.GetActiveLayer() == Layer;
            Contents?.Redo(drawing);
            drawing.Layers.Remove(Layer);
            if (_wasActive && Contents is ChangeLayerEdit move)
                drawing.ActiveLayerId = move.DestinationId;
            else
                drawing.ActiveLayerId = drawing.GetActiveLayer()?.Id;
        }
    }

    private sealed record ChangeLayerEdit(IReadOnlyDictionary<Guid, Guid> OriginalLayers, Guid DestinationId) : IDrawingEdit
    {
        public string Description => OriginalLayers.Count == 1 ? "Change layer of 1 object" : $"Change layer of {OriginalLayers.Count} objects";

        public void Undo(DrawingDocument drawing) => Apply(drawing, null);
        public void Redo(DrawingDocument drawing) => Apply(drawing, DestinationId);

        private void Apply(DrawingDocument drawing, Guid? destination)
        {
            // Erase and restore can replace entity instances between the move and its undo.
            foreach (var entity in drawing.Entities)
                if (OriginalLayers.TryGetValue(entity.Id, out var original))
                    entity.LayerId = destination ?? original;
        }
    }

    private sealed record TransformEntitiesEdit(
        string Action,
        IReadOnlyList<DrawingEntity> Before,
        IReadOnlyList<DrawingEntity> After,
        bool IsPropertyEdit = false) : IDrawingEdit
    {
        public string Description => $"{Action} {(Before.Count == 1 ? "entity" : $"{Before.Count} entities")}";
        public void Undo(DrawingDocument drawing) => Apply(drawing, Before);
        public void Redo(DrawingDocument drawing) => Apply(drawing, After);

        private static void Apply(DrawingDocument drawing, IReadOnlyList<DrawingEntity> snapshots)
        {
            if (snapshots.Count == 1)
            {
                var match = drawing.Entities.Find(e => e.Id == snapshots[0].Id);
                if (match is not null) ApplySnapshot(match, snapshots[0]);
                return;
            }
            var byId = snapshots.ToDictionary(e => e.Id);
            foreach (var entity in drawing.Entities)
                if (byId.TryGetValue(entity.Id, out var snapshot)) ApplySnapshot(entity, snapshot);
        }
    }

    private sealed record EraseEntitiesEdit(IReadOnlyList<IndexedEntity> Entities) : IDrawingEdit
    {
        public string Description => Entities.Count == 1 ? "Erase entity" : $"Erase {Entities.Count} entities";

        public void Undo(DrawingDocument drawing)
        {
            foreach (var item in Entities.OrderBy(item => item.Index))
                drawing.Entities.Insert(Math.Min(item.Index, drawing.Entities.Count), Clone(item.Entity));
        }

        public void Redo(DrawingDocument drawing)
        {
            var ids = Entities.Select(item => item.Entity.Id).ToHashSet();
            drawing.Entities.RemoveAll(item => ids.Contains(item.Id));
        }
    }
}
