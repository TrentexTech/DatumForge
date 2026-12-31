using DatumForge.Core.Commands;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Export;
using SkiaSharp;

namespace DatumForge.App.Output;

// Record each consecutive layer run once, in paper millimetres. All output devices replay these pictures.
internal sealed partial class SheetScene : IDisposable
{
    internal sealed record Run(Guid Layer, string Name, SKPicture Picture);
    private readonly List<Run> _runs = [];
    public IReadOnlyList<Run> Runs => _runs;
    public PaperSheet Sheet { get; }
    public List<double> Scales { get; } = [];

    private SheetScene(PaperSheet sheet) => Sheet = sheet;

    public static SheetScene Create(PaperSheet sheet, IReadOnlyDictionary<Guid, DrawingDocument> drawings,
        PaperColor color = PaperColor.Monochrome, double percent = 100)
    {
        sheet.Validate();
        if (percent is < 1 or > 1000 || !double.IsFinite(percent)) throw new InvalidDataException("Choose a print scale from 1 to 1000%.");
        var scene = new SheetScene(sheet);
        try
        {
            foreach (var viewport in sheet.Viewports)
            {
                if (!drawings.TryGetValue(viewport.DrawingId, out var drawing))
                    throw new InvalidDataException("A viewport drawing is missing. Choose another source.");
                if (viewport.ViewId is { } viewId && !drawing.Views.Any(v => v.Id == viewId))
                    throw new InvalidDataException("A named view is missing. Choose another view.");
                var source = new DrawingDocument
                {
                    Units = drawing.Units,
                    LetteringFont = drawing.LetteringFont,
                    DimensionStyle = drawing.DimensionStyle,
                    Layers = drawing.Layers.Select(layer =>
                    {
                        var copy = layer.Clone();
                        copy.IsVisible &= !viewport.HiddenLayers.Contains(layer.Id);
                        return copy;
                    }).ToList(),
                    Entities = drawing.Entities.Where(e => viewport.ViewId == null || e.View?.Id == viewport.ViewId).ToList()
                };
                scene.Scales.Add(scene.Record(source, viewport, color, percent / 100));
            }
            if (sheet.TitleBlock) scene.Frame(drawings, percent / 100);
            return scene;
        }
        catch { scene.Dispose(); throw; }
    }

    private void Frame(IReadOnlyDictionary<Guid, DrawingDocument> drawings, double zoom)
    {
        var paper = Sheet;
        var unit = paper.Viewports.Select(v => drawings[v.DrawingId].Units).Distinct().ToArray();
        var scale = Scales.Distinct().Count() == 1 && Scales[0] > 0
            ? DrawingView.FormatScale(Scales[0] * zoom) : "NTS";
        if (scale.Length > 12 || paper.Viewports.Any(v => v.Scale == 0)) scale = "NTS";
        var layer = new DrawingLayer { Id = Guid.Empty, Name = "Sheet frame", Color = "#000000", LineWeightMm = .35 };
        var border = new DrawingDocument { Layers = [layer] };
        using var font = TypefaceFor(border.LetteringFont);
        using var metrics = new SKFont(font, 100);
        var engine = new DrawingCommandEngine(border) { MeasureTextInEms = s => metrics.MeasureText(s) / 100d };
        var right = paper.Width - paper.Right;
        var bottom = paper.Height - paper.Bottom;
        var factor = Math.Min(1, paper.UsableWidth / 180);
        border.Entities = [new DrawingEntity
        {
            Kind = EntityKind.Rectangle,
            Points = [.. RectangleGeometry.FromOppositeCorners(new(paper.Left, -bottom), new(right, -paper.Top))]
        }, .. engine.TitleBlock(new(right - 180 * factor, -bottom), factor, paper.Paper, paper.Name, paper.Number,
            paper.Revision, paper.Material, scale, unit.Length == 1 ? DimensionGeometry.UnitSymbol(unit[0]) : "Mixed")];
        foreach (var item in border.Entities) item.LayerId = layer.Id;
        Record(border, new PaperViewport
        {
            Width = paper.Width,
            Height = paper.Height,
            Scale = 1,
            AutoCenter = false,
            CenterX = paper.Width / 2,
            CenterY = -paper.Height / 2
        }, PaperColor.Monochrome, zoom);
    }

