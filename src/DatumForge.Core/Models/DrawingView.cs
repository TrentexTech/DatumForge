using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using DatumForge.Core.Editing;

namespace DatumForge.Core.Models;

// Coordinates remain in sheet space. A view owns its members by stable ID, so
// objects on different layers keep their draw order and individual grips.
public sealed record DrawingView(Guid Id, string Name, double Scale = 1,
    double RotationDegrees = 0, bool IsVisible = true)
{
    public ImmutableArray<Guid> MemberIds { get; init; } = [];

    public IEnumerable<DrawingEntity> Members(DrawingDocument drawing) =>
        drawing.Entities.Where(e => e.View?.Id == Id);

    // Keep a stable sheet pivot even when adding annotations or editing an edge.
    public CadPoint? Origin { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotToScale { get; init; }

    [JsonIgnore]
    public string DisplayScale => NotToScale ? "NTS" : FormatScale(Scale);

    public static string FormatScale(double scale)
    {
        // Prefer the simplest exact drafting ratio. Keep decimal precision for
        // arbitrary calibration factors that have no small denominator.
        for (var denominator = 1; denominator <= 1000; denominator++)
        {
            var numerator = Math.Round(scale * denominator);
            if (numerator is > 0 and <= 1000000 && Math.Abs(numerator / denominator - scale) <= scale * 1e-12)
                return FormattableString.Invariant($"{numerator:0}:{denominator}");
        }
        return scale < 1 && double.IsFinite(1 / scale)
            ? FormattableString.Invariant($"1:{1 / scale:G12}")
            : FormattableString.Invariant($"{scale:G12}:1");
    }

    internal void RefreshCaption(DrawingEntity entity, Func<string, double>? measure = null)
    {
        if (entity.Kind != EntityKind.Text || entity.ViewCaption == ViewCaptionKind.None || entity.Points.Count == 0) return;
        var text = entity.ViewCaption == ViewCaptionKind.Detail
            ? $"{Name.ToUpperInvariant()}  {DisplayScale}" : NotToScale ? $"{Name}  NTS" : Name;
        if (entity.Marker is { } marker)
        {
            var title = $"{marker.Kind} {marker.Letter}";
            var suffix = Name.Equals(title, StringComparison.OrdinalIgnoreCase) ? "" : $"  {Name}";
            text = marker.Kind == MarkerKind.Section
                ? $"SECTION {marker.Letter}–{marker.Letter}{suffix}" + (NotToScale ? "  NTS" : "")
                : $"DETAIL {marker.Letter}{suffix}  {DisplayScale}";
        }
        if (entity.Text == text) return;
        var anchor = TextGeometry.Anchor(entity);
        entity.Text = text;
        if (entity.TextPlacement is { } box)
            entity.TextPlacement = box with { WidthInEms = measure?.Invoke(text) ?? TextGeometry.Width(text, 1) };
        TextGeometry.SetAnchor(entity, anchor);
    }

    internal static CadPoint Center(DrawingEntity[] members) =>
        EntityGeometry.SelectionCenter(members.Where(e => e.Kind is not
            (EntityKind.Text or EntityKind.Dimension or EntityKind.Leader))) ??
        EntityGeometry.SelectionCenter(members) ?? default;

    internal static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && !name.Any(char.IsControl);

    internal static string UniqueName(string name, HashSet<string> names)
    {
        var candidate = name;
        for (var i = 2; !names.Add(candidate); i++) candidate = $"{name} {i}";
        return candidate;
    }
}

public sealed partial class DrawingDocument : IJsonOnDeserialized
{
    private IReadOnlyList<DrawingView> _views = [];
    private IReadOnlyList<DrawingView>? _loadedViews;
    private bool _viewsDirty = true;

    [JsonInclude]
    public IReadOnlyList<DrawingView> Views
    {
        get
        {
            if (_viewsDirty) CollectViews();
            return _views;
        }
        private set => _loadedViews = value ?? throw new JsonException("Missing drawing views.");
    }

    // Journal snapshots retain immutable view references. Reconcile ownership
    // after undo, erase, copy and path replacement, without a second undo stack.
    private void CollectViews()
    {
        List<DrawingView> views = [];
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (var group in Entities.Where(e => e.View != null).GroupBy(e => e.View!.Id))
        {
            var view = group.First().View!;
            var name = DrawingView.UniqueName(view.Name, names);
            if (view.Origin == null || name != view.Name || !view.MemberIds.SequenceEqual(group.Select(e => e.Id)))
                view = view with
                {
                    Name = name,
                    MemberIds = [.. group.Select(e => e.Id)],
                    Origin = view.Origin ?? DrawingView.Center(group.ToArray())
                };
            foreach (var member in group)
            {
                member.View = view;
                view.RefreshCaption(member);
            }
            views.Add(view);
        }
        _views = views;
        _viewsDirty = false;
    }

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (Entities == null || Entities.Any(e => e == null)) throw new JsonException("Invalid drawing entities.");
        if (_loadedViews != null)
        {
            var available = new Dictionary<Guid, DrawingEntity>();
            foreach (var entity in Entities)
                if (entity.View != null || !available.TryAdd(entity.Id, entity))
                    throw new JsonException("Ambiguous view ownership.");
            HashSet<Guid> ids = [];
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
            foreach (var view in _loadedViews)
            {
                if (view == null || !ids.Add(view.Id) || !names.Add(view.Name) || view.MemberIds.IsDefaultOrEmpty)
                    throw new JsonException("Invalid or duplicate drawing view.");
                foreach (var id in view.MemberIds)
                {
                    if (!available.Remove(id, out var member))
                        throw new JsonException("Missing or repeated view member.");
                    member.View = view;
                }
            }
            _loadedViews = null;
        }
        // Version 16 embedded the same descriptor in each member. Copies could
        // share a name but have different IDs. Preserve them as separate views.
        foreach (var entity in Entities)
        {
            if (entity.Marker is { } marker && (marker.Id == Guid.Empty || !Enum.IsDefined(marker.Kind) ||
                marker.Letter is not { Length: 1 } || !char.IsAsciiLetterUpper(marker.Letter[0])))
                throw new JsonException("Invalid drawing marker.");
            if (entity.View is { } view && (view.Id == Guid.Empty || !DrawingView.ValidName(view.Name) ||
                !(view.Scale > 0) || !double.IsFinite(view.Scale) || !double.IsFinite(view.RotationDegrees)))
                throw new JsonException("Invalid drawing view properties.");
        }
        CollectViews();
    }
}
