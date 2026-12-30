using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Fact]
    public Task NewProjectValidatesNamesAndSpacingAndCancelsWithoutWriting() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        var original = owner.ActiveDrawing;
        Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "New project"));
        var dialog = Assert.IsType<NewProjectDialog>(((MainWindow)window).ActiveDialog);
        var name = dialog.FindControl<TextBox>("ProjectName")!;
        var drawing = dialog.FindControl<TextBox>("DrawingName")!;
        var folder = dialog.FindControl<TextBox>("Folder")!;
        var spacing = dialog.FindControl<TextBox>("GridSpacing")!;
        var create = dialog.FindControl<Button>("CreateProject")!;
        Assert.True(name.IsFocused);
        Assert.Equal(name.Text, name.SelectedText);
        Assert.Equal("Drawing 1", drawing.Text);
        Assert.Equal("25", spacing.Text);
        Assert.Equal(DrawingUnits.Millimeters, dialog.FindControl<ComboBox>("Units")!.SelectedItem);
        Assert.True(dialog.FindControl<CheckBox>("ShowGrid")!.IsChecked);
        Assert.True(dialog.FindControl<CheckBox>("SnapToGrid")!.IsChecked);
        name.Text = "CON";
        drawing.Text = "../file";
        folder.Text = "relative";
        spacing.Text = "-1";
        Dispatcher.UIThread.RunJobs();
        Assert.False(create.IsEffectivelyEnabled);
        foreach (var field in new[] { name, drawing, folder, spacing })
        {
            Assert.Contains("invalid", field.Classes);
            Assert.False(string.IsNullOrEmpty(AutomationProperties.GetHelpText(field)));
        }

        name.Text = new string('A', 180);
        drawing.Text = "Profile";
        folder.Text = owner.UserDataDirectory;
        spacing.Text = "0,25";
        Dispatcher.UIThread.RunJobs();
        Assert.True(create.IsEffectivelyEnabled);
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Application.Current!.RequestedThemeVariant = theme;
            foreach (var scale in new[] { 1, 1.25, 1.5, 2 })
            {
                window.SetRenderScaling(scale);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.InRange(create.TranslatePoint(default, window)!.Value.Y, 0, window.ClientSize.Height - create.Bounds.Height);
                var body = dialog.GetVisualDescendants().OfType<ScrollViewer>().Single(v => v.Classes.Contains("dialog-body"));
                Assert.True(body.Extent.Width <= body.Viewport.Width + 1);
            }
        }
        Press(window, PhysicalKey.Escape);
        Assert.Null(((MainWindow)window).ActiveDialog);
        Assert.Same(original, owner.ActiveDrawing);
        Assert.Empty(owner.RecentProjects);
        Assert.False(Directory.Exists(Path.Combine(owner.UserDataDirectory, name.Text)));
    });

    [Fact]
    public async Task WelcomeCreatesANamedProjectWithDefaultsAfterCorrectingACollision()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch<bool>(async () =>
        {
            var parent = Directory.CreateTempSubdirectory("DatumForge.NewProject.");
            var store = new ProjectStore();
            using var owner = new MainViewModel(store, new UserSettingsStore(parent.FullName));
            owner.UserSettings.Window.IsMaximized = false;
            var window = new MainWindow { DataContext = owner, Width = 1024, Height = 680 };
            window.Show();
            try
            {
                Click(window, window.FindControl<Button>("WelcomeNewProject")!);
                var dialog = Assert.IsType<NewProjectDialog>(window.ActiveDialog);
                var name = dialog.FindControl<TextBox>("ProjectName")!;
                name.Text = "Taken";
                Directory.CreateDirectory(Path.Combine(parent.FullName, name.Text));
                dialog.FindControl<TextBox>("Folder")!.Text = parent.FullName;
                dialog.FindControl<TextBox>("DrawingName")!.Text = "Upper bracket";
                dialog.FindControl<ComboBox>("Units")!.SelectedItem = DrawingUnits.Inches;
                dialog.FindControl<TextBox>("GridSpacing")!.Text = "0,5";
                Click(window, dialog.FindControl<CheckBox>("ShowGrid")!);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("Grid spacing (in)", dialog.FindControl<TextBlock>("SpacingLabel")!.Text);
                Click(window, dialog.FindControl<Button>("CreateProject")!);
                Assert.Same(dialog, window.ActiveDialog);
                Assert.True(owner.IsWelcomeVisible);
                Assert.Empty(owner.RecentProjects);
                Assert.Contains("already", dialog.FindControl<TextBlock>("NameError")!.Text);
                Assert.True(name.IsFocused);
                name.Text = "Workshop";
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var path = Path.Combine(parent.FullName, "Workshop", "Workshop.dfproj");
                Assert.Equal(path, dialog.FindControl<TextBlock>("Destination")!.Text);
                var closed = new TaskCompletionSource();
                dialog.DetachedFromVisualTree += (_, _) => closed.TrySetResult();
                Press(window, PhysicalKey.Enter);
                await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Null(window.ActiveDialog);
                Assert.Equal("Workshop", Assert.Single(owner.RecentProjects).DisplayName);
                Assert.Equal("Upper bracket", owner.ActiveDrawing!.Name);
                Assert.Equal(DrawingUnits.Inches, owner.ActiveDrawing.Units);
                Assert.False(owner.GridVisible);
                Assert.True(owner.GridSnapEnabled);
                Assert.Equal(.5, owner.SelectedLayout!.GridSpacing);
                Assert.False(owner.HasUnsavedWork);
                var loaded = await store.LoadProjectAsync(path);
                Assert.Equal(owner.ActiveDrawing.Id, Assert.Single(loaded.Drawings.Values).Id);
            }
            finally
            {
                window.Close();
                parent.Delete(true);
            }
            return true;
        }, CancellationToken.None);
    }
}
