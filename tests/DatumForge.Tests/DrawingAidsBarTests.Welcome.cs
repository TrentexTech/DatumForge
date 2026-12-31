using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.Controls;
using DatumForge.App.ViewModels;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Fact]
    public Task WelcomeSearchFiltersNamesAndPathsAndClearsFromKeyboard() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        window.UpdateLayout();
        var panel = window.FindControl<RecentFilesPanel>("RecentFiles")!;
        var search = panel.FindControl<TextBox>("SearchBox")!;
        Button Action(string text) => panel.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text);

        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Bracket", "Mill assembly", "Cover"], owner.VisibleRecentFiles.Select(file => file.Entry.DisplayName));
        Click(window, Action("Projects"));
        Assert.True(Assert.Single(owner.VisibleRecentFiles).IsProject);
        window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.F, RawInputModifiers.Control);
        Assert.True(search.IsFocused);
        window.KeyTextInput("bracket");
        window.UpdateLayout();
        Assert.True(owner.NoMatchingFiles);
        Click(window, Action("Clear filters"));
        Assert.True(owner.ShowAllFiles);
        Assert.False(owner.HasRecentSearch);
        search.Focus();
        window.KeyTextInput("  PARTS ");
        Assert.Equal("Cover", Assert.Single(owner.VisibleRecentFiles).Entry.DisplayName);
        Press(window, PhysicalKey.Escape);
        Assert.True(search.IsFocused);
        Assert.Equal(3, owner.VisibleRecentFiles.Count);
        Click(window, Action("Drawings"));
        Assert.Equal(2, owner.VisibleRecentFiles.Count);
        Assert.All(owner.VisibleRecentFiles, file => Assert.False(file.IsProject));
    }, settings =>
    {
        settings.RememberDrawing("Parts/Cover.dfdraw");
        settings.RememberProject("Mill assembly.dfproj");
        settings.RememberDrawing("Bracket.dfdraw");
        settings.RecentDrawings[0].LastOpenedUtc = DateTimeOffset.UtcNow;
        settings.RecentProjects[0].LastOpenedUtc = DateTimeOffset.UtcNow.AddDays(-1);
        settings.RecentDrawings[1].LastOpenedUtc = DateTimeOffset.UtcNow.AddDays(-2);
    });

    [Fact]
    public Task WelcomeSampleOpensFreshTemporaryDrawingAndActionsFitBothThemes() => InWorkspace((window, owner, _) =>
    {
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            owner.SelectedProjectTab = owner.ProjectTabs[0];
            Application.Current!.RequestedThemeVariant = theme;
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            window.UpdateLayout();

            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Dispatcher.UIThread.RunJobs();
            foreach (var name in new[] { "NewDrawing", "Templates", "OpenDrawing", "ImportSvg", "NewProject", "OpenProject" })
            {
                var action = window.FindControl<Button>("Welcome" + name)!;
                Assert.True(action.IsEffectivelyVisible && action.IsEnabled);
                Assert.InRange(action.TranslatePoint(default, window)!.Value.Y, 0, window.ClientSize.Height - action.Bounds.Height);
            }

            Click(window, window.FindControl<Button>("OpenSample")!);

            Assert.NotNull(owner.SelectedDrawingTab);
            Assert.True(owner.SelectedDrawingTab.IsTemporary);
            Assert.False(owner.HasUnsavedWork);
            Assert.True(owner.HasNoRecentItems);
            var document = owner.ActiveDrawing!;
            Assert.Equal(3, document.Layers.Count);
            Assert.Contains(document.Entities, entity => entity.Kind == EntityKind.Dimension && entity.Radius == 120);
            Assert.Equal(6, document.Entities.Count(entity => entity.Kind == EntityKind.Circle && entity.Radius == 2.5));
            document.Entities.Clear();
        }
    });
}
