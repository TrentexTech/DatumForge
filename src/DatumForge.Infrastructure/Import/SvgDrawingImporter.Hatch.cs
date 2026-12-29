using System.Collections.Immutable;
using System.Text.Json;
using System.Xml.Linq;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Import;

public sealed partial class SvgDrawingImporter
{
    private readonly Dictionary<Guid, Guid> _boundaryIds = [];

    private bool NativeHatch(XElement element, Style style, Matrix matrix)
    {
        // A nonuniform transformation no longer has a single spacing for both families.
        // Leave the visible primitives to the normal SVG reader in that case.
        if (!matrix.Uniform || matrix.Scale <= 0) return false;
        if (!Enum.TryParse<HatchPattern>((string?)element.Attribute("data-hatch"), out var pattern) ||
            !Enum.IsDefined(pattern)) throw new InvalidDataException("Unknown hatch pattern.");
        ImmutableArray<HatchLoop> loops;
        try
        {
            loops = JsonSerializer.Deserialize<ImmutableArray<HatchLoop>>((string?)element.Attribute("data-loops") ?? "");
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid SVG hatch loops.", ex); }
        var values = Numbers((string?)element.Attribute("data-contours"), 2 * MaxPoints);
        if (values.Length % 2 != 0 || values.Length / 2 > MaxPoints - _points)
            throw new InvalidDataException("Invalid SVG hatch point count.");
        var spacing = Length((string?)element.Attribute("data-spacing")) * matrix.Scale;
        var angle = Length((string?)element.Attribute("data-angle"));
        var (sin, cos) = double.SinCosPi(angle / 180);
        var mapped = Math.Atan2(matrix.B * cos - matrix.D * sin, matrix.A * cos - matrix.C * sin) * 180 / Math.PI;
        if (matrix.A * matrix.D > matrix.B * matrix.C) mapped += 180;
        if (matrix.B == 0 && matrix.C == 0 && matrix.A > 0 && matrix.D < 0) mapped = angle;
        var hatch = new DrawingEntity
        {
            Kind = EntityKind.Hatch,
            Hatch = new(pattern, spacing, mapped, (string?)element.Attribute("data-associative") == "true", loops)
        };
        for (var i = 0; i < values.Length; i += 2)
            hatch.Points.Add(matrix.Map(new(values[i], values[i + 1])));
        if (Layer(style, matrix, false) is { } layer) Add(layer, hatch);
        return true;
    }

    private void RestoreHatchLinks()
    {
        foreach (var entity in _drawing.Entities)
        {
            if (entity.Hatch is not { } hatch) continue;
            entity.Hatch = hatch with
            {
                Associative = hatch.Associative && hatch.Loops.All(l => _boundaryIds.ContainsKey(l.SourceId)),
                Loops = [.. hatch.Loops.Select(l => l with { SourceId = _boundaryIds.GetValueOrDefault(l.SourceId) })]
            };
        }
    }
}
