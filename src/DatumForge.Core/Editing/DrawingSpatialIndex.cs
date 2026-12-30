using DatumForge.Core.Models;

namespace DatumForge.Core.Editing;

/// <summary>
/// A reusable, drawing-order-preserving broad phase. Exact visibility, hit and snap
/// tests run on the returned candidates. Invalidate after editing geometry in place.
/// </summary>
public sealed class DrawingSpatialIndex
{
    private const int Fanout = 16;
    private const int AppendLimit = 128;
    private readonly Func<DrawingEntity, (double World, double Pixels)>? _renderPadding;
    private readonly List<Node[]> _levels = [];
    private readonly List<Node> _appended = [];
    private List<DrawingEntity>? _source;
    private DrawingUnits _units;
    private int _count;
    private int _revision;

    // Leaves refer to positions in the drawing. Parents refer to contiguous groups
    // of children in the preceding level. Padding is only applied to render queries.
    private readonly record struct Node(CadSelectionBounds Bounds, int Index,
        double WorldPadding = 0, double PixelPadding = 0, bool CenterOnly = false);

    private readonly Func<DrawingEntity, TextPlacement>? _measureText;

    public DrawingSpatialIndex(Func<DrawingEntity, (double World, double Pixels)>? renderPadding = null,
        Func<DrawingEntity, TextPlacement>? measureText = null) =>
        (_renderPadding, _measureText) = (renderPadding, measureText);

    public void Invalidate()
    {
        _source = null;
        _levels.Clear();
        _appended.Clear();
    }

    /// <summary>Keep the packed tree for small, known appends. Rebuild lazily for other edits.</summary>
    public void OnDrawingChanged(DrawingDocument? drawing)
    {
        if (drawing is not null && _source == drawing.Entities && _units == drawing.Units && _levels.Count > 0 &&
            drawing.GeometryRevision == _revision + 1 && drawing.LastAppendStart == _count &&
            _appended.Count + drawing.Entities.Count - _count <= AppendLimit)
        {
            AddLeaves(drawing.Entities, _count, _appended);
            _count = drawing.Entities.Count;
            _revision = drawing.GeometryRevision;
            return;
        }
        Invalidate();
    }

    public IReadOnlyList<DrawingEntity> Query(DrawingDocument drawing, CadSelectionBounds area,
        bool includeArcCenters = false, double worldUnitsPerPixel = 0)
    {
        var entities = drawing.Entities;
        if (_source is not null && (_source != entities || _units != drawing.Units ||
            _count != entities.Count || _revision != drawing.GeometryRevision))
            OnDrawingChanged(drawing);
        if (_source is null) Build(drawing);
        if (_levels.Count == 0) return [];

        var root = _levels[^1][0].Bounds;
        if (_appended.Count == 0 && area.Left <= root.Left && area.Right >= root.Right &&
            area.Bottom <= root.Bottom && area.Top >= root.Top)
            return entities;

        var hits = new List<int>();
        Visit(_levels.Count - 1, _levels[^1][0]);
        foreach (var leaf in _appended) Visit(0, leaf);
        if (hits.Count == 0) return [];

        return InDrawingOrder(entities, hits);

        void Visit(int level, in Node node)
        {
            if (node.CenterOnly && !includeArcCenters) return;
            var bounds = node.Bounds;
            if (worldUnitsPerPixel > 0)
                bounds = bounds.Inflate(node.WorldPadding + node.PixelPadding * worldUnitsPerPixel);
            if (!bounds.Intersects(area)) return;
            if (level == 0)
            {
                hits.Add(node.Index);
                return;
            }

            var children = _levels[level - 1];
            var end = Math.Min(node.Index + Fanout, children.Length);
            for (var i = node.Index; i < end; i++) Visit(level - 1, children[i]);
        }
    }

    // Preserve paint order, topmost hits and equal-distance snap ties. An arc can
    // match by both its sweep and its center, so emit each drawing position once.
    private static List<DrawingEntity> InDrawingOrder(List<DrawingEntity> entities, List<int> hits)
    {
        var result = new List<DrawingEntity>(hits.Count);
        if (hits.Count > entities.Count / 4)
        {
            // Dense views are cheaper to walk once than to sort by drawing position.
            var included = new bool[entities.Count];
            foreach (var index in hits) included[index] = true;
            for (var i = 0; i < included.Length; i++)
                if (included[i]) result.Add(entities[i]);
            return result;
        }

        hits.Sort();
        var previous = -1;
        foreach (var index in hits)
        {
            if (index != previous) result.Add(entities[index]);
            previous = index;
        }
        return result;
    }

