using CommunityToolkit.Mvvm.ComponentModel;
using DatumForge.Core.Commands;
using DatumForge.Core.Editing;

namespace DatumForge.App.ViewModels;

public partial class MainViewModel
{
    public IReadOnlyList<ArrayMode> ArrayModes { get; } = Enum.GetValues<ArrayMode>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsArrayGrid), nameof(IsArrayCircle), nameof(ArrayCountLabel))]
    public partial ArrayMode ArrayKind { get; set; }

    [ObservableProperty] public partial string ArrayCount { get; set; } = "4";
    [ObservableProperty] public partial string ArrayRows { get; set; } = "2";
    [ObservableProperty] public partial string ArraySweep { get; set; } = "360";

    public bool IsArrayGrid => ArrayKind == ArrayMode.Rectangular;
    public bool IsArrayCircle => ArrayKind == ArrayMode.Circular;
    public string ArrayCountLabel => IsArrayGrid ? "Columns" : "Items";
    public string ArraySummary
    {
        get
        {
            if (Commands.Pattern.Problem(SelectedEntityCount) is { } problem) return problem;
            if (SelectedEntityCount == 0) return "Select objects to repeat";
            var copies = SelectedEntityCount * (Commands.Pattern.Positions - 1);
            return $"{copies} new {(copies == 1 ? "object" : "objects")} · Counts include the original";
        }
    }

    partial void OnArrayKindChanged(ArrayMode value) => UpdatePattern();
    partial void OnArrayCountChanged(string value) => UpdatePattern();
    partial void OnArrayRowsChanged(string value) => UpdatePattern();
    partial void OnArraySweepChanged(string value) => UpdatePattern();

    private void UpdatePattern()
    {
        int.TryParse(ArrayCount, out var count);
        int.TryParse(ArrayRows, out var rows);
        DrawingCommandEngine.TryNumber(ArraySweep.Trim().TrimEnd('°').Replace(',', '.'), out var sweep);
        Commands.ConfigureArray(new(ArrayKind, count, rows, sweep));
        OnPropertyChanged(nameof(ArraySummary));
        if (Commands.Tool == DrawingCommand.Array)
        {
            LayoutRevision++;
            StatusText = Commands.IsSelectingTargets ? Commands.TargetPrompt : Commands.ArrayPrompt;
        }
    }
}
