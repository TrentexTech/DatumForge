using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Fact]
    public Task OutsideClickCancelsWithoutActivatingTheEditor() => InWorkspace((window, owner, _) =>
    {
        var editor = window.FindControl<TextBox>("CoordinateInput")!;
        Assert.True(editor.Focus());
        var dialog = new SaveDrawingDialog(owner, owner.SelectedDrawingTab!);
        var result = dialog.ShowDialog<string?>(window);
        var inside = dialog.TranslatePoint(new Point(8, 8), window)!.Value;
        var outside = new Point(40, 100);
        window.MouseDown(inside, MouseButton.Left);
        window.MouseUp(inside, MouseButton.Left);
        window.MouseDown(inside, MouseButton.Left);
        window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
        window.MouseUp(outside, MouseButton.Left);
        window.MouseDown(outside, MouseButton.Right);
        window.MouseUp(outside, MouseButton.Right);
        Assert.False(result.IsCompleted);
        Click(window, window.FindControl<Button>("SettingsButton")!);
        Assert.True(result.IsCompletedSuccessfully);
        Assert.Null(result.GetAwaiter().GetResult());
        Assert.True(editor.IsFocused);
        Assert.Null(((MainWindow)window).ActiveDialog);
        Assert.NotEmpty(window.KeyBindings);
    });

    [Fact]
    public Task OutsideClickExplainsRequiredDecisionsUntilCancelled() => InWorkspace((window, owner, _) =>
    {
        var frame = window.FindControl<Border>("ModalFrame")!;
        ModalDialog[] dialogs =
        [
            new UnsavedChangesDialog("Drawing 1"),
            new DeleteLayerDialog { DataContext = new LayerDeletionViewModel(owner, owner.Layers[0]) }
        ];
        foreach (var dialog in dialogs)
        {
            var result = dialog.ShowDialog(window);
            var hint = dialog.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("decision-hint"));
            var title = dialog.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("dialog-title"));
            var cancel = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsCancel);
            Assert.False(hint.IsVisible);
            var bounds = frame.Bounds;
            var titleBounds = title.Bounds;
            var cancelPosition = cancel.TranslatePoint(default, window);
            Assert.NotNull(cancelPosition);
            Click(window, window.FindControl<Button>("SettingsButton")!);
            Assert.False(result.IsCompleted);
            Assert.True(hint.IsEffectivelyVisible);
            Assert.Equal("Decision required", hint.Text);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(hint));
            Assert.Same(window.FindResource(window.ActualThemeVariant, "DfWarning"), frame.BorderBrush);
            Assert.Equal(bounds, frame.Bounds);
            Assert.Equal(titleBounds, title.Bounds);
            Assert.True(title.Bounds.Right <= hint.Bounds.Left);
            Assert.All(hint.TextLayout.TextLines, line => Assert.False(line.HasOverflowed));
            Assert.Equal(cancelPosition, cancel.TranslatePoint(default, window));
            Assert.True(dialog.IsKeyboardFocusWithin);
            Press(window, PhysicalKey.Escape);
            Assert.True(result.IsCompletedSuccessfully);
        }
    });

    [Fact]
    public Task HeaderCloseCancelsAnExplicitDecision() => InWorkspace((window, owner, _) =>
    {
        var dialog = new UnsavedChangesDialog("Drawing 1");
        var result = dialog.ShowDialog<UnsavedChangesChoice>(window);
        Click(window, window.FindControl<Button>("SettingsButton")!);
        Assert.False(result.IsCompleted);
        Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("dialog-close")));
        Assert.True(result.IsCompletedSuccessfully);
        Assert.Equal(UnsavedChangesChoice.Cancel, result.GetAwaiter().GetResult());
        Assert.Null(((MainWindow)window).ActiveDialog);
        Assert.NotEmpty(window.KeyBindings);
    });

    [Fact]
    public Task ModalShadowExtendsPastRoundedSettingsCorners() => InWorkspace((window, owner, _) =>
    {
        var dialog = new SettingsWindow(owner);
        dialog.ShowDialog(window);
        var frame = window.FindControl<Border>("ModalFrame")!;
        // A uniform backdrop makes the shadow measurable independently of the drawing.
        window.Background = Brushes.White;
        window.FindControl<Grid>("EditorSurface")!.Opacity = 0;
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            foreach (var scale in new[] { 1, 1.25, 1.5, 2 })
            {
                window.SetRenderScaling(scale);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                using var capture = window.CaptureRenderedFrame();
                Assert.NotNull(capture);
                using var stream = new MemoryStream();
                capture.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                using var pixels = SkiaSharp.SKBitmap.Decode(stream.ToArray());
                var origin = frame.TranslatePoint(default, window)!.Value;
                var size = frame.Bounds.Size;
                byte Red(double x, double y) => pixels.GetPixel((int)((origin.X + x) * scale), (int)((origin.Y + y) * scale)).Red;
                Assert.True(Red(-4, size.Height / 2) < Red(-48, size.Height / 2));
                // Just inside each corner we should still see the backdrop, even under the sidebar.
                foreach (var (inside, outside) in new[] { (1d, -1d), (size.Width - 1, size.Width + 1) })
                    foreach (var y in new[] { 1, size.Height - 1 })
                        Assert.InRange(Math.Abs(Red(inside, y) - Red(outside, y)), 0, 20);
            }
        }
        dialog.Close();
    });
}
