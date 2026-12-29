using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private static string MarkerLetter(string input) =>
        input.Length == 1 && char.IsAsciiLetter(input[0]) ? input.ToUpperInvariant()
            : throw new ExpressionError("Use one letter from A to Z.");

    private DrawingEntity[] MarkExistingView(DrawingEntity[] sources, string[] args, MarkerKind kind)
    {
        var target = ViewMembers(args[1]);
        var view = target[0].View!;
        if (!view.IsVisible || sources.Length == 0 || sources.Any(e => e.View?.Id == view.Id) ||
            sources.Select(e => e.View?.Id).Distinct().Count() != 1)
            throw new ExpressionError("Select geometry in one source view and choose a different visible destination.");
        if (target.Any(e => e.Marker != null && e.ViewCaption != ViewCaptionKind.None))
            throw new ExpressionError("This view already has a marker. Use Relabel marker to change its letter.");
        var letter = MarkerLetter(args[2]);
        var height = Drawing!.DimensionStyle.LabelHeightMm / Drawing.Units.MillimetersPerUnit();
        var box = ViewBounds(sources);
        List<DrawingEntity> result = [];
        if (kind == MarkerKind.Detail)
        {
            var center = new CadPoint((box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2);
            var radius = double.Hypot(box.Right - box.Left, box.Top - box.Bottom) / 2 + height;
            result.Add(new() { Kind = EntityKind.Circle, Radius = radius, Points = [center, new(center.X + radius, center.Y)] });
            result.Add(Caption(new(center.X, center.Y + radius + height), letter, height));
        }
        else
        {
            var vertical = Is(args[3], "Vertical");
            if (!vertical && !Is(args[3], "Horizontal")) throw new ExpressionError("Choose Horizontal or Vertical.");
            var min = vertical ? box.Left : box.Bottom;
            var max = vertical ? box.Right : box.Top;
            var cut = Is(args[4], "Mid") ? (min + max) / 2 : DraftNumber(args[4]);
            if (cut < min || cut > max) throw new ExpressionError("Place the cut inside the selection bounds.");
            var start = (vertical ? box.Bottom : box.Left) - 2 * height;
            var end = (vertical ? box.Top : box.Right) + 2 * height;
            CadPoint Point(double along, double across = 0) => vertical ? new(cut - across, along) : new(along, cut + across);
            result.Add(new() { Kind = EntityKind.Centerline, Points = [Point(start), Point(end)] });
            foreach (var station in new[] { start, end })
            {
                var tip = Point(station);
                result.Add(Edge(tip, Point(station, 2 * height)));
                foreach (var sign in new[] { -1, 1 }) result.Add(Edge(tip, Point(station + sign * height / 3, height)));
                result.Add(Caption(Point(station, 3 * height), letter, height));
            }
        }
        var bounds = ViewBounds(target);
        var caption = Caption(new((bounds.Left + bounds.Right) / 2, bounds.Bottom - 2 * height), letter, height);
        caption.View = view;
        result.Add(caption);
        return [.. result];
    }

    private CommandResult RelabelMarker(DrawingEntity[] selection, string input)
    {
        if (selection.Where(e => e.Marker != null).Select(e => e.Marker!).Distinct().ToArray() is not [var before])
            return CommandResult.Failure("Select a single marker or its caption.");
        var marker = before with { Letter = MarkerLetter(input) };
        if (marker == before) return CommandResult.Failure("This marker already uses that letter.");
        var parts = Drawing!.Entities.Where(e => e.Marker?.Id == marker.Id).ToArray();
        var view = parts.FirstOrDefault(e => e.ViewCaption != ViewCaptionKind.None)?.View;
        if (view?.Name == $"{before.Kind} {before.Letter}")
        {
            var name = $"{marker.Kind} {marker.Letter}";
            if (Drawing.Views.Any(v => v.Id != view.Id && Is(v.Name, name)))
                return CommandResult.Failure("That view name is already in use.");
            parts = parts.Union(view.Members(Drawing)).ToArray();
            view = view with { Name = name };
        }
        var editable = Drawing.Layers.Where(l => !l.IsLocked && l.IsVisible).Select(l => l.Id).ToHashSet();
        if (parts.Any(e => !e.IsViewVisible || !editable.Contains(e.LayerId)))
            return CommandResult.Failure("Show and unlock the marker and destination first.");
        var edits = parts.Select(e => e.Clone()).ToArray();
        foreach (var edit in edits)
        {
            if (view != null && edit.View?.Id == view.Id) edit.View = view;
            if (edit.Marker == before)
            {
                edit.Marker = marker;
                if (edit.Kind == EntityKind.Text && edit.ViewCaption == ViewCaptionKind.None)
                {
                    var anchor = TextGeometry.Anchor(edit);
                    edit.Text = marker.Letter;
                    if (edit.TextPlacement is { } box)
                        edit.TextPlacement = box with { WidthInEms = MeasureTextInEms?.Invoke(edit.Text) ?? TextGeometry.Width(edit.Text, 1) };
                    TextGeometry.SetAnchor(edit, anchor);
                }
            }
            edit.View?.RefreshCaption(edit, MeasureTextInEms);
        }
        Journal.ApplyProperties(Drawing, parts, edits);
        ReturnToSelect();
        return new(true, true, $"Updated {marker.Kind} {marker.Letter}.", CommandEffect.Properties);
    }
}
