using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using DatumForge.Core.Editing;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public sealed record ShortcutDefinition(string Id, string Name, string Category, string? CommandParameter = null);

public static class ShortcutCatalog
{
    public static KeyGesture? ParseGesture(string text)
    {
        try
        {
            var gesture = KeyGesture.Parse(text);
            return gesture.Key != Key.None && Enum.IsDefined(gesture.Key) ? gesture : null;
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    public static IReadOnlyList<ShortcutDefinition> All { get; } =
    [
        new(KeyBindingDefaults.Save, "Save", "Editing"),
        new(KeyBindingDefaults.Undo, "Undo", "Editing"),
        new(KeyBindingDefaults.Redo, "Redo", "Editing"),
        new(KeyBindingDefaults.Erase, "Erase selection", "Editing"),
        new(KeyBindingDefaults.CommandBar, "Focus command bar or canvas", "Editing"),
        new(KeyBindingDefaults.Select, "Select tool", "Draw", "Select"),
        new(KeyBindingDefaults.Line, "Line tool", "Draw", "Line"),
        new(KeyBindingDefaults.Polyline, "Polyline tool", "Draw", "Polyline"),
        new(KeyBindingDefaults.Spline, "Spline tool", "Draw", "Spline"),
        new(KeyBindingDefaults.Bezier, "Bézier tool", "Draw", "Bezier"),
        new(KeyBindingDefaults.Polygon, "Polygon tool", "Draw", "Polygon"),
        new(KeyBindingDefaults.Circle, "Circle tool", "Draw", "Circle"),
        new(KeyBindingDefaults.Ellipse, "Ellipse tool", "Draw", "Ellipse"),
        new(KeyBindingDefaults.EllipticalArc, "Elliptical arc tool", "Draw", "EllipticalArc"),
        new(KeyBindingDefaults.Arc, "Arc tool", "Draw", "Arc"),
        new(KeyBindingDefaults.Rectangle, "Rectangle tool", "Draw", "Rectangle"),
        new(KeyBindingDefaults.CenterMark, "Center mark", "Annotate", "CenterMark"),
        new(KeyBindingDefaults.Centerline, "Centerline", "Annotate", "Centerline"),
        new(KeyBindingDefaults.Leader, "Leader or hole callout", "Annotate", "Leader"),
        new(KeyBindingDefaults.Text, "Text tool", "Annotate", "Text"),
        new(KeyBindingDefaults.Dimension, "Aligned dimension", "Annotate", "Dimension"),
        new(KeyBindingDefaults.DimHorizontal, "Horizontal dimension", "Annotate", "DimHorizontal"),
        new(KeyBindingDefaults.DimVertical, "Vertical dimension", "Annotate", "DimVertical"),
        new(KeyBindingDefaults.DimRadius, "Radius dimension", "Annotate", "DimRadius"),
        new(KeyBindingDefaults.DimDiameter, "Diameter dimension", "Annotate", "DimDiameter"),
        new(KeyBindingDefaults.DimAngular, "Angular dimension", "Annotate", "DimAngular"),
        new(KeyBindingDefaults.DimAngular3P, "Three-point angular dimension", "Annotate", "DimAngular3P"),
        new(KeyBindingDefaults.Move, "Move tool", "Modify", "Move"),
        new(KeyBindingDefaults.Copy, "Copy tool", "Modify", "Copy"),
        new(KeyBindingDefaults.Rotate, "Rotate tool", "Modify", "Rotate"),
        new(KeyBindingDefaults.Scale, "Scale tool", "Modify", "Scale"),
        new(KeyBindingDefaults.Mirror, "Mirror tool", "Modify", "Mirror"),
        new(KeyBindingDefaults.Array, "Array tool", "Modify", "Array"),
        new(KeyBindingDefaults.Stretch, "Stretch tool", "Modify", "Stretch"),
        new(KeyBindingDefaults.Split, "Split tool", "Modify", "Split"),
        new(KeyBindingDefaults.Trim, "Trim tool", "Modify", "Trim"),
        new(KeyBindingDefaults.Extend, "Extend tool", "Modify", "Extend"),
        new(KeyBindingDefaults.Offset, "Offset tool", "Modify", "Offset"),
        new(KeyBindingDefaults.Fillet, "Fillet tool", "Modify", "Fillet"),
        new(KeyBindingDefaults.Chamfer, "Chamfer tool", "Modify", "Chamfer"),
        new(KeyBindingDefaults.Join, "Join tool", "Modify", "Join"),
        new(KeyBindingDefaults.Explode, "Explode tool", "Modify", "Explode"),
        new(KeyBindingDefaults.ToggleGrid, "Toggle grid", "View"),
        new(KeyBindingDefaults.ToggleOrtho, "Toggle orthographic tracking", "View"),
        new(KeyBindingDefaults.TogglePolar, "Toggle polar tracking", "View"),
        new(KeyBindingDefaults.ToggleGridSnap, "Toggle grid snap", "View"),
        new(KeyBindingDefaults.ToggleObjectSnap, "Toggle object snap", "View")
    ];
}

public partial class SettingsViewModel : ViewModelBase
{
    private readonly MainViewModel _mainViewModel;

    public SettingsViewModel(MainViewModel mainViewModel)
    {
        _mainViewModel = mainViewModel;
        Shortcuts = ShortcutCatalog.All.Select(definition => new ShortcutItemViewModel(
            definition, mainViewModel.UserSettings.KeyBindings.GetValueOrDefault(definition.Id, string.Empty))).ToArray();
        foreach (var item in Shortcuts)
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ShortcutItemViewModel.Gesture)) RefreshShortcuts();
            };
        Categories = [AllCategories, .. Shortcuts.Select(item => item.Category).Distinct()];
        Typography = mainViewModel.UserSettings.Preferences.Typography;
        IsLightTheme = mainViewModel.UserSettings.Preferences.Theme == UserPreferences.LightTheme;
        IsArcEndSecond = mainViewModel.IsArcEndSecond;
        RecentItemLimit = mainViewModel.UserSettings.Preferences.RecentItemLimit;
        RecoverySeconds = mainViewModel.UserSettings.Preferences.RecoverySeconds.ToString();
        HistoryCount = mainViewModel.UserSettings.Preferences.HistoryCount.ToString();
        HistoryMiB = mainViewModel.UserSettings.Preferences.HistoryMiB.ToString();
        RefreshShortcuts();

