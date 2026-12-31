using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.Tests;

[Collection("Viewport input")]
public sealed class SettingsWindowTests
{
    private static async Task InSettings(Action<SettingsWindow, MainViewModel, SettingsViewModel> test)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch(() =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.Settings.");
            using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(directory.FullName));
            var main = new MainWindow { DataContext = owner };
            main.Show();
            var window = new SettingsWindow(owner);
            window.ShowDialog(main);
            try { test(window, owner, (SettingsViewModel)window.DataContext!); }
            finally
            {
                window.Close();
                main.Close();
                directory.Delete(true);
            }
        }, CancellationToken.None);
    }

    private static MainWindow Host(SettingsWindow dialog) => Assert.IsType<MainWindow>(TopLevel.GetTopLevel(dialog));

    private static void Click(SettingsWindow dialog, Control control)
    {
        var window = Host(dialog);
        window.UpdateLayout();
        var mouse = control.TranslatePoint(new Rect(control.Bounds.Size).Center, window)!.Value;
        window.MouseMove(mouse);
        window.MouseDown(mouse, MouseButton.Left);
        window.MouseUp(mouse, MouseButton.Left);
        window.UpdateLayout();
    }

    private static void Press(SettingsWindow dialog, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var window = Host(dialog);
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        window.UpdateLayout();
    }

    [Fact]
    public async Task ThemePreviewUpdatesOpenWindowsAndOnlySavePersistsIt()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch<bool>(async () =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.Theme.");
            var store = new UserSettingsStore(directory.FullName);
            var owner = new MainViewModel(new ProjectStore(), store);
            owner.UserSettings.Window.IsMaximized = false;
            var main = new MainWindow { DataContext = owner };
            main.Show();
            try
            {
                owner.NewTemporaryDrawing();
                main.UpdateLayout();
                var layout = owner.SelectedLayout!;
                var canvas = layout.BackgroundColor;
                var layer = owner.ActiveLayer!.Layer.Color;
                var command = main.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "COMMAND");
                var darkText = Assert.IsAssignableFrom<ISolidColorBrush>(command.Foreground).Color;
                var darkBackground = Assert.IsAssignableFrom<ISolidColorBrush>(main.Background).Color;
                Assert.Equal(ThemeVariant.Dark, main.ActualThemeVariant);
                var dialog = new SettingsWindow(owner);
                var result = dialog.ShowDialog<bool>(main);
                var workspace = dialog.FindControl<ListBoxItem>("WorkspacePage")!;
                Click(dialog, workspace);
                Assert.Same(dialog.FindResource(ThemeVariant.Dark, "DfSelectedHover"), workspace.Background);
                var light = dialog.FindControl<RadioButton>("LightTheme")!;
                var dark = dialog.FindControl<RadioButton>("DarkTheme")!;
                Assert.True(dark.IsChecked);
                Click(dialog, light);
                Assert.Equal(ThemeVariant.Light, dialog.ActualThemeVariant);
                Assert.Equal(ThemeVariant.Light, main.ActualThemeVariant);
                Assert.Same(dialog.FindResource(ThemeVariant.Light, "DfSelectedHover"), light.Background);
                Assert.Same(dialog.FindResource(ThemeVariant.Light, "DfSelected"), workspace.Background);
                Assert.Same(dialog.FindResource(ThemeVariant.Light, "DfPanel"), dark.Background);
                Assert.NotEqual(darkText, Assert.IsAssignableFrom<ISolidColorBrush>(command.Foreground).Color);
                var cream = Assert.IsAssignableFrom<ISolidColorBrush>(main.Background).Color;
                Assert.True(cream.R > cream.G && cream.G > cream.B && cream.B > 200);
                Assert.True(((SettingsViewModel)dialog.DataContext!).HasChanges);
                Assert.Equal("Dark", owner.UserSettings.Preferences.Theme);
                Assert.Equal(canvas, layout.BackgroundColor);
                Assert.Equal(layer, owner.ActiveLayer.Layer.Color);
                Assert.False(owner.HasUnsavedWork);
                Click(dialog, dark);
                Assert.False(((SettingsViewModel)dialog.DataContext!).HasChanges);
                Click(dialog, light);
                main.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                Assert.False(await result.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.Equal(ThemeVariant.Dark, main.ActualThemeVariant);
                Assert.Equal(darkText, Assert.IsAssignableFrom<ISolidColorBrush>(command.Foreground).Color);
                Assert.Equal(darkBackground, Assert.IsAssignableFrom<ISolidColorBrush>(main.Background).Color);

                dialog = new SettingsWindow(owner);
                result = dialog.ShowDialog<bool>(main);
                Click(dialog, dialog.FindControl<ListBoxItem>("WorkspacePage")!);
                Click(dialog, dialog.FindControl<RadioButton>("LightTheme")!);
                Click(dialog, dialog.FindControl<Button>("SaveSettings")!);
                Assert.True(await result.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.Equal(ThemeVariant.Light, main.ActualThemeVariant);
                Assert.Equal("Light", store.Load().Preferences.Theme);
                main.Close();

                Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
                var reopened = new MainViewModel(new ProjectStore(), store);
                main = new MainWindow { DataContext = reopened };
                main.Show();
                Assert.Equal(ThemeVariant.Light, main.ActualThemeVariant);
                dialog = new SettingsWindow(reopened);
                result = dialog.ShowDialog<bool>(main);
                Click(dialog, dialog.FindControl<ListBoxItem>("WorkspacePage")!);
                Assert.True(dialog.FindControl<RadioButton>("LightTheme")!.IsChecked);
                Click(dialog, dialog.FindControl<RadioButton>("DarkTheme")!);
                Assert.Equal(ThemeVariant.Dark, main.ActualThemeVariant);
                Click(dialog, main.FindControl<Button>("SettingsButton")!);
                Assert.False(await result.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.Equal(ThemeVariant.Light, main.ActualThemeVariant);
                return true;
            }
            finally
            {
                main.Close();
                directory.Delete(true);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public Task ShortcutTableKeepsActionsAlignedAndHighlightsFocusedRows() => InSettings((window, _, settings) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Application.Current!.RequestedThemeVariant = theme;
            Host(window).SetRenderScaling(theme == ThemeVariant.Light ? 1.25 : 1.5);
            window.UpdateLayout();
            var header = window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("panel-header"));
            var row = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("table-row"));
            var columns = Assert.IsType<Grid>(row.Child);
            var titles = Assert.IsType<Grid>(header.Child);
            Assert.Equal(titles.ColumnDefinitions.Select(c => c.ActualWidth), columns.ColumnDefinitions.Select(c => c.ActualWidth));
            Assert.Same(window.FindResource(theme, "DfDivider"), row.BorderBrush);
            var assign = columns.Children.OfType<Button>().Single(b => b.Classes.Contains("assignment"));
            assign.Focus(NavigationMethod.Tab);
            Assert.Equal(ToolTip.GetTip(assign), AutomationProperties.GetHelpText(assign));
            Assert.False(ToolTip.GetIsOpen(assign));
            Assert.Same(window.FindResource(theme, "DfHover"), row.Background);
            Assert.InRange(assign.Bounds.Right, 0, columns.Bounds.Width);
        }
        settings.SearchText = "does-not-match-a-command";
        window.UpdateLayout();
        Assert.False(settings.HasMatches);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("table-row") && b.IsEffectivelyVisible);
    });

    [Fact]
    public Task FormFieldsFollowTheThemeThroughFocusSelectionAndDisable() => InSettings((window, _, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        window.UpdateLayout();
        var search = window.FindControl<TextBox>("SearchBox")!;
        var category = window.GetVisualDescendants().OfType<ComboBox>().Single();
        var outline = search.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_BorderElement");
        var picker = category.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Background");
        Assert.Equal(36, search.Bounds.Height);
        Assert.Equal(search.Bounds.Height, category.Bounds.Height);
        Assert.Equal(search.Padding, category.Padding);
        Assert.Equal(new CornerRadius(5), category.CornerRadius);
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            search.Focus(NavigationMethod.Tab);
            window.UpdateLayout();
            Assert.Same(window.FindResource(theme, "DfFocus"), outline.BorderBrush);
            Assert.Same(window.FindResource(theme, "DfPrimary"), search.SelectionBrush);
            Assert.Equal(new Thickness(2), outline.BorderThickness);
            category.Focus(NavigationMethod.Tab);
            Assert.Same(window.FindResource(theme, "DfFocus"), picker.BorderBrush);
            Assert.Same(window.FindResource(theme, "DfStrongBorder"), outline.BorderBrush);
            var point = search.TranslatePoint(new Rect(search.Bounds.Size).Center, Host(window))!.Value;
            Host(window).MouseMove(point);
            Assert.Same(window.FindResource(theme, "DfHover"), outline.Background);
            search.IsEnabled = false;
            Assert.Same(window.FindResource(theme, "DfPanel"), outline.Background);
            search.IsEnabled = true;
            category.IsDropDownOpen = true;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var popup = Host(window).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PopupBorder");
            Assert.Same(window.FindResource(theme, "DfHeader"), popup.Background);
            Assert.Equal(new CornerRadius(7), popup.CornerRadius);
            category.IsDropDownOpen = false;
        }
    });

    [Fact]
    public Task SettingsShortcutCaptureHandlesCancelConflictsAndReset() => InSettings((window, owner, settings) =>
    {
        Button Action(string name) => window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);
        var undo = settings.Shortcuts.Single(item => item.Id == KeyBindingDefaults.Undo);
        var save = window.FindControl<Button>("SaveSettings")!;
        Click(window, Action("Undo"));
        Assert.True(undo.IsCapturing);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfFocus"), Action("Undo").BorderBrush);
        Press(window, PhysicalKey.Escape);
        Assert.True(window.IsVisible);
        Assert.False(undo.IsCapturing);
        Assert.False(settings.HasChanges);
        Click(window, Action("Undo"));
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Assert.True(settings.HasValidationMessage);
        Assert.Equal(2, settings.Shortcuts.Count(item => item.HasError));
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfErrorBorder"), Action("Undo").BorderBrush);
        Assert.False(save.IsEffectivelyEnabled);
        Click(window, Action("Reset Undo"));
        Assert.False(settings.HasValidationMessage);
        Assert.True(save.IsEffectivelyEnabled);
        Click(window, Action("Undo"));
        Press(window, PhysicalKey.Delete);
        Assert.True(undo.IsUnassigned);
        Assert.True(settings.HasChanges);
        Assert.Equal("Ctrl+Z", owner.UserSettings.KeyBindings[KeyBindingDefaults.Undo]);
        Click(window, Action("Reset all shortcuts"));
        Assert.False(settings.HasChanges);
    });

    [Fact]
    public Task InitializingAnotherDialogPreservesWorkspaceChoicesAndMcpClose() => InSettings((current, owner, _) =>
    {
        // Reproduce the overlap before either dialog has its own visual root.
        var first = new SettingsWindow(owner);
        var draft = (SettingsViewModel)first.DataContext!;
        try
        {
            Assert.False(draft.HasChanges);
            Assert.True(first.FindControl<RadioButton>("EndSecond")!.IsChecked);
            var other = new SettingsWindow(owner);
            try
            {
                Assert.Equal(owner.IsArcEndSecond, draft.IsArcEndSecond);
                Assert.False(draft.HasChanges);
                foreach (var dialog in new[] { first, other })
                {
                    Assert.True(dialog.FindControl<RadioButton>("EndSecond")!.IsChecked);
                    Assert.False(dialog.FindControl<RadioButton>("MidSecond")!.IsChecked);
                    Assert.True(dialog.FindControl<RadioButton>("DarkTheme")!.IsChecked);
                    Assert.False(dialog.FindControl<RadioButton>("LightTheme")!.IsChecked);
                }
            }
            finally { other.Close(); }

            var main = Host(current);
            current.Close();
            first.ShowDialog(main);
            Click(first, first.FindControl<ListBoxItem>("McpPage")!);
            Assert.False(draft.HasChanges);
            Assert.True(first.FindControl<Button>("CloseMcpSettings")!.IsEffectivelyVisible);
            Assert.False(first.FindControl<Button>("SaveSettings")!.IsVisible);
        }
        finally { first.Close(); }
    });

    [Fact]
    public Task McpPagePreservesSaveAndCancelForPendingWorkspaceChanges() => InSettings((window, _, settings) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Click(window, window.FindControl<ListBoxItem>("McpPage")!);
        var close = window.FindControl<Button>("CloseMcpSettings")!;
        var save = window.FindControl<Button>("SaveSettings")!;
        var configuration = window.FindControl<TextBox>("McpConfiguration")!;
        Assert.True(configuration.IsEffectivelyVisible);
        Assert.True(configuration.IsReadOnly);
        configuration.Focus(NavigationMethod.Tab);
        configuration.SelectAll();
        Assert.NotEmpty(configuration.SelectedText);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfPanel"), configuration.Background);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfFocus"), configuration.BorderBrush);
        Assert.True(close.IsEffectivelyVisible);
        Assert.False(save.IsVisible);
        settings.RecentItemLimit++;
        Assert.False(close.IsVisible);
        Assert.True(save.IsEffectivelyVisible);
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content as string == "Cancel");
        settings.RecentItemLimit--;
        Assert.False(settings.HasChanges);
        Assert.True(close.IsEffectivelyVisible);
        Assert.False(save.IsVisible);
    });

    [Fact]
    public Task LicensesFilterOpenCopyAndReturnWithoutEditingPreferences() => InSettings((window, _, settings) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Click(window, window.FindControl<ListBoxItem>("LicensesPage")!);
        var browser = window.FindControl<LicenseBrowser>("Licenses")!;
        var search = browser.FindControl<TextBox>("LicenseSearch")!;
        var close = window.FindControl<Button>("CloseMcpSettings")!;
        var list = browser.FindControl<ItemsControl>("ResourcesList")!;
        Assert.True(browser.IsEffectivelyVisible);
        Assert.True(close.IsEffectivelyVisible);
        Assert.Equal(LicenseEntry.All.Count, list.ItemCount);
        Press(window, PhysicalKey.F, RawInputModifiers.Control);
        Assert.True(search.IsFocused);
        Host(window).KeyTextInput("oFl");
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var fonts = list.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.Equal(2, fonts.Length);
        Assert.Contains(fonts, item => item.DataContext is LicenseEntry { Name: "Inter" });
        var button = Assert.Single(fonts, item => item.DataContext is LicenseEntry { Name: "JetBrains Mono" });
        Assert.Contains("JetBrains Mono", AutomationProperties.GetName(button));
        Click(window, button);
        var text = browser.FindControl<TextBox>("DocumentText")!;
        Assert.True(text.IsEffectivelyVisible);
        Assert.True(text.IsReadOnly);
        Assert.Contains("SIL OPEN FONT LICENSE", text.Text);
        Assert.Contains("The JetBrains Mono Project Authors", text.Text);
        Assert.False(browser.FindControl<Button>("SwitchDocument")!.IsVisible);
        var copy = browser.FindControl<Button>("CopyText")!;
        Click(window, copy);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Copied", copy.Content);
        Click(window, browser.FindControl<Button>("BackToList")!);
        Assert.True(button.IsFocused);
        Assert.Equal("oFl", search.Text);
        Assert.False(settings.HasChanges);
        search.Text = "no such license";
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(browser.FindControl<TextBlock>("NoMatches")!.IsEffectivelyVisible);
        Click(window, browser.FindControl<Button>("ClearFilter")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(LicenseEntry.All.Count, list.ItemCount);
        Assert.True(search.IsFocused);
        settings.RecentItemLimit++;
        Assert.False(close.IsVisible);
        Assert.True(window.FindControl<Button>("SaveSettings")!.IsEffectivelyVisible);
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content as string == "Cancel");
    });

    [Theory]
    [InlineData(true, 1.25)]
    [InlineData(false, 1.5)]
    public Task LicensesShowScrollableNoticesAtMinimumSize(bool light, double scale) => InSettings((window, _, settings) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Application.Current!.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        Host(window).SetRenderScaling(scale);
        Click(window, window.FindControl<ListBoxItem>("LicensesPage")!);
        var browser = window.FindControl<LicenseBrowser>("Licenses")!;
        var search = browser.FindControl<TextBox>("LicenseSearch")!;
        var scroll = browser.FindControl<ScrollViewer>("ResultsScroll")!;
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        Assert.True(scroll.Extent.Width <= scroll.Viewport.Width);
        scroll.ScrollToEnd();
        window.UpdateLayout();
        var list = browser.FindControl<ItemsControl>("ResourcesList")!;
        var last = list.GetVisualDescendants().OfType<Button>().Last();
        Assert.True(last.TranslatePoint(new Rect(last.Bounds.Size).BottomRight, scroll)!.Value.Y <= scroll.Bounds.Height + 1);
        search.Text = "SkiaSharp";
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Click(window, Assert.Single(list.GetVisualDescendants().OfType<Button>()));
        var toggle = browser.FindControl<Button>("SwitchDocument")!;
        var text = browser.FindControl<TextBox>("DocumentText")!;
        Assert.True(toggle.IsEffectivelyVisible);
        Assert.Contains("Xamarin", text.Text);
        Click(window, toggle);
        Assert.Contains("THIRD-PARTY SOFTWARE NOTICES", text.Text);
        Assert.Contains("HarfBuzz", text.Text);
        Assert.True(text.Bounds.Height > 100);
        var reader = text.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(reader.Extent.Height > reader.Viewport.Height);
        reader.ScrollToEnd();
        window.UpdateLayout();
        Assert.True(reader.Offset.Y > 0);
        Click(window, toggle);
        Assert.Equal(0, reader.Offset.Y);
        Assert.Contains("Xamarin", text.Text);
        Press(window, PhysicalKey.F, RawInputModifiers.Control);
        Assert.True(search.IsFocused);
        Assert.Equal("SkiaSharp", search.SelectedText);
        Assert.False(settings.HasChanges);
        Assert.Empty(settings.SearchText);
    });

    [Fact]
    public Task SettingsNavigationStopsCaptureAndKeepsWorkspaceEditsLocalUntilSave() => InSettings((window, owner, settings) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        var assignment = window.GetVisualDescendants().OfType<Button>().First(button => button.Classes.Contains("assignment"));
        Click(window, assignment);
        Click(window, window.FindControl<ListBoxItem>("WorkspacePage")!);
        Assert.DoesNotContain(settings.Shortcuts, item => item.IsCapturing);
        var midSecond = window.FindControl<RadioButton>("MidSecond")!;
        var endSecond = window.FindControl<RadioButton>("EndSecond")!;
        foreach (var choice in new[] { endSecond, midSecond })
        {
            var arrows = choice.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                .Where(path => path.Classes.Contains("compact-icon")).ToArray();
            Assert.Equal(2, arrows.Length);
            Assert.All(arrows, arrow => Assert.Same(window.FindResource("DfArrowRight"), arrow.Data));
        }
        Click(window, midSecond);
        Assert.False(settings.IsArcEndSecond);
        Click(window, endSecond);
        Assert.True(settings.IsArcEndSecond);
        Click(window, midSecond);
        Assert.False(settings.IsArcEndSecond);
        Assert.True(owner.IsArcEndSecond);
        var slider = window.GetVisualDescendants().OfType<Slider>().Single();
        slider.Value = 18;
        Assert.Equal(18, settings.RecentItemLimit);
        Assert.Equal(10, owner.UserSettings.Preferences.RecentItemLimit);
        Press(window, PhysicalKey.F, RawInputModifiers.Control);
        Host(window).KeyTextInput("undo");
        Assert.Equal("Undo", Assert.Single(settings.Shortcuts, item => item.MatchesFilter).Name);
        Host(window).KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(window.IsVisible);
        Assert.True(owner.IsArcEndSecond);
        Assert.Equal(10, owner.UserSettings.Preferences.RecentItemLimit);
    });
}
