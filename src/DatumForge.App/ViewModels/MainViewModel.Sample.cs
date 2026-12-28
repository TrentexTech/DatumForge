using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    public void OpenSampleDrawing()
    {
        var outline = new DrawingLayer { Name = "Plate", Color = "#91EBC8", LineWeightMm = 0.3 };
        var centers = new DrawingLayer { Name = "Centerlines", Color = "#93A9B6", Opacity = 0.72, LineType = CadLineType.Center, LineWeightMm = 0.13 };
        var dimensions = new DrawingLayer { Name = "Dimensions", Color = "#BBCBD3", LineWeightMm = 0.18 };
        var drawing = new DrawingDocument
        {
            Name = "Mounting plate",
            DimensionStyle = DimensionStyle.Technical,
            Layers = [outline, centers, dimensions],
            ActiveLayerId = outline.Id
        };

        void Add(DrawingLayer layer, EntityKind kind, double radius, params List<CadPoint> points) =>
            drawing.Entities.Add(new DrawingEntity { LayerId = layer.Id, Kind = kind, Radius = radius, Points = points });

        foreach (var side in new[] { -1, 1 })
        {
            var x = 60 * side;
            Add(outline, EntityKind.Arc, 18, new(x, 18), new(78 * side, 0), new(x, -18));
            Add(outline, EntityKind.Circle, 7, new CadPoint(x, 0));
            Add(outline, EntityKind.Line, 0, new(x, 18), new(24 * side, 18));
            Add(outline, EntityKind.Line, 0, new(x, -18), new(24 * side, -18));
            Add(outline, EntityKind.Arc, 30, new(-24, 18 * side), new(0, 30 * side), new(24, 18 * side));
            Add(centers, EntityKind.CenterMark, 0, new(x, 0), new(x, 11));
        }
        Add(outline, EntityKind.Circle, 13, new CadPoint(0, 0));
        Add(outline, EntityKind.Circle, 16, new CadPoint(0, 0));
        for (var i = 0; i < 6; i++)
        {
            var angle = i * Math.PI / 3;
            Add(outline, EntityKind.Circle, 2.5, new CadPoint(23 * Math.Cos(angle), 23 * Math.Sin(angle)));
        }
        Add(centers, EntityKind.Circle, 23, new CadPoint(0, 0));
        Add(centers, EntityKind.Centerline, 0, new(-83, 0), new(83, 0));
        Add(centers, EntityKind.Centerline, 0, new(0, -34), new(0, 34));
        drawing.Entities.Add(new DrawingEntity
        {
            LayerId = dimensions.Id,
            Kind = EntityKind.Dimension,
            Points = [new(-60, 0), new(60, 0)],
            Radius = 120,
            DimensionOffset = -39
        });
        void Callout(CadPoint center, double radius, int count, CadPoint landing)
        {
            var leader = LeaderGeometry.Callout(center, radius, count, landing)!;
            leader.LayerId = dimensions.Id;
            drawing.Entities.Add(leader);
        }
        Callout(new(60, 0), 7, 1, new(80, 25));
        Callout(new(-11.5, 23 * Math.Sin(Math.PI / 3)), 2.5, 6, new(-30, 30));

        AddTemporaryTab(drawing);
        StatusText = "Sample drawing · Save to keep a copy";
    }
}
