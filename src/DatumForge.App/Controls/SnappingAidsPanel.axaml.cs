using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DatumForge.App.Controls;

public partial class SnappingAidsPanel : UserControl
{
    public SnappingAidsPanel()
    {
        InitializeComponent();
        // A nested flyout can restore focus to the outer launch button. Keep
        // Escape in the panel so closing it doesn't cancel the active drawing.
        PolarSettings.Flyout!.Closed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (this.IsAttachedToVisualTree()) PolarSettings.Focus();
        }, DispatcherPriority.Input);
    }
}