    private void AddLeaves(List<DrawingEntity> entities, int start, List<Node> leaves)
    {
        for (var i = start; i < entities.Count; i++)
        {
            var entity = entities[i];
            if (entity.Points.Count == 0) continue;
            var bounds = BoundsOf(entity, out var arcCenter, _measureText);
            if (AnnotationPath.Create(entity, _units) is { } annotation)
                bounds = annotation.IncludeIn(bounds);
            var (world, pixels) = _renderPadding?.Invoke(entity) ?? default;
            leaves.Add(new Node(bounds, i, world, pixels));

            // A shallow arc's center can be far from its visible sweep. Index it separately
            // so the empty space between them doesn't enter every nearby query.
            if (arcCenter is { } center && !bounds.Contains(center, 0))
                leaves.Add(new Node(CadSelectionBounds.Around(center, 0), i, CenterOnly: true));
        }
    }

    private void Build(DrawingDocument drawing)
    {
        _units = drawing.Units;
        var leaves = new List<Node>(drawing.Entities.Count);
        AddLeaves(drawing.Entities, 0, leaves);
        if (leaves.Count > 0)
        {
            var nodes = leaves.ToArray();
            _levels.Add(nodes);
            while (nodes.Length > 1)
            {
                nodes = Pack(nodes);
                _levels.Add(nodes);
            }
        }
        _source = drawing.Entities;
        _count = _source.Count;
        _revision = drawing.GeometryRevision;
    }

    // Sort-Tile-Recursive packing keeps nearby boxes together without subdividing
    // long entities or choosing a grid size in drawing units.
    private static Node[] Pack(Node[] children)
    {
        var parents = new Node[(children.Length + Fanout - 1) / Fanout];
        var slice = (int)Math.Ceiling(Math.Sqrt(parents.Length)) * Fanout;
        Array.Sort(children, ByX);
        for (var i = 0; i < children.Length; i += slice)
            Array.Sort(children, i, Math.Min(slice, children.Length - i), ByY);

        for (var i = 0; i < parents.Length; i++)
        {
            var start = i * Fanout;
            var end = Math.Min(start + Fanout, children.Length);
            var bounds = children[start].Bounds;
            double world = 0, pixels = 0;
            for (var j = start; j < end; j++)
            {
                ref readonly var child = ref children[j];
                bounds = bounds.Union(child.Bounds);
                world = Math.Max(world, child.WorldPadding);
                pixels = Math.Max(pixels, child.PixelPadding);
            }
            parents[i] = new Node(bounds, start, world, pixels);
        }
        return parents;
    }

    private static readonly IComparer<Node> ByX = Comparer<Node>.Create((a, b) =>
        (a.Bounds.Left + a.Bounds.Right).CompareTo(b.Bounds.Left + b.Bounds.Right));
    private static readonly IComparer<Node> ByY = Comparer<Node>.Create((a, b) =>
        (a.Bounds.Bottom + a.Bounds.Top).CompareTo(b.Bounds.Bottom + b.Bounds.Top));

    internal static CadSelectionBounds BoundsOf(DrawingEntity entity, out CadPoint? arcCenter,
        Func<DrawingEntity, TextPlacement>? measureText = null)
    {
        arcCenter = null;
        var points = entity.Points;
        var bounds = CadSelectionBounds.Around(points[0], 0);
        // Include picks as well as derived geometry for grips and exact endpoint snaps.
        for (var i = 1; i < points.Count; i++) bounds = bounds.Include(points[i]);

        if (entity.Kind == EntityKind.Arc && points.Count >= 3 &&
            ArcGeometry.TryCreate(points[0], points[1], points[2], out var arc))
        {
            arcCenter = arc.Center;
            foreach (var point in ArcGeometry.BoundsPoints(arc)) bounds = bounds.Include(point);
            // Match CadArc.ContainsAngle's tolerance at the ends of the sweep.
            return bounds.Inflate(arc.Radius * 1e-9);
        }
        if (entity.Kind is EntityKind.Hatch or EntityKind.CenterMark or EntityKind.Spline or EntityKind.Circle or EntityKind.Ellipse or EntityKind.EllipticalArc or EntityKind.Text or EntityKind.Dimension)
            foreach (var point in EntityGeometry.BoundsPoints(entity, measureText)) bounds = bounds.Include(point);
        return bounds.Inflate(bounds.SegmentMargin);
    }
}
