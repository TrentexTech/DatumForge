using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DatumForge.App.ViewModels;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class NewDrawingDialog : Window
{
    private readonly MainViewModel? _owner;
    private readonly ProjectWorkspace? _workspace;

    public NewDrawingDialog() : this(null) { }

    public NewDrawingDialog(MainViewModel? owner)
    {
        InitializeComponent();
        _owner = owner;
        _workspace = owner?.SelectedProjectTab?.Workspace;
        ProjectOption.IsEnabled = _workspace is not null;
        ProjectOption.IsChecked = _workspace is not null;
        StandaloneOption.IsChecked = _workspace is null;
        ProjectInfo.Text = _workspace is null ? "Open or create a project to use this option." :
            $"{_workspace.Project.Name} · {_workspace.Project.Settings.DefaultUnits}";
        Folder.Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        DrawingName.Text = _workspace?.NextDrawingName() ?? SuggestStandaloneName(Folder.Text);
        StandaloneOption.IsCheckedChanged += (_, _) => ValidateInput();
        DrawingName.TextChanged += (_, _) => ValidateInput();
        Folder.TextChanged += (_, _) => ValidateInput();
        ValidateInput();
        Closing += (_, args) => args.Cancel = !Form.IsEnabled;
        Opened += (_, _) =>
        {
            DrawingName.Focus();
            DrawingName.SelectAll();
        };
    }

    private static string SuggestStandaloneName(string folder)
    {
        var number = 1;
        while (folder.Length > 0 && Path.Exists(Path.Combine(folder, $"Drawing {number}{ProjectStore.DrawingExtension}")))
            number++;
        return $"Drawing {number}";
    }

    private string NameInput => DrawingName.Text?.Trim() ?? "";
    private string FileStem => NameInput.EndsWith(ProjectStore.DrawingExtension, StringComparison.OrdinalIgnoreCase)
        ? NameInput[..^ProjectStore.DrawingExtension.Length].TrimEnd() : NameInput;

    private void ValidateInput()
    {
        var standalone = StandaloneOption.IsChecked == true;
        Location.IsVisible = standalone;
        var error = standalone ? ProjectStore.StandaloneNameError(FileStem) : _workspace?.DrawingNameError(NameInput);
        if (standalone && error is null && !Path.IsPathFullyQualified(Folder.Text?.Trim() ?? ""))
            error = "Choose a folder or enter its full path.";
        Feedback.Text = error;
        CreateDrawing.IsEnabled = error is null;
    }

    private async void Browse_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose a folder for the drawing",
                AllowMultiple = false
            });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) Folder.Text = path;
        }
        catch (Exception exception) { Feedback.Text = exception.Message; }
    }

    private async void Create_OnClick(object? sender, RoutedEventArgs e)
    {
        ValidateInput();
        if (_owner is null || !CreateDrawing.IsEnabled) return;
        if (StandaloneOption.IsChecked != true)
        {
            if (_workspace == _owner.SelectedProjectTab?.Workspace && _owner.AddDrawing(NameInput)) Close();
            return;
        }

        Form.IsEnabled = false;
        try
        {
            var path = Path.Combine(Folder.Text!.Trim(), FileStem + ProjectStore.DrawingExtension);
            await _owner.CreateStandaloneDrawingAsync(path);
        }
        catch (Exception exception)
        {
            Feedback.Text = exception.Message;
            return;
        }
        finally { Form.IsEnabled = true; }
        Close();
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
