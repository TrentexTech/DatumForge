using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private ViewportHistory History => ViewportHistory.For(Layout!);
    private (double Zoom, CadPoint Pan) CurrentView => (Layout!.Zoom, Layout.Pan);
    private (double Zoom, CadPoint Pan) _panStart;
    private bool _zoomWindow;
    private Point _zoomStart;
    private IPointer? _zoomPointer;
    public event Action<string>? NavigationNotice;

    public string? Navigate(string action)
    {
        if (Layout is null || Drawing is null) return "Open a drawing to navigate.";
        if (_gripPointer is not null || _selectionDrag is not null || _lastPanPosition is not null)
            return "Finish dragging before changing views.";
        CancelZoomWindow();
        switch (action)
        {
            case "ZoomAll":
            case "ZoomSelection":
                var selection = action == "ZoomSelection" ? Engine.Selection : null;
                if (EntityGeometry.VisibleBounds(Drawing, selection) is not { } box)
                    return selection is null ? "No visible geometry to fit." : "Select visible objects to zoom to.";
                if (ViewportNavigation.Fit(box, Bounds.Width, Bounds.Height) is not { } fit)
                    return "Drawing bounds exceed the viewport range.";
                // Measure at the candidate fit scale, independently of the current view.
                var labelSize = LabelSizeAt(fit.Zoom);
                if (labelSize < MinVisibleFontSize)
                {
                    ApplyView(fit);
                    break;
                }
                var visible = Drawing.Layers.Where(l => l.IsVisible).Select(l => l.Id).ToHashSet();
                var padded = box;
                foreach (var leader in Drawing.Entities)
                {
                    if (!leader.IsViewVisible || leader.Kind != EntityKind.Leader || !visible.Contains(leader.LayerId) ||
                        selection is not null && !selection.Contains(leader.Id) || !LeaderGeometry.Valid(leader)) continue;
                    var text = LeaderGeometry.Label(leader, Drawing.Units, Drawing.DimensionStyle);
                    var label = AnnotationText(text, Brushes.White, labelSize);
                    var width = (22 + label.Width) / fit.Zoom;
                    var halfHeight = (1 + label.Height / 2) / fit.Zoom;
                    var end = leader.Points[1];
                    var sign = end.X < leader.Points[0].X ? -1 : 1;
                    padded = padded.Include(new(end.X + sign * width, end.Y + halfHeight))
                        .Include(new(end.X, end.Y - halfHeight));
                }
                ApplyView(padded == box ? fit : ViewportNavigation.Fit(padded, Bounds.Width, Bounds.Height) ?? fit);
                break;
            case "ZoomWindow":
                _zoomWindow = true;
                RefreshPointerFeedback();
                InvalidateVisual();
                break;
            case "PreviousView":
            case "NextView":
                var forward = action == "NextView";
                if (History.Step(CurrentView, forward) is not { } next)
                    return forward ? "No next view." : "No previous view.";
                ApplyView(next, replay: true);
                break;
            case "Origin":
                ApplyView((Layout.Zoom, default));
                break;
            default:
                if (!int.TryParse(action, out var percent) || percent < 1 || percent > ViewportNavigation.MaximumZoom * 100)
                    return "Unknown view command.";
                ApplyView((percent / 100d, Layout.Pan));
                break;
        }
        return null;
    }

    internal void RequestNavigation(string action)
    {
        if (Navigate(action) is { } message) NavigationNotice?.Invoke(message);
    }

    private void ApplyView((double Zoom, CadPoint Pan) view, bool replay = false, bool wheel = false)
    {
        if (Layout is null || view == CurrentView) return;
        if (!replay) History.Record(CurrentView, wheel ? Environment.TickCount64 : null);
        (Layout.Zoom, Layout.Pan) = view;
        RefreshPointerFeedback();
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    private static readonly Dictionary<string, KeyGesture> ViewGestures = new()
    {
        ["ZoomSelection"] = new(Key.F),
        ["ZoomWindow"] = new(Key.Z),
        ["Origin"] = new(Key.Home),
        ["PreviousView"] = new(Key.Left, KeyModifiers.Alt),
        ["NextView"] = new(Key.Right, KeyModifiers.Alt)
    };

    // Both the viewport and the menu yield to shortcuts assigned in Settings.
    internal static KeyGesture? ViewGesture(Control source, string action)
    {
        // Full screen is handled by the window, including when focus is outside the viewport.
        if (action == "FullScreen") return new KeyGesture(Key.F11);
        if (!ViewGestures.TryGetValue(action, out var gesture)) return null;
        return TopLevel.GetTopLevel(source)?.KeyBindings.Any(binding => gesture.Equals(binding.Gesture)) == true
            ? null : gesture;
    }

    private bool HandleViewKey(KeyEventArgs e)
    {
        foreach (var (action, gesture) in ViewGestures)
        {
            if (gesture.Key != e.Key || gesture.KeyModifiers != e.KeyModifiers) continue;
            if (ViewGesture(this, action) is null) return false;
            RequestNavigation(action);
            return true;
        }
        return false;
    }

    private void CancelZoomWindow()
    {
        if (!_zoomWindow) return;
        _zoomWindow = false;
        var pointer = _zoomPointer;
        _zoomPointer = null;
        if (pointer?.Captured == this) pointer.Capture(null);
        RefreshPointerFeedback();
        InvalidateVisual();
    }

    private Point WindowCorner(Point point) => new(
        Math.Clamp(point.X, 0, Bounds.Width), Math.Clamp(point.Y, 0, Bounds.Height));

    private void FinishZoomWindow(Point end)
    {
        var rect = new Rect(_zoomStart, WindowCorner(end)).Normalize();
        CancelZoomWindow();
        if (rect.Width < 4 || rect.Height < 4) return;
        var box = CadSelectionBounds.FromPoints(ToWorld(rect.TopLeft), ToWorld(rect.BottomRight));
        if (ViewportNavigation.Fit(box, Bounds.Width, Bounds.Height, 1) is { } fit) ApplyView(fit);
    }

    private void DrawZoomWindow(DrawingContext context)
    {
        if (_lastPointerPosition is not { } pointer) return;
        if (_zoomPointer is null)
        {
            DrawReadout(context, pointer, false, "Zoom window", "Drag a box · Esc to cancel");
            return;
        }
        var box = new Rect(_zoomStart, WindowCorner(pointer)).Normalize();
        context.DrawRectangle(new SolidColorBrush(Color.FromArgb(36, 103, 214, 173)), PreviewPen, box);
    }
}
