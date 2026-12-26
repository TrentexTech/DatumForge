using Avalonia.Controls;
using Avalonia.Threading;
using DatumForge.App.ViewModels;
using DatumForge.Core.Commands;

namespace DatumForge.App.Controls;

public partial class ViewportModuleView : UserControl
{
    private readonly DispatcherTimer _viewSettingsSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    public ViewportModuleView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Classes.Set("narrow", e.NewSize.Width < 220);
        DrawingSurface.NavigationNotice += message =>
        {
            if (ViewModel?.Owner is { } owner) owner.StatusText = message;
        };
        _viewSettingsSaveTimer.Tick += ViewSettingsSaveTimer_OnTick;
    }

    public ViewportModuleItemViewModel? ViewModel => DataContext as ViewportModuleItemViewModel;
    internal DrawingViewport Canvas => DrawingSurface;
    internal void ShowHeader(bool visible) => ModuleHeader.IsVisible = visible;

    public event EventHandler? TextEntryRequested;

    public CommandResult SubmitCoordinate(string? input) => DrawingSurface.SubmitCoordinate(input);

    public bool HandleEscape() => DrawingSurface.HandleEscape();

    private void Viewport_OnSelectionChanged(object? sender, EntitySelectionChangedEventArgs e) =>
        ViewModel?.Owner.UpdateSelection(e.EntityIds);

    private void Viewport_OnInteractionCancelled(object? sender, EventArgs e)
    {
        if (ViewModel?.Owner is { } owner) owner.StatusText = $"Cancelled {owner.ActiveTool} operation";
    }

    private void Viewport_OnSelectToolRequested(object? sender, EventArgs e) =>
        ViewModel?.Owner.SelectToolCommand.Execute("Select");

    private void Viewport_OnTextEntryRequested(object? sender, EventArgs e)
    {
        if (ViewModel?.Owner is { } owner)
        {
            owner.CoordinateInputText = string.Empty;
            owner.StatusText = "Text insertion point set; enter text content, then press Enter";
        }
        TextEntryRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Viewport_OnViewChanged(object? sender, EventArgs e)
    {
        ViewModel?.Owner.NotifyViewportChanged();
        _viewSettingsSaveTimer.Stop();
        _viewSettingsSaveTimer.Start();
    }

    private void ViewSettingsSaveTimer_OnTick(object? sender, EventArgs e)
    {
        _viewSettingsSaveTimer.Stop();
        if (ViewModel?.Owner is not { } owner) return;
        try { owner.SaveUserSettings(); }
        catch (Exception exception) { owner.StatusText = $"Could not save viewport settings: {exception.Message}"; }
    }
}
