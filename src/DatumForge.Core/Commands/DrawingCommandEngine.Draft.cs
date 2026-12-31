using System.Globalization;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private const string DraftUsage = "Use DRAFT followed by a tool name, for example DRAFT GEAR 24 2. " +
        "Find tools on the Drafting, Insert and Annotate tabs.";

    private static double DraftNumber(string value, bool positive = false)
    {
        if (double.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
            double.IsFinite(n) && (!positive || n > 0)) return n;
        throw new ExpressionError(positive ? "Enter a positive size." : "Enter a finite number.");
    }

    private CommandResult Draft(string[] args)
    {
        if (args.Length == 0 || Drawing is null) return CommandResult.Failure(DraftUsage);
        var selected = Drawing.Entities.Where(e => Selection.Contains(e.Id)).ToArray();
        var operation = args[0].ToUpperInvariant();
        if (operation == "REFERENCE" && args.Length == 2) return ChangeProperty(operation, args[1], Expressions, true, out _);
        if (operation == "SYNC" && args.Length == 1) return SyncProjection(selected);
        if (operation == "RELABEL" && args.Length == 2) return RelabelMarker(selected, args[1]);
        if (operation is "HIDEVIEW" or "SHOWVIEW")
        {
            if (args.Length != 2) return CommandResult.Failure("Use DRAFT HIDEVIEW name or SHOWVIEW name.");
            return ChangeViewVisibility(ViewMembers(args[1]), operation == "SHOWVIEW");
        }
        if (operation is "VIEW" or "ADDVIEW" or "REMOVEVIEW" or "RENAMEVIEW" or "UNGROUP" or "ALIGN"
            or "PLACEVIEW" or "SCALEVIEW" or "ROTATEVIEW" or "CALIBRATEVIEW")
            return EditView(selected, operation, args);
        if (operation is "LINK" or "UNLINK" or "TOLERANCE" or "SPACE")
            return EditAnnotations(selected, operation, args);
        string? summary = null;
        var output = operation switch
        {
            "GEAR" => SpurGear(args, out summary),
            "PROJECT" or "GUIDES" when args.Length == 4 => ProjectEdges(selected, args),
            "DETAIL" when args.Length == 5 => Detail(selected, args),
            "DETAILMARK" when args.Length == 3 => MarkExistingView(selected, args, MarkerKind.Detail),
            "CUTMARK" when args.Length == 5 => MarkExistingView(selected, args, MarkerKind.Section),
            "CAPTION" when args.Length == 3 => [ViewCaption(args)],
            "HATCH" => [HatchArguments(selected, args)],
            "AXIAL" when args.Length == 8 => AxialSection(selected, args),
            "SECTION" when args.Length == 6 => Section(selected, args),
            "HOLE" => BuildHole(ReadHole(args)),
            "THROUGH" when args.Length == 2 => Holes(selected, ReadHoleFeature(operation, args[1], [])),
            "COUNTERBORE" or "COUNTERSINK" or "TAP" when args.Length == 4 =>
                Holes(selected, ReadHoleFeature(operation, args[3], args[1..3])),
            "DATUM" or "FINISH" when args.Length == 3 => EdgeSymbol(selected, operation, args),
            "ISO" when args.Length == 5 => ProjectFace(selected, args),
            "ROW" when args.Length == 4 => TitleRow(selected, args),
            "SHEET" when args.Length == 7 => Sheet(args),
            _ => throw new ExpressionError(DraftUsage)
        };
        if (output.Length == 0) return CommandResult.Failure("No geometry to create.");
        if (output.Length > 10000) return CommandResult.Failure("Reduce the selection or increase spacing.");
        DrawingLayer[] added = [];
        var layer = Drawing.GetActiveLayer();
        if (operation == "GUIDES")
        {
            layer = Drawing.Layers.Find(l => Is(l.Name, "Construction"));
            if (layer is null)
            {
                layer = new() { Name = "Construction", Color = "#43AFC6", LineType = CadLineType.Dotted, IsPrintable = false };
                added = [layer];
            }
            if (layer.IsLocked || !layer.IsVisible || layer.IsPrintable)
                return CommandResult.Failure("Construction needs to be visible, unlocked and non-printing.");
        }
        if (layer is null) return CommandResult.Failure(NoLayerMessage);
        if (operation == "SHEET" && !layer.IsPrintable) return CommandResult.Failure("Choose a printable layer for the sheet.");
        foreach (var entity in output)
        {
            entity.LayerId = layer.Id;
            if (EntityProperties.ValidateEdit(entity) is { } error) return CommandResult.Failure(error);
        }
        if (operation is "HATCH" or "DATUM" or "FINISH" or "THROUGH" or "COUNTERBORE" or "COUNTERSINK" or "TAP"
            && CommonView(selected) is { } owner)
            foreach (var item in output) item.View = owner;
        if (operation == "SHEET") GroupView(output.Skip(2), "Title block");
        if (operation is "PROJECT" or "ISO")
            GroupView(output, operation == "PROJECT" ? $"{args[1]} projection" : $"{args[1]} view",
                operation == "PROJECT" ? selected[0].View?.Scale ?? 1 : 1);
        // A subsequent Move should reposition only the new view. Cut arrows and
        // detail references stay with the parent when it is a named view.
        var created = output;
        if (operation is "DETAIL" or "SECTION" or "AXIAL" or "DETAILMARK" or "CUTMARK")
        {
            created = output.Where(e => e.View != null).ToArray();
            var pieces = output.Where(e => e.View == null).ToArray();
            var kind = operation is "DETAIL" or "DETAILMARK" ? MarkerKind.Detail : MarkerKind.Section;
            var marker = new DrawingMarker(Guid.NewGuid(), kind, pieces.First(e => e.Kind == EntityKind.Text).Text!);
            var caption = created.Last(e => e.Kind == EntityKind.Text);
            caption.Marker = marker;
            caption.ViewCaption = kind == MarkerKind.Detail ? ViewCaptionKind.Detail : ViewCaptionKind.Section;
            caption.View!.RefreshCaption(caption, MeasureTextInEms);
            foreach (var piece in pieces)
            {
                piece.Marker = marker;
                piece.View = CommonView(selected);
            }
            if (operation is "DETAILMARK" or "CUTMARK") created = pieces;
        }
        Journal.Import(Drawing, added, output, operation);
        ReturnToSelect();
        SetSelection(created.Select(e => e.Id));
        return new(true, true, summary ?? $"{operation} created {output.Length} objects.", CommandEffect.Script);
    }

    private static DrawingEntity Edge(CadPoint a, CadPoint b) => new() { Kind = EntityKind.Line, Points = [a, b] };

    private static DrawingEntity HatchArguments(DrawingEntity[] selected, string[] args)
    {
        var pattern = HatchPattern.Parallel;
        if (args.Length is not (3 or 4 or 6 or 7) ||
            args.Length >= 4 && (!Enum.TryParse(args[3], true, out pattern) || !Enum.IsDefined(pattern)) ||
            args.Length == 7 && !Is(args[6], "On") && !Is(args[6], "Off"))
            throw new ExpressionError("Use HATCH spacing angle [Parallel|Crosshatch|Steel|Brass|Solid [originX originY [On|Off]]].");
        return Hatch(selected, DraftNumber(args[1], true), DraftNumber(args[2]), pattern,
            args.Length >= 6 ? new(DraftNumber(args[4]), DraftNumber(args[5])) : null,
            args.Length < 7 || Is(args[6], "On"));
    }

    private CommandResult SyncProjection(DrawingEntity[] selected)
    {
        var views = selected.Where(e => e.View != null).Select(e => e.View!.Id).ToHashSet();
        var sources = Drawing!.Entities.ToDictionary(e => e.Id);
        bool Included(DrawingEntity e) => Selection.Contains(e.Id) || e.View != null && views.Contains(e.View.Id);
        var edges = Drawing.Entities.Where(e => e.Kind is EntityKind.Line or EntityKind.Centerline &&
            e.Attachment != null && (Included(e) || sources.TryGetValue(e.Attachment.First.Source, out var owner) && Included(owner))).ToArray();
        if (edges.Length == 0) return CommandResult.Failure("Select a linked projection or its source view.");
        var editable = Drawing.Layers.Where(l => !l.IsLocked && l.IsVisible).Select(l => l.Id).ToHashSet();
        var changes = edges.Select(e => e.Clone()).ToArray();
        foreach (var edge in changes)
        {
            var link = edge.Attachment!;
            if (!edge.IsViewVisible || !editable.Contains(edge.LayerId))
                return CommandResult.Failure("Show and unlock the projected edges first.");
            if (!sources.TryGetValue(link.First.Source, out var source) || source.Attachment != null ||
                DraftLinks.Features(source) is not { } features || (uint)link.First.Index >= (uint)features.Count)
                return CommandResult.Failure("A projected edge has lost its source feature.");
            DraftLinks.Project(edge, features[link.First.Index], link.Vertical);
        }
        var count = edges.Zip(changes).Count(pair => !DrawingEditJournal.SameEntity(pair.First, pair.Second));
        if (count > 0) Journal.ApplyProperties(Drawing, edges, changes);
        ReturnToSelect();
        SetSelection(edges.Select(e => e.Id));
        return new(true, true, $"Refreshed {count} of {edges.Length} projected edges.",
            count > 0 ? CommandEffect.Properties : CommandEffect.Selection);
    }

    private static DrawingEntity[] ProjectEdges(DrawingEntity[] sources, string[] args)
    {
        var direction = args[1].ToUpperInvariant();
        var gap = DraftNumber(args[2]);
        var depth = DraftNumber(args[3], true);
        if (gap < 0 || direction is not ("UP" or "DOWN" or "LEFT" or "RIGHT"))
            throw new ExpressionError("Choose Up, Down, Left or Right and a nonnegative gap.");
        if (sources.Length == 0 || sources.Any(e => e.Attachment != null || DraftLinks.Features(e).Count == 0)
            || EntityGeometry.SelectionBounds(sources) is not { } box)
            throw new ExpressionError("Select original lines, rectangles, polylines, arcs or circles.");
        if (sources.Any(e => e.View?.NotToScale == true) || sources.Select(e => e.View?.Scale ?? 1).Distinct().Count() > 1)
            throw new ExpressionError("Choose source geometry at one view scale.");
        var vertical = direction is "UP" or "DOWN";
        var sign = direction is "UP" or "RIGHT" ? 1 : -1;
        var start = (direction switch { "UP" => box.Top, "DOWN" => box.Bottom, "RIGHT" => box.Right, _ => box.Left }) + sign * gap;
        var end = start + sign * depth;
        var edges = new SortedDictionary<double, DrawingEntity>();
        foreach (var source in sources)
        {
            var features = DraftLinks.Features(source);
            for (var i = 0; i < features.Count; i++)
            {
                var station = vertical ? features[i].X : features[i].Y;
                var edge = vertical ? Edge(new(station, start), new(station, end)) : Edge(new(start, station), new(end, station));
                if (source.Kind == EntityKind.Circle && i == 0) edge.Kind = EntityKind.Centerline;
                edge.Attachment = new(new(source.Id, i), Vertical: vertical);
                edges.TryAdd(station, edge);
            }
        }
        return [.. edges.Values];
    }
}
