using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private CommandResult EditAnnotations(DrawingEntity[] selection, string operation, string[] args)
    {
        var originals = operation == "LINK" ? selection.Where(e => e.Kind is EntityKind.Dimension or EntityKind.Leader).ToArray() : selection;
        if (originals.Length == 0) return CommandResult.Failure("Select objects to edit.");
        var editable = Drawing!.Layers.Where(l => !l.IsLocked && l.IsVisible).Select(l => l.Id).ToHashSet();
        if (originals.Any(e => !editable.Contains(e.LayerId))) return CommandResult.Failure("Unlock the selected objects first.");
        var changes = originals.Select(e => e.Clone()).ToArray();
        switch (operation)
        {
            case "LINK" when args.Length == 1:
                var geometry = selection.Where(e => e.Kind is not (EntityKind.Dimension or EntityKind.Leader)).ToArray();
                foreach (var leader in changes.Where(e => e.Kind == EntityKind.Leader))
                    if (!AttachLeader(leader, geometry))
                        return CommandResult.Failure("Select the source at the arrow tip. Include all equal circles for a counted callout.");
                if (changes.Any(e => e.Kind == EntityKind.Dimension))
                    LinkDimensions(geometry, changes.Where(e => e.Kind == EntityKind.Dimension).ToArray());
                break;
            case "UNLINK" when args.Length == 1:
                foreach (var target in changes) target.Attachment = null;
                break;
            case "TOLERANCE" when args.Length == 2:
                if (changes.Any(e => e.Kind != EntityKind.Dimension) || string.IsNullOrWhiteSpace(args[1]) ||
                    args[1].Contains("<>") || args[1].Any(char.IsControl))
                    return CommandResult.Failure("Select dimensions and supply a tolerance or fit, e.g. ±0.02 or H7.");
                foreach (var dim in changes) dim.Text = Is(args[1], "Clear") ? null : "<> " + args[1];
                break;
            case "SPACE" when args.Length == 3:
                var sign = Is(args[1], "Positive") ? 1 : Is(args[1], "Negative") ? -1 : 0;
                if (sign == 0) return CommandResult.Failure("Choose Positive or Negative.");
                SpaceAnnotations(changes, sign, DraftNumber(args[2], true));
                break;
            default:
                return CommandResult.Failure("Use DRAFT LINK, UNLINK, TOLERANCE suffix or SPACE Positive|Negative spacing.");
        }
        foreach (var change in changes)
            if (EntityProperties.ValidateEdit(change) is { } problem) return CommandResult.Failure(problem);
        if (originals.Zip(changes).All(pair => DrawingEditJournal.SameEntity(pair.First, pair.Second)))
            return operation == "LINK" ? new(true, true, "Annotations already linked.")
                : CommandResult.Failure("No change to the selected objects.");
        Journal.ApplyProperties(Drawing, originals, changes);
        ReturnToSelect();
        return new(true, true, $"Updated {changes.Length} objects.", CommandEffect.Properties);
    }

    private void LinkDimensions(DrawingEntity[] selection, DrawingEntity[] dimensions)
    {
        var automatic = selection.Length == 0;
        if (automatic)
        {
            var visible = Drawing!.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
            selection = Drawing.Entities.Where(e => e.IsViewVisible && visible.Contains(e.LayerId)).ToArray();
        }
        var candidates = selection.SelectMany(source => DraftLinks.Features(source)
            .Select((point, index) => (source, point, index))).ToArray();
        if ((long)candidates.Length * dimensions.Length > 4000000)
            throw new ExpressionError("Link fewer dimensions at a time.");
        foreach (var dimension in dimensions)
        {
            var radial = dimension.DimensionKind != DimensionKind.Linear;
            if (dimension.DimensionKind == DimensionKind.Angular)
            {
                var lines = selection.Where(e => e.Kind == EntityKind.Line && InScope(e)).ToArray();
                if (!automatic && lines.Length != 2 || (long)lines.Length * lines.Length * dimensions.Length > 4000000)
                    throw new ExpressionError("Select the two lines defining the measured angle.");
                DraftAttachment? match = null;
                for (var i = 0; i < lines.Length; i++)
                    for (var j = i + 1; j < lines.Length; j++)
                        if (AngularDimension.Link(dimension, lines[i], lines[j], DistanceTolerance) is { } link)
                        {
                            if (match != null) throw new ExpressionError("Ambiguous angle. Select the two measured lines.");
                            match = link;
                        }
                dimension.Attachment = match ?? throw new ExpressionError("Select the two lines defining the measured angle.");
            }
            else dimension.Attachment = new(Match(dimension.Points[0]), radial ? null : Match(dimension.Points[1]));

            var owners = selection.Where(e => e.Id == dimension.Attachment.First.Source ||
                e.Id == dimension.Attachment.Second?.Source).Select(e => e.View).Distinct().ToArray();
            if (owners.Length > 1 && owners.Select(v => v?.Scale ?? 1).Distinct().Count() > 1)
                throw new ExpressionError("Link dimensions to features at a single view scale.");
            if (owners is [DrawingView view])
            {
                dimension.View = view;
                dimension.MeasurementScale = view.Scale;
            }
            bool InScope(DrawingEntity source) => !automatic || source.View?.Id == dimension.View?.Id;

            FeaturePoint Match(CadPoint reference)
            {
                FeaturePoint? match = null;
                foreach (var (source, point, index) in candidates)
                {
                    if (!InScope(source)) continue;
                    var location = point;
                    if (radial)
                    {
                        if (index != 0 || !ObjectSnapper.TryGetCurve(source, out var curve) ||
                            source.Kind == EntityKind.Arc && dimension.DimensionKind != DimensionKind.Radius ||
                            Math.Abs(curve.Radius - dimension.Radius) > DistanceTolerance) continue;
                        location = curve.Center;
                    }
                    if (EntityInspection.Distance(location, reference) > DistanceTolerance) continue;
                    if (match != null && match.Source != source.Id)
                        throw new ExpressionError("Ambiguous reference. Select only the measured source objects and dimensions.");
                    match ??= new(source.Id, index);
                }
                return match ?? throw new ExpressionError("Select the source as well. Snap dimensions to vertices or circle features.");
            }
        }
    }

    private void SpaceAnnotations(DrawingEntity[] changes, int sign, double spacing)
    {
        if (changes.Any(e => e.Kind is not (EntityKind.Leader or EntityKind.Dimension) ||
            e.DimensionKind != DimensionKind.Linear))
            throw new ExpressionError("Select leaders and horizontal or vertical dimensions.");
        var visible = Drawing!.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        var captions = Drawing.Entities.Where(e => e.IsViewVisible && e.Kind == EntityKind.Text && visible.Contains(e.LayerId))
            .Select(EntityGeometry.VisibleBoundsForText).OfType<CadSelectionBounds>().OrderBy(c => c.Top).ToArray();
        var mm = 1 / Drawing.Units.MillimetersPerUnit();
        var height = Drawing.DimensionStyle.LabelHeightMm * mm;
        foreach (var group in changes.Where(e => e.Kind == EntityKind.Leader).GroupBy(e => e.Points[1].X < e.Points[0].X))
        {
            var x = group.Key ? group.Min(e => e.Points[1].X) : group.Max(e => e.Points[1].X);
            var y = group.Average(e => e.Points[1].Y) - spacing * (group.Count() - 1) / 2;
            foreach (var leader in group.OrderBy(e => e.Points[0].Y))
            {
                var label = LeaderGeometry.Label(leader, Drawing.Units, Drawing.DimensionStyle);
                var width = Math.Max(TextGeometry.Width(label, height),
                    MeasurePlacement(label, TextJustification.Left, TextVerticalAlignment.Middle).WidthInEms * height);
                var left = group.Key ? x - 4 * mm - width : x + 4 * mm;
                // Keep the landing clear at export size, even if the caption was added later.
                foreach (var caption in captions)
                {
                    var bounds = new CadSelectionBounds(left, y - height / 2, left + width, y + height / 2).Inflate(mm);
                    if (bounds.Intersects(caption)) y = caption.Top + height / 2 + 2 * mm;
                }
                leader.Points[1] = new(x, y);
                y += spacing;
            }
        }
        var dims = changes.Where(e => e.Kind == EntityKind.Dimension);
        foreach (var group in dims.GroupBy(e => e.DimensionAxisDegrees ??
            (e.Points[0].X == e.Points[1].X ? -90 : e.Points[0].Y == e.Points[1].Y ? 0 : 45)))
        {
            if (group.Key is not (0 or -90)) throw new ExpressionError("Select only horizontal or vertical dimensions.");
            double Along(CadPoint p) => group.Key == 0 ? p.X : p.Y;
            double Across(CadPoint p) => group.Key == 0 ? p.Y : p.X;
            var edge = group.SelectMany(e => e.Points).Max(p => sign * Across(p));
            // Short chains share a row. Larger overlapping spans go outside them.
            List<List<(double Start, double End)>> rows = [];
            foreach (var dim in group.OrderBy(e => e.Radius))
            {
                var start = dim.Points.Min(Along);
                var end = dim.Points.Max(Along);
                var row = rows.FindIndex(intervals => intervals.All(interval => interval.End <= start || interval.Start >= end));
                if (row < 0)
                {
                    row = rows.Count;
                    rows.Add([]);
                }
                rows[row].Add((start, end));
                var station = sign * (edge + spacing * (row + 1));
                var offset = station - Across(dim.Points[0]);
                if (dim.DimensionAxisDegrees is null)
                {
                    var forward = Along(dim.Points[1]) > Along(dim.Points[0]);
                    if (forward == (group.Key == -90)) offset = -offset;
                }
                dim.DimensionOffset = offset;
            }
        }
    }
}
