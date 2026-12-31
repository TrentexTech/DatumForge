using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;

namespace DatumForge.App.Output;

internal sealed record PdfDetails(string Title, string Author, string Subject, bool Layers);

internal static class SheetPdf
{
    private const float PointsPerMm = 72f / 25.4f;

    public static void Save(string path, IReadOnlyList<SheetScene> pages, PdfDetails details)
    {
        if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Choose a .pdf file.");
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                Write(stream, pages, details);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public static void Write(Stream destination, IReadOnlyList<SheetScene> pages, PdfDetails details)
    {
        if (pages.Count == 0) throw new InvalidDataException("Select at least one sheet.");
        using var buffer = new MemoryStream();
        var metadata = new SKDocumentPdfMetadata
        {
            // Skia rounds the media box to this grid. Use 100 steps per mm for metric paper.
            Title = details.Title,
            Author = details.Author,
            Subject = details.Subject,
            Creator = "DatumForge",
            RasterDpi = 2540
        };
        using (var pdf = SKDocument.CreatePdf(details.Layers ? buffer : destination, metadata)
            ?? throw new IOException("Cannot create PDF output."))
        {
            foreach (var scene in pages)
            {
                if (scene.Runs.Count == 0) throw new InvalidDataException($"{scene.Sheet.Name} has no printable content.");
                if (details.Layers)
                    foreach (var run in scene.Runs) Page(pdf, scene, run);
                else Page(pdf, scene, null);
            }
            pdf.Close();
        }
        if (details.Layers) ComposeLayers(destination, buffer, pages, details);
    }

    private static void Page(SKDocument pdf, SheetScene scene, SheetScene.Run? run)
    {
        var canvas = pdf.BeginPage((float)scene.Sheet.Width * PointsPerMm, (float)scene.Sheet.Height * PointsPerMm);
        canvas.Scale(PointsPerMm);
        if (run == null) scene.Draw(canvas);
        else canvas.DrawPicture(run.Picture);
        pdf.EndPage();
    }

    // Skia owns text subsetting and all path rendering. Import each run as a vector form,
    // associating non-adjacent runs with the same optional content group without reordering.
    private static void ComposeLayers(Stream destination, MemoryStream buffer, IReadOnlyList<SheetScene> pages, PdfDetails details)
    {
        buffer.Position = 0;
        using var source = XPdfForm.FromStream(buffer);
        using var document = new PdfDocument { Version = 17 };
        document.Info.Title = details.Title;
        document.Info.Author = details.Author;
        document.Info.Subject = details.Subject;
        document.Info.Creator = "DatumForge";
        var layers = new Dictionary<Guid, PdfDictionary>();
        var order = new PdfArray(document);
        var index = 0;
        foreach (var scene in pages)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromMillimeter(scene.Sheet.Width);
            page.Height = XUnit.FromMillimeter(scene.Sheet.Height);
            using var gfx = XGraphics.FromPdfPage(page);
            foreach (var run in scene.Runs)
            {
                if (!layers.TryGetValue(run.Layer, out var group))
                {
                    group = new PdfDictionary(document);
                    group.Elements.SetName("/Type", "/OCG");
                    group.Elements.SetString("/Name", run.Name);
                    document.Internals.AddObject(group);
                    layers.Add(run.Layer, group);
                    order.Elements.Add(group.Reference!);
                }
                source.PageNumber = ++index;
                gfx.DrawImage(source, 0, 0, page.Width.Point, page.Height.Point);
                var forms = page.Resources.Elements.GetDictionary("/XObject")!;
                foreach (var key in forms.Elements.Keys)
                {
                    var form = forms.Elements.GetDictionary(key)!;
                    if (!form.Elements.ContainsKey("/OC")) form.Elements["/OC"] = group.Reference!;
                }
            }
        }
        var config = new PdfDictionary(document);
        config.Elements["/Order"] = order;
        config.Elements.SetName("/BaseState", "/ON");
        var properties = new PdfDictionary(document);
        properties.Elements["/OCGs"] = order;
        properties.Elements["/D"] = config;
        document.Internals.Catalog.Elements["/OCProperties"] = properties;
        document.Save(destination, false);
    }
}
