using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.App.ViewModels;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class NewDrawingDialog : ModalDialog
{
    private readonly MainViewModel? _owner;
    private readonly ProjectWorkspace? _workspace;
    private readonly DrawingTemplate? _template;

    public NewDrawingDialog() : this(null) { }

    public NewDrawingDialog(MainViewModel? owner, DrawingTemplate? template = null)
    {
        InitializeComponent();
        _owner = owner;
        _template = template;
        _workspace = owner?.SelectedProjectTab?.Workspace;
        ProjectOption.IsEnabled = _workspace is not null;
        ProjectOption.IsChecked = _workspace is not null;
        StandaloneOption.IsChecked = _workspace is null;
        ProjectInfo.Text = _workspace is null ? "Open or create a project to use this option." :
            $"{_workspace.Project.Name} · {template?.Drawing.Units ?? _workspace.Project.Settings.DefaultUnits}";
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
        if (_workspace != _owner.SelectedProjectTab?.Workspace) return;
        try
        {
            if (_template != null)
                _owner.CreateFromTemplate(_template, StandaloneOption.IsChecked == true ? null : DrawingName.Text ?? "");
            else if (StandaloneOption.IsChecked == true) _owner.NewTemporaryDrawing();
            else if (!_owner.AddDrawing(DrawingName.Text ?? "")) return;
            Close(true);
        }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }

    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
