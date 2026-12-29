using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.App.ViewModels;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class NewDrawingDialog : ModalDialog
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
        DrawingName.Text = _workspace?.NextDrawingName();
        StandaloneOption.IsCheckedChanged += (_, _) => ValidateInput();
        DrawingName.TextChanged += (_, _) => ValidateInput();
        ValidateInput();
        Opened += (_, _) =>
        {
            if (_workspace is null)
            {
                StandaloneOption.Focus();
                return;
            }
            DrawingName.Focus();
            DrawingName.SelectAll();
        };
    }

    private void ValidateInput()
    {
        var error = StandaloneOption.IsChecked == true ? null : _workspace?.DrawingNameError(DrawingName.Text);
        Feedback.Text = error;
        CreateDrawing.IsEnabled = error is null;
    }

    private void Create_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_owner is null) return;
        if (StandaloneOption.IsChecked == true) _owner.NewTemporaryDrawing();
        else if (_workspace != _owner.SelectedProjectTab?.Workspace || !_owner.AddDrawing(DrawingName.Text ?? "")) return;
        Close();
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
