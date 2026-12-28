using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.Views;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Fact]
    public Task AnnotateContainsCentersAndLeaderAndAppliesStyleInOneEdit() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.SelectedRibbonTab = "Annotate";
        window.UpdateLayout();
        foreach (var tool in new[] { "CenterMark", "Centerline", "Leader" })
        {
            var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == tool);
            Assert.True(button.IsEffectivelyVisible);
            Click(window, button);
            Assert.Equal(tool, owner.ActiveTool);
        }
        owner.ActiveTool = "Select";
        Click(window, window.FindControl<Button>("EditDimensionStyle")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.OwnedWindows.OfType<DimensionStyleDialog>());
        Click(dialog, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Technical"));
        Click(dialog, dialog.FindControl<Button>("ApplyStyle")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(DimensionStyle.Technical, owner.ActiveDrawing!.DimensionStyle);
        owner.UndoCommand.Execute(null);
        Assert.Equal(DimensionStyle.Classic, owner.ActiveDrawing.DimensionStyle);
    });
}
