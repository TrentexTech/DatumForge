using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.Controls;
using DatumForge.App.Views;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Tests;

public sealed partial class DrawingAidsBarTests
{
    [Fact]
    public Task BrowserPreviewsAndRepairsAFreeDimensionById() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("C 0,0 5\nDDI #001 10,10\nSELECT LAST\nDRAFT UNLINK");
        owner.SelectedRibbonTab = "View";
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("ObjectBrowserButton")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<ObjectBrowserDialog>());
        dialog.FindControl<TextBox>("Search")!.Text = "#002 free";
        Dispatcher.UIThread.RunJobs();
        Assert.Single(dialog.FindControl<ListBox>("Objects")!.Items);
        Assert.Contains("#001", dialog.FindControl<TextBlock>("Sources")!.Text);
        Assert.Null(owner.ActiveDrawing!.Entities[1].Attachment);
        Click(window, dialog.FindControl<Button>("Link")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(owner.ActiveDrawing.Entities[0].Id, owner.ActiveDrawing.Entities[1].Attachment!.First.Source);
    });

    [Fact]
    public Task ManagerCanInspectHiddenViewsAndLocateTheirMembers() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nSELECT ALL\nDRAFT VIEW Body\nDRAFT HIDEVIEW Body\nC 120,0 4\nSELECT LAST\nDRAFT VIEW Lug");
        owner.SelectedRibbonTab = "View";
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("ViewManagerButton")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<ViewManagerDialog>());
        dialog.FindControl<TextBox>("Search")!.Text = "bod";
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.FindControl<Button>("Locate")!.IsEnabled);
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        Assert.True(preview.NavigationOnly);
        Assert.True(Assert.Single(preview.Drawing!.Entities).IsViewVisible);
        Assert.False(owner.ActiveDrawing!.Entities[0].IsViewVisible);
        Click(window, dialog.FindControl<Button>("Toggle")!);
        Dispatcher.UIThread.RunJobs();
        Click(window, dialog.FindControl<Button>("Locate")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(owner.ActiveDrawing.Entities[0].Id, Assert.Single(owner.Commands.Selection));
        owner.Commands.Execute("UNDO");
        Assert.False(owner.ActiveDrawing.Entities[0].IsViewVisible);
    });

    [Fact]
    public Task ViewPickerPreviewsAndAppliesScaleWithoutSelectingMembersFirst() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nSELECT ALL\nDRAFT VIEW Body\nDRAFT CAPTION Auto 3\nSELECT NONE");
        owner.SelectedRibbonTab = "Drafting";
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("ViewTools")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<DrawingViewsDialog>());
        var search = dialog.FindControl<TextBox>("ToolSearch")!;
        search.Text = "plate section";
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
        search.Text = "rescale";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Rescale view", dialog.FindControl<ListBox>("Operation")!.SelectedItem);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Body", dialog.FindControl<ComboBox>("ViewPicker")!.SelectedItem);
        var scale = dialog.FindControl<StackPanel>("Fields")!.Children.Single()
            .GetVisualDescendants().OfType<TextBox>().Single();
        scale.Text = "2";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, Assert.Single(owner.ActiveDrawing!.Views).Scale);
        Assert.Equal(2, Assert.Single(dialog.FindControl<DrawingViewport>("PreviewCanvas")!.Drawing!.Views).Scale);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, Assert.Single(owner.ActiveDrawing.Views).Scale);
        owner.Commands.Execute("SELECT LAST");
        Assert.True(owner.PropertyEditor!.HasView);
        owner.PropertyEditor.SelectViewCommand.Execute(null);
        Assert.Equal(2, owner.Commands.Selection.Count);
        owner.Commands.Execute("UNDO");
        Assert.Equal(1, Assert.Single(owner.ActiveDrawing.Views).Scale);
    });

    [Fact]
    public Task HatchPickerPreviewsAndCreatesOneLinkedRegion() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nC 5,5 2");
        owner.Commands.SetSelection([]);
        owner.SelectedRibbonTab = "Annotate";
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("HatchTool")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<HatchDialog>());
        var apply = dialog.FindControl<Button>("ApplyHatch")!;
        var canvas = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        Assert.False(apply.IsEnabled);
        Click(window, canvas);
        var steel = dialog.GetVisualDescendants().OfType<RadioButton>()
            .Single(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Steel");
        Click(window, steel);
        var spacing = dialog.FindControl<TextBox>("LineSpacing")!;
        spacing.Text = "-1";
        Dispatcher.UIThread.RunJobs();
        Assert.False(apply.IsEnabled);
        spacing.Text = "2,5";
        Dispatcher.UIThread.RunJobs();
        Assert.True(apply.IsEnabled, dialog.FindControl<TextBlock>("Feedback")!.Text);
        var preview = Assert.Single(canvas.PropertyPreview!);
        Assert.Equal(HatchPattern.Steel, preview.Hatch!.Pattern);
        Assert.Equal(2, preview.Hatch.Loops.Length);
        Assert.Equal(2, owner.ActiveDrawing!.Entities.Count);
        Click(window, apply);
        Dispatcher.UIThread.RunJobs();
        var hatch = owner.ActiveDrawing.Entities.Last();
        Assert.Equal(HatchPattern.Steel, hatch.Hatch!.Pattern);
        Assert.True(hatch.Hatch.Associative);
        Assert.Equal(2.5, hatch.Hatch.Spacing);
        Assert.Equal(hatch.Id, Assert.Single(owner.Commands.Selection));
        owner.Commands.Execute("UNDO");
        Assert.Equal(2, owner.ActiveDrawing.Entities.Count);
    });
    [Fact]
    public Task CancelHatchKeepsOriginalSelectionAndDrawing() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nSELECT ALL");
        var original = Assert.Single(owner.Commands.Selection);
        owner.SelectedRibbonTab = "Annotate";
        Click(window, window.FindControl<Button>("HatchTool")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<HatchDialog>());
        var canvas = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        Assert.Single(canvas.PropertyPreview!);
        Click(window, dialog.FindControl<CheckBox>("Associative")!);
        Assert.False(Assert.Single(canvas.PropertyPreview!).Hatch!.Associative);
        Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsCancel));
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        Assert.Equal(original, Assert.Single(owner.Commands.Selection));
        Assert.Single(owner.ActiveDrawing!.Entities);
    });
    [Fact]
    public Task HatchPropertiesPreviewCancelAndApplyChoices() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nSELECT ALL\nHATCH 3 45");
        window.UpdateLayout();
        var panel = window.GetVisualDescendants().OfType<EntityPropertiesPanel>().Single(p => p.IsEffectivelyVisible);
        ComboBox Picker(string label) => panel.GetVisualDescendants().OfType<ComboBox>()
            .Single(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == label);
        var pattern = Picker("Pattern");
        Assert.Equal(5, pattern.ItemCount);
        var editor = owner.PropertyEditor!;
        pattern.SelectedItem = "Solid";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(HatchPattern.Solid, Assert.Single(editor.Preview).Hatch!.Pattern);
        Assert.Equal(HatchPattern.Parallel, owner.ActiveDrawing!.Entities.Last().Hatch!.Pattern);
        editor.Cancel();
        Assert.Equal("Parallel", pattern.SelectedItem);
        Picker("Associative").SelectedItem = "Off";
        Dispatcher.UIThread.RunJobs();
        editor.Apply();
        Assert.False(owner.ActiveDrawing.Entities.Last().Hatch!.Associative);
        owner.Commands.Execute("UNDO");
        Assert.True(owner.ActiveDrawing.Entities.Last().Hatch!.Associative);
    });
    [Fact]
    public Task DetailDialogPreviewsAndAppliesAnEnlargedDetail() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nSELECT ALL");
        owner.SelectedRibbonTab = "Drafting";
        Click(window, window.FindControl<Button>("DetailTools")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<DetailDialog>());
        var apply = dialog.FindControl<Button>("ApplyDraft")!;
        var operations = dialog.FindControl<ComboBox>("Mode")!;
        Assert.Equal(3, operations.ItemCount);
        Assert.Equal("Enlarged detail", operations.SelectedItem);
        Assert.True(apply.IsEnabled);
        Click(window, apply);
        Dispatcher.UIThread.RunJobs();
        var view = owner.ActiveDrawing!.Entities.Last().View!;
        Assert.Equal("Detail B", view.Name);
        Assert.True(owner.Commands.SelectView(view.Id).Success);
        Assert.Equal(2, owner.Commands.Selection.Count);
    });
    [Fact]
    public Task CommandBarCompletesUniqueDraftAndSelectionPrefixesWithoutExecuting() => InWorkspace((window, owner, _) =>
    {
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        var hint = window.FindControl<TextBlock>("CommandHint")!;
        input.Focus();
        window.KeyTextInput("dra");
        Press(window, PhysicalKey.Tab);
        Assert.Equal("DRAFT ", input.Text);
        window.KeyTextInput("axi");
        Press(window, PhysicalKey.Tab);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("DRAFT AXIAL ", input.Text);
        Assert.True(hint.IsVisible);
        Assert.Contains("Seat depth", hint.Text);
        input.Text = "";
        window.KeyTextInput("select type cir");
        Press(window, PhysicalKey.Tab);
        Assert.Equal("select type Circle ", input.Text);
        Assert.Empty(owner.ActiveDrawing!.Entities);
        input.Text = "DRAFT AXIAL 1";
        Press(window, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();
        Assert.False(hint.IsVisible);
        Assert.False(string.IsNullOrEmpty(window.FindControl<TextBlock>("CommandError")!.Text));
    });
    [Theory]
    [InlineData("Text")]
    [InlineData("Leader")]
    public Task LocalEditorPreviewsLiteralContentAndHandlesRepositionCommitAndCancel(string tool) => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = tool;
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        if (tool == "Leader") Assert.True(viewport.SubmitCoordinate("-75,-50").Success);
        Click(window, viewport);
        var editor = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "NoteInput" && t.IsEffectivelyVisible);
        Assert.True(editor.IsFocused);
        Press(window, PhysicalKey.Enter);
        Assert.True(editor.IsFocused);
        Assert.Empty(owner.ActiveDrawing!.Entities);
        window.KeyTextInput("LINE");
        Assert.Equal("LINE", viewport.CommandText);
        if (tool == "Leader")
        {
            var preview = owner.Commands.PreviewLeader(new(222, 333), viewport.CommandText)!;
            Assert.Equal(new CadPoint(0, 0), preview.Points[1]);
            Assert.Equal("LINE", preview.Text);
        }
        var moved = viewport.TranslatePoint(new Point(viewport.Bounds.Width - 12, 12), window)!.Value;
        window.MouseMove(moved);
        window.MouseDown(moved, MouseButton.Left);
        window.MouseUp(moved, MouseButton.Left);
        window.UpdateLayout();
        Assert.NotEqual(new CadPoint(0, 0), owner.Commands.TextInsertion);
        Assert.Equal("LINE", editor.Text);
        var editorPosition = editor.TranslatePoint(default, viewport)!.Value;
        Assert.InRange(editorPosition.X + editor.Bounds.Width, 0, viewport.Bounds.Width);
        Assert.InRange(editorPosition.Y + editor.Bounds.Height, 0, viewport.Bounds.Height);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("LINE", Assert.Single(owner.ActiveDrawing.Entities).Text);
        Assert.False(editor.IsEffectivelyVisible);
        Assert.True(viewport.IsFocused);
        if (tool == "Leader") Assert.True(viewport.SubmitCoordinate("100,50").Success);
        Click(window, viewport);
        editor.Text = "Discard this";
        Press(window, PhysicalKey.Escape);
        Assert.False(editor.IsEffectivelyVisible);
        Assert.False(owner.Commands.HasPendingInput);
        Assert.Empty(owner.CoordinateInputText);
        Assert.Single(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task LocalEditorButtonsPlaceOrDiscardAndSwitchingToolsClearsTheDraft() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "Text";
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Click(window, viewport);
        var editor = window.GetVisualDescendants().OfType<Border>().Single(t => t.Name == "NoteEditor" && t.IsEffectivelyVisible);
        var buttons = editor.GetVisualDescendants().OfType<Button>().ToList();
        owner.CoordinateInputText = "FAN";
        Click(window, buttons.Single(b => b.Content as string == "Place"));
        Assert.Equal("FAN", Assert.Single(owner.ActiveDrawing!.Entities).Text);
        Click(window, viewport);
        owner.CoordinateInputText = "Discard";
        Click(window, buttons.Single(b => b.Content as string == "×"));
        Assert.False(editor.IsVisible);
        Click(window, viewport);
        owner.CoordinateInputText = "LINE 0,0 1,1";
        Assert.Null(owner.SubmitMultiline("LINE 0,0 1,1\nLINE 0,0 2,2"));
        owner.ActiveTool = "Line";
        window.UpdateLayout();
        Assert.False(editor.IsVisible);
        Assert.Empty(owner.CoordinateInputText);
        Assert.Single(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task TextPlacementUsesMeasuredWidthAndCommitsTheLivePreview() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "Text";
        window.UpdateLayout();
        var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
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
    public Task DisplayLabelCentersOnPickedPointAndEditorClearsTopAlignedText() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "Text";
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var vertical = window.FindControl<ComboBox>("TextVerticalAlignPicker")!;
        Assert.True(vertical.IsEffectivelyVisible);
        Assert.Equal(TextVerticalAlignment.Bottom, vertical.SelectedItem);
        Click(window, viewport);
        var editor = window.GetVisualDescendants().OfType<Border>().Single(t => t.Name == "NoteEditor" && t.IsEffectivelyVisible);
        window.KeyTextInput("DISPLAY");
        window.FindControl<ComboBox>("TextAlignPicker")!.SelectedItem = TextJustification.Center;
        window.FindControl<ComboBox>("TextHeightPicker")!.SelectedItem = 50d;
        vertical.SelectedItem = TextVerticalAlignment.Top;
        window.UpdateLayout();
        var top = owner.Commands.PreviewText(viewport.CommandText)!;
        Assert.Equal(-50 * owner.Commands.LineHeightInEms, top.Points[0].Y, 8);
        Assert.True(editor.TranslatePoint(default, viewport)!.Value.Y >= viewport.Bounds.Height / 2 + TextGeometry.LineHeight(top));
        vertical.SelectedItem = TextVerticalAlignment.Middle;
        window.FindControl<ComboBox>("TextHeightPicker")!.SelectedItem = 10d;
        window.UpdateLayout();
        var preview = owner.Commands.PreviewText(viewport.CommandText)!;
        var corners = TextGeometry.Corners(preview);
        Assert.Equal(-corners[0].X, corners[2].X, 8);
        Assert.Equal(-corners[0].Y, corners[2].Y, 8);
        Click(window, editor.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Place"));
        var placed = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(preview.Points, placed.Points);
        Assert.Equal(preview.TextPlacement, placed.TextPlacement);
        Assert.Equal("DISPLAY", placed.Text);
    });

    [Fact]
    public Task AlignmentPickerPreviewsAndAppliesMixedLabelsAsOneEdit() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("TEXT 40,30 DISPLAY\nTEXT 0,-20 FAN ALIGN RIGHT\nSELECT ALL");
        window.UpdateLayout();
        var labels = owner.ActiveDrawing!.Entities;
        var panel = window.GetVisualDescendants().OfType<EntityPropertiesPanel>().Single(p => p.IsEffectivelyVisible);
        var picker = panel.FindControl<ComboBox>("TextAnchorPicker")!;
        Assert.True(picker.IsEffectivelyVisible);
        Assert.Equal(9, picker.ItemCount);
        Assert.Null(picker.SelectedItem);
        picker.SelectedItem = "Middle Center";
        Dispatcher.UIThread.RunJobs();
        var editor = owner.PropertyEditor!;
        Assert.True(editor.Pending);
        Assert.Equal(2, editor.Preview.Count);
        Assert.Equal(labels.Select(TextGeometry.Anchor), editor.Preview.Select(TextGeometry.Anchor));
        Assert.All(editor.Preview, e => Assert.Equal(TextVerticalAlignment.Middle, e.TextPlacement!.Vertical));
        Assert.All(labels, e => Assert.Equal(TextVerticalAlignment.Bottom, e.TextPlacement!.Vertical));
        editor.Cancel();
        window.UpdateLayout();
        Assert.Null(picker.SelectedItem);
        Assert.False(editor.Pending);
        picker.SelectedItem = "Middle Center";
        Dispatcher.UIThread.RunJobs();
        Click(window, panel.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Apply"));
        Assert.All(labels, e => Assert.Equal(TextJustification.Center, e.TextPlacement!.Horizontal));
        Assert.Equal("Middle Center", owner.PropertyEditor!.Alignment);
        owner.Commands.Execute("UNDO");
        Assert.Equal(TextJustification.Left, labels[0].TextPlacement!.Horizontal);
        Assert.Equal(TextJustification.Right, labels[1].TextPlacement!.Horizontal);
    });

    [Fact]
    public Task ChainToggleContinuesFromTheSharedEndpointAndStopsWhenUnchecked() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveTool = "DimHorizontal";
        window.UpdateLayout();
        var toggle = window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("ChainDimensions")!;
        Click(window, toggle);
        var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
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
        var current = "Screen";
        foreach (var choice in new[] { "Scaled", "Hairline", "Screen" })
        {
            Click(window, menu);
            Dispatcher.UIThread.RunJobs();
            var rows = ((MenuFlyout)menu.Flyout!).Items.OfType<MenuItem>().ToArray();
            Assert.Equal(current, rows.Single(m => m.IsChecked).CommandParameter);
            AssertMenuMarks(rows);
            var item = rows.Single(m => m.CommandParameter as string == choice);
            Click(window, item);
            Dispatcher.UIThread.RunJobs();
            current = choice;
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
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<DimensionStyleDialog>());
        Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Technical"));
        dialog.FindControl<ComboBox>("LabelHeight")!.SelectedItem = 5d;
        var precision = dialog.FindControl<ComboBox>("Precision")!;
        Assert.True(precision.IsEffectivelyVisible);
        Assert.Equal("Auto (adaptive)", precision.SelectedItem);
        precision.SelectedItem = "12";
        Click(window, dialog.FindControl<Button>("ApplyStyle")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(DimensionStyle.Technical with { LabelHeightMm = 5, Precision = 12 }, owner.ActiveDrawing!.DimensionStyle);
        var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Assert.Equal(2.5, canvas.LabelSizeAt(0.5));
        Assert.Equal(5, canvas.LabelSizeAt(1));
        Assert.Equal(25, canvas.LabelSizeAt(5));
        Assert.Equal(500, canvas.LabelSizeAt(100));
        owner.UndoCommand.Execute(null);
        Assert.Equal(DimensionStyle.Classic, owner.ActiveDrawing.DimensionStyle);
    });

    [Fact]
    public Task SpurGearPreviewPlacesAndValidatesBeforeApplyingBothObjects() => InWorkspace((window, owner, _) =>
    {
        owner.SelectedRibbonTab = "Insert";
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("SpurGearTool")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<GearGeneratorDialog>());
        Assert.False(dialog.FindControl<ComboBox>("Mode")!.IsVisible);
        Assert.False(dialog.FindControl<TextBox>("ToolSearch")!.IsEffectivelyVisible);
        Assert.Equal("Gear Generator", dialog.FindControl<TextBlock>("Heading")!.Text);
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        var apply = dialog.FindControl<Button>("ApplyDraft")!;
        var feedback = dialog.FindControl<TextBlock>("Feedback")!;
        TextBox Input(string name) => dialog.FindControl<StackPanel>("Fields")!.GetVisualDescendants()
            .OfType<TextBox>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == name);
        Assert.Equal(EntityKind.Polyline, Assert.Single(preview.Drawing!.Entities).Kind);
        Input("Bore Ø (0 for none)").Text = "44";
        Dispatcher.UIThread.RunJobs();
        Assert.False(apply.IsEnabled);
        Assert.False(dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PlaceGear").IsEnabled);
        Assert.Contains("bore", feedback.Text);
        Input("Bore Ø (0 for none)").Text = "10";
        Input("Module").Text = "2,5";
        Dispatcher.UIThread.RunJobs();
        Assert.True(apply.IsEnabled);
        Assert.Contains("Pitch Ø60", feedback.Text);
        window.UpdateLayout();
        var at = new Rect(preview.Bounds.Size).Center + new Vector(30, -15);
        var expected = preview.ToWorld(at);
        var mouse = preview.TranslatePoint(at, window)!.Value;
        window.MouseMove(mouse);
        window.MouseDown(mouse, MouseButton.Left);
        window.MouseUp(mouse, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var entities = preview.Drawing.Entities;
        Assert.Equal(2, entities.Count);
        Assert.Equal(5, entities[1].Radius);
        Assert.Equal(expected.X, entities[1].Points[0].X, 8);
        Assert.Equal(expected.Y, entities[1].Points[0].Y, 8);
        Assert.Empty(owner.ActiveDrawing!.Entities);
        Click(window, apply);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, owner.Commands.Selection.Count);
        Assert.Equal(entities[0].Points, owner.ActiveDrawing.Entities[0].Points);
        Assert.Equal(entities[1].Points, owner.ActiveDrawing.Entities[1].Points);
        owner.Commands.Execute("UNDO");
        Assert.Empty(owner.ActiveDrawing.Entities);
    });

    private static DrawingViewport StartGearPlacement(Window window)
    {
        var owner = (DatumForge.App.ViewModels.MainViewModel)window.DataContext!;
        owner.SelectedRibbonTab = "Insert";
        Click(window, window.FindControl<Button>("SpurGearTool")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<GearGeneratorDialog>());
        TextBox Input(string name) => dialog.FindControl<StackPanel>("Fields")!.GetVisualDescendants()
            .OfType<TextBox>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == name);
        Input("Module").Text = "8";
        Input("Bore Ø (0 for none)").Text = "30";
        Input("Rotation (°)").Text = "15";
        Dispatcher.UIThread.RunJobs();
        Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PlaceGear"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Gear", owner.ActiveTool);
        var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Assert.True(canvas.IsFocused);
        return canvas;
    }

    [Fact]
    public Task SpurGearFollowsGridAndAimsFirstToothBeforeOneUndoablePlacement() => InWorkspace((window, owner, _) =>
    {
        var canvas = StartGearPlacement(window);
        var origin = canvas.TranslatePoint(new Rect(canvas.Bounds.Size).Center, window)!.Value;
        var pick = origin + new Vector(-77, 27);
        window.MouseMove(pick);
        Assert.Equal("Grid", canvas.SnapModeText);
        var gear = canvas.PendingGear!.Value;
        Assert.Equal(new CadPoint(-75, -25), gear.Center);
        Assert.Equal(15, gear.Degrees);
        window.MouseDown(pick, MouseButton.Left);
        window.MouseUp(pick, MouseButton.Left);
        Assert.Equal(gear.Center, owner.Commands.Anchor);
        var aim = origin + new Vector(52, -101);
        window.MouseMove(aim);
        Assert.Equal(45, canvas.PendingGear!.Value.Degrees, 8);
        Assert.Empty(owner.ActiveDrawing!.Entities);
        Assert.False(owner.SelectedDrawingTab!.IsDirty);

        // The bore and tooth profile are already painted in the main window.
        window.UpdateLayout();
        using var capture = window.CaptureRenderedFrame();
        using var stream = new MemoryStream();
        capture!.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        using var image = SkiaSharp.SKBitmap.Decode(stream.ToArray());
        foreach (var radius in new[] { 15, 104 })
            Assert.Contains(Enumerable.Range(-2, 5), dx =>
            {
                var pixel = image.GetPixel((int)origin.X - 75 - radius + dx, (int)origin.Y + 25);
                return pixel.Green > 135 && pixel.Green > pixel.Red + 40;
            });

        window.MouseDown(aim, MouseButton.Left);
        window.MouseUp(aim, MouseButton.Left);
        Assert.Null(canvas.PendingGear);
        Assert.Equal("Select", owner.ActiveTool);
        Assert.Equal(2, owner.Commands.Selection.Count);
        Assert.Equal(gear.Center, owner.ActiveDrawing.Entities[1].Points[0]);
        Assert.Equal(15, owner.ActiveDrawing.Entities[1].Radius);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        input.Focus();
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("DRAFT GEAR 24 8 20 30 -75 -25 45", input.Text);
    });

    [Fact]
    public Task SpurGearAcceptsCanvasCoordinatesAndLiveTypedRotation() => InWorkspace((window, owner, _) =>
    {
        var canvas = StartGearPlacement(window);
        window.KeyTextInput("12.5,-78");
        Press(window, PhysicalKey.Backspace);
        Assert.Equal(new CadPoint(12.5, -7), canvas.PendingGear!.Value.Center);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(12.5, -7), owner.Commands.Anchor);
        Assert.Empty(owner.CoordinateInputText);
        window.KeyTextInput("-22.5");
        Assert.Equal(-22.5, canvas.PendingGear!.Value.Degrees);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(12.5, -7), owner.ActiveDrawing!.Entities[1].Points[0]);
        Assert.Empty(owner.CoordinateInputText);
        Assert.Null(canvas.PendingGear);
    });

    [Fact]
    public Task SpurGearUsesObjectSnapAndCancelsEitherStepWithoutChangingGeometry() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("C 33,17 40");
        var canvas = StartGearPlacement(window);
        var origin = canvas.TranslatePoint(new Rect(canvas.Bounds.Size).Center, window)!.Value;
        var pick = origin + new Vector(35, -19);
        window.MouseMove(pick);
        Assert.Equal("Center", canvas.SnapModeText);
        Assert.Equal(new CadPoint(33, 17), canvas.PendingGear!.Value.Center);
        window.MouseDown(pick, MouseButton.Left);
        window.MouseUp(pick, MouseButton.Left);
        Assert.Equal(new CadPoint(33, 17), owner.Commands.Anchor);
        owner.SelectedLayout!.SnapToGrid = false;
        owner.SelectedLayout.PolarTracking = true;
        window.MouseMove(origin + new Vector(133, -110));
        Assert.Equal("Polar", canvas.SnapModeText);
        Assert.Equal(45, canvas.PendingGear!.Value.Degrees, 8);
        window.KeyTextInput("35");
        Press(window, PhysicalKey.Escape);
        Assert.Null(canvas.PendingGear);
        Assert.Empty(owner.CoordinateInputText);
        Assert.Equal("Select", owner.ActiveTool);
        StartGearPlacement(window);
        Press(window, PhysicalKey.Escape);
        Assert.False(owner.Commands.HasPendingInput);
        Assert.Single(owner.ActiveDrawing!.Entities);
    });

    [Fact]
    public Task SpurGearCommandBarAcceptsExactCenterAndEnterKeepsInitialAngle() => InWorkspace((window, owner, _) =>
    {
        var canvas = StartGearPlacement(window);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        input.Focus();
        window.KeyTextInput("37,11");
        Assert.Equal(new CadPoint(37, 11), canvas.PendingGear!.Value.Center);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(new CadPoint(37, 11), owner.Commands.Anchor);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(2, owner.ActiveDrawing!.Entities.Count);
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("DRAFT GEAR 24 8 20 30 37 11 15", input.Text);
        StartGearPlacement(window);
        input.Focus();
        window.KeyTextInput("10,25");
        Press(window, PhysicalKey.Enter);
        window.KeyTextInput("@10,10");
        Assert.Equal(45, canvas.PendingGear!.Value.Degrees, 8);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("DRAFT GEAR 24 8 20 30 10 25 45", input.Text);
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("DRAFT GEAR 24 8 20 30 37 11 15", input.Text);
    });

    [Fact]
    public Task SpurGearOpenAndCancelPreserveTheDrawingAndSelection() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nSELECT ALL");
        var original = Assert.Single(owner.ActiveDrawing!.Entities);
        owner.SelectedRibbonTab = "Insert";
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("SpurGearTool")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<GearGeneratorDialog>());
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        Assert.Equal(2, preview.Drawing!.Entities.Count);
        Assert.Equal(original.Id, preview.Drawing.Entities[0].Id);
        Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsCancel));
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.GetVisualDescendants().OfType<GearGeneratorDialog>());
        Assert.Same(original, Assert.Single(owner.ActiveDrawing.Entities));
        Assert.Equal(original.Id, Assert.Single(owner.Commands.Selection));
    });

    private static HoleFeaturesDialog OpenHoles(Window window)
    {
        ((DatumForge.App.ViewModels.MainViewModel)window.DataContext!).SelectedRibbonTab = "Insert";
        Click(window, window.FindControl<Button>("HoleFeatures")!);
        Dispatcher.UIThread.RunJobs();
        return Assert.Single(window.GetVisualDescendants().OfType<HoleFeaturesDialog>());
    }

    [Fact]
    public Task HoleFeaturesStartWithAThroughHoleAndSnapInAnEmptyDrawing() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        Assert.True(dialog.FindControl<RadioButton>("NewHole")!.IsChecked);
        Assert.False(dialog.FindControl<RadioButton>("Existing")!.IsEnabled);
        Assert.Equal("Ø8 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        var apply = dialog.FindControl<Button>("ApplyDraft")!;
        Assert.True(apply.IsEnabled);
        Assert.Empty(owner.ActiveDrawing!.Entities);
        Click(window, apply);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Hole", owner.ActiveTool);
        var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var origin = canvas.TranslatePoint(new Rect(canvas.Bounds.Size).Center, window)!.Value;
        var pick = origin + new Vector(48, -72);
        window.MouseMove(pick);
        Assert.Equal("Grid", canvas.SnapModeText);
        Assert.Empty(owner.ActiveDrawing.Entities);
        window.MouseDown(pick, MouseButton.Left);
        window.MouseUp(pick, MouseButton.Left);
        Assert.Equal("Select", owner.ActiveTool);
        Assert.Equal(3, owner.ActiveDrawing.Entities.Count);
        Assert.Equal(new CadPoint(50, 75), owner.ActiveDrawing.Entities[0].Points[0]);
        Assert.Equal(4, owner.ActiveDrawing.Entities[0].Radius);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        input.Focus();
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("DRAFT HOLE 8 50 75 Right", input.Text);
    });

    [Fact]
    public Task HoleFeaturesCanToggleSizeNotesAndKeepTheSelectedSide() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        var toggle = dialog.FindControl<CheckBox>("AddSizeNote")!;
        var side = dialog.FindControl<ComboBox>("Side")!;
        var note = dialog.FindControl<TextBlock>("Note")!;
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        Assert.True(toggle.IsChecked);
        side.SelectedItem = "Left";
        Click(window, toggle);
        Assert.False(side.IsEnabled);
        Assert.Empty(note.Text!);
        Assert.Equal(2, preview.Drawing!.Entities.Count);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        Assert.False(toggle.IsChecked);
        Assert.DoesNotContain(preview.Drawing!.Entities, e => e.Kind == EntityKind.Leader);
        Click(window, toggle);
        Assert.True(side.IsEnabled);
        Assert.Equal("Left", side.SelectedItem);
        Assert.Equal("M10 × 1.5 THRU", note.Text);
        Assert.True(preview.Drawing!.Entities[^1].Points[1].X < 0);
        Click(window, toggle);
        Assert.Empty(note.Text!);
        Click(window, dialog.FindControl<Button>("CreateAt")!);
        Dispatcher.UIThread.RunJobs();
        var entities = owner.ActiveDrawing!.Entities;
        Assert.Equal([EntityKind.Circle, EntityKind.Arc, EntityKind.CenterMark], entities.Select(e => e.Kind));
        owner.UndoCommand.Execute(null);
        Assert.Empty(entities);
    });

    [Fact]
    public Task HoleFeaturesCanOmitCenterMarksIndependentlyOfSizeNotes() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        var marks = dialog.FindControl<CheckBox>("AddCenterMarks")!;
        var note = dialog.FindControl<CheckBox>("AddSizeNote")!;
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        Assert.True(marks.IsChecked);
        Click(window, marks);
        Assert.True(note.IsChecked);
        Assert.Equal([EntityKind.Circle, EntityKind.Leader], preview.Drawing!.Entities.Select(e => e.Kind));
        Assert.Equal("Ø8 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        Click(window, note);
        Assert.Equal(EntityKind.Circle, Assert.Single(preview.Drawing!.Entities).Kind);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        Assert.Equal([EntityKind.Circle, EntityKind.Arc], preview.Drawing!.Entities.Select(e => e.Kind));
        Click(window, dialog.FindControl<RadioButton>("Through")!);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("12,8");
        Press(window, PhysicalKey.Enter);
        var opening = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(EntityKind.Circle, opening.Kind);
        Assert.Equal(new CadPoint(12, 8), opening.Points[0]);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task HoleFeaturesOnlyAllowApplyingChangesToExistingOpenings() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("C 0,0 4\nC 30,0 4\nSELECT ALL");
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("Through")!);
        Click(window, dialog.FindControl<CheckBox>("AddCenterMarks")!);
        Click(window, dialog.FindControl<CheckBox>("AddSizeNote")!);
        var apply = dialog.FindControl<Button>("ApplyDraft")!;
        Assert.False(apply.IsEnabled);
        Assert.Contains("center marks", dialog.FindControl<TextBlock>("Feedback")!.Text);
        Click(window, dialog.FindControl<RadioButton>("Counterbore")!);
        Assert.True(apply.IsEnabled);
        Click(window, apply);
        Dispatcher.UIThread.RunJobs();
        var entities = owner.ActiveDrawing!.Entities;
        Assert.Equal(4, entities.Count);
        Assert.All(entities, e => Assert.Equal(EntityKind.Circle, e.Kind));
        Assert.All(entities.Skip(2), e => Assert.Equal(7, e.Radius));
        owner.UndoCommand.Execute(null);
        Assert.Equal(2, entities.Count);
    });

    [Fact]
    public Task HoleFeaturesCanSkipTheSharedNoteOnExistingCircles() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("C 0,0 4\nC 30,0 4\nSELECT ALL");
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("Through")!);
        Assert.Equal("2 × Ø8 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        Click(window, dialog.FindControl<CheckBox>("AddSizeNote")!);
        Assert.Empty(dialog.FindControl<TextBlock>("Note")!.Text!);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        var entities = owner.ActiveDrawing!.Entities;
        Assert.Equal(4, entities.Count);
        Assert.All(entities.Skip(2), e => Assert.Equal(EntityKind.CenterMark, e.Kind));
        owner.UndoCommand.Execute(null);
        Assert.Equal(2, entities.Count);
    });

    [Fact]
    public Task HoleFeaturesShowSpecificFeedbackAndCreateAtEnteredCenter() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("Counterbore")!);
        var diameter = dialog.FindControl<TextBox>("Diameter")!;
        var create = dialog.FindControl<Button>("CreateAt")!;
        diameter.Text = "7";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("8 mm", dialog.FindControl<TextBlock>("Feedback")!.Text);
        Assert.False(create.IsEnabled);
        Assert.False(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
        diameter.Text = "15";
        dialog.FindControl<TextBox>("CenterX")!.Text = "31.5";
        dialog.FindControl<TextBox>("CenterY")!.Text = "-5";
        dialog.FindControl<ComboBox>("Side")!.SelectedItem = "Left";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Ø8 THRU  ⌴ Ø15 ↧6", dialog.FindControl<TextBlock>("Note")!.Text);
        Click(window, create);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(4, owner.ActiveDrawing!.Entities.Count);
        Assert.Equal(new CadPoint(31.5, -5), owner.ActiveDrawing.Entities[0].Points[0]);
        Assert.True(owner.ActiveDrawing.Entities[^1].Points[1].X < 31.5);
    });

    [Fact]
    public Task HoleFeaturesPickExistingCirclesAndCorrectMixedSizesWithoutClosing() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 100,60\nC 15,15 4\nC 85,15 4\nC 50,40 10");
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("Existing")!);
        Click(window, dialog.FindControl<RadioButton>("Countersink")!);
        var apply = dialog.FindControl<Button>("ApplyDraft")!;
        Assert.False(apply.IsEnabled);
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        var list = dialog.FindControl<ListBox>("Circles")!;
        Assert.Equal(3, list.ItemCount);
        var view = preview.Layout!;
        var at = new Rect(preview.Bounds.Size).Center + new Vector((19 + view.Pan.X) * view.Zoom, -(15 + view.Pan.Y) * view.Zoom);
        var point = preview.TranslatePoint(at, window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Assert.Single(list.SelectedItems!.Cast<object>());
        Click(window, (Control)list.ContainerFromIndex(2)!);
        Assert.Contains("different diameters", dialog.FindControl<TextBlock>("Feedback")!.Text);
        Assert.False(apply.IsEnabled);
        Click(window, (Control)list.ContainerFromIndex(2)!);
        Click(window, (Control)list.ContainerFromIndex(1)!);
        Assert.Equal("2 × Ø8 THRU  ⌵ Ø16 × 90°", dialog.FindControl<TextBlock>("Note")!.Text);
        Assert.Equal(4, owner.ActiveDrawing!.Entities.Count);
        Assert.Empty(owner.Commands.Selection);
        Click(window, apply);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(9, owner.ActiveDrawing.Entities.Count);
        Assert.Equal("2 × Ø8 THRU  ⌵ Ø16 × 90°", owner.ActiveDrawing.Entities[^1].Text);
        owner.UndoCommand.Execute(null);
        Assert.Equal(4, owner.ActiveDrawing.Entities.Count);
    });

    [Fact]
    public Task HoleFeaturesCancelKeepsTheOriginalSelectionAndDrawing() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("C 0,0 3\nSELECT ALL");
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<Button>("ClearPicks")!);
        Click(window, dialog.FindControl<RadioButton>("NewHole")!);
        Assert.True(dialog.FindControl<TextBox>("Opening")!.IsEffectivelyVisible);
        Press(window, PhysicalKey.Escape);
        Assert.Equal(Assert.Single(owner.ActiveDrawing!.Entities).Id, Assert.Single(owner.Commands.Selection));
        dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("NewHole")!);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("12,8");
        Press(window, PhysicalKey.Escape);
        Assert.Empty(owner.CoordinateInputText);
        Assert.Equal("Select", owner.ActiveTool);
        Assert.Single(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task HoleFeaturesPreviewAllMetricClearanceFits() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        var sizes = dialog.FindControl<ComboBox>("ScrewSize")!;
        var fit = dialog.FindControl<ComboBox>("ClearanceFit")!;
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        Assert.Equal("Custom", sizes.SelectedItem);
        Assert.False(fit.IsEnabled);
        Assert.Equal(51, MetricClearance.Sizes.Count);
        double previous = 0;
        foreach (var size in MetricClearance.Sizes)
        {
            Assert.True(previous < size.Screw && size.Screw < size.Close && size.Close < size.Normal && size.Normal < size.Loose);
            previous = size.Screw;
            sizes.SelectedItem = size.Name;
            Assert.True(fit.IsEnabled);
            foreach (var choice in Enum.GetValues<HoleFit>())
            {
                fit.SelectedItem = choice;
                var entities = preview.Drawing!.Entities;
                Assert.Equal(size.Diameter(choice) / 2, entities[0].Radius);
                Assert.Equal(FormattableString.Invariant($"Ø{size.Diameter(choice)} THRU"), entities[^1].Text);
                Assert.True(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
            }
        }
        Assert.Empty(owner.ActiveDrawing!.Entities);
    });

    [Fact]
    public Task HoleFeaturesClearanceUpdatesOpeningNoteAndPlacement() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        var sizes = dialog.FindControl<ComboBox>("ScrewSize")!;
        var fit = dialog.FindControl<ComboBox>("ClearanceFit")!;
        var opening = dialog.FindControl<TextBox>("Opening")!;
        var note = dialog.FindControl<TextBlock>("Note")!;
        sizes.SelectedItem = "M6";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(HoleFit.Normal, fit.SelectedItem);
        Assert.Equal(6.6, double.Parse(opening.Text!));
        Assert.Equal("Ø6.6 THRU", note.Text);
        fit.SelectedItem = HoleFit.Close;
        Assert.Equal(6.4, double.Parse(opening.Text!));
        fit.SelectedItem = HoleFit.Loose;
        Assert.Equal("Ø7 THRU", note.Text);
        sizes.SelectedItem = "M8";
        Assert.Equal("Ø10 THRU", note.Text);
        Click(window, dialog.FindControl<RadioButton>("Counterbore")!);
        Assert.Equal("Ø10 THRU  ⌴ Ø14 ↧6", note.Text);
        Click(window, dialog.FindControl<RadioButton>("Countersink")!);
        Assert.Equal("Ø10 THRU  ⌵ Ø16 × 90°", note.Text);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        Assert.False(sizes.IsEffectivelyVisible);
        Assert.Equal("M10 × 1.5 THRU", note.Text);
        Click(window, dialog.FindControl<RadioButton>("Through")!);
        Assert.Equal("Ø10 THRU", note.Text);
        sizes.SelectedItem = "M6";
        fit.SelectedItem = HoleFit.Normal;
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("12,8");
        Press(window, PhysicalKey.Enter);
        var entities = owner.ActiveDrawing!.Entities;
        Assert.Equal(new CadPoint(12, 8), entities[0].Points[0]);
        Assert.Equal(3.3, entities[0].Radius);
        Assert.Equal("Ø6.6 THRU", entities[^1].Text);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task HoleFeaturesConvertClearanceToDrawingUnitsAndKeepManualOverrides() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveDrawing!.Units = DrawingUnits.Inches;
        var dialog = OpenHoles(window);
        var sizes = dialog.FindControl<ComboBox>("ScrewSize")!;
        var opening = dialog.FindControl<TextBox>("Opening")!;
        sizes.SelectedItem = "M2.5";
        Assert.Equal(2.9 / 25.4, double.Parse(opening.Text!), tolerance: 1e-12);
        opening.Text = "0.125";
        Assert.Equal("Custom", sizes.SelectedItem);
        Assert.False(dialog.FindControl<ComboBox>("ClearanceFit")!.IsEnabled);
        Assert.Equal("Ø0.125 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        sizes.SelectedItem = "M12";
        Click(window, dialog.FindControl<Button>("CreateAt")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(13.5 / 25.4 / 2, owner.ActiveDrawing.Entities[0].Radius, tolerance: 1e-12);
    });

    [Fact]
    public Task HoleFeaturesCompareClearanceWithoutResizingExistingCircles() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("C 0,0 3.5\nSELECT ALL");
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("Through")!);
        dialog.FindControl<ComboBox>("ScrewSize")!.SelectedItem = "M6";
        var feedback = dialog.FindControl<TextBlock>("Feedback")!;
        Assert.Contains("suggested clearance for M6", feedback.Text);
        Assert.True(dialog.FindControl<TextBox>("Opening")!.IsReadOnly);
        Assert.Equal("Ø7 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        var fit = dialog.FindControl<ComboBox>("ClearanceFit")!;
        fit.SelectedItem = HoleFit.Loose;
        Assert.DoesNotContain("suggested clearance", feedback.Text);
        fit.SelectedItem = HoleFit.Close;
        Assert.Contains("suggested clearance", feedback.Text);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        var entities = owner.ActiveDrawing!.Entities;
        Assert.Equal(3.5, Assert.Single(entities, e => e.Kind == EntityKind.Circle).Radius);
        Assert.Equal("Ø7 THRU", entities[^1].Text);
    });

    [Fact]
    public Task HoleFeaturesAllMetricPresetsProduceValidPreviews() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        var sizes = dialog.FindControl<ComboBox>("ThreadSize")!;
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        var pitches = dialog.FindControl<ComboBox>("ThreadPitch")!;
        Assert.Equal(MetricThread.Coarse.Count + 1, sizes.ItemCount);
        double previous = 0;
        foreach (var thread in MetricThread.Coarse)
        {
            Assert.True(thread.Diameter > previous);
            previous = thread.Diameter;
            sizes.SelectedItem = thread.Name;
            Assert.Equal(0, pitches.SelectedIndex);
            var options = MetricThread.Fine.Where(t => t.Diameter == thread.Diameter).Prepend(thread).ToArray();
            Assert.Equal(options.Length, pitches.ItemCount);
            double previousPitch = double.PositiveInfinity;
            for (var i = 0; i < options.Length; i++)
            {
                var choice = options[i];
                Assert.True(choice.Pitch < previousPitch);
                previousPitch = choice.Pitch;
                pitches.SelectedIndex = i;
                Assert.Contains(i == 0 ? "Coarse" : "Fine", pitches.SelectedItem!.ToString());
                Assert.True(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled, thread.Name);
                var items = preview.Drawing!.Entities;
                Assert.Equal(choice.Drill / 2, items[0].Radius);
                Assert.Equal(choice.Diameter / 2, items[1].Radius, 8);
                Assert.Equal(FormattableString.Invariant($"{thread.Name} × {choice.Pitch} THRU"), items[^1].Text);
            }
        }
        Assert.Empty(owner.ActiveDrawing!.Entities);
    });

    [Fact]
    public Task HoleFeaturesFinePitchUpdatesDrillPreviewAndPlacement() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        var pitches = dialog.FindControl<ComboBox>("ThreadPitch")!;
        Assert.False(pitches.IsEffectivelyVisible);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        Assert.True(pitches.IsEffectivelyVisible);
        Assert.False(dialog.FindControl<TextBox>("Detail")!.IsEffectivelyVisible);
        var drill = dialog.FindControl<TextBox>("Opening")!;
        var note = dialog.FindControl<TextBlock>("Note")!;
        Assert.Equal("M10 × 1.5 THRU", note.Text);
        pitches.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(8.8, double.Parse(drill.Text!));
        Assert.Equal("M10 × 1.25 THRU", note.Text);
        pitches.SelectedIndex = 2;
        Assert.Equal(9, double.Parse(drill.Text!));
        Assert.Equal("M10 × 1 THRU", note.Text);
        Click(window, dialog.FindControl<RadioButton>("Counterbore")!);
        Assert.False(pitches.IsEffectivelyVisible);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        Assert.Equal("M10 × 1 THRU", note.Text);
        var sizes = dialog.FindControl<ComboBox>("ThreadSize")!;
        sizes.SelectedItem = "M6";
        Assert.Equal("M6 × 1 THRU", note.Text);
        Assert.Equal(5, double.Parse(drill.Text!));
        pitches.SelectedIndex = 1;
        Assert.Equal(5.2, double.Parse(drill.Text!));
        Assert.Equal("M6 × 0.75 THRU", note.Text);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("11,-7");
        Press(window, PhysicalKey.Enter);
        var entities = owner.ActiveDrawing!.Entities;
        Assert.Equal(new CadPoint(11, -7), entities[0].Points[0]);
        Assert.Equal(2.6, entities[0].Radius);
        Assert.Equal("M6 × 0.75 THRU", entities[^1].Text);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task HoleFeaturesFinePitchConvertsDrillAndAllowsCustomOverrides() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveDrawing!.Units = DrawingUnits.Inches;
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        var sizes = dialog.FindControl<ComboBox>("ThreadSize")!;
        var pitches = dialog.FindControl<ComboBox>("ThreadPitch")!;
        var drill = dialog.FindControl<TextBox>("Opening")!;
        sizes.SelectedItem = "M8";
        pitches.SelectedIndex = 1;
        Assert.Equal(7 / 25.4, double.Parse(drill.Text!), tolerance: 1e-12);
        Assert.Equal("M8 × 1 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        sizes.SelectedItem = "Custom";
        Assert.False(pitches.IsEffectivelyVisible);
        var pitch = dialog.FindControl<TextBox>("Detail")!;
        Assert.True(pitch.IsEffectivelyVisible);
        Assert.Equal("1", pitch.Text);
        pitch.Text = "0.9";
        Assert.Equal("M8 × 0.9 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        sizes.SelectedItem = "M8";
        Assert.Equal(6.8 / 25.4, double.Parse(drill.Text!), tolerance: 1e-12);
        pitches.SelectedIndex = 2;
        Assert.Equal(7.2 / 25.4, double.Parse(drill.Text!), tolerance: 1e-12);
        drill.Text = "0.285";
        Assert.Equal("Custom", sizes.SelectedItem);
        Assert.Equal("M8 × 0.75 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
    });

    [Fact]
    public Task HoleFeaturesMetricPresetDrivesPreviewPlacementAndUndo() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        var sizes = dialog.FindControl<ComboBox>("ThreadSize")!;
        Assert.False(sizes.IsEffectivelyVisible);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        sizes.SelectedItem = "M6";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("M6", sizes.SelectedItem);
        Assert.Equal("6", dialog.FindControl<TextBox>("Diameter")!.Text);
        Assert.Equal("1", dialog.FindControl<TextBox>("Detail")!.Text);
        Assert.Equal("5", dialog.FindControl<TextBox>("Opening")!.Text);
        Assert.Equal("M6 × 1 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!.Drawing!;
        Assert.Equal(2.5, preview.Entities[0].Radius);
        Assert.Equal(3, preview.Entities[1].Radius, 8);
        Assert.Empty(owner.ActiveDrawing!.Entities);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("30,10");
        Press(window, PhysicalKey.Enter);
        var created = owner.ActiveDrawing.Entities;
        Assert.Equal(new CadPoint(30, 10), created[0].Points[0]);
        Assert.Equal(2.5, created[0].Radius);
        Assert.Equal("M6 × 1 THRU", created[^1].Text);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task HoleFeaturesSwitchBetweenCoarsePresetsAndCustomDimensions() => InWorkspace((window, owner, _) =>
    {
        var dialog = OpenHoles(window);
        var opening = dialog.FindControl<TextBox>("Opening")!;
        opening.Text = "11";
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        var sizes = dialog.FindControl<ComboBox>("ThreadSize")!;
        var pitch = dialog.FindControl<TextBox>("Detail")!;
        Assert.Equal("M10", sizes.SelectedItem);
        Assert.Equal(8.5, double.Parse(opening.Text!));
        sizes.SelectedItem = "M8";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(6.8, double.Parse(opening.Text!));
        Assert.Equal(1.25, double.Parse(pitch.Text!));
        pitch.Text = "1";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Custom", sizes.SelectedItem);
        opening.Text = "7";
        Click(window, dialog.FindControl<RadioButton>("Through")!);
        Assert.Equal("11", opening.Text);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        Assert.Equal("7", opening.Text);
        Assert.Equal("1", pitch.Text);
        sizes.SelectedItem = "M2.5";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2.05, double.Parse(opening.Text!));
        Assert.Equal("M2.5 × 0.45 THRU", dialog.FindControl<TextBlock>("Note")!.Text);
        opening.Text = "2";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Custom", sizes.SelectedItem);
    });

    [Fact]
    public Task HoleFeaturesConvertOnlyTheDrillForInchDrawings() => InWorkspace((window, owner, _) =>
    {
        owner.ActiveDrawing!.Units = DrawingUnits.Inches;
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        dialog.FindControl<ComboBox>("ThreadSize")!.SelectedItem = "M12";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(10.2 / 25.4, double.Parse(dialog.FindControl<TextBox>("Opening")!.Text!), tolerance: 1e-12);
        Click(window, dialog.FindControl<Button>("CreateAt")!);
        Dispatcher.UIThread.RunJobs();
        var entities = owner.ActiveDrawing.Entities;
        Assert.Equal(5.1 / 25.4, entities[0].Radius, tolerance: 1e-12);
        Assert.Equal(6 / 25.4, entities[1].Radius, 10);
        Assert.Equal("M12 × 1.75 THRU", entities[^1].Text);
    });

    [Fact]
    public Task HoleFeaturesPresetsKeepExistingCirclesAndExplainDrillDifferences() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("C 0,0 2.5\nSELECT ALL");
        var dialog = OpenHoles(window);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        var sizes = dialog.FindControl<ComboBox>("ThreadSize")!;
        var feedback = dialog.FindControl<TextBlock>("Feedback")!;
        sizes.SelectedItem = "M8";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("suggested drill", feedback.Text);
        Assert.True(dialog.FindControl<TextBox>("Opening")!.IsReadOnly);
        sizes.SelectedItem = "M6";
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("suggested drill", feedback.Text);
        var pitches = dialog.FindControl<ComboBox>("ThreadPitch")!;
        pitches.SelectedIndex = 1;
        Assert.Contains("suggested drill", feedback.Text);
        Assert.Equal(2.5, Assert.Single(owner.ActiveDrawing!.Entities).Radius);
        pitches.SelectedIndex = 0;
        Assert.DoesNotContain("suggested drill", feedback.Text);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        var entities = owner.ActiveDrawing!.Entities;
        Assert.Equal(2.5, Assert.Single(entities, e => e.Kind == EntityKind.Circle).Radius);
        Assert.Equal("M6 × 1 THRU", entities[^1].Text);
    });

    [Fact]
    public Task HoleFeaturesSwitchToTappedPilot() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("C 0,0 3\nSELECT ALL");
        owner.SelectedRibbonTab = "Insert";
        Click(window, window.FindControl<Button>("HoleFeatures")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<HoleFeaturesDialog>());
        Assert.True(dialog.FindControl<RadioButton>("Existing")!.IsChecked);
        Click(window, dialog.FindControl<RadioButton>("TappedHole")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.True(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(owner.ActiveDrawing.Entities, e => e.Kind == EntityKind.Leader && e.Text == "M10 × 1.5 THRU");
        owner.Commands.Execute("UNDO");
        Assert.Single(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task MechanicalSymbolsSwitchToSurfaceFinish() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("L 0,0 50,0\nSELECT ALL");
        owner.SelectedRibbonTab = "Annotate";
        Click(window, window.FindControl<Button>("MechanicalSymbols")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<MechanicalSymbolsDialog>());
        var mode = dialog.FindControl<ComboBox>("Mode")!;
        Assert.Equal(2, mode.ItemCount);
        mode.SelectedItem = "Machined surface";
        Dispatcher.UIThread.RunJobs();
        Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.True(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(owner.ActiveDrawing.Entities, e => e.Text == "Ra 3.2");
        owner.Commands.Execute("UNDO");
        Assert.Single(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task SheetDesignerChecksScaleAndCanInspectAndExtendTheTitleBlock() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 500,200");
        owner.SelectedRibbonTab = "Drafting";
        Click(window, window.FindControl<Button>("SheetDesigner")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<SheetDesignerDialog>());
        var apply = dialog.FindControl<Button>("ApplyDraft")!;
        var preview = dialog.FindControl<DrawingViewport>("PreviewCanvas")!;
        TextBox Input(string name) => dialog.FindControl<StackPanel>("Fields")!.GetVisualDescendants()
            .OfType<TextBox>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == name);
        Input("Scale denominator").Text = "1";
        Dispatcher.UIThread.RunJobs();
        Assert.False(apply.IsEnabled);
        Input("Scale denominator").Text = "Auto";
        Input("Title").Text = "Drive plate";
        Dispatcher.UIThread.RunJobs();
        Assert.True(apply.IsEnabled);
        Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Contains(preview.Drawing!.Entities, e => e.Text == "1:2");
        var zoom = preview.Layout!.Zoom;
        Click(window, dialog.FindControl<Button>("FocusPreview")!);
        Assert.True(preview.Layout.Zoom > zoom);
        Click(window, apply);
        Dispatcher.UIThread.RunJobs();
        var drawing = owner.ActiveDrawing;
        Assert.Contains(drawing.Entities, e => e.Text == "Drive plate");
        var count = drawing.Entities.Count;
        Click(window, window.FindControl<Button>("ExtendTitleBlock")!);
        Dispatcher.UIThread.RunJobs();
        dialog = Assert.Single(window.GetVisualDescendants().OfType<SheetDesignerDialog>());
        Assert.Equal("Extend title block", dialog.FindControl<ComboBox>("Mode")!.SelectedItem);
        Input("Field name").Text = "CHECKED";
        Input("Value").Text = "AB";
        Dispatcher.UIThread.RunJobs();
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(drawing.Entities, e => e.Text == "CHECKED" && e.View?.Name == "Title block");
        owner.Commands.Execute("UNDO");
        Assert.Equal(count, drawing.Entities.Count);
        owner.Commands.Execute("UNDO");
        Assert.Single(drawing.Entities);
    });

    [Fact]
    public Task AnnotationEditorAppliesReferenceInOneStep() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("DHO 0,0 40,0 5\nSELECT ALL");
        owner.SelectedRibbonTab = "Annotate";
        Click(window, window.FindControl<Button>("EditAnnotations")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<AnnotationEditDialog>());
        var mode = dialog.FindControl<ComboBox>("Mode")!;
        Assert.Equal(5, mode.ItemCount);
        mode.SelectedItem = "Reference dimension";
        Dispatcher.UIThread.RunJobs();
        Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.True(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Assert.Single(owner.ActiveDrawing.Entities).IsReference);
        owner.Commands.Execute("UNDO");
        Assert.False(Assert.Single(owner.ActiveDrawing.Entities).IsReference);
    });

    [Fact]
    public Task DraftShortcutsOpenTheirOwnOperationsWithoutChangingTheDrawing() => InWorkspace((window, owner, _) =>
    {
        foreach (var (tab, codes) in new[]
        {
            ("Insert", "GEAR GUIDES"),
            ("Annotate", "TOLERANCE DATUM"),
            ("Drafting", "VIEW PROJECT ISO SYNC SECTION AXIAL CUTMARK DETAIL DETAILMARK RELABEL SHEET ROW")
        })
        {
            owner.SelectedRibbonTab = tab;
            window.UpdateLayout();
            foreach (var code in codes.Split(' '))
            {
                var button = Assert.Single(window.FindControl<Border>("RibbonContents")!
                    .GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Tag as string == code);
                Click(window, button);
                Dispatcher.UIThread.RunJobs();
                var dialog = Assert.Single(window.GetVisualDescendants().OfType<DraftForm>());
                Assert.StartsWith($"DRAFT {code} ", dialog.FindControl<SelectableTextBlock>("CommandPreview")!.Text);
                dialog.Close();
                Dispatcher.UIThread.RunJobs();
            }
        }
        Assert.Empty(owner.ActiveDrawing!.Entities);
        Assert.False(owner.Commands.CanUndo);
    });

    [Fact]
    public void DraftCompletionPreservesAllOperationsAcrossDialogs()
    {
        const string operations = "PROJECT GEAR DETAIL DETAILMARK CUTMARK RELABEL SYNC AXIAL VIEW ADDVIEW REMOVEVIEW " +
            "RENAMEVIEW PLACEVIEW SCALEVIEW CALIBRATEVIEW ROTATEVIEW HIDEVIEW SHOWVIEW ALIGN CAPTION UNGROUP ROW " +
            "GUIDES HATCH SECTION HOLE THROUGH COUNTERBORE COUNTERSINK TAP DATUM FINISH LINK UNLINK REFERENCE TOLERANCE SPACE ISO SHEET";
        Assert.Equal(operations.Split(' ').Order(), DraftCatalog.Codes.Order());
        foreach (var code in DraftCatalog.Codes)
            Assert.StartsWith($"DRAFT {code} ", DraftCatalog.Usage(code.ToLowerInvariant()));
    }

    [Fact]
    public Task SectionDialogKeepsCutTypesTogether() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nSELECT ALL");
        owner.SelectedRibbonTab = "Drafting";
        Click(window, window.FindControl<Button>("AxialTool")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<SectionDialog>());
        var mode = dialog.FindControl<ComboBox>("Mode")!;
        Assert.Equal("Axial section", mode.SelectedItem);
        Assert.Equal(3, mode.ItemCount);
        mode.SelectedItem = "Plate section";
        Dispatcher.UIThread.RunJobs();
        Assert.True(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(owner.ActiveDrawing!.Entities, e => e.Kind == EntityKind.Hatch);
        owner.Commands.Execute("UNDO");
        Assert.Single(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task ProjectionPreviewAppliesOneUndoableProjection() => InWorkspace((window, owner, _) =>
    {
        owner.RunScript("RECT 0,0 40,20\nSELECT ALL");
        owner.SelectedRibbonTab = "Drafting";
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("ProjectionTools")!);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.GetVisualDescendants().OfType<ProjectionDialog>());
        Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(3, dialog.FindControl<DrawingViewport>("PreviewCanvas")!.Drawing!.Entities.Count);
        var gap = dialog.FindControl<StackPanel>("Fields")!.GetVisualDescendants().OfType<TextBox>()
            .Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Gap");
        gap.Text = "-1";
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
        gap.Text = "12,5";
        Dispatcher.UIThread.RunJobs();
        Assert.True(dialog.FindControl<Button>("ApplyDraft")!.IsEnabled);
        Click(window, dialog.FindControl<Button>("ApplyDraft")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, owner.ActiveDrawing.Entities.Count);
        Assert.Equal(-12.5, owner.ActiveDrawing.Entities[1].Points[0].Y);
        owner.Commands.Execute("UNDO");
        Assert.Single(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task TrackingPlaneSwitchesToIsometricOrtho() => InWorkspace((window, owner, bar) =>
    {
        owner.Commands.Execute("POLAR ON");
        var panel = OpenSnappingSettings(window, bar);
        var planes = panel.FindControl<ComboBox>("TrackingPlane")!;
        planes.SelectedIndex = 2;
        Assert.Equal(OrthoPlane.Left, owner.SelectedLayout!.TrackingPlane);
        Assert.True(owner.OrthoEnabled);
        Assert.False(owner.PolarEnabled);
        var point = TrackingConstraints.ApplyOrthographic(default, new(10, -5), owner.SelectedLayout.TrackingPlane);
        Assert.Equal(-point.X / Math.Sqrt(3), point.Y, 9);
        planes.SelectedIndex = 1;
        Assert.Equal(OrthoPlane.Top, owner.SelectedLayout.TrackingPlane);
        point = TrackingConstraints.ApplyOrthographic(default, new(10, 5), owner.SelectedLayout.TrackingPlane);
        Assert.Equal(point.X / Math.Sqrt(3), point.Y, 9);
        planes.SelectedIndex = 3;
        Assert.Equal(new CadPoint(0, 10), TrackingConstraints.ApplyOrthographic(default, new(1, 10), owner.SelectedLayout.TrackingPlane));
        planes.SelectedIndex = 0;
        Assert.Equal(OrthoPlane.Standard, owner.SelectedLayout.TrackingPlane);
    });
}