    private double Record(DrawingDocument source, PaperViewport view, PaperColor color, double zoom)
    {
        if (!SvgDrawingExporter.HasPrintableGeometry(source)) return 0;
        using var face = TypefaceFor(source.LetteringFont);
        using var metrics = new SKFont(face, 100);
        var svg = SvgDrawingExporter.Create(source, text => metrics.MeasureText(text) / 100d).Root!;
        var box = Numbers(svg.Attribute("viewBox")!.Value);
        var unit = source.Units.MillimetersPerUnit();
        var x = view.AutoCenter ? box[0] + box[2] / 2 : view.CenterX;
        var y = view.AutoCenter ? box[1] + box[3] / 2 : -view.CenterY;
        var (s, c) = double.SinCosPi(view.Rotation / 180);
        var w = box[2] * Math.Abs(c) + box[3] * Math.Abs(s);
        var h = box[3] * Math.Abs(c) + box[2] * Math.Abs(s);
        var mm = view.Scale == 0 ? Math.Min(view.Width / w, view.Height / h) : view.Scale * unit;
        if (!(mm > 0 && double.IsFinite(mm))) throw new InvalidDataException("Viewport scale is out of range.");
        foreach (var group in svg.Elements().Where(e => e.Name.LocalName == "g"))
        {
            using var recorder = new SKPictureRecorder();
            var canvas = recorder.BeginRecording(SKRect.Create((float)Sheet.Width, (float)Sheet.Height));
            canvas.Scale((float)zoom, (float)zoom, (float)(Sheet.Width / 2), (float)(Sheet.Height / 2));
            canvas.ClipRect(SKRect.Create((float)view.X, (float)view.Y, (float)view.Width, (float)view.Height));
            canvas.Translate((float)(view.X + view.Width / 2), (float)(view.Y + view.Height / 2));
            canvas.RotateDegrees((float)-view.Rotation);
            canvas.Scale((float)mm);
            canvas.Translate((float)-x, (float)-y);
            DrawGroup(canvas, group, face, color, (float)(unit / mm));
            _runs.Add(new(Guid.Parse(group.Attribute("data-layer-id")!.Value), group.Attribute("data-layer")!.Value,
                recorder.EndRecording()));
        }
        return mm / unit;
    }

    public void Draw(SKCanvas canvas, bool guides = false)
    {
        foreach (var run in _runs) canvas.DrawPicture(run.Picture);
        if (!guides) return;
        using var dash = SKPathEffect.CreateDash([2, 1], 0);
        using var line = new SKPaint
        {
            Color = SKColors.SteelBlue,
            StrokeWidth = (float)Math.Max(Sheet.Width, Sheet.Height) / 900,
            IsStroke = true,
            IsAntialias = true,
            PathEffect = dash
        };
        canvas.DrawRect((float)Sheet.Left, (float)Sheet.Top, (float)Sheet.UsableWidth, (float)Sheet.UsableHeight, line);
        foreach (var v in Sheet.Viewports) canvas.DrawRect((float)v.X, (float)v.Y, (float)v.Width, (float)v.Height, line);
    }

    public SKBitmap Raster(double pixelsPerMm, bool guides = false)
    {
        var bitmap = new SKBitmap((int)Math.Ceiling(Sheet.Width * pixelsPerMm), (int)Math.Ceiling(Sheet.Height * pixelsPerMm));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        canvas.Scale((float)pixelsPerMm);
        Draw(canvas, guides);
        return bitmap;
    }

    public void Dispose()
    {
        foreach (var run in _runs) run.Picture.Dispose();
        _runs.Clear();
    }
}
