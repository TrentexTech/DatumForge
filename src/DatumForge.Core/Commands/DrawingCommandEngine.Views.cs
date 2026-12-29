using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private static double ViewScale(string value)
    {
        var parts = value.Split(':');
        if (parts.Length == 1) return DraftNumber(value, true);
        if (parts.Length == 2)
        {
            var scale = DraftNumber(parts[0], true) / DraftNumber(parts[1], true);
            if (scale > 0 && double.IsFinite(scale)) return scale;
        }
        throw new ExpressionError("Use a positive scale such as 3:1 or 1:2.");
    }

    private void GroupView(IEnumerable<DrawingEntity> entities, string name, double scale = 1)
    {
        var names = Drawing!.Views.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var view = new DrawingView(Guid.NewGuid(), DrawingView.UniqueName(name, names), scale);
        foreach (var entity in entities) entity.View = view;
    }

    private DrawingEntity[] ViewMembers(string? name = null)
    {
        var views = Drawing!.Views.Where(v => name == null ? v.MemberIds.Any(Selection.Contains) : Is(v.Name, name))
            .Take(2).ToArray();
        if (views.Length != 1) throw new ExpressionError("Pick a member of one view or supply a unique view name.");
        return views[0].Members(Drawing).ToArray();
    }

    private static CadSelectionBounds ViewBounds(DrawingEntity[] members)
    {
        var geometry = members.Where(e => e.Kind is not (EntityKind.Text or EntityKind.Dimension or EntityKind.Leader));
        return EntityGeometry.SelectionBounds(geometry) ?? EntityGeometry.SelectionBounds(members)
            ?? throw new ExpressionError("Select geometry for the view.");
    }

    private CommandResult ChangeViewVisibility(DrawingEntity[] members, bool visible)
    {
        var view = members[0].View!;
        if (view.IsVisible == visible)
            return CommandResult.Failure(visible ? "View is already visible." : "View is already hidden.");
        var updated = view with { IsVisible = visible };
        var changes = members.Select(e => e.Clone()).ToArray();
        foreach (var member in changes) member.View = updated;
        Journal.ApplyProperties(Drawing!, members, changes);
        ReturnToSelect();
        SetSelection([]);
        return new(true, true, $"{(visible ? "Showing" : "Hiding")} {view.Name}", CommandEffect.Properties);
    }

    private CommandResult EditView(DrawingEntity[] selected, string operation, string[] args)
    {
        var members = operation is "VIEW" or "ADDVIEW" or "REMOVEVIEW" ? selected : ViewMembers();
        var editable = Drawing!.Layers.Where(l => l.IsVisible && !l.IsLocked).Select(l => l.Id).ToHashSet();
        if (members.Length == 0 || members.Any(e => !editable.Contains(e.LayerId)))
            return CommandResult.Failure("Select geometry and make all view layers visible and editable.");
        var ids = members.Select(e => e.Id).ToArray();
        if (operation == "PLACEVIEW")
        {
            if (args.Length != 3) return CommandResult.Failure("Use DRAFT PLACEVIEW x y.");
            var target = new CadPoint(DraftNumber(args[1]), DraftNumber(args[2]));
            if (Journal.Move(Drawing, ids, members[0].View!.Origin!.Value, target) == 0)
                return CommandResult.Failure("No change to the view position.");
        }
        else if (operation is "ROTATEVIEW" or "SCALEVIEW")
        {
            if (args.Length != 2) return CommandResult.Failure("Use DRAFT ROTATEVIEW degrees or SCALEVIEW ratio.");
            var value = operation == "SCALEVIEW" ? ViewScale(args[1]) : DraftNumber(args[1]);
            if (Journal.TransformView(Drawing, members, value, operation == "ROTATEVIEW") == 0)
                return CommandResult.Failure("No change or invalid view transformation.");
        }
        else if (operation == "ALIGN")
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
            var name = args.ElementAtOrDefault(1)?.Trim() ?? "";
            DrawingView? owner;
            switch (operation)
            {
                case "VIEW" when args.Length is 2 or 3 && DrawingView.ValidName(name):
                    if (Drawing.Views.Any(v => Is(v.Name, name)))
                        return CommandResult.Failure("That view already exists. Use DRAFT ADDVIEW to add members.");
                    if (members.Any(e => e.View != null))
                        return CommandResult.Failure("Remove existing view members before creating a different view.");
                    var scales = members.Where(Measured).Select(e => e.MeasurementScale).Distinct().Take(2).ToArray();
                    if (args.Length == 2 && scales.Length > 1)
                        return CommandResult.Failure("Specify a single view scale for these dimensions.");
                    var nts = args.Length == 3 && Is(args[2], "NTS");
                    owner = new(Guid.NewGuid(), name, args.Length == 3 && !nts ? ViewScale(args[2]) : scales.FirstOrDefault(1))
                    { NotToScale = nts };
                    break;
                case "ADDVIEW" when args.Length == 2:
                    owner = Drawing.Views.FirstOrDefault(v => Is(v.Name, name));
                    if (owner is not { IsVisible: true }) return CommandResult.Failure("Choose a visible view.");
                    if (members.Any(e => e.View != null && e.View.Id != owner.Id))
                        return CommandResult.Failure("Remove objects from their previous view first.");
                    if (members.All(e => e.View != null)) return CommandResult.Failure("Already in that view.");
                    break;
                case "RENAMEVIEW" when args.Length == 2 && DrawingView.ValidName(name):
                    if (Drawing.Views.Any(v => v.Id != members[0].View!.Id && Is(v.Name, name)))
                        return CommandResult.Failure("That view name is already in use.");
                    owner = members[0].View! with { Name = name };
                    break;
                case "CALIBRATEVIEW" when args.Length == 2:
                    owner = Is(args[1], "NTS") ? members[0].View! with { NotToScale = true }
                        : members[0].View! with { Scale = ViewScale(args[1]), NotToScale = false };
                    break;
                case "REMOVEVIEW" when args.Length == 1:
                    if (CommonView(members) == null) return CommandResult.Failure("Select members of one view to remove.");
                    owner = null;
                    break;
                case "UNGROUP" when args.Length == 1:
                    owner = null;
                    break;
                default:
                    return CommandResult.Failure("Use DRAFT VIEW name [scale], ADDVIEW name, REMOVEVIEW, RENAMEVIEW name or UNGROUP.");
            }
            var changes = members.Select(e => e.Clone()).ToArray();
            foreach (var change in changes)
            {
                if (owner is { NotToScale: false } && (change.View == null || operation == "CALIBRATEVIEW") && Measured(change))
                    change.MeasurementScale = owner.Scale;
                change.View = owner;
                if (owner == null && change.ViewCaption != ViewCaptionKind.None)
                {
                    change.ViewCaption = ViewCaptionKind.None;
                    change.Marker = null;
                }
                else owner?.RefreshCaption(change, MeasureTextInEms);
            }
            if (members.Zip(changes).All(p => DrawingEditJournal.SameEntity(p.First, p.Second)))
                return CommandResult.Failure("No change to the view.");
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
        var requested = ViewScale(args[2]);
        var offset = new CadPoint(DraftNumber(args[3]), DraftNumber(args[4]));
        if (sources.Length == 0 || sources.All(e => e.Kind is EntityKind.Dimension or EntityKind.Text or EntityKind.Leader))
            throw new ExpressionError("Select the detail geometry.");
        var scales = sources.Select(e => e.View?.Scale ?? 1).Distinct().ToArray();
        if (sources.Any(e => e.View?.NotToScale == true))
            throw new ExpressionError("Calibrate the illustrative view before creating a scaled detail.");
        if (scales.Length != 1)
            throw new ExpressionError("Use source geometry at a single view scale.");
        // A ratio is an absolute drawing scale. Keep bare multipliers for existing scripts.
        var ratio = args[2].Contains(':') ? requested : scales[0] * requested;
        var scale = ratio / scales[0];
        if (!double.IsFinite(ratio) || !double.IsFinite(scale) || scale <= 1)
            throw new ExpressionError($"Choose a detail larger than the source ({DrawingView.FormatScale(scales[0])}).");
        var box = ViewBounds(sources);
        var center = new CadPoint((box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2);
        var copies = DrawingEditJournal.ScaledCopies(sources, center, scale, detail: true);
        copies = DrawingEditJournal.TranslatedCopies(copies, default, offset);
        if (copies.Length == 0) throw new ExpressionError("Use a nonzero offset and a valid detail scale.");
        HatchLinks.AssignCopyIds(copies, copies.Length);
        for (var i = 0; i < copies.Length; i++)
        {
            var copy = copies[i];
            if (copy.Hatch is { } hatch) copy.Hatch = hatch with { Spacing = sources[i].Hatch!.Spacing };
            copy.ViewCaption = ViewCaptionKind.None;
            copy.Marker = null;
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
            $"DETAIL {letter}  {DrawingView.FormatScale(ratio)}", height);
        caption.ViewCaption = ViewCaptionKind.Detail;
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
        if (Is(args[1], "Auto")) caption.ViewCaption = ViewCaptionKind.Name;
        view.RefreshCaption(caption, MeasureTextInEms);
        return caption;
    }
}
