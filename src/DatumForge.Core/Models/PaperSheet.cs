using System.Text.Json.Serialization;

namespace DatumForge.Core.Models;

// Paper coordinates are millimetres from the upper left. Model centers stay in drawing units.
public sealed record PaperSheet
{
    public static IReadOnlyDictionary<string, (double Width, double Height)> Sizes { get; } =
        new Dictionary<string, (double, double)>
        {
            ["A0"] = (841, 1189),
            ["A1"] = (594, 841),
            ["A2"] = (420, 594),
            ["A3"] = (297, 420),
            ["A4"] = (210, 297),
            ["A5"] = (148, 210),
            ["Letter"] = (215.9, 279.4),
            ["Legal"] = (215.9, 355.6),
            ["Tabloid"] = (279.4, 431.8)
        };

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "Sheet 1";
    public string Paper { get; init; } = "A4";
    public bool Landscape { get; init; } = true;
    public double CustomWidth { get; init; } = 210;
    public double CustomHeight { get; init; } = 297;
    public double Left { get; init; } = 10;
    public double Top { get; init; } = 10;
    public double Right { get; init; } = 10;
    public double Bottom { get; init; } = 10;
    public bool TitleBlock { get; init; }
    public string Number { get; init; } = "001";
    public string Revision { get; init; } = "A";
    public string Material { get; init; } = "—";
    public List<PaperViewport> Viewports { get; init; } = [];

    private (double Width, double Height) Size => Paper == "Custom" ? (CustomWidth, CustomHeight)
        : Sizes.TryGetValue(Paper, out var dimensions) ? dimensions : throw new InvalidDataException("Choose a paper size.");
    [JsonIgnore] public double Width => Landscape ? Size.Height : Size.Width;
    [JsonIgnore] public double Height => Landscape ? Size.Width : Size.Height;
    [JsonIgnore] public double UsableWidth => Width - Left - Right;
    [JsonIgnore] public double UsableHeight => Height - Top - Bottom;

    public PaperViewport FullViewport(Guid drawingId) => new()
    {
        DrawingId = drawingId,
        X = Left,
        Y = Top,
        Width = UsableWidth,
        Height = UsableHeight - (TitleBlock ? 34 : 0)
    };

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidDataException("Enter a sheet name.");
        if (!(Width is >= 25 and <= 5000 && Height is >= 25 and <= 5000))
            throw new InvalidDataException("Paper dimensions must be 25–5000 mm.");
        if (!(Left >= 0 && Right >= 0 && Top >= 0 && Bottom >= 0 && UsableWidth >= 1 && UsableHeight >= 1))
            throw new InvalidDataException("Margins must leave room on the paper.");
        if (TitleBlock && (UsableWidth < 100 || UsableHeight < 40))
            throw new InvalidDataException("The title block needs at least 100 × 40 mm inside the margins.");
        if (Viewports is not { Count: > 0 }) throw new InvalidDataException("Add a viewport.");
        foreach (var view in Viewports)
        {
            if (view == null || view.DrawingId == Guid.Empty || view.HiddenLayers == null ||
                !(view.X >= Left && view.Y >= Top && view.Width > 0 && view.Height > 0 &&
                  view.X + view.Width <= Width - Right + 1e-7 && view.Y + view.Height <= Height - Bottom + 1e-7))
                throw new InvalidDataException("Keep each viewport inside the printable margins.");
            if (!double.IsFinite(view.Rotation) || !(view.Scale is >= 0 and <= 100000) ||
                !double.IsFinite(view.CenterX) || !double.IsFinite(view.CenterY))
                throw new InvalidDataException("Check viewport rotation, scale and center.");
        }
    }

    public static void ValidateAll(List<PaperSheet>? sheets)
    {
        if (sheets == null || sheets.Any(s => s == null) || sheets.Select(s => s.Id).Distinct().Count() != sheets.Count)
            throw new InvalidDataException("Missing or repeated paper sheets.");
        foreach (var sheet in sheets) sheet.Validate();
    }

    public static List<PaperSheet> Remap(IEnumerable<PaperSheet> sheets, IReadOnlyDictionary<Guid, Guid> ids) =>
        sheets.Select(sheet => sheet with
        {
            Viewports = sheet.Viewports.Select(v => v with { DrawingId = ids.GetValueOrDefault(v.DrawingId, v.DrawingId) }).ToList()
        }).ToList();
}

public sealed record PaperViewport
{
    public Guid DrawingId { get; init; }
    public Guid? ViewId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public double Scale { get; init; } // 0 fits the visible model. 0.5 is 1:2.
    public double Rotation { get; init; }
    public bool AutoCenter { get; init; } = true;
    public double CenterX { get; init; }
    public double CenterY { get; init; }
    public bool Locked { get; init; }
    public HashSet<Guid> HiddenLayers { get; init; } = [];
}

public enum PaperColor { Monochrome, Grayscale, Color }

public sealed record PrintPreset(string Name, string Printer, PaperColor Color, double Percent, int Copies, bool PdfLayers)
{
    [JsonIgnore]
    public bool IsValid => !string.IsNullOrWhiteSpace(Name) && Printer != null &&
        Enum.IsDefined(Color) && Percent is >= 1 and <= 1000 && Copies is >= 1 and <= 999;
}
