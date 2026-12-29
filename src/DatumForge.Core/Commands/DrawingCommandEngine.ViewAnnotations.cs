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

    private readonly DrawingSpatialIndex _viewFeatures = new();

    public double PendingMeasurementScale(CadPoint end)
    {
        if (Drawing == null || Drawing.Views.Count == 0) return 1;
        if (_dimensionCurve != null) return _dimensionCurve.View?.Scale ?? 1;
        return Anchor is { } start ? SpanView(start, DimensionEnd ?? end)?.Scale ?? 1 : 1;
    }

    // Both picks must resolve to one visible view. Shared corners within the
    // same view are fine. Never guess a scale for overlapping or mixed views.
    private DrawingView? SpanView(CadPoint start, CadPoint end)
    {
        var visible = Drawing!.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        var owner = At(start);
        return owner != null && At(end)?.Id == owner.Id ? owner : null;

        DrawingView? At(CadPoint pick)
        {
            DrawingView? match = null;
            foreach (var source in _viewFeatures.Query(Drawing, CadSelectionBounds.Around(pick, 1e-8)))
            {
                if (!source.IsViewVisible || !visible.Contains(source.LayerId) ||
                    !DraftLinks.Features(source).Any(point => EntityInspection.Distance(point, pick) < 1e-8)) continue;
                if (source.View == null || match != null && match.Id != source.View.Id) return null;
                match = source.View;
            }
            return match;
        }
    }
}
