using Avalonia.Controls;

namespace DatumForge.App.Controls;

public partial class DrawingAidsBar : UserControl
{
    public DrawingAidsBar() => InitializeComponent();

    public event Action<string>? NavigationRequested;

    private void Navigate_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string action })
            Avalonia.Threading.Dispatcher.UIThread.Post(() => NavigationRequested?.Invoke(action));
    }
}
