using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.Controls;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Fact]
    public async Task VersionHistoryRibbonPreviewsComparesCheckpointsAndRestores()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch<bool>(async () =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.HistoryDialog.");
            var store = new ProjectStore();
            using var owner = new MainViewModel(store, new UserSettingsStore(directory.FullName));
            var window = new MainWindow { DataContext = owner };
            window.Show();
            try
            {
                async Task Until(Func<bool> ready)
                {
                    for (var i = 0; i < 250 && !ready(); i++) await Task.Delay(20);
                    Assert.True(ready(), window.ActiveDialog?.FindControl<TextBlock>("Feedback")?.Text ?? owner.StatusText);
                }

                await owner.CreateProjectAsync(directory.FullName, "History");
                owner.AddLayerCommand.Execute(null);
                Assert.True(await owner.SaveActiveAsync());
                window.Width = window.MinWidth;
                window.Height = window.MinHeight;
                window.UpdateLayout();
                Click(window, window.FindControl<Button>("VersionHistoryButton")!);
                var dialog = Assert.IsType<VersionHistoryDialog>(window.ActiveDialog);
                var restore = dialog.FindControl<Button>("Restore")!;
                var revisions = dialog.FindControl<ListBox>("Revisions")!;
                await Until(() => restore.IsEnabled);
                Assert.Equal(2, revisions.ItemCount);
                var name = dialog.FindControl<TextBox>("CheckpointName")!;
                var create = dialog.FindControl<Button>("Create")!;
                create.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                Click(window, create);
                Assert.Contains("name", dialog.FindControl<TextBlock>("Feedback")!.Text);
                name.Text = "Review";
                Click(window, create);
                await Until(() => revisions.ItemCount == 3 && restore.IsEffectivelyEnabled);
                revisions.SelectedIndex = 2;
                await Until(() => restore.IsEnabled);
                Click(window, dialog.FindControl<ToggleButton>("Compare")!);
                foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
                {
                    Application.Current!.RequestedThemeVariant = theme;
                    window.UpdateLayout();
                    var previews = dialog.GetVisualDescendants().OfType<DrawingViewport>().ToArray();
                    Assert.Equal(2, previews.Length);
                    Assert.All(previews, preview => Assert.True(preview.NavigationOnly && preview.Bounds.Width > 250));
                    Assert.Single(previews[0].Drawing!.Layers);
                    Assert.Equal(2, previews[1].Drawing!.Layers.Count);
                }
                Assert.Equal(2, owner.Layers.Count);
                Click(window, restore);
                Assert.Equal("Confirm restore", restore.Content);
                Click(window, restore);
                await Until(() => window.ActiveDialog == null);
                Assert.Single(owner.Layers);
                Assert.True(owner.HasUnsavedWork);
                var path = owner.SelectedProjectTab!.Workspace!.ProjectFilePath;
                Assert.Equal(2, (await store.LoadProjectAsync(path)).Drawings.Values.Single().Layers.Count);
                return true;
            }
            finally
            {
                window.ActiveDialog?.Close();
                window.Close();
                if (window.ActiveDialog is UnsavedChangesDialog prompt) prompt.Close(UnsavedChangesChoice.Discard);
                owner.Dispose();
                directory.Delete(true);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public Task RecoveryPreviewRequiresConfirmationAndRestoresOnlyTheChosenDrawing() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        RecoveryCopy Copy(string name)
        {
            var drawing = ProjectStore.NewStandaloneDrawing();
            drawing.Name = name;
            return new(Guid.NewGuid(), "", DateTimeOffset.UtcNow, new(null, [drawing]));
        }
        var first = Copy(new string('L', 90));
        var second = Copy("Second");
        var dialog = new RecoveryDialog([first, second]);
        var result = dialog.ShowDialog(window);
        Dispatcher.UIThread.RunJobs();
        var preview = dialog.GetVisualDescendants().OfType<DrawingViewport>().Single();
        Assert.True(preview.NavigationOnly);
        Assert.Same(first.Snapshot.Drawings[0], preview.Drawing);
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            window.UpdateLayout();
            Assert.True(preview.Bounds.Width > 400 && preview.Bounds.Height > 250);
        }
        var discard = dialog.FindControl<Button>("Discard")!;
        Click(window, discard);
        Assert.Equal("Confirm discard", discard.Content);
        Assert.False(result.IsCompleted);
        Click(window, discard);
        Assert.Same(second.Snapshot.Drawings[0], preview.Drawing);
        Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Restore"));
        Assert.True(result.IsCompletedSuccessfully);
        Assert.Same(second.Snapshot.Drawings[0], owner.ActiveDrawing);
        Assert.True(owner.HasUnsavedWork);
    });

    [Fact]
    public Task SplitInspectorsKeepTheCanvasAndActionsVisibleAtMinimumSize() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        var engine = owner.Commands;
        ModalDialog[] dialogs =
        [
            new GearGeneratorDialog(engine, true), new SheetDesignerDialog(engine, "SHEET"),
            new DrawingViewsDialog(engine), new ProjectionDialog(engine, "PROJECT"),
            new SectionDialog(engine, "SECTION"), new DetailDialog(engine, "DETAIL"),
            new MechanicalSymbolsDialog(engine), new AnnotationEditDialog(engine),
            new HoleFeaturesDialog(engine, true), new HatchDialog(engine),
            new ObjectBrowserDialog(engine), new ViewManagerDialog(engine)
        ];
        foreach (var dialog in dialogs)
        {
            dialog.ShowDialog(window);
            Dispatcher.UIThread.RunJobs();
            var header = Assert.Single(dialog.GetVisualDescendants().OfType<DialogHeader>());
            Assert.NotNull(header.Icon);
            var canvas = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
            var pane = canvas.FindAncestorOfType<Border>()!;
            Assert.Contains("preview-pane", pane.Classes);
            var inspector = Assert.Single(dialog.GetVisualDescendants().OfType<Control>(), c => c.Classes.Contains("inspector"));
            var footer = Assert.Single(dialog.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("dialog-footer"));
            var tools = Assert.Single(pane.GetVisualDescendants().OfType<Grid>(), g => g.Classes.Contains("preview-tools"));
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                Application.Current!.RequestedThemeVariant = theme;
                window.UpdateLayout();
                Assert.True(inspector.TranslatePoint(new Point(inspector.Bounds.Width, 0), pane)!.Value.X <= 0);
                Assert.True(tools.Bounds.Bottom <= canvas.Bounds.Top);
                Assert.True(canvas.Bounds.Width > 400 && canvas.Bounds.Height > 250);
                Assert.Equal(header.Bounds.Bottom, pane.TranslatePoint(default, dialog)!.Value.Y);
                Assert.Equal(dialog.Bounds.Height, footer.Bounds.Bottom);
                Assert.InRange(dialog.TranslatePoint(default, window)!.Value.Y, 12, window.ClientSize.Height - dialog.Bounds.Height - 12);
                Assert.Equal(footer.Bounds.Top, pane.TranslatePoint(new Point(0, pane.Bounds.Height), dialog)!.Value.Y);
                Assert.InRange(footer.TranslatePoint(new Point(0, footer.Bounds.Height), window)!.Value.Y, 0, window.ClientSize.Height);
            }
            if (dialog is DraftForm)
            {
                var command = dialog.FindControl<SelectableTextBlock>("CommandPreview")!;
                var viewer = Assert.IsType<ScrollViewer>(command.Parent);
                Assert.False(viewer.IsVisible);
                Click(window, dialog.FindControl<ToggleButton>("ShowCommand")!);
                Assert.True(viewer.IsVisible);
                Assert.True(command.IsEffectivelyVisible);
                Assert.True(command.Bounds.Height > 0);
                Assert.StartsWith("DRAFT ", command.Text);
            }
            Click(window, header.GetVisualDescendants().OfType<Button>().Single());
            Assert.Null(((MainWindow)window).ActiveDialog);
        }
        Assert.Empty(owner.ActiveDrawing!.Entities);
    });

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
