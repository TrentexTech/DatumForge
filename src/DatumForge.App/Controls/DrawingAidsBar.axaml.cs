using Avalonia.Controls;
using DatumForge.App.ViewModels;

namespace DatumForge.App.Controls;

public partial class DrawingAidsBar : UserControl
{
    public DrawingAidsBar() => InitializeComponent();

    public event Action<string>? NavigationRequested;

    private void ZoomMenu_OnOpening(object? sender, EventArgs e)
    {
        if (sender is not MenuFlyout menu || DataContext is not MainViewModel owner) return;
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            if (item.Tag is not string action) continue;
            if (int.TryParse(action, out var percent))
                item.IsChecked = owner.SelectedLayout?.Zoom == percent / 100d;
            else
                item.InputGesture = DrawingViewport.ViewGesture(this, action);
        }
    }

    private void Navigate_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string action })
            Avalonia.Threading.Dispatcher.UIThread.Post(() => NavigationRequested?.Invoke(action));
    }
}
