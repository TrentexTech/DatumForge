using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private void GroupView(IEnumerable<DrawingEntity> entities, string name, double scale = 1)
    {
        var names = Drawing!.Entities.Select(e => e.View?.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unique = name;
        for (var n = 2; names.Contains(unique); n++) unique = $"{name} {n}";
        var view = new DrawingView(Guid.NewGuid(), unique, scale);
        foreach (var entity in entities) entity.View = view;
    }

    private DrawingEntity[] ViewMembers(string? name = null)
    {
        var views = Drawing!.Entities.Where(e => e.View != null &&
            (name == null ? Selection.Contains(e.Id) : Is(e.View.Name, name)))
            .Select(e => e.View!.Id).Distinct().Take(2).ToArray();
        if (views.Length != 1) throw new ExpressionError("Pick a member of one view or supply a unique view name.");
        return Drawing.Entities.Where(e => e.View?.Id == views[0]).ToArray();
    }

    private static CadSelectionBounds ViewBounds(DrawingEntity[] members)
    {
        var geometry = members.Where(e => e.Kind is not (EntityKind.Text or EntityKind.Dimension or EntityKind.Leader));
        return EntityGeometry.SelectionBounds(geometry) ?? EntityGeometry.SelectionBounds(members)
            ?? throw new ExpressionError("Select geometry for the view.");
    }

    private CommandResult EditView(DrawingEntity[] selected, string[] args)
    {
        var group = Is(args[0], "VIEW");
        var align = Is(args[0], "ALIGN");
        var members = group ? selected : ViewMembers();
        var editable = Drawing!.Layers.Where(l => l.IsVisible && !l.IsLocked).Select(l => l.Id).ToHashSet();
        if (members.Length == 0 || members.Any(e => !editable.Contains(e.LayerId)))
            return CommandResult.Failure("Select geometry and make all view layers visible and editable.");
        var ids = members.Select(e => e.Id).ToArray();
        if (align)
        {
            if (args.Length != 3 || !Is(args[1], "X") && !Is(args[1], "Y"))
                return CommandResult.Failure("Use DRAFT ALIGN X|Y referenceView.");
            var from = ViewBounds(members);
            var to = ViewBounds(ViewMembers(args[2]));
            var delta = Is(args[1], "X")
                ? new CadPoint((to.Left + to.Right - from.Left - from.Right) / 2, 0)
                : new CadPoint(0, (to.Top + to.Bottom - from.Top - from.Bottom) / 2);
            if (Journal.Move(Drawing, ids, default, delta) == 0)
                return CommandResult.Failure("No change to the view position.");
        }
        else
        {
            if (args.Length != (group ? 2 : 1) || group && (string.IsNullOrWhiteSpace(args[1]) || args[1].Any(char.IsControl)))
                return CommandResult.Failure("Use DRAFT VIEW name or DRAFT UNGROUP.");
            var changes = members.Select(e => e.Clone()).ToArray();
            if (group) GroupView(changes, args[1]);
            else foreach (var change in changes) change.View = null;
            Journal.ApplyProperties(Drawing, members, changes);
        }
        ReturnToSelect();
        SetSelection(ids);
        return new(true, true, $"{members[0].View?.Name ?? "Ungrouped"} · {ids.Length} objects", CommandEffect.Properties);
    }

    private DrawingEntity[] Detail(DrawingEntity[] sources, string[] args)
    {
        var letter = args[1].ToUpperInvariant();
        if (letter.Length != 1 || !char.IsAsciiLetter(letter[0])) throw new ExpressionError("Use a single detail letter.");
        var scale = DraftNumber(args[2], true);
        var offset = new CadPoint(DraftNumber(args[3]), DraftNumber(args[4]));
        if (scale <= 1 || sources.Length == 0 || sources.All(e => e.Kind is EntityKind.Dimension or EntityKind.Text or EntityKind.Leader))
            throw new ExpressionError("Select the detail geometry and enter an enlargement greater than one.");
        var scales = sources.Select(e => e.View?.Scale ?? 1).Distinct().ToArray();
        if (scales.Length != 1 || !double.IsFinite(scales[0] * scale))
            throw new ExpressionError("Use source geometry at a single view scale.");
        var ratio = scales[0] * scale;
        var box = ViewBounds(sources);
        var center = new CadPoint((box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2);
        var copies = DrawingEditJournal.ScaledCopies(sources, center, new(center.X + 1, center.Y), new(center.X + scale, center.Y));
        copies = DrawingEditJournal.TranslatedCopies(copies, default, offset);
        if (copies.Length == 0) throw new ExpressionError("Use a nonzero offset and a valid detail scale.");
        HatchLinks.AssignCopyIds(copies, copies.Length);
        for (var i = 0; i < copies.Length; i++)
        {
            var copy = copies[i];
            if (copy.Kind is EntityKind.Dimension or EntityKind.Leader)
                copy.MeasurementScale *= scale;
            if (copy.Kind == EntityKind.Text)
            {
                var anchor = TextGeometry.Anchor(copy);
                copy.TextHeight = TextGeometry.Height(sources[i]);
                TextGeometry.SetAnchor(copy, anchor);
            }
        }
        var height = Drawing!.DimensionStyle.LabelHeightMm / Drawing.Units.MillimetersPerUnit();
        var radius = double.Hypot(box.Right - box.Left, box.Top - box.Bottom) / 2 + height;
        var circle = new DrawingEntity
        {
            Kind = EntityKind.Circle,
            Radius = radius,
            Points = [center, new(center.X + radius, center.Y)]
        };
        var tag = Caption(new(center.X, center.Y + radius + height), letter, height);
        var detailBounds = ViewBounds(copies);
        var caption = Caption(new(center.X + offset.X, detailBounds.Bottom - 2 * height),
            $"DETAIL {letter}  {Size(ratio)}:1", height);
        GroupView([.. copies, caption], $"Detail {letter}", ratio);
        return [circle, tag, .. copies, caption];
    }

    private DrawingEntity ViewCaption(string[] args)
    {
        var members = ViewMembers();
        var view = members[0].View!;
        var height = DraftNumber(args[2], true);
        var box = ViewBounds(members);
        var caption = Caption(new((box.Left + box.Right) / 2, box.Bottom - 2 * height),
            Is(args[1], "Auto") ? view.Name : args[1], height);
        caption.View = view;
        return caption;
    }
}