        var assembly = typeof(SettingsViewModel).Assembly;
        Version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                  ?? assembly.GetName().Version?.ToString()
                  ?? "Development build";
        Executable = Path.GetFileName(Environment.ProcessPath) ?? "DatumForge.App";
        Runtime = $".NET {Environment.Version} · {RuntimeInformation.ProcessArchitecture}";
        LocalData = mainViewModel.UserDataDirectory;
    }

    private const string AllCategories = "All categories";
    public IReadOnlyList<ShortcutItemViewModel> Shortcuts { get; }
    public IReadOnlyList<string> Categories { get; }
    public string Version { get; }
    public string Executable { get; }
    public string Runtime { get; }
    public string LocalData { get; }
    public string License => "MIT License";

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial string Category { get; set; } = AllCategories;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Theme), nameof(HasChanges))]
    public partial bool IsLightTheme { get; set; }
    public string Theme => IsLightTheme ? UserPreferences.LightTheme : UserPreferences.DarkTheme;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasChanges))]
    public partial TypographyPreferences Typography { get; set; } = new();
    [ObservableProperty] public partial bool IsArcEndSecond { get; set; }
    [ObservableProperty] public partial int RecentItemLimit { get; set; }
    [ObservableProperty] public partial string RecoverySeconds { get; set; } = "";
    partial void OnRecoverySecondsChanged(string value) => RefreshShortcuts();
    [ObservableProperty] public partial string HistoryCount { get; set; } = "";
    partial void OnHistoryCountChanged(string value) => RefreshShortcuts();
    [ObservableProperty] public partial string HistoryMiB { get; set; } = "";
    partial void OnHistoryMiBChanged(string value) => RefreshShortcuts();
    [ObservableProperty] public partial bool HasMatches { get; private set; }
    [ObservableProperty] public partial bool CanReset { get; private set; }
    [ObservableProperty] public partial bool IsSaving { get; private set; }
    [ObservableProperty] public partial string SaveError { get; private set; } = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    public partial string ValidationMessage { get; private set; } = "";

    public bool HasValidationMessage => ValidationMessage.Length > 0;
    public bool HasSearch => !string.IsNullOrEmpty(SearchText);
    public bool HasChanges => Theme != _mainViewModel.UserSettings.Preferences.Theme ||
        Typography != _mainViewModel.UserSettings.Preferences.Typography ||
        IsArcEndSecond != _mainViewModel.IsArcEndSecond ||
        RecentItemLimit != _mainViewModel.UserSettings.Preferences.RecentItemLimit ||
        RecoverySeconds != _mainViewModel.UserSettings.Preferences.RecoverySeconds.ToString() ||
        HistoryCount != _mainViewModel.UserSettings.Preferences.HistoryCount.ToString() ||
        HistoryMiB != _mainViewModel.UserSettings.Preferences.HistoryMiB.ToString() ||
        Shortcuts.Any(item => item.Gesture != _mainViewModel.UserSettings.KeyBindings.GetValueOrDefault(item.Id, ""));

    partial void OnRecentItemLimitChanged(int value) => OnPropertyChanged(nameof(HasChanges));
    partial void OnIsArcEndSecondChanged(bool value) => OnPropertyChanged(nameof(HasChanges));
    partial void OnCategoryChanged(string value) => FilterShortcuts();
    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasSearch));
        FilterShortcuts();
    }

    private void FilterShortcuts()
    {
        var query = SearchText?.Trim() ?? "";
        foreach (var item in Shortcuts)
            item.MatchesFilter = (Category == AllCategories || item.Category == Category) &&
                (item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 item.Gesture.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 item.Category.Contains(query, StringComparison.OrdinalIgnoreCase));
        HasMatches = Shortcuts.Any(item => item.MatchesFilter);
    }

    private void RefreshShortcuts()
    {
        FilterShortcuts();
        CanReset = Shortcuts.Any(item => item.IsCustom);
        OnPropertyChanged(nameof(HasChanges));

        var assigned = new Dictionary<KeyGesture, ShortcutItemViewModel>();
        string? error = null;
        foreach (var item in Shortcuts)
        {
            item.HasError = false;
            if (string.IsNullOrWhiteSpace(item.Gesture)) continue;
            if (ShortcutCatalog.ParseGesture(item.Gesture) is not { } gesture)
            {
                item.HasError = true;
                error ??= $"{item.Gesture} is not a valid shortcut for {item.Name}.";
                continue;
            }
            if (assigned.TryAdd(gesture, item)) continue;
            var first = assigned[gesture];
            first.HasError = item.HasError = true;
            error ??= $"{item.Gesture} is assigned to both {first.Name} and {item.Name}.";
        }
        ValidationMessage = error ?? ValidateHistorySettings();
    }

    private string ValidateHistorySettings()
    {
        if (!int.TryParse(RecoverySeconds, out var valueRecoverySeconds) || valueRecoverySeconds is < 5 or > 3600)
            return "Workspace · Recovery interval (seconds) must be 5–3600.";
        if (!int.TryParse(HistoryCount, out var valueHistoryCount) || valueHistoryCount is < 1 or > 10000)
            return "Workspace · Maximum revisions must be 1–10000.";
        if (!int.TryParse(HistoryMiB, out var valueHistoryMiB) || valueHistoryMiB is < 1 or > 102400)
            return "Workspace · Storage per document (MiB) must be 1–102400.";
        return "";
    }

    public void ResetKeyBindings()
    {
        foreach (var shortcut in Shortcuts) shortcut.Reset();
    }

    public async Task<bool> SaveAsync()
    {
        if (HasValidationMessage || IsSaving) return false;
        IsSaving = true;
        SaveError = "";
        try
        {
            await _mainViewModel.UpdateSettingsAsync(
                Shortcuts.ToDictionary(item => item.Id, item => item.Gesture, StringComparer.OrdinalIgnoreCase),
                new UserPreferences
                {
                    Theme = Theme,
                    RecoverySeconds = int.Parse(RecoverySeconds),
                    HistoryCount = int.Parse(HistoryCount),
                    HistoryMiB = int.Parse(HistoryMiB),
                    Typography = Typography,
                    ArcOrder = IsArcEndSecond ? ArcPointOrder.StartEndMid : ArcPointOrder.StartMidEnd,
                    RecentItemLimit = RecentItemLimit
                });
            OnPropertyChanged(nameof(HasChanges));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SaveError = $"Could not save settings. {exception.Message}";
            return false;
        }
        finally { IsSaving = false; }
    }
}

public partial class ShortcutItemViewModel : ViewModelBase
{
    public ShortcutItemViewModel(ShortcutDefinition definition, string gesture)
    {
        Id = definition.Id;
        Name = definition.Name;
        Category = definition.Category;
        Gesture = gesture;
    }

    public string Id { get; }
    public string Name { get; }
    public string Category { get; }

    private string DefaultGesture => KeyBindingDefaults.Values.GetValueOrDefault(Id, "");
    public bool IsCustom => Gesture != DefaultGesture;
    public bool IsUnassigned => string.IsNullOrWhiteSpace(Gesture);
    public string ResetLabel => $"Reset {Name}";
    public void Reset() => Gesture = DefaultGesture;

    [ObservableProperty] public partial bool HasError { get; set; }
    [ObservableProperty] public partial bool MatchesFilter { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayGesture), nameof(IsCustom), nameof(IsUnassigned))]
    public partial string Gesture { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayGesture))]
    public partial bool IsCapturing { get; set; }

    public string DisplayGesture => IsCapturing
        ? "Press shortcut…"
        : IsUnassigned ? "Not assigned" : Gesture;
}
