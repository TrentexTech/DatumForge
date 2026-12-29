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
