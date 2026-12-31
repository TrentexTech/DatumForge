using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    private static void AssertSheetTabs(SheetOutputDialog dialog, string selected)
    {
        foreach (var name in new[] { "PaperTab", "ViewTab", "OutputTab" })
        {
            var tab = dialog.FindControl<RadioButton>(name)!;
            var mark = tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "StateMark");
            Assert.Equal(name == selected, mark.IsVisible);
            Assert.Equal(14, mark.Width);
            Assert.Equal(2, mark.Height);
            Assert.True(tab.Bounds.Height <= 36);
            var label = tab.GetVisualDescendants().OfType<TextBlock>().Single();
            var center = label.TranslatePoint(new Rect(label.Bounds.Size).Center, tab)!.Value;
            Assert.InRange(Math.Abs(center.X - tab.Bounds.Width / 2), 0, 1);
            Assert.InRange(Math.Abs(center.Y - tab.Bounds.Height / 2), 0, 1);
        }
    }

    [Fact]
    public Task SheetOutputRibbonShowsScaledPaperAndCancelsWithoutModelEdits() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.NewTemporaryDrawing();
        Assert.True(owner.Commands.Execute("LINE 0,0 100,60").Success);
        Assert.True(owner.Commands.Execute("CIRCLE 50,30 18").Success);
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("SheetOutputButton")!);
        var dialog = Assert.IsType<SheetOutputDialog>(((MainWindow)window).ActiveDialog);
        var preview = dialog.FindControl<Image>("Preview")!;
        Assert.NotNull(preview.Source);
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            window.SetRenderScaling(theme == ThemeVariant.Dark ? 1 : 1.25);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(preview.Bounds.Width > 400);
            Assert.Equal(297d / 210, preview.Bounds.Width / preview.Bounds.Height, 2);
            var export = dialog.FindControl<Button>("Export")!;
            AssertSheetTabs(dialog, "PaperTab");
            CaptureOutput(window, theme == ThemeVariant.Dark ? "paper" : "light");
            Assert.True(export.TranslatePoint(new Point(export.Bounds.Width, export.Bounds.Height), window)!.Value.Y <= window.ClientSize.Height);
        }
        var margin = dialog.FindControl<TextBox>("LeftMargin")!;
        margin.Text = "500";
        Click(window, dialog.FindControl<Button>("ApplyLayouts")!);
        Assert.NotNull(((MainWindow)window).ActiveDialog);
        Assert.Contains("margin", dialog.FindControl<TextBlock>("Problem")!.Text, StringComparison.OrdinalIgnoreCase);
        margin.Text = "12";
        Click(window, dialog.FindControl<RadioButton>("ViewTab")!);
        Click(window, dialog.FindControl<Button>("Split")!);
        Assert.Equal(2, dialog.FindControl<ComboBox>("ViewPicker")!.ItemCount);
        Click(window, dialog.FindControl<CheckBox>("Locked")!);
        Assert.False(dialog.FindControl<TextBox>("Rotation")!.IsEffectivelyEnabled);
        Press(window, PhysicalKey.Escape);
        Assert.Null(((MainWindow)window).ActiveDialog);
        Assert.Empty(owner.ActiveDrawing!.Sheets);
        Assert.Equal(2, owner.ActiveDrawing.Entities.Count);
    });

    private static void CaptureOutput(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("DATUMFORGE_OUTPUT_QA") is not { } folder) return;
        using var frame = window.CaptureRenderedFrame();
        using var stream = File.Create(Path.Combine(folder, name + ".png"));
        frame!.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    [Fact]
    public async Task SheetOutputExportsAndPrintsFromPreviewOnlyAfterConfirmation()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch<bool>(async () =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.Output.");
            using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(directory.FullName));
            var window = new MainWindow { DataContext = owner };
            window.Show();
            try
            {
                owner.NewTemporaryDrawing();
                Assert.True(owner.Commands.Execute("CIRCLE 10,10 10").Success);
                var printer = new SheetOutputTests.CapturePrinter();
                var dialog = new SheetOutputDialog(owner, printer);
                var completed = dialog.ShowDialog(window);
                var path = Path.Combine(directory.FullName, "Output.pdf");
                dialog.PickPdfAsync = _ => Task.FromResult<string?>(null);
                var export = dialog.FindControl<Button>("Export")!;
                Click(window, export);
                Assert.Contains("cancelled", dialog.FindControl<TextBlock>("Status")!.Text);
                dialog.PickPdfAsync = _ => Task.FromResult<string?>(path);
                Click(window, dialog.FindControl<CheckBox>("Frame")!);
                Click(window, dialog.FindControl<RadioButton>("ViewTab")!);
                Click(window, dialog.FindControl<Button>("Split")!);
                dialog.FindControl<TextBox>("Rotation")!.Text = "90";
                Click(window, export);
                async Task WaitForOutput()
                {
                    for (var i = 0; i < 250 && !dialog.IsEnabled; i++) await Task.Delay(20);
                    Assert.True(dialog.IsEnabled);
                }
                await WaitForOutput();
                Assert.True(File.Exists(path), dialog.FindControl<TextBlock>("Status")!.Text);
                AssertSheetTabs(dialog, "ViewTab");
                CaptureOutput(window, "views");
                Click(window, dialog.FindControl<RadioButton>("OutputTab")!);
                dialog.FindControl<ComboBox>("Printer")!.SelectedIndex = 0;
                dialog.FindControl<TextBox>("Copies")!.Text = "3";
                var print = dialog.FindControl<Button>("Print")!;
                Click(window, print);
                Assert.Equal("Confirm print", print.Content);
                Assert.Empty(printer.Pages);
                AssertSheetTabs(dialog, "OutputTab");
                CaptureOutput(window, "output");
                Click(window, print);
                await WaitForOutput();
                Assert.Single(printer.Pages);
                Assert.Equal(3, printer.Copies);
                Assert.Empty(owner.ActiveDrawing!.Sheets);
                Click(window, dialog.FindControl<Button>("ApplyLayouts")!);
                Assert.True(completed.IsCompletedSuccessfully);
                var sheet = owner.ActiveDrawing.Sheets.Single();
                Assert.True(sheet.TitleBlock);
                Assert.Equal(90, sheet.Viewports[1].Rotation);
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
}
