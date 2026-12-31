using Avalonia.Controls;
using Avalonia.VisualTree;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    private static Border CardMark(RadioButton card) =>
        card.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "StateMark");

    [Fact]
    public Task SelectionCardsMarkOnlyTheActiveChoiceInEachGroup() => InWorkspace((window, owner, _) =>
    {
        void CheckGroup(ModalDialog dialog, bool stacked, params string[] names)
        {
            var cards = names.Select(name => dialog.FindControl<RadioButton>(name)!).ToArray();
            foreach (var card in cards)
            {
                Click(window, card);
                foreach (var other in cards)
                    Assert.Equal(other == card, CardMark(other).IsVisible);

                var mark = CardMark(card);
                Assert.False(mark.IsHitTestVisible);
                if (stacked)
                {
                    Assert.Equal(3, mark.Width);
                    Assert.Equal(Math.Clamp(card.Bounds.Height * 0.35, 16, 40), mark.Height);
                    Assert.Equal(4, mark.Bounds.Left);
                    Assert.InRange(Math.Abs(mark.Bounds.Center.Y - card.Bounds.Height / 2), 0, 1);
                }
                else
                {
                    Assert.Equal(Math.Clamp(card.Bounds.Width * 0.25, 14, 64), mark.Width);
                    Assert.Equal(2, mark.Height);
                    Assert.Equal(3, card.Bounds.Height - mark.Bounds.Bottom);
                    Assert.InRange(Math.Abs(mark.Bounds.Center.X - card.Bounds.Width / 2), 0, 1);
                }
            }
        }

        var settings = new SettingsWindow(owner);
        settings.ShowDialog(window);
        Click(window, settings.FindControl<ListBoxItem>("WorkspacePage")!);
        CheckGroup(settings, false, "LightTheme", "DarkTheme");
        CheckGroup(settings, false, "MidSecond", "EndSecond");
        settings.Close();

        var holes = OpenHoles(window);
        CheckGroup(holes, false, "Through", "Counterbore", "Countersink", "TappedHole");
        holes.Close();

        var workspace = new ProjectWorkspace("Workshop.dfproj", new ProjectDocument { Name = "Workshop" }, []);
        var project = new ProjectTabViewModel(workspace.Project.Name, workspace);
        owner.ProjectTabs.Add(project);
        owner.SelectedProjectTab = project;
        var drawing = new NewDrawingDialog(owner);
        drawing.ShowDialog(window);
        CheckGroup(drawing, true, "StandaloneOption", "ProjectOption");
        drawing.Close();
    });

    [Fact]
    public Task SelectionMarksFollowResizesWithinTheirLimits() => InWorkspace((window, owner, _) =>
    {
        var settings = new SettingsWindow(owner);
        settings.ShowDialog(window);
        Click(window, settings.FindControl<ListBoxItem>("WorkspacePage")!);
        var theme = settings.FindControl<RadioButton>("DarkTheme")!;
        foreach (var (width, length) in new[] { (280, 64), (200, 50), (52, 14) })
        {
            theme.Width = width;
            window.UpdateLayout();
            Assert.Equal(length, CardMark(theme).Width);
        }
        settings.Close();

        var drawing = new NewDrawingDialog(owner);
        drawing.ShowDialog(window);
        var standalone = drawing.FindControl<RadioButton>("StandaloneOption")!;
        foreach (var (height, length) in new[] { (40, 16), (80, 28), (120, 40) })
        {
            standalone.Height = height;
            window.UpdateLayout();
            Assert.Equal(length, CardMark(standalone).Height);
        }
        drawing.Close();
    });
}
