using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private static bool Measured(DrawingEntity entity) =>
        entity.Kind == EntityKind.Dimension || entity.Kind == EntityKind.Leader && entity.HoleCount > 0;

    private static DrawingView? CommonView(DrawingEntity[] sources) =>
        sources.Length > 0 && sources[0].View is { } owner && sources.All(e => e.View?.Id == owner.Id) ? owner : null;

    private void InheritView(DrawingEntity entity)
    {
        if (!Measured(entity) || Drawing!.Views.Count == 0) return;
        entity.View = entity.Kind == EntityKind.Leader ? CommonView(_holes) : entity.DimensionKind switch
        {
            DimensionKind.Linear => SpanView(entity.Points[0], entity.Points[1]),
            DimensionKind.Angular => FirstAngleLine != null && _secondAngleLine != null ?
                CommonView([FirstAngleLine, _secondAngleLine]) : null,
            _ => _dimensionCurve?.View
        };
        if (entity.View != null) entity.MeasurementScale = entity.View.Scale;
    }

    // Both picks must resolve to one visible view. Shared corners within the
    // same view are fine. Never guess a scale for overlapping or mixed views.
    private DrawingView? SpanView(CadPoint start, CadPoint end)
    {
        var visible = Drawing!.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        DrawingView? owner = null;
        bool first = false, second = false;
        foreach (var source in Drawing.Entities)
        {
            if (!source.IsViewVisible || !visible.Contains(source.LayerId)) continue;
            foreach (var point in DraftLinks.Features(source))
            {
                var a = EntityInspection.Distance(point, start) < 1e-8;
                var b = EntityInspection.Distance(point, end) < 1e-8;
                if (!a && !b) continue;
                if (source.View == null || owner != null && owner.Id != source.View.Id) return null;
                owner = source.View;
                first |= a;
                second |= b;
            }
        }
        return first && second ? owner : null;
    }
}
