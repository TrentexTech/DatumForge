using CommunityToolkit.Mvvm.ComponentModel;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    public IReadOnlyList<PolygonMode> PolygonModes { get; } = Enum.GetValues<PolygonMode>();

    [ObservableProperty] public partial PolygonMode PolygonKind { get; set; }
    [ObservableProperty] public partial string PolygonSides { get; set; } = "6";

    public string PolygonSummary => Commands.Polygon.Problem ?? PolygonKind switch
    {
        PolygonMode.Inscribed => "Pick the center, then a vertex. The radius reaches each corner.",
        PolygonMode.Circumscribed => "Pick the center, then the midpoint of a side. The radius touches each side.",
        _ => "Pick the first edge. The polygon lies to the left as you go from start to end."
    };

    partial void OnPolygonKindChanged(PolygonMode value) => UpdatePolygon();
    partial void OnPolygonSidesChanged(string value) => UpdatePolygon();

    private void UpdatePolygon()
    {
        int.TryParse(PolygonSides, out var sides);
        Commands.ConfigurePolygon(new(sides, PolygonKind));
        OnPropertyChanged(nameof(PolygonSummary));
        if (Commands.Tool == DrawingCommand.Polygon)
        {
            LayoutRevision++;
            StatusText = Commands.PolygonPrompt;
        }
    }
}
