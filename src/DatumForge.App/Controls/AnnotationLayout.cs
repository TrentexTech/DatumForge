using Avalonia;

namespace DatumForge.App.Controls;

// Screen-space only. Keep the hit box with the lettering and leave model coordinates intact.
internal sealed class AnnotationLayout
{
    private Rect _viewport;
    private readonly Dictionary<(int X, int Y), List<Rect>> _cells = [];

    public void Reset(Rect viewport)
    {
        _viewport = viewport;
        if (_cells.Count > 4096) _cells.Clear();
        else foreach (var cell in _cells.Values) cell.Clear();
    }

    public Rect Place(Rect requested, Point normal)
    {
        var result = requested;
        if (Overlaps(requested))
        {
            // Search nearby rows first, preferring the outside of the dimension.
            var direction = normal.Y > 0 ? 1 : -1;
            for (var i = 1; i <= 8; i++)
            {
                var dy = direction * ((i + 1) / 2) * (requested.Height + 3);
                var candidate = requested.Translate(new(0, i % 2 == 1 ? dy : -dy));
                if (candidate.Top < 0 || candidate.Bottom > _viewport.Bottom || Overlaps(candidate)) continue;
                result = candidate;
                break;
            }
        }
        Reserve(result);
        return result;
    }

    public void Reserve(Rect result)
    {
        var (left, top, right, bottom) = Cells(result);
        for (var y = top; y <= bottom; y++)
            for (var x = left; x <= right; x++)
            {
                if (!_cells.TryGetValue((x, y), out var list)) _cells[(x, y)] = list = [];
                list.Add(result);
            }
    }

    private bool Overlaps(Rect box)
    {
        var padded = box.Inflate(1);
        var (left, top, right, bottom) = Cells(padded);
        for (var y = top; y <= bottom; y++)
            for (var x = left; x <= right; x++)
                if (_cells.TryGetValue((x, y), out var list))
                    foreach (var other in list)
                        if (other.Intersects(padded)) return true;
        return false;
    }

    private (int, int, int, int) Cells(Rect box)
    {
        var region = box.Intersect(_viewport);
        return ((int)(region.Left / 96), (int)(region.Top / 32), (int)(region.Right / 96), (int)(region.Bottom / 32));
    }
}
