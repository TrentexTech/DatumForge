using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.Views;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Fact]
    public Task TextPlacementUsesMeasuredWidthAndCommitsTheLivePreview() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "Text";
        window.UpdateLayout();
        var canvas = window.GetVisualDescendants().OfType<App.Controls.DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var align = window.FindControl<ComboBox>("TextAlignPicker")!;
        var height = window.FindControl<ComboBox>("TextHeightPicker")!;
        Assert.True(align.IsEffectivelyVisible);
        Assert.True(canvas.SubmitCoordinate("40,10").Success);
        owner.CoordinateInputText = "SET";
        Assert.Equal(40, owner.Commands.PreviewText(canvas.CommandText)!.Points[0].X);
        height.SelectedItem = 7d;
        align.SelectedIndex = 1;
        var width = owner.Commands.MeasureTextInEms!("SET") * 7;
        Assert.Equal(40 - width / 2, owner.Commands.PreviewText(canvas.CommandText)!.Points[0].X, 8);
        align.SelectedIndex = 2;
        var preview = owner.Commands.PreviewText(canvas.CommandText)!;
        Assert.Equal(40 - width, preview.Points[0].X, 8);
        Assert.Empty(owner.ActiveDrawing!.Entities);
        var result = canvas.SubmitCoordinate(canvas.CommandText).CreatedEntity!;
        Assert.Equal(preview.Points, result.Points);
        Assert.Equal(7, result.TextHeight);
        Assert.Null(owner.Commands.PreviewText("SET"));
    });

    [Fact]
    public Task ChainToggleContinuesFromTheSharedEndpointAndStopsWhenUnchecked() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "DimHorizontal";
        window.UpdateLayout();
        var toggle = window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("ChainDimensions")!;
        Click(window, toggle);
        var canvas = window.GetVisualDescendants().OfType<App.Controls.DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        foreach (var input in new[] { "0,0", "40,0", "20,-10", "80,0" })
            Assert.True(canvas.SubmitCoordinate(input).Success);
        Assert.True(owner.Commands.ContinuingDimension);
        Assert.Equal(2, owner.ActiveDrawing!.Entities.Count(e => e.Kind == EntityKind.Dimension));
        Click(window, toggle);
        Assert.False(owner.Commands.HasPendingInput);
        owner.ActiveTool = "DimRadius";
        Assert.False(toggle.IsEffectivelyVisible);
    });

    [Fact]
    public Task ViewWeightsMenuChangesOnlyTheCurrentLayout() => InWorkspace((window, owner, _) =>
    {
        owner.SelectedRibbonTab = "View";
        window.UpdateLayout();
        var menu = window.FindControl<Button>("LineWeightMenu")!;
        foreach (var choice in new[] { "Scaled", "Hairline", "Screen" })
        {
            Click(window, menu);
            Dispatcher.UIThread.RunJobs();
            var item = window.GetVisualDescendants().OfType<MenuItem>().Single(m => m.CommandParameter as string == choice);
            Click(window, item);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(choice == "Scaled", owner.SelectedLayout!.ScaleLineWeights);
            Assert.Equal(choice != "Hairline", owner.SelectedLayout.ShowLineWeights);
        }
        Assert.False(owner.HasUnsavedWork);
    });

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
        dialog.FindControl<ComboBox>("LabelHeight")!.SelectedItem = 5d;
        Click(dialog, dialog.FindControl<Button>("ApplyStyle")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(DimensionStyle.Technical with { LabelHeightMm = 5 }, owner.ActiveDrawing!.DimensionStyle);
        var canvas = window.GetVisualDescendants().OfType<App.Controls.DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Assert.Equal(12, canvas.LabelSizeAt(1));
        Assert.Equal(25, canvas.LabelSizeAt(5));
        Assert.Equal(64, canvas.LabelSizeAt(100));
        owner.UndoCommand.Execute(null);
        Assert.Equal(DimensionStyle.Classic, owner.ActiveDrawing.DimensionStyle);
    });
}
