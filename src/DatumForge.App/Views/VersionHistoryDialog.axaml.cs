using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.App.ViewModels;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class VersionHistoryDialog : ModalDialog
{
    private MainViewModel.VersionHistory _history = null!;
    private IReadOnlyList<SavedVersion> _versions = [];
    private DocumentSnapshot? _preview;
    private bool _confirmRestore;
    private int _request;
    private bool _refreshing;
    protected override bool CanDismiss => IsEnabled;

    public VersionHistoryDialog()
    {
        InitializeComponent();
        Compare.IsCheckedChanged += (_, _) =>
        {
            CurrentPane.IsVisible = Compare.IsChecked == true;
            Panes.ColumnDefinitions = new(CurrentPane.IsVisible ? "*,*" : "*,0");
            if (CurrentPane.IsVisible) CurrentPreview.ShowSnapshot(_history.Current, _history.DrawingId);
        };
        Revisions.SelectionChanged += async (_, _) =>
        {
            if (!_refreshing) await ShowRevisionAsync();
        };
    }

    internal VersionHistoryDialog(MainViewModel model) : this()
    {
        _history = new(model, true);
        Scope.ItemsSource = new[] { "Whole project", "Active drawing" };
        Scope.SelectedIndex = _history.IsProject ? 0 : 1;
        Scope.IsVisible = _history.CanSwitchScope;
        Scope.SelectionChanged += async (_, _) =>
        {
            _history = new(model, Scope.SelectedIndex == 0);
            await RefreshAsync();
        };
        Opened += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        _refreshing = true;
        Scope.IsEnabled = Create.IsEnabled = Revisions.IsEnabled = false;
        ClearPreview();
        DocumentName.Text = _history.Current.Name;
        if (CurrentPane.IsVisible) CurrentPreview.ShowSnapshot(_history.Current, _history.DrawingId);
        try
        {
            _versions = await _history.ListAsync(includeLatest: true);
            Revisions.ItemsSource = _versions.Select(Label).ToArray();
            Revisions.SelectedIndex = _versions.Count == 0 ? -1 : 0;
            if (_versions.Count == 0) Details.Text = "No saved revisions yet. Create a checkpoint to keep this state.";
        }
        catch (Exception ex)
        {
            Revisions.ItemsSource = null;
            Feedback.Text = ex.Message;
            return;
        }
        finally
        {
            _refreshing = false;
            Scope.IsEnabled = Create.IsEnabled = Revisions.IsEnabled = true;
        }
        if (_versions.Count > 0) await ShowRevisionAsync();
    }

    private static string Label(SavedVersion version)
    {
        var entry = version.Entry;
        var title = entry.Checkpoint ?? $"Revision {entry.Revision}";
        if (entry.RelativePath.Length == 0) title += " · on disk";
        var size = version.Bytes < 1024 ? $"{version.Bytes} B" : $"{version.Bytes / 1024d:N1} KiB";
        return $"{title}\n{entry.CreatedAtUtc.LocalDateTime:G} · {size}";
    }

    private void ClearPreview()
    {
        _request++;
        _preview = null;
        _confirmRestore = false;
        Restore.Content = "Restore";
        Restore.IsEnabled = OpenCopy.IsEnabled = false;
        Details.Text = Feedback.Text = null;
        SavedPreview.ShowSnapshot(null);
    }

    private async Task ShowRevisionAsync()
    {
        ClearPreview();
        if (_versions.ElementAtOrDefault(Revisions.SelectedIndex) is not { } version) return;
        var request = _request;
        Details.Text = version.Entry.Description;
        try
        {
            var preview = await _history.LoadAsync(version);
            if (request != _request || Owner == null) return;
            SavedPreview.ShowSnapshot(preview, _history.DrawingId);
            _preview = preview;
            Restore.IsEnabled = OpenCopy.IsEnabled = true;
        }
        catch (Exception ex)
        {
            if (request == _request) Feedback.Text = $"Cannot preview this revision. {ex.Message}";
        }
    }

    private async void Create_OnClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(CheckpointName.Text))
        {
            Feedback.Text = "Enter a checkpoint name.";
            CheckpointName.Focus();
            return;
        }
        IsEnabled = false;
        try
        {
            await _history.CheckpointAsync(CheckpointName.Text, Description.Text);
            CheckpointName.Text = Description.Text = "";
            await RefreshAsync();
        }
        catch (Exception ex) { Feedback.Text = ex.Message; }
        finally { IsEnabled = true; }
    }

    private async void Copy_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_preview == null) return;
        IsEnabled = false;
        try
        {
            string? path = null;
            if (_preview.Project != null)
            {
                path = await RecoveryDialog.PickCopyPathAsync(Owner!, _preview);
                if (path == null) return;
            }
            await _history.OpenCopyAsync(_preview, path);
        }
        catch (Exception ex) { Feedback.Text = ex.Message; return; }
        finally { IsEnabled = true; }
        Close();
    }

    private async void Restore_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_preview == null) return;
        if (!_confirmRestore)
        {
            _confirmRestore = true;
            Restore.Content = "Confirm restore";
            Feedback.Text = "Restoring replaces the open content and clears its undo history. Unsaved edits are kept in a checkpoint. Review before saving.";
            return;
        }
        IsEnabled = false;
        try { await _history.RestoreAsync(_preview); }
        catch (Exception ex) { Feedback.Text = ex.Message; return; }
        finally { IsEnabled = true; }
        Close();
    }

    private void Close_OnClick(object? sender, RoutedEventArgs e) => Close();
}
