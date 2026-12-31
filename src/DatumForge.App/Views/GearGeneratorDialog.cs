using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DatumForge.Core.Commands;

namespace DatumForge.App.Views;

internal sealed class GearGeneratorDialog : DraftForm
{
    internal bool PlaceInViewport { get; private set; }

    internal GearGeneratorDialog(DrawingCommandEngine engine, bool canPlace) : base(engine, "Gear Generator", "DfIconGear", DraftCatalog.Gear)
    {
        ContextLabel.Text = $"Spur gear · {engine.Drawing?.Units}";
        ApplyDraft.Content = "Create at X,Y";
        ToolTip.SetTip(ApplyDraft, "Use the center and rotation entered here.");
        if (canPlace)
        {
            ApplyDraft.IsDefault = false;
            ApplyDraft.Classes.Remove("primary");
            var place = new Button
            {
                Name = "PlaceGear",
                Content = "Place in drawing",
                Classes = { "action", "primary" },
                IsDefault = true
            };
            ToolTip.SetTip(place, "Pick the center and aim the first tooth in the drawing.");
            place.Bind(IsEnabledProperty, ApplyDraft.GetObservable(IsEnabledProperty));
            place.Click += (_, _) =>
            {
                if (ValidatedCommand() is not { } command) return;
                PlaceInViewport = true;
                Close(command);
            };
            Actions.Children.Add(place);
        }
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
