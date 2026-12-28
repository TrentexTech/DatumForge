using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.ViewModels;

public sealed record WelcomeFile(RecentFileEntry Entry, bool IsProject)
{
    public string Kind => IsProject ? "Project" : "Drawing";
    public string LastOpened => Entry.LastOpenedUtc == default ? "—" : Entry.LastOpenedUtc.ToLocalTime().ToString("g");
    public string RemoveLabel => $"Remove {Entry.DisplayName} from recent files";
}

public partial class MainViewModel
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRecentSearch))]
    public partial string? RecentSearch { get; set; }
    public bool HasRecentSearch => !string.IsNullOrEmpty(RecentSearch);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowAllFiles), nameof(ShowProjects), nameof(ShowDrawings))]
    public partial string RecentFilter { get; private set; } = "All";
    public bool ShowAllFiles => RecentFilter == "All";
    public bool ShowProjects => RecentFilter == "Projects";
    public bool ShowDrawings => RecentFilter == "Drawings";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasVisibleFiles))]
    public partial IReadOnlyList<WelcomeFile> VisibleRecentFiles { get; private set; } = [];
    public bool HasVisibleFiles => VisibleRecentFiles.Count > 0;
    public bool NoMatchingFiles => !HasNoRecentItems && VisibleRecentFiles.Count == 0;

    [ObservableProperty] public partial string? WelcomeMessage { get; private set; }

    partial void OnStatusTextChanged(string value)
    {
        if (IsWelcomeVisible) WelcomeMessage = value;
    }

    partial void OnRecentSearchChanged(string? value) => FilterRecentItems();
    partial void OnRecentFilterChanged(string value) => FilterRecentItems();

    [RelayCommand]
    private void FilterFiles(string filter) => RecentFilter = filter;

    [RelayCommand]
    private void ResetFileFilters()
    {
        RecentSearch = null;
        RecentFilter = "All";
    }

    private void RefreshRecentItems()
    {
        OnPropertyChanged(nameof(RecentProjects));
        OnPropertyChanged(nameof(RecentDrawings));
        OnPropertyChanged(nameof(HasRecentProjects));
        OnPropertyChanged(nameof(HasRecentDrawings));
        OnPropertyChanged(nameof(HasNoRecentItems));
        FilterRecentItems();
    }

    private void FilterRecentItems()
    {
        var query = RecentSearch?.Trim() ?? string.Empty;
        VisibleRecentFiles = RecentProjects.Select(entry => new WelcomeFile(entry, true))
            .Concat(RecentDrawings.Select(entry => new WelcomeFile(entry, false)))
            .Where(file => ShowAllFiles || file.IsProject == ShowProjects)
            .Where(file => file.Entry.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           file.Entry.Path.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(file => file.Entry.LastOpenedUtc)
            .ToArray();
        OnPropertyChanged(nameof(NoMatchingFiles));
    }

    [RelayCommand]
    private Task OpenRecentProjectAsync(RecentFileEntry? entry) =>
        entry is null ? Task.CompletedTask : OpenWelcomeFileAsync(new WelcomeFile(entry, true));

    [RelayCommand]
    private Task OpenRecentDrawingAsync(RecentFileEntry? entry) =>
        entry is null ? Task.CompletedTask : OpenWelcomeFileAsync(new WelcomeFile(entry, false));

    [RelayCommand]
    private async Task OpenWelcomeFileAsync(WelcomeFile file)
    {
        if (!File.Exists(file.Entry.Path))
        {
            await ForgetFileAsync(file, missing: true);
            return;
        }

        try
        {
            if (file.IsProject) await OpenProjectAsync(file.Entry.Path);
            else await OpenDrawingAsync(file.Entry.Path);
        }
        catch (Exception exception) { StatusText = $"Could not open recent {file.Kind.ToLowerInvariant()}: {exception.Message}"; }
    }

    [RelayCommand]
    private Task RemoveRecentFileAsync(WelcomeFile file) => ForgetFileAsync(file, missing: false);

    private async Task ForgetFileAsync(WelcomeFile file, bool missing)
    {
        var entries = file.IsProject ? UserSettings.RecentProjects : UserSettings.RecentDrawings;
        var index = entries.IndexOf(file.Entry);
        if (index < 0) return;
        entries.RemoveAt(index);
        try
        {
            await SaveUserSettingsAsync();
            StatusText = missing ? $"Removed missing {file.Kind.ToLowerInvariant()}: {file.Entry.DisplayName}"
                : $"Removed {file.Entry.DisplayName} from recent files.";
        }
        catch (Exception exception)
        {
            entries.Insert(Math.Min(index, entries.Count), file.Entry);
            StatusText = $"Could not update recent files: {exception.Message}";
        }
        RefreshRecentItems();
    }
}
