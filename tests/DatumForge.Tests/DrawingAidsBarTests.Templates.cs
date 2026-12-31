using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using DatumForge.App.Controls;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Fact]
    public Task DrawingTemplateLibraryChoosesDefaultsAndCreatesProjectCopies() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        var main = (MainWindow)window;
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        Dispatcher.UIThread.RunJobs();
        CaptureOutput(window, "template-welcome");
        Assert.False(window.FindControl<Button>("SaveAsTemplate")!.IsEffectivelyEnabled);
        Click(window, window.FindControl<Button>("WelcomeTemplates")!);
        var dialog = Assert.IsType<DrawingTemplatesDialog>(main.ActiveDialog);
        var list = dialog.FindControl<ListBox>("Library")!;
        Assert.Equal(0, list.SelectedIndex);
        list.SelectedIndex = 2;
        var create = dialog.FindControl<Button>("UseTemplate")!;
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            window.SetRenderScaling(theme == ThemeVariant.Dark ? 1 : 1.25);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(create.IsEffectivelyEnabled);
            Assert.True(create.TranslatePoint(new Point(create.Bounds.Width, create.Bounds.Height), window)!.Value.Y <= window.ClientSize.Height);
            CaptureOutput(window, theme == ThemeVariant.Dark ? "templates" : "templates-light");
        }
        Click(window, dialog.FindControl<Button>("MakeDefault")!);
        Assert.Equal(owner.DefaultTemplate.Key, new UserSettingsStore(owner.UserDataDirectory).Load().DefaultDrawingTemplate);
        Press(window, PhysicalKey.Escape);
        Assert.Null(main.ActiveDialog);
        Assert.Null(owner.ActiveDrawing);
        Click(window, window.FindControl<Button>("WelcomeNewDrawing")!);
        Assert.Equal(DrawingUnits.Inches, owner.ActiveDrawing!.Units);
        Assert.Equal(.25, owner.SelectedLayout!.GridSpacing);
        Assert.Contains(owner.ActiveDrawing.Layers, l => !l.IsPrintable);
        var workspace = new ProjectWorkspace("Workshop.dfproj", new ProjectDocument { Name = "Workshop" }, []);
        workspace.AddDrawing("Part");
        var project = new ProjectTabViewModel(workspace.Project.Name, workspace);
        owner.ProjectTabs.Add(project);
        owner.SelectedProjectTab = project;
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("NewFromTemplate")!);
        dialog = Assert.IsType<DrawingTemplatesDialog>(main.ActiveDialog);
        dialog.FindControl<ListBox>("Library")!.SelectedIndex = 1;
        Click(window, dialog.FindControl<Button>("UseTemplate")!);
        var next = Assert.IsType<NewDrawingDialog>(main.ActiveDialog);
        next.FindControl<TextBox>("DrawingName")!.Text = "Pin";
        Click(window, next.FindControl<Button>("CreateDrawing")!);
        Assert.Null(main.ActiveDialog);
        Assert.Equal("Pin", owner.ActiveDrawing!.Name);
        Assert.Equal(workspace.Project.Id, owner.ActiveDrawing.ProjectId);
        Assert.Equal(5, owner.SelectedLayout!.GridSpacing);
        Assert.Equal(DimensionStyle.Technical, owner.ActiveDrawing.DimensionStyle);
    });

    [Fact]
    public async Task DrawingTemplateSavePreviewAndMissingDefaultKeepSourceIndependent()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch<bool>(async () =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.Templates.");
            using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(directory.FullName));
            var window = new MainWindow { DataContext = owner };
            window.Show();
            try
            {
                async Task Until(Func<bool> ready)
                {
                    for (var i = 0; i < 250 && !ready(); i++) await Task.Delay(20);
                    Assert.True(ready(), owner.StatusText);
                    window.UpdateLayout();
                }

                owner.NewTemporaryDrawing();
                var source = owner.ActiveDrawing!;
                Assert.True(owner.Commands.Execute("LINE 0,0 100,60").Success);
                Assert.True(owner.Commands.Execute("CIRCLE 50,30 18").Success);
                Assert.True(owner.TrySetGridSpacing(2));
                window.UpdateLayout();
                Click(window, window.FindControl<Button>("SaveAsTemplate")!);
                var save = Assert.IsType<SaveDrawingDialog>(window.ActiveDialog);
                var name = save.FindControl<TextBox>("FileName")!;
                name.Text = "bad/";
                Dispatcher.UIThread.RunJobs();
                Assert.False(save.FindControl<Button>("SaveFile")!.IsEnabled);
                name.Text = "Fixture";
                save.FindControl<TextBox>("Description")!.Text = "A fixture with a reference circle.";
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                CaptureOutput(window, "template-save");
                Click(window, save.FindControl<Button>("SaveFile")!);
                await Until(() => window.ActiveDialog == null);
                Assert.Same(source, owner.ActiveDrawing);
                Assert.True(owner.SelectedDrawingTab!.IsDirty);
                Assert.True(owner.Commands.CanUndo);
                Assert.Empty(owner.RecentDrawings);
                var path = Assert.Single(owner.UserSettings.DrawingTemplates);
                var original = await File.ReadAllBytesAsync(path);
                Click(window, window.FindControl<Button>("SaveAsTemplate")!);
                save = Assert.IsType<SaveDrawingDialog>(window.ActiveDialog);
                save.FindControl<TextBox>("FileName")!.Text = "Fixture";
                Dispatcher.UIThread.RunJobs();
                Assert.False(save.FindControl<Button>("SaveFile")!.IsEnabled);
                Assert.True(save.FindControl<CheckBox>("ReplaceTemplate")!.IsVisible);
                Press(window, PhysicalKey.Escape);

                Click(window, window.FindControl<Button>("NewFromTemplate")!);
                var picker = Assert.IsType<DrawingTemplatesDialog>(window.ActiveDialog);
                picker.FindControl<ListBox>("Library")!.SelectedIndex = 3;
                await Until(() => picker.FindControl<Button>("UseTemplate")!.IsEnabled);
                Assert.Equal(2, picker.FindControl<DrawingViewport>("PreviewCanvas")!.Drawing!.Entities.Count);
                Assert.Contains("fixture", picker.FindControl<TextBlock>("Description")!.Text);
                CaptureOutput(window, "template-preview");
                Click(window, picker.FindControl<Button>("MakeDefault")!);
                Click(window, picker.FindControl<Button>("UseTemplate")!);
                Assert.NotEqual(source.Id, owner.ActiveDrawing!.Id);
                Assert.Equal(2, owner.SelectedLayout!.GridSpacing);
                Assert.True(owner.SelectedDrawingTab!.IsTemporary);
                Assert.True(owner.SelectedDrawingTab.IsDirty);
                Assert.False(owner.Commands.CanUndo);
                Assert.True(owner.Commands.Execute("LINE 0,0 1,1").Success);
                Assert.Equal(2, source.Entities.Count);
                owner.RequestSavePathAsync = _ => Task.FromResult<string?>(Path.Combine(directory.FullName, "Copy.dfdraw"));
                Assert.True(await owner.SaveStandaloneDrawingAsync(owner.SelectedDrawingTab));
                Assert.Equal(original, await File.ReadAllBytesAsync(path));
                var copy = owner.ActiveDrawing;
                File.Move(path, path + ".moved");
                Click(window, window.FindControl<Button>("AddDrawing")!);
                await Until(() => window.ActiveDialog is DrawingTemplatesDialog);
                picker = (DrawingTemplatesDialog)window.ActiveDialog!;
                await Until(() => !string.IsNullOrEmpty(picker.FindControl<TextBlock>("Feedback")!.Text));
                Assert.False(picker.FindControl<Button>("UseTemplate")!.IsEnabled);
                Assert.Same(copy, owner.ActiveDrawing);
                File.Move(path + ".moved", path);
                Click(window, picker.FindControl<Button>("Forget")!);
                Assert.Empty(owner.UserSettings.DrawingTemplates);
                Assert.Empty(owner.DefaultTemplate.Key);
                Assert.True(File.Exists(path));
                picker.PickTemplateAsync = () => Task.FromResult<string?>(path);
                Click(window, picker.FindControl<Button>("BrowseTemplate")!);
                await Until(() => picker.Selection != null);
                Assert.Equal(path, Assert.Single(owner.UserSettings.DrawingTemplates));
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
