using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DatumForge.App.ViewModels;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class SaveDrawingDialog : ModalDialog
{
    private readonly MainViewModel? _owner;

    public SaveDrawingDialog() => InitializeComponent();

    public SaveDrawingDialog(MainViewModel owner, DrawingTabViewModel tab) : this()
    {
        _owner = owner;
        Heading.Text = $"Save {tab.Name} as";
        FileName.Text = tab.Name + ProjectStore.DrawingExtension;
        Folder.Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        FileName.TextChanged += (_, _) => ValidateInput();
        Folder.TextChanged += (_, _) => ValidateInput();
        ValidateInput();
        Opened += (_, _) =>
        {
            FileName.Focus();
            FileName.SelectionStart = 0;
            FileName.SelectionEnd = tab.Name.Length;
        };
    }

    private string? ValidateInput()
    {
        var name = FileName.Text?.Trim() ?? "";
        if (name.EndsWith(ProjectStore.DrawingExtension, StringComparison.OrdinalIgnoreCase))
            name = name[..^ProjectStore.DrawingExtension.Length].TrimEnd();
        var nameError = ProjectStore.StandaloneNameError(name);
        var folder = Folder.Text?.Trim() ?? "";
        var folderError = Path.IsPathFullyQualified(folder) ? null : "Choose a folder or enter its full path.";
        NameError.Text = nameError;
        Feedback.Text = folderError;
        var valid = nameError is null && folderError is null;
        SaveFile.IsEnabled = valid;
        return valid ? Path.Combine(folder, name + ProjectStore.DrawingExtension) : null;
    }

    private async void Browse_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (Owner == null) return;
            var folders = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose a folder for the drawing",
                AllowMultiple = false
            });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) Folder.Text = path;
        }
        catch (Exception exception) { Feedback.Text = exception.Message; }
    }

    private void Save_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ValidateInput() is not { } path || _owner is null) return;
        try
        {
            var fullPath = Path.GetFullPath(path);
            if (_owner.NewDrawingPathError(fullPath) is { } error) NameError.Text = error;
            else Close(fullPath);
        }
        catch (Exception exception) { Feedback.Text = exception.Message; }
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
