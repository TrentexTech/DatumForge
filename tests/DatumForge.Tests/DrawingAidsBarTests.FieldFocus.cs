using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.Controls;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Theory]
    [InlineData("Apply", 72)]
    [InlineData("Cancel", 50)]
    public Task ClickingAPropertyLabelLeavesThePreviewAvailableForApplyOrCancel(string action, double expected) => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("CIRCLE 0,0 50\nSELECT #001");
        window.UpdateLayout();
        var panel = window.GetVisualDescendants().OfType<EntityPropertiesPanel>().Single(p => p.IsEffectivelyVisible);
        var radius = panel.GetVisualDescendants().OfType<TextBox>()
            .Single(box => box.DataContext is PropertyInput input && input.Property.Key == "RADIUS");
        var label = panel.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Radius");
        var circle = Assert.Single(owner.ActiveDrawing!.Entities);
        Click(window, radius);
        radius.SelectAll();
        window.KeyTextInput("72");
        Click(window, label);
        Assert.False(radius.IsFocused);
        window.KeyTextInput("3");
        Assert.Equal("72", radius.Text);
        Assert.Equal(72, Assert.Single(owner.PropertyEditor!.Preview).Radius);
        Assert.Equal(50, circle.Radius);
        Click(window, panel.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == action));
        Assert.Equal(expected, circle.Radius);
        Assert.False(owner.PropertyEditor!.Pending);
    });

    [Fact]
    public Task ClickingTheCanvasStillConfirmsTheTypedDistanceOnce() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "Line";
        window.UpdateLayout();
        var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Click(window, canvas);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        Click(window, input);
        window.KeyTextInput("37");
        var target = canvas.TranslatePoint(new Rect(canvas.Bounds.Size).Center, window)!.Value + new Vector(100, 0);
        window.MouseMove(target);
        Assert.True(input.IsFocused);
        window.MouseDown(target, MouseButton.Left);
        window.MouseUp(target, MouseButton.Left);
        Assert.True(canvas.IsFocused);
        var line = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(37, line.Points[1].X - line.Points[0].X);
        Assert.Empty(owner.CoordinateInputText);
    });

    [Fact]
    public Task LeavingTheCommandFieldResumesViewportSizeEntryWithoutPlacingAPoint() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "Rectangle";
        window.UpdateLayout();
        var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        var caption = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "COMMAND");
        Click(window, canvas);
        var anchor = owner.Commands.Anchor;
        Assert.NotNull(anchor);
        Click(window, input);
        window.KeyTextInput("80");
        Assert.True(input.IsFocused);
        Click(window, caption);
        Assert.True(canvas.IsFocused);
        Assert.Equal(anchor, owner.Commands.Anchor);
        Assert.Equal("80", owner.CoordinateInputText);
        Assert.Empty(owner.ActiveDrawing!.Entities);

        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("35");
        Assert.Equal("80x35", input.Text);
        var center = canvas.TranslatePoint(new Rect(canvas.Bounds.Size).Center, window)!.Value;
        window.MouseMove(center + new Vector(50, -20));
        Press(window, PhysicalKey.Enter);
        var rectangle = Assert.Single(owner.ActiveDrawing.Entities);
        Assert.Equal(80, rectangle.Points[2].X - rectangle.Points[0].X);
        Assert.Equal(35, rectangle.Points[2].Y - rectangle.Points[0].Y);
    });

    [Fact]
    public Task ToolOptionsReleaseFocusOnBlankSpaceAndKeepThePendingPolygon() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "Polygon";
        window.UpdateLayout();
        var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var sides = window.FindControl<TextBox>("PolygonSidesInput")!;
        var mode = window.FindControl<ComboBox>("PolygonModePicker")!;
        var caption = window.FindControl<Border>("PolygonOptions")!.GetVisualDescendants()
            .OfType<TextBlock>().Single(t => t.Text == "Sides");
        Click(window, canvas);
        Click(window, sides);
        sides.SelectAll();
        window.KeyTextInput("7");
        Click(window, caption);
        Assert.True(canvas.IsFocused);
        Assert.True(mode.Focus());
        Click(window, caption);
        Assert.True(canvas.IsFocused);
        window.KeyTextInput("24");
        Assert.Equal("7", sides.Text);
        Assert.Equal("24", owner.CoordinateInputText);
        Assert.True(owner.Commands.HasPendingInput);
        Assert.Empty(owner.ActiveDrawing!.Entities);
    });

    [Fact]
    public Task ClickingFlyoutBackgroundKeepsTheDraftLocalAndEscapeClosesOnlyTheFlyout() => InWorkspace((window, owner, bar) =>
    {
        owner.ActiveTool = "Line";
        Click(window, window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible));
        window.KeyTextInput("42");
        var grid = bar.FindControl<Button>("GridSettings")!;
        var spacing = owner.SelectedLayout!.GridSpacing;
        Click(window, grid);
        Dispatcher.UIThread.RunJobs();
        var editor = window.GetVisualDescendants().OfType<DrawingValueEditor>().Single();
        var custom = editor.FindControl<TextBox>("CustomValue")!;
        Assert.True(custom.IsFocused);
        window.KeyTextInput("12");
        Click(window, editor.FindControl<TextBlock>("EditorTitle")!);
        Assert.False(custom.IsFocused);
        Assert.True(grid.Flyout!.IsOpen);
        window.KeyTextInput("3");
        Assert.Equal("12", custom.Text);
        Press(window, PhysicalKey.Escape);
        Assert.False(grid.Flyout.IsOpen);
        Assert.Equal(spacing, owner.SelectedLayout.GridSpacing);
        Assert.Equal("42", owner.CoordinateInputText);
        Assert.True(owner.Commands.HasPendingInput);
    });

    [Fact]
    public Task ClickingDialogPaddingKeepsFocusInTheDialogAndPreservesInput() => InWorkspace((window, owner, _) =>
    {
        var dialog = new NewProjectDialog(owner);
        dialog.ShowDialog(window);
        var spacing = dialog.FindControl<TextBox>("GridSpacing")!;
        Click(window, spacing);
        spacing.SelectAll();
        window.KeyTextInput("12");
        var padding = dialog.TranslatePoint(new Point(3, 10), window)!.Value;
        window.MouseDown(padding, MouseButton.Left);
        window.MouseUp(padding, MouseButton.Left);
        Assert.False(spacing.IsFocused);
        Assert.True(dialog.IsKeyboardFocusWithin);
        window.KeyTextInput("5");
        Assert.Equal("12", spacing.Text);
        Press(window, PhysicalKey.Escape);
        Assert.Null(((MainWindow)window).ActiveDialog);
    });

    [Fact]
    public Task LeavingWelcomeSearchKeepsTheFilterAndFindShortcut() => InWorkspace((window, owner, _) =>
    {
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        window.UpdateLayout();
        var panel = window.FindControl<RecentFilesPanel>("RecentFiles")!;
        var search = panel.FindControl<TextBox>("SearchBox")!;
        Click(window, search);
        window.KeyTextInput("part");
        Click(window, panel.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Recent files"));
        Assert.False(search.IsFocused);
        Assert.Equal("part", owner.RecentSearch);
        window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.F, RawInputModifiers.Control);
        Assert.True(search.IsFocused);
    }, settings => settings.RememberDrawing("Parts/Cover.dfdraw"));
}
