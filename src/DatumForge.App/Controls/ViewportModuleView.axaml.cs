using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
        NoteInput.AddHandler(KeyDownEvent, NoteKeyDown, RoutingStrategies.Tunnel);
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
        if (ViewModel?.Owner is not { } owner) return;
        if (!NoteEditor.IsVisible)
        {
            owner.CoordinateInputText = string.Empty;
            DrawingSurface.TextEntryLayoutChanged += PositionNoteEditor;
        }
        owner.StatusText = "Type the annotation · Click to reposition · Enter to place · Esc to cancel";
        NoteEditor.IsVisible = true;
        PositionNoteEditor();
        NoteInput.Focus();
    }

    private void PositionNoteEditor()
    {
        if (DrawingSurface.TextEntryPosition is not { } point)
        {
            DrawingSurface.TextEntryLayoutChanged -= PositionNoteEditor;
            NoteEditor.IsVisible = false;
            if (ViewModel?.Owner is { } owner) owner.CoordinateInputText = string.Empty;
            return;
        }
        var bounds = DrawingSurface.Bounds;
        var width = Math.Clamp(bounds.Width - 16, 0, 340);
        NoteEditor.Width = width;
        const double gap = 18;
        var height = Math.Max(44, NoteEditor.Bounds.Height);
        var y = point.Y + gap;
        if (y + height > bounds.Height - 8)
            y = point.Y - height - gap - (DrawingSurface.ActiveTool == "Text"
                ? (ViewModel?.Owner.LetterHeight ?? 0) * (DrawingSurface.Layout?.Zoom ?? 1) : 0);
        Avalonia.Controls.Canvas.SetLeft(NoteEditor, Math.Clamp(point.X - 12, 8, Math.Max(8, bounds.Width - width - 8)));
        Avalonia.Controls.Canvas.SetTop(NoteEditor, Math.Clamp(y, 8, Math.Max(8, bounds.Height - height - 8)));
    }

    private void NoteKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) PlaceNote(sender, e);
        else if (e.Key == Key.Escape) CancelNote(sender, e);
        else return;
        e.Handled = true;
    }

    private void PlaceNote(object? sender, RoutedEventArgs e)
    {
        if (!DrawingSurface.IsAwaitingTextEntry) return;
        if (SubmitCoordinate(NoteInput.Text).Success) DrawingSurface.Focus();
        else NoteInput.Focus();
    }

    private void CancelNote(object? sender, RoutedEventArgs e)
    {
        if (DrawingSurface.IsAwaitingTextEntry) HandleEscape();
        DrawingSurface.Focus();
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
