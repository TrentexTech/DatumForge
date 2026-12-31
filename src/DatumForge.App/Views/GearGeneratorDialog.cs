using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Commands;

namespace DatumForge.App.Views;

internal sealed class GearGeneratorDialog : DraftForm
{
    internal GearGeneratorDialog(DrawingCommandEngine engine) : base(engine, "Gear Generator", DraftCatalog.Gear)
    {
        ApplyDraft.Content = "Create gear";
        FocusPreview.Content = "Fit gear";
        PreviewCanvas.AddHandler(PointerPressedEvent, (_, e) =>
        {
            var pointer = e.GetCurrentPoint(PreviewCanvas);
            if (!pointer.Properties.IsLeftButtonPressed) return;
            var point = PreviewCanvas.ToWorld(pointer.Position);
            ((TextBox)Inputs["Center X"]).Text = point.X.ToString("R");
            ((TextBox)Inputs["Center Y"]).Text = point.Y.ToString("R");
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }
}
