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
        if (entity.Kind == EntityKind.Leader)
        {
            if (entity.HoleCount > 0)
            {
                var nearest = _holes.MinBy(h => EntityGeometry.Distance(h.Points[0], entity.Points[1]))!;
                entity.Attachment = LeaderGeometry.HoleLink(nearest, _holes);
                entity.View = CommonView(_holes);
                entity.MeasurementScale = entity.View?.Scale ?? 1;
            }
            else AttachLeader(entity, [], creating: true);
            return;
        }
        if (!Measured(entity)) return;
        entity.View = entity.DimensionKind switch
        {
            DimensionKind.Linear => SpanView(entity.Points[0], entity.Points[1], entity),
            DimensionKind.Angular => FirstAngleLine != null && _secondAngleLine != null ?
                CommonView([FirstAngleLine, _secondAngleLine]) : null,
            _ => _dimensionCurve?.View
        };
        if (entity.Kind == EntityKind.Dimension && _dimensionCurve is { } source)
            entity.Attachment = new(new(source.Id, 0));
        if (entity.DimensionKind == DimensionKind.Angular && FirstAngleLine != null && _secondAngleLine != null)
            entity.Attachment = AngularDimension.Link(entity, FirstAngleLine, _secondAngleLine, DistanceTolerance);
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
    private DrawingView? SpanView(CadPoint start, CadPoint end, DrawingEntity? dimension = null)
    {
        var visible = Drawing!.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
        var a = At(start);
        var b = At(end);
        if (a.owner?.Id != b.owner?.Id) return null;
        if (dimension != null && a.feature != null && b.feature != null)
            dimension.Attachment = new(a.feature, b.feature);
        return a.owner;

        (DrawingView? owner, FeaturePoint? feature) At(CadPoint pick)
        {
            DrawingView? match = null;
            FeaturePoint? feature = null;
            var shared = false;
            foreach (var source in _viewFeatures.Query(Drawing, CadSelectionBounds.Around(pick, DistanceTolerance)))
            {
                if (!source.IsViewVisible || !visible.Contains(source.LayerId)) continue;
                var features = DraftLinks.Features(source);
                for (var i = 0; i < features.Count; i++)
                {
                    if (EntityInspection.Distance(features[i], pick) >= DistanceTolerance) continue;
                    if (feature != null && source.View?.Id != match?.Id) return default;
                    if (feature != null && source.Id != feature.Source) shared = true;
                    feature ??= new(source.Id, i);
                    match = source.View;
                }
            }
            return (match, shared ? null : feature);
        }
    }
}
