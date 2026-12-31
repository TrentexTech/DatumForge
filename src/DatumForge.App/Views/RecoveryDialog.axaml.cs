using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DatumForge.App.ViewModels;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class RecoveryDialog : ModalDialog
{
    private readonly List<RecoveryCopy> _copies = [];
    private bool _confirmDiscard;
    protected override bool CanDismiss => IsEnabled;

    public RecoveryDialog()
    {
        InitializeComponent();
        Copies.SelectionChanged += (_, _) => ShowSelection();
    }

    internal RecoveryDialog(IReadOnlyList<RecoveryCopy> copies) : this()
    {
        _copies.AddRange(copies);
        RefreshList();
    }

    private void RefreshList()
    {
        Copies.ItemsSource = _copies.Select(c =>
            $"{c.Snapshot.Name}\n{c.SavedAtUtc.LocalDateTime:g} · {(c.Snapshot.Project == null ? "Drawing" : "Project")}").ToArray();
        Copies.SelectedIndex = 0;
        ShowSelection();
    }

    private void ShowSelection()
    {
        if (_copies.ElementAtOrDefault(Copies.SelectedIndex) is not { } copy) return;
        _confirmDiscard = false;
        Discard.Content = "Discard";
        Feedback.Text = null;
        Source.Text = copy.SourcePath.Length == 0 ? "Never saved" : copy.SourcePath;
        Preview.ShowSnapshot(copy.Snapshot);
    }

    private async Task ResolveAsync(Func<MainViewModel, RecoveryCopy, Task<bool>> resolve)
    {
        if (Owner?.DataContext is not MainViewModel model || _copies.ElementAtOrDefault(Copies.SelectedIndex) is not { } copy) return;
        IsEnabled = false;
        try
        {
            if (!await resolve(model, copy)) return;
            _copies.Remove(copy);
        }
        catch (Exception ex) { Feedback.Text = ex.Message; return; }
        finally { IsEnabled = true; }
        if (_copies.Count == 0) Close();
        else RefreshList();
    }

    private async void Restore_OnClick(object? sender, RoutedEventArgs e) =>
        await ResolveAsync(async (model, copy) =>
        {
            await model.RestoreRecoveryAsync(copy);
            return true;
        });

    private async void Copy_OnClick(object? sender, RoutedEventArgs e) =>
        await ResolveAsync(async (model, copy) =>
        {
            var path = await PickCopyPathAsync(Owner!, copy.Snapshot);
            if (path is null) return false;
            await model.SaveRecoveryCopyAsync(copy, path);
            return true;
        });

    internal static async Task<string?> PickCopyPathAsync(Window owner, DocumentSnapshot snapshot)
    {
        var project = snapshot.Project != null;
        var extension = project ? ProjectStore.ProjectExtension : ProjectStore.DrawingExtension;
        using var file = await owner.StorageProvider.SaveFilePickerAsync(new()
        {
            Title = project ? "Save project copy in a new folder named after the file" : "Save drawing copy",
            SuggestedFileName = ProjectStore.SafeFileName(snapshot.Name) + " copy" + extension,
            DefaultExtension = extension[1..],
            FileTypeChoices = [new FilePickerFileType(project ? "DatumForge project" : "DatumForge drawing") { Patterns = ["*" + extension] }]
        });
        if (file is null) return null;
        return file.TryGetLocalPath() ?? throw new IOException("Choose a local file.");
    }

    private async void Discard_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!_confirmDiscard)
        {
            _confirmDiscard = true;
            Discard.Content = "Confirm discard";
            Feedback.Text = "Discard permanently deletes this recovery copy.";
            return;
        }
        await ResolveAsync((model, copy) =>
        {
            model.DiscardRecovery(copy);
            return Task.FromResult(true);
        });
    }

    private void Later_OnClick(object? sender, RoutedEventArgs e) => Close();
}
