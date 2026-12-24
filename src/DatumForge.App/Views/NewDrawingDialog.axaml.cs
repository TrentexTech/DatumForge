using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class NewDrawingDialog : Window
{
    public NewDrawingDialog() => InitializeComponent();

    public NewDrawingDialog(ProjectWorkspace workspace) : this()
    {
        ProjectInfo.Text = $"{workspace.Project.Name} · {workspace.Project.Settings.DefaultUnits}";
        DrawingName.Text = workspace.NextDrawingName();
        DrawingName.TextChanged += (_, _) =>
        {
            var error = workspace.DrawingNameError(DrawingName.Text);
            Feedback.Text = error;
            CreateDrawing.IsEnabled = error is null;
        };
        Opened += (_, _) =>
        {
            DrawingName.Focus();
            DrawingName.SelectAll();
        };
    }

    private void Create_OnClick(object? sender, RoutedEventArgs e) => Close(DrawingName.Text?.Trim());
    private void Cancel_OnClick(object? sender, RoutedEventArgs e) => Close();
}
