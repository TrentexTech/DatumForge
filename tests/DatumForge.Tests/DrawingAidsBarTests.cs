using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DatumForge.App;
using DatumForge.App.Controls;
using DatumForge.App.ViewModels;
using DatumForge.Core.Editing;
using DatumForge.Core.Models;
using DatumForge.Infrastructure.Persistence;
using IconPath = Avalonia.Controls.Shapes.Path;

namespace DatumForge.Tests;

[Collection("Viewport input")]
public sealed partial class DrawingAidsBarTests
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<DatumForge.App.App>()
        .UseSkia().WithDatumForgeFonts()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, OverlayPopups = true });

    private static void Click(Window window, Control control)
    {
        window.UpdateLayout();
        var mouse = control.TranslatePoint(new Rect(control.Bounds.Size).Center, window)!.Value;
        window.MouseMove(mouse);
        window.MouseDown(mouse, MouseButton.Left);
        window.MouseUp(mouse, MouseButton.Left);
        window.UpdateLayout();
    }

    private static SnappingAidsPanel OpenSnappingSettings(Window window, DrawingAidsBar bar)
    {
        Click(window, bar.FindControl<Button>("SnappingSettings")!);
        Dispatcher.UIThread.RunJobs();
        return window.GetVisualDescendants().OfType<SnappingAidsPanel>().Single();
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
    }

    private static async Task InWorkspace(Action<Window, MainViewModel, DrawingAidsBar> test, Action<UserSettings>? seed = null)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch(() =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.Aids.");
            var settings = new UserSettingsStore(directory.FullName);
            if (seed is not null)
            {
                var initial = new UserSettings();
                seed(initial);
                settings.Save(initial);
            }
            var owner = new MainViewModel(new ProjectStore(), settings);
            var loose = ProjectTabViewModel.CreateLooseDrawings();
            owner.ProjectTabs.Add(loose);
            owner.SelectedProjectTab = loose;
            var drawing = new DrawingDocument { Layers = [new DrawingLayer()] };
            var tab = new DrawingTabViewModel(drawing, "drawing.dfdraw", false);
            owner.DrawingTabs.Add(tab);
            owner.Layouts.Add(new LayoutDefinition { ActiveDrawingId = drawing.Id, Name = "Model" });
            owner.SelectedDrawingTab = tab;
            owner.UserSettings.Window.IsMaximized = false;
            var window = new DatumForge.App.Views.MainWindow { DataContext = owner };
            window.Show();
            try
            {
                var bar = window.GetVisualDescendants().OfType<DrawingAidsBar>().Single();
                test(window, owner, bar);
            }
            finally
            {
                // Finish any test-only prompts and pending renders while the session's fonts are still registered.
                window.ActiveDialog?.Close();
                window.Close();
                while (window.ActiveDialog is DatumForge.App.Views.UnsavedChangesDialog prompt)
                    prompt.Close(DatumForge.App.Views.UnsavedChangesChoice.Discard);
                Dispatcher.UIThread.RunJobs();
                directory.Delete(true);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public Task WorkspaceUsesInterAndDrawingUsesOsifont() => InWorkspace((window, owner, _) =>
    {
        var bundled = new FontFamily("fonts:Inter#Inter");
        Assert.Equal(bundled.Key!.Source, FontManager.Current.DefaultFontFamily.Key?.Source);
        Assert.Equal(bundled.Key.Source, window.FontFamily.Key?.Source);
        Assert.Equal(bundled.Name, window.FontFamily.Name);

        Assert.StartsWith("Inter", new Typeface(window.FontFamily).GlyphTypeface.FamilyName);
        var face = new Typeface("fonts:Drawing#osifont");
        Assert.Equal("osifont", face.GlyphTypeface.FamilyName);
        Assert.Equal("osifont", new DrawingTextMetrics().Face.GlyphTypeface.FamilyName);
        const string sample = "4 × Ø10 mm Wi ";
        var reference = new FormattedText(sample, System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, face, 100, Brushes.Black);
        var width = reference.WidthIncludingTrailingWhitespace / 100;
        Assert.Equal(width, new DrawingTextMetrics().MeasureInEms(sample));
        Assert.Equal(width, owner.Commands.MeasureTextInEms!(sample));
        Assert.Equal(reference.Height / 100, owner.Commands.LineHeightInEms);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task UnavailableDrawingFontFallsBackToInter(bool corrupt) => InWorkspace((_, _, _) =>
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.ttf");
        try
        {
            if (corrupt) File.WriteAllText(path, "Invalid font");
            FontManager.Current.RemoveFontCollection(new Uri("fonts:Drawing"));
            AppFonts.RegisterLettering(FontManager.Current, path);
            Assert.Equal("JetBrains Mono", AppFonts.Resolve("osifont", "JetBrains Mono").Name);
            var metrics = new DrawingTextMetrics();
            Assert.StartsWith("Inter", metrics.Face.GlyphTypeface.FamilyName);
            Assert.True(metrics.MeasureInEms("Ø10") > 0);
        }
        finally
        {
            if (corrupt) File.Delete(path);
        }
    });

    [Fact]
    public Task DrawingFontTracksActiveTabWhenCreatingAndMeasuringText() => InWorkspace((window, owner, _) =>
    {
        var first = owner.SelectedDrawingTab!;
        var width = owner.Commands.MeasureTextInEms!("WWW");
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>()
            .First(v => v.Drawing == owner.ActiveDrawing);
        Assert.Equal("JetBrains Mono", viewport.Lettering.Face.GlyphTypeface.FamilyName);
        Assert.Equal(owner.Commands.MeasureTextInEms("iii"), owner.Commands.MeasureTextInEms("WWW"));
        Assert.NotEqual(width, owner.Commands.MeasureTextInEms("WWW"));
        owner.RunScript("TEXT 0,0 WWW");
        var placement = Assert.Single(owner.ActiveDrawing!.Entities).TextPlacement!;
        Assert.Equal(viewport.Lettering.MeasureInEms("WWW"), placement.WidthInEms);
        Assert.Equal(owner.Commands.LineHeightInEms, placement.HeightInEms);
        owner.SelectedDrawingTab = first;
        Assert.Equal(width, owner.Commands.MeasureTextInEms("WWW"));
    }, settings => settings.Preferences.Typography = new() { Drawing = new("JetBrains Mono") });

    [Fact]
    public Task FailedSystemFontLookupCannotBecomeAnAvailableFont() => InWorkspace((window, _, _) =>
    {
        const string missing = "DatumForge Unavailable Mono";
        var fonts = FontManager.Current.SystemFonts;
        // Avalonia can publish a family name even when it caches a failed lookup.
        Assert.False(fonts.TryGetGlyphTypeface(missing, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, out _));
        Assert.DoesNotContain(missing, AppFonts.Families);
        AppFonts.Apply(new() { InterfaceFont = missing, CommandFont = missing });
        window.UpdateLayout();
        Assert.Equal("Inter", window.FontFamily.Name);
        Assert.Equal("JetBrains Mono", window.FindControl<TextBox>("CoordinateInput")!.FontFamily.Name);
        var metrics = new DrawingTextMetrics(missing);
        Assert.Equal("osifont", metrics.Face.GlyphTypeface.FamilyName);
        Assert.True(metrics.MeasureInEms("Ø10") > 0);
    });

    [Fact]
    public Task ConfiguredFontsApplyAtStartupAndUpdateOpenControls() => InWorkspace((window, _, _) =>
    {
        Click(window, window.FindControl<ToggleButton>("ScriptToggle")!);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        var editor = window.FindControl<ScriptPanel>("Scripts")!.FindControl<TextBox>("Editor")!;
        void Check(string ui, int body, string command, int size)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(ui, window.FontFamily.Name);
            Assert.Equal(body, window.FontSize);
            foreach (var field in new[] { input, editor })
            {
                Assert.Equal(command, field.FontFamily.Name);
                Assert.Equal(size, field.FontSize);
            }
        }
        Check("JetBrains Mono", 14, "Inter", 18);
        AppFonts.Apply(new() { InterfaceFont = "Missing Typeface", CommandFont = "Missing Typeface" });
        Check("Inter", 13, "JetBrains Mono", 13);
        var fonts = FontManager.Current.SystemFonts;
        var candidates = fonts.ToArray();
        var offered = AppFonts.Families.ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? installed = null;
        foreach (var font in candidates)
        {
            if (!FontFamilyName.IsValid(font.Name) || font.Name is "Inter" or "JetBrains Mono" or "osifont") continue;
            var usable = fonts.TryGetGlyphTypeface(font.Name, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal,
                out var face) && face.GlyphCount > 0;
            Assert.True(usable == offered.Contains(font.Name), font.Name);
            if (usable) installed ??= font.Name;
        }
        if (installed is null) return;
        AppFonts.Apply(new() { CommandFont = installed, CommandSize = 17 });
        Check("Inter", 13, installed, 17);
    }, settings => settings.Preferences.Typography = new()
    {
        InterfaceFont = "JetBrains Mono",
        InterfaceSize = 14,
        CommandFont = "Inter",
        CommandSize = 18
    });

    [Fact]
    public Task CommandLineAndScriptsUseBundledJetBrainsMono() => InWorkspace((window, _, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Dispatcher.UIThread.RunJobs();
        Click(window, window.FindControl<ToggleButton>("ScriptToggle")!);
        var command = window.FindControl<TextBox>("CoordinateInput")!;
        var script = window.FindControl<ScriptPanel>("Scripts")!.FindControl<TextBox>("Editor")!;
        foreach (var editor in new[] { command, script })
        {
            Assert.True(editor.IsEffectivelyVisible);
            Assert.Equal(new Uri("avares://DatumForge.App/Assets/Fonts"), editor.FontFamily.Key?.Source);
            var face = new Typeface(editor.FontFamily, editor.FontStyle, editor.FontWeight);
            Assert.Equal("JetBrains Mono", face.GlyphTypeface.FamilyName);
            Assert.Equal(FontWeight.Normal, face.GlyphTypeface.Weight);
            double Width(string text) => new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, face, editor.FontSize, Brushes.Black).WidthIncludingTrailingWhitespace;
            Assert.Equal(Width("iiii"), Width("WWWW"));
            Assert.Equal(Width("0000"), Width("1,-."));
        }
        Assert.Equal("Inter", window.FontFamily.Name);
    });

    [Fact]
    public Task CommandFieldKeepsInvalidInputAndFocusVisibleInBothThemes() => InWorkspace((window, _, _) =>
    {
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        var message = window.FindControl<TextBlock>("CommandError")!;
        var outline = input.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_BorderElement");
        Assert.Equal(30, input.MinHeight);
        Assert.Equal(13, input.FontSize);
        Assert.Equal(new CornerRadius(5), input.CornerRadius);
        Assert.True(input.AcceptsReturn);
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            input.Focus();
            input.Text = "not-a-command";
            Press(window, PhysicalKey.Enter);
            window.UpdateLayout();
            Assert.Equal("not-a-command", input.Text);
            Assert.True(message.IsEffectivelyVisible);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(message));
            Assert.Same(window.FindResource(theme, "DfError"), message.Foreground);
            Assert.False(string.IsNullOrEmpty(message.Text));
            Assert.Equal(message.Text, AutomationProperties.GetHelpText(input));
            Assert.Same(window.FindResource(theme, "DfErrorSurface"), outline.Background);
            Assert.Same(window.FindResource(theme, "DfFocus"), outline.BorderBrush);
            Assert.Equal(new Thickness(2), outline.BorderThickness);
            window.FindControl<ToggleButton>("ScriptToggle")!.Focus();
            Assert.Same(window.FindResource(theme, "DfErrorBorder"), outline.BorderBrush);
            input.Text = "";
            Assert.False(message.IsVisible);
            Assert.DoesNotContain("invalid", input.Classes);
            Assert.Same(window.FindResource(theme, "DfInput"), outline.Background);
            Assert.Same(window.FindResource(theme, "DfStrongBorder"), outline.BorderBrush);
        }
    });

    private static MenuFlyoutPresenter OpenEditorMenu(Window window, TextBox input)
    {
        var point = input.TranslatePoint(new Point(18, 12), window)!.Value;
        window.MouseDown(point, MouseButton.Right);
        window.MouseUp(point, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return Assert.Single(window.GetVisualDescendants().OfType<MenuFlyoutPresenter>());
    }

    [Fact]
    public Task EditorContextMenuFollowsThemeAndPreservesClipboardCommands() => InWorkspace((window, _, _) =>
    {
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        input.Text = "LINE 0,0";
        Click(window, input);
        var menu = OpenEditorMenu(window, input);
        var items = menu.GetVisualDescendants().OfType<MenuItem>().ToArray();
        var copy = items.Single(i => i.InputGesture?.Key == Key.C);
        Assert.False(copy.IsEffectivelyEnabled);
        var surface = menu.GetVisualDescendants().OfType<Border>().First();
        var hint = copy.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_InputGestureText");
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            window.UpdateLayout();
            Assert.Same(window.FindResource(theme, "DfHeader"), surface.Background);
            Assert.Same(window.FindResource(theme, "DfBorder"), surface.BorderBrush);
            Assert.Equal(new CornerRadius(7), surface.CornerRadius);
            Assert.Equal(new Thickness(12), surface.Padding);
            Assert.Same(window.FindResource(theme, "DfMuted"), hint.Foreground);
            Assert.Equal(12, hint.FontSize);
            Assert.All(items, item =>
            {
                Assert.Equal(13, item.FontSize);
                Assert.True(item.Bounds.Height >= 30);
            });
        }
        Press(window, PhysicalKey.Escape);
        Assert.False(input.ContextFlyout!.IsOpen);
        Assert.Equal("LINE 0,0", input.Text);
        input.SelectAll();
        var cut = OpenEditorMenu(window, input).GetVisualDescendants().OfType<MenuItem>().Single(i => i.InputGesture?.Key == Key.X);
        Assert.True(cut.IsEffectivelyEnabled);
        Assert.True(cut.IsFocused);
        Press(window, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();
        Assert.True(string.IsNullOrEmpty(input.Text));
        var paste = OpenEditorMenu(window, input).GetVisualDescendants().OfType<MenuItem>().Single(i => i.InputGesture?.Key == Key.V);
        Click(window, paste);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("LINE 0,0", input.Text);
    });

    private static void AssertMenuMarks(IEnumerable<MenuItem> items, bool adaptive = false)
    {
        foreach (var item in items)
        {
            var marks = item.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Name == "StateMark" && b.IsEffectivelyVisible);
            if (!adaptive)
            {
                var label = item.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>()
                    .Single(p => p.Name == "PART_HeaderPresenter");
                Assert.Equal(13, label.TranslatePoint(default, item)!.Value.X);
            }
            if (!item.IsChecked)
            {
                Assert.Empty(marks);
                continue;
            }
            var mark = Assert.Single(marks);
            Assert.False(mark.IsHitTestVisible);
            Assert.Same(item.FindResource(item.ActualThemeVariant, "DfAccent"), mark.Background);
            Assert.Equal(3, mark.Bounds.Width);
            var length = adaptive ? Math.Clamp(item.Bounds.Height * 0.35, 16, 40) : 16;
            Assert.InRange(Math.Abs(mark.Bounds.Height - length), 0, 1);
            Assert.Equal(4, mark.TranslatePoint(default, item)!.Value.X);
            var center = mark.TranslatePoint(new Rect(mark.Bounds.Size).Center, item)!.Value;
            Assert.InRange(Math.Abs(center.Y - item.Bounds.Height / 2), 0, 1);
        }
    }

    [Fact]
    public Task ZoomMenuKeepsCurrentPresetSeparateFromKeyboardFocusAndPendingInput() => InWorkspace((window, owner, bar) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.Commands.Execute("LINE");
        Click(window, window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible));
        var anchor = owner.Commands.Anchor;
        Assert.NotNull(anchor);
        var button = bar.FindControl<Button>("ZoomMenu")!;
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        MenuItem Row(string action) => menu.Items.OfType<MenuItem>().Single(i => i.Tag as string == action);
        static Border Face(MenuItem item) => item.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_LayoutRoot");
        Click(window, button);
        Dispatcher.UIThread.RunJobs();
        Press(window, PhysicalKey.ArrowDown);
        var zoom = Row("ZoomWindow");
        var preset = Row("100");
        Assert.True(zoom.IsFocused);
        Assert.Equal(Key.Z, zoom.InputGesture?.Key);
        Assert.True(preset.IsChecked);
        var separator = menu.Items.OfType<Separator>().First();
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            window.UpdateLayout();
            Assert.Same(window.FindResource(theme, "DfFocus"), Face(zoom).BorderBrush);
            AssertMenuMarks(menu.Items.OfType<MenuItem>());
            Assert.Same(window.FindResource(theme, "DfSelected"), Face(preset).Background);
            Assert.Same(window.FindResource(theme, "DfDivider"), separator.Background);
            Assert.Same(window.FindResource(theme, "DfSecondary"),
                zoom.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_InputGestureText").Foreground);
        }
        var point = preset.TranslatePoint(new Point(30, 12), window)!.Value;
        window.MouseMove(point);
        Assert.Same(window.FindResource(ThemeVariant.Light, "DfSelectedHover"), Face(preset).Background);
        Press(window, PhysicalKey.Escape);
        Assert.False(menu.IsOpen);
        Assert.Equal(anchor, owner.Commands.Anchor);

        owner.SelectedLayout!.Zoom = 1.001;
        window.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Z), Command = owner.ToggleGridCommand });
        Click(window, button);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(zoom.InputGesture);
        Assert.DoesNotContain(menu.Items.OfType<MenuItem>(), item => item.IsChecked);
        AssertMenuMarks(menu.Items.OfType<MenuItem>());
        Press(window, PhysicalKey.Escape);
        Assert.Equal(anchor, owner.Commands.Anchor);
    });

    [Fact]
    public Task WorkspaceButtonsFollowThemeAndRestoreStateAfterPress() => InWorkspace((window, owner, bar) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.SelectedRibbonTab = "View";
        if (!owner.GridVisible) owner.ToggleGridCommand.Execute(null);
        window.UpdateLayout();
        var layer = window.GetVisualDescendants().OfType<LayersPanel>().Single(p => p.IsEffectivelyVisible).FindControl<Button>("AddLayer")!;
        var enter = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Enter");
        var toggle = bar.FindControl<ToggleButton>("GridToggle")!;
        var options = bar.FindControl<Button>("GridSettings")!;
        Assert.Equal(30, enter.MinHeight);
        Assert.Equal(12, enter.Padding.Left);
        Assert.Equal(13, enter.FontSize);
        Assert.Equal(new CornerRadius(5), enter.CornerRadius);
        Assert.Equal(0, options.BorderThickness.Left);
        Assert.Equal(1, toggle.BorderThickness.Right);

        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            void Check(Button button, string key)
            {
                Assert.Same(window.FindResource(theme, key), button.Background);
                Assert.Same(button.Background, button.Presenter!.Background);
            }
            window.MouseMove(new Point(1, 1));
            Check(layer, "DfControl");
            Check(window.FindControl<Button>("AddDrawing")!, "DfControl");
            Check(options, "DfSelected");
            Check(toggle, "DfSelected");
            Assert.True(toggle.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "StateMark").IsVisible);
            var point = toggle.TranslatePoint(new Rect(toggle.Bounds.Size).Center, window)!.Value;
            window.MouseMove(point);
            Check(toggle, "DfSelectedHover");
            window.MouseDown(point, MouseButton.Left);
            Check(toggle, "DfPressed");
            window.MouseUp(point, MouseButton.Left);
            Check(toggle, "DfHover");
            Check(options, "DfControl");
            Click(window, toggle);
            Check(toggle, "DfSelectedHover");
            window.MouseMove(layer.TranslatePoint(new Rect(layer.Bounds.Size).Center, window)!.Value);
            Check(layer, "DfHover");
            layer.IsEnabled = false;
            Check(layer, "DfControl");
            Assert.InRange(layer.Opacity, 0.5, 0.9);
            Assert.Equal(1, layer.Presenter!.Opacity);
            layer.IsEnabled = true;
        }
    });

    [Fact]
    public Task RecentButtonsCanScrollIntoViewAtMinimumSize() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var recent = window.GetVisualDescendants().OfType<Button>().Last(b => b.DataContext is WelcomeFile && b.Classes.Contains("list-action"));
        Assert.True(recent.TranslatePoint(default, window)!.Value.Y > window.ClientSize.Height);
        recent.Focus(NavigationMethod.Tab);
        // Keyboard navigation scrolls the focused control into view on the next frame.
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(recent.IsFocused);
        Assert.InRange(recent.TranslatePoint(default, window)!.Value.Y, 0, window.ClientSize.Height - recent.Bounds.Height);
    }, settings =>
    {
        settings.Preferences.RecentItemLimit = 12;
        for (int i = 1; i <= 12; i++) settings.RememberDrawing($"Drawings/Drawing {i}.dfdraw");
    });

    [Fact]
    public Task ModalBlocksDrawingShortcutsAndRestoresFocusOnEscape() => InWorkspace((window, owner, _) =>
    {
        owner.Commands.Execute("LINE 0,0 20,0");
        var editor = window.FindControl<TextBox>("CoordinateInput")!;
        Assert.True(editor.Focus());
        var dialog = new DatumForge.App.Views.UnsavedChangesDialog("Drawing 1");
        var result = dialog.ShowDialog<DatumForge.App.Views.UnsavedChangesChoice>(window);
        Assert.Empty(window.OwnedWindows);
        Assert.False(editor.IsEffectivelyEnabled);
        Assert.True(dialog.IsKeyboardFocusWithin);
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Single(owner.ActiveDrawing!.Entities);
        Press(window, PhysicalKey.Escape);
        Assert.True(result.IsCompletedSuccessfully);
        Assert.True(editor.IsFocused);
        Assert.True(editor.IsEffectivelyEnabled);
        Assert.NotEmpty(window.KeyBindings);
    });

    [Fact]
    public Task DrawingDialogsShareLayoutAndSafeDefaultsInBothThemes() => InWorkspace((window, owner, _) =>
    {
        DatumForge.App.Views.ModalDialog[] dialogs =
        [
            new DatumForge.App.Views.NewProjectDialog(owner),
            new DatumForge.App.Views.NewDrawingDialog(owner),
            new DatumForge.App.Views.DimensionStyleDialog(),
            new DatumForge.App.Views.SaveDrawingDialog(owner, owner.SelectedDrawingTab!),
            new DatumForge.App.Views.LayerPropertiesDialog { DataContext = new LayerEditorViewModel(owner, owner.Layers[0]) },
            new DatumForge.App.Views.DeleteLayerDialog { DataContext = new LayerDeletionViewModel(owner, owner.Layers[0]) }
        ];
        foreach (var dialog in dialogs)
        {
            dialog.ShowDialog(window);
            Dispatcher.UIThread.RunJobs();
            var layout = Assert.IsType<Grid>(dialog.Content);
            var header = Assert.Single(layout.Children.OfType<DatumForge.App.Views.DialogHeader>());
            Assert.NotNull(header.Icon);
            Assert.Equal(dialog.Bounds.Width, header.Bounds.Width);
            Assert.Empty(window.OwnedWindows);
            Assert.Same(window, TopLevel.GetTopLevel(dialog));
            var heading = layout.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("dialog-title"));
            Assert.Equal(16, heading.FontSize);
            Assert.Equal(FontWeight.SemiBold, heading.FontWeight);
            var body = Assert.Single(layout.Children.OfType<ScrollViewer>());
            var bar = Assert.Single(layout.Children.OfType<Border>(), b => b.Classes.Contains("dialog-footer"));
            var footer = Assert.IsType<StackPanel>(bar.Child);
            Assert.Equal(HorizontalAlignment.Right, footer.HorizontalAlignment);
            Assert.True(Assert.IsType<Button>(footer.Children[0]).IsCancel);
            Assert.Contains("quiet", footer.Children[0].Classes);
            var confirm = Assert.IsType<Button>(footer.Children[1]);
            Assert.Equal(dialog is not DatumForge.App.Views.DeleteLayerDialog, confirm.IsDefault);
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                Application.Current!.RequestedThemeVariant = theme;
                dialog.UpdateLayout();
                var frame = window.FindControl<Border>("ModalFrame")!;
                Assert.Equal(new Thickness(2), frame.BorderThickness);
                Assert.Equal(new CornerRadius(8), frame.CornerRadius);
                Assert.Equal(new CornerRadius(6), window.FindControl<Border>("ModalCard")!.CornerRadius);
                Assert.Same(dialog.FindResource(theme, "DfDialogSurface"), frame.Background);
                Assert.Same(dialog.FindResource(theme, "DfDialogBar"), bar.Background);
                Assert.Same(dialog.FindResource(theme, "DfDialogEdge"), frame.BorderBrush);
                Assert.Same(dialog.FindResource(theme, "DfText"), heading.Foreground);
                Assert.True(body.Extent.Height <= body.Viewport.Height + 1);
                Assert.Equal(dialog.Bounds.Width, bar.Bounds.Width);
                Assert.Equal(dialog.Bounds.Height, bar.Bounds.Bottom);
                Assert.True(body.Bounds.Top >= header.Bounds.Bottom && body.Bounds.Bottom <= bar.Bounds.Top);
            }
            if (dialog is DatumForge.App.Views.NewDrawingDialog)
                Assert.True(dialog.FindControl<RadioButton>("StandaloneOption")!.IsFocused);
            var close = header.GetVisualDescendants().OfType<Button>().Single();
            Assert.Equal("Close dialog", AutomationProperties.GetName(close));
            Click(window, close);
            Assert.Null(((DatumForge.App.Views.MainWindow)window).ActiveDialog);
        }
    });

    [Fact]
    public Task LongUnsavedDialogScrollsWithoutMovingTheWarningOrActions() => InWorkspace((window, _, _) =>
    {
        var summary = string.Join(", ", Enumerable.Range(1, 150).Select(i => $"Detailed floor plan {i}"));
        var dialog = new DatumForge.App.Views.UnsavedChangesDialog(summary);
        var result = dialog.ShowDialog<DatumForge.App.Views.UnsavedChangesChoice>(window);
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        var text = dialog.FindControl<TextBlock>("SummaryText")!;
        var scroll = text.FindAncestorOfType<ScrollViewer>()!;
        var save = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsDefault);
        var position = save.TranslatePoint(default, dialog)!.Value;
        Assert.Equal(summary, text.Text);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        Assert.True(scroll.Focus(NavigationMethod.Tab));
        Press(window, PhysicalKey.PageDown);
        dialog.UpdateLayout();
        Assert.True(scroll.Offset.Y > 0);
        Assert.Equal(position, save.TranslatePoint(default, dialog)!.Value);
        Assert.True(position.Y + save.Bounds.Height <= dialog.Bounds.Size.Height - 12);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(result.IsCompletedSuccessfully);
        Assert.Equal(DatumForge.App.Views.UnsavedChangesChoice.Cancel, result.GetAwaiter().GetResult());
    });

    [Fact]
    public Task NarrowPanelsKeepLayerActionsAndPropertyInputsReachableWithScriptOpen() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        var host = window.FindControl<ViewportModuleHost>("ViewportModulesHost")!;
        host.ColumnDefinitions[0].Width = new GridLength(160);
        host.ColumnDefinitions[4].Width = new GridLength(160);
        var drawing = owner.ActiveDrawing!;
        var circle = new DrawingEntity
        {
            Kind = EntityKind.Circle,
            LayerId = drawing.Layers[0].Id,
            Radius = 50,
            Points = [new(0, 0), new(50, 0)]
        };
        drawing.Entities.Add(circle);
        owner.UpdateSelection([circle.Id]);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Click(window, window.FindControl<ToggleButton>("ScriptToggle")!);
        var scripts = window.FindControl<ScriptPanel>("Scripts")!;
        Assert.True(scripts.IsEffectivelyVisible);
        var editor = scripts.FindControl<TextBox>("Editor")!;
        var layers = host.GetVisualDescendants().OfType<LayersPanel>().Single(p => p.IsEffectivelyVisible);
        var properties = host.GetVisualDescendants().OfType<EntityPropertiesPanel>().Single(p => p.IsEffectivelyVisible);
        var picker = properties.FindControl<ComboBox>("LayerPicker")!;
        var target = layers.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("layer-target"));
        var tools = layers.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Classes.Contains("layer-tools"));
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var headers = window.GetVisualDescendants().OfType<Border>()
                .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("panel-header")).ToArray();
            Assert.Equal(4, headers.Length);
            Assert.All(headers, header =>
            {
                Assert.Equal(32, header.Bounds.Height);
                Assert.Same(window.FindResource(theme, "DfHeader"), header.Background);
                Assert.Same(window.FindResource(theme, "DfDivider"), header.BorderBrush);
            });
            Assert.Equal(160, properties.Bounds.Width);
            Assert.Equal(properties.Bounds.Width - 24, picker.Bounds.Width);
            Assert.True(tools.Bounds.Top >= target.Bounds.Bottom);
            Assert.True(tools.Bounds.Width <= layers.Bounds.Width - 24);
            AssertActiveLayerMark(layers, owner.ActiveLayer!);
            Assert.True(editor.Bounds.Height >= 60);
            Assert.True(host.Bounds.Height > scripts.Bounds.Height);
        }

        var radius = properties.GetVisualDescendants().OfType<TextBox>()
            .Single(b => b.DataContext is PropertyInput f && f.Property.Key == "RADIUS");
        radius.Focus();
        radius.Text = "-1";
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var body = radius.FindAncestorOfType<ScrollViewer>()!;
        var footer = properties.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("panel-footer"));
        Assert.InRange(radius.TranslatePoint(default, body)!.Value.Y, 0, body.Bounds.Height - radius.Bounds.Height);
        Assert.True(footer.Bounds.Top >= body.Bounds.Bottom);
        Assert.Equal(properties.Bounds.Height, footer.Bounds.Bottom);
        Press(window, PhysicalKey.Escape);
        Assert.Equal("50", radius.Text);
    });

    [Fact]
    public Task WidePanelsFitTheWindowAndRecoverTheirPreferredWidths() => InWorkspace((window, owner, _) =>
    {
        var host = window.FindControl<ViewportModuleHost>("ViewportModulesHost")!;
        var columns = host.ColumnDefinitions;
        columns[0].Width = new GridLength(650);
        columns[4].Width = new GridLength(450);
        window.Width = window.MinWidth;
        window.UpdateLayout();
        Assert.True(columns[2].ActualWidth >= 320);
        Assert.Equal(host.Bounds.Width, columns.Sum(c => c.ActualWidth));
        window.Width = 1500;
        window.UpdateLayout();
        Assert.Equal(650, columns[0].ActualWidth);
        Assert.Equal(450, columns[4].ActualWidth);
        Assert.False(owner.HasUnsavedWork);
    });

    [Fact]
    public Task WorkspaceTabsShareSelectionHoverAndFocusInBothThemes() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        owner.Layouts.Add(new LayoutDefinition { Name = "Section", ActiveDrawingId = owner.ActiveDrawing!.Id });
        window.UpdateLayout();
        var strips = window.GetVisualDescendants().OfType<WorkspaceTabStrip>().ToArray();
        Assert.Equal(3, strips.Length);
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            foreach (var strip in strips)
            {
                window.MouseMove(default);
                window.UpdateLayout();
                Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(strip)));
                var selected = (ListBoxItem)strip.ContainerFromIndex(strip.SelectedIndex)!;
                var other = (ListBoxItem)strip.ContainerFromIndex(strip.SelectedIndex == 0 ? 1 : 0)!;
                Avalonia.Controls.Presenters.ContentPresenter TabContent(ListBoxItem item) =>
                    item.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Single(p => p.Name == "TabContent");
                var content = TabContent(selected);
                if (strip.Classes.Contains("projects") || strip.Classes.Contains("drawings"))
                {
                    var inactive = TabContent(other);
                    Assert.Same(window.FindResource(theme, "DfControl"), inactive.Background);
                    Assert.Same(window.FindResource(theme, "DfBorder"), inactive.BorderBrush);
                    Assert.Equal(new Thickness(1), inactive.BorderThickness);
                }
                Border Part(ListBoxItem item, string name) => item.GetVisualDescendants().OfType<Border>().Single(b => b.Name == name);
                Assert.Equal(30, selected.Bounds.Height);
                Assert.Same(window.FindResource(theme, "DfSelected"), content.Background);
                Assert.Same(window.FindResource(theme, "DfAccentText"), content.Foreground);
                Assert.Same(window.FindResource(theme, "DfSelectedBorder"), content.BorderBrush);
                Assert.True(Part(selected, "CurrentTab").IsVisible);
                Assert.False(Part(other, "CurrentTab").IsVisible);
                Assert.True(selected.Focus(NavigationMethod.Tab));
                Assert.True(Part(selected, "TabFocus").IsVisible);
                Assert.Same(window.FindResource(theme, "DfFocus"), Part(selected, "TabFocus").BorderBrush);
                Assert.False(ToolTip.GetIsOpen(selected));
                window.MouseMove(other.TranslatePoint(new Point(10, 12), window)!.Value);
                Assert.Same(window.FindResource(theme, "DfHover"), other.Background);
                Assert.True(selected.IsSelected);
                var center = selected.TranslatePoint(new Point(10, 12), window)!.Value;
                window.MouseMove(center);
                Assert.Same(window.FindResource(theme, "DfSelectedHover"), content.Background);
                window.MouseDown(center, MouseButton.Left);
                Assert.Same(window.FindResource(theme, "DfPressed"), content.Background);
                window.MouseUp(center, MouseButton.Left);
                Assert.Same(window.FindResource(theme, "DfSelectedHover"), content.Background);
            }
        }
        var drawings = window.FindControl<WorkspaceTabStrip>("DrawingTabList")!;
        drawings.ContainerFromIndex(1)!.Focus(NavigationMethod.Tab);
        Press(window, PhysicalKey.ArrowLeft);
        Assert.Same(owner.DrawingTabs[0], owner.SelectedDrawingTab);
        Assert.True(drawings.ContainerFromIndex(0)!.IsFocused);
        Press(window, PhysicalKey.ArrowRight);
        Assert.Same(owner.DrawingTabs[1], owner.SelectedDrawingTab);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task WorkspaceOverflowListsOnlyHiddenDrawingsAndRevealsTheChoice() => InWorkspace((window, owner, _) =>
    {
        void Layout()
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        for (int i = 0; i < 10; i++)
            owner.DrawingTabs.Add(new DrawingTabViewModel(new DrawingDocument { Name = $"Section {i}" }, "Section.dfdraw", true));
        var drawing = new DrawingDocument
        {
            Name = "North wall — connector dimensions and schedules",
            ProjectId = Guid.NewGuid(),
            Layers = [new DrawingLayer()]
        };
        var tab = new DrawingTabViewModel(drawing, "Wall.dfdraw", true);
        owner.DrawingTabs.Add(tab);
        owner.SelectedDrawingTab = tab;
        owner.DismissWarningCommand.Execute(null);
        Layout();
        owner.AddLayerCommand.Execute(null);
        Layout();
        var strip = window.FindControl<WorkspaceTabStrip>("DrawingTabList")!;
        var panel = strip.ItemsPanelRoot!;
        var item = strip.ContainerFromItem(tab)!;
        var overflow = strip.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TabOverflow");
        MenuItem[] OpenOverflow()
        {
            Assert.True(overflow.IsEffectivelyVisible);
            var hidden = new List<string>();
            foreach (var drawing in owner.DrawingTabs)
            {
                var bounds = strip.ContainerFromItem(drawing)!.Bounds;
                if (!bounds.Intersects(new Rect(panel.Bounds.Size))) hidden.Add(drawing.Title);
                else Assert.InRange(bounds.Right, bounds.Width, panel.Bounds.Width);
            }
            Assert.NotEmpty(hidden);
            Assert.DoesNotContain(owner.SelectedDrawingTab!.Title, hidden);
            Click(window, overflow);
            Layout();
            var menu = Assert.Single(window.GetVisualDescendants().OfType<MenuFlyoutPresenter>());
            var entries = menu.GetVisualDescendants().OfType<MenuItem>().ToArray();
            Assert.Equal(hidden, entries.Select(AutomationProperties.GetName));
            return entries;
        }
        var label = item.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("tab-label"));
        Assert.True(label.TextLayout.TextLines[0].HasCollapsed);
        Assert.Equal(tab.Title, AutomationProperties.GetName(item));
        Assert.Equal(tab.Title, ToolTip.GetTip(item));
        Assert.True(item.Focus(NavigationMethod.Tab));
        Assert.True(ToolTip.GetIsOpen(item));
        Assert.Contains(item.GetVisualDescendants().OfType<IconPath>(), icon => icon.IsEffectivelyVisible && icon.Classes.Contains("project-warning"));
        Assert.Contains(item.GetVisualDescendants().OfType<IconPath>(), icon => icon.IsEffectivelyVisible && icon.Data == window.FindResource("DfUnsaved"));
        var close = item.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("tab-close"));
        Assert.Equal($"Close {tab.Name}", AutomationProperties.GetName(close));
        Assert.InRange(item.Bounds.Right, item.Bounds.Width, panel.Bounds.Width);
        var first = OpenOverflow().First();
        Assert.Equal(owner.DrawingTabs[0].Title, AutomationProperties.GetName(first));
        Assert.Same(tab, owner.SelectedDrawingTab);
        Click(window, first);
        Layout();
        Assert.Empty(window.GetVisualDescendants().OfType<MenuFlyoutPresenter>());
        Assert.Same(owner.DrawingTabs[0], owner.SelectedDrawingTab);
        var last = OpenOverflow().Last();
        Assert.Equal(tab.Title, AutomationProperties.GetName(last));
        Click(window, last);
        Layout();
        Assert.Same(tab, owner.SelectedDrawingTab);
        window.Width = 2100;
        Layout();
        Assert.False(overflow.IsVisible);
        window.Width = window.MinWidth;
        Layout();
        Assert.True(overflow.IsVisible);
        Assert.InRange(item.Bounds.Right, item.Bounds.Width, panel.Bounds.Width);
        var left = panel.Children.First(t => t.Bounds.X == 0);
        var leftIndex = strip.IndexFromContainer(left);
        Assert.True(leftIndex > 0);
        Click(window, left.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("tab-label")));
        Layout();
        Assert.Equal(0, left.Bounds.X);
        Assert.True(left.Focus(NavigationMethod.Tab));
        Press(window, PhysicalKey.ArrowLeft);
        Layout();
        Assert.Equal(leftIndex - 1, strip.SelectedIndex);
        var revealed = panel.Children[leftIndex - 1].Bounds;
        Assert.InRange(revealed.Right, revealed.Width, panel.Bounds.Width);
        OpenOverflow();
        Press(window, PhysicalKey.Escape);
        Assert.Equal(leftIndex - 1, strip.SelectedIndex);
        owner.CloseStandaloneDrawing(tab, discard: true);
    });

    [Fact]
    public Task WorkspaceOverflowSelectsTheChosenProjectEvenWithDuplicateTitles() => InWorkspace((window, owner, _) =>
    {
        var strip = window.FindControl<WorkspaceTabStrip>("ProjectTabList")!;
        strip.MaxWidth = 250;
        owner.ProjectTabs.Add(new ProjectTabViewModel("Project_A", null));
        var target = new ProjectTabViewModel("Project_A", null);
        owner.ProjectTabs.Add(target);
        window.UpdateLayout();
        var overflow = strip.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TabOverflow");
        Click(window, overflow);
        Dispatcher.UIThread.RunJobs();
        var menu = Assert.Single(window.GetVisualDescendants().OfType<MenuFlyoutPresenter>());
        var entries = menu.GetVisualDescendants().OfType<MenuItem>()
            .Where(i => AutomationProperties.GetName(i) == target.Title).ToArray();
        Assert.Equal(2, entries.Length);
        Assert.Equal(target.Title, Assert.IsType<TextBlock>(entries[1].Header).Text);
        Click(window, entries[1]);
        window.UpdateLayout();
        Assert.Same(target, owner.SelectedProjectTab);
        var bounds = strip.ContainerFromItem(target)!.Bounds;
        Assert.InRange(bounds.Right, bounds.Width, strip.ItemsPanelRoot!.Bounds.Width);
    });

    [Fact]
    public Task WorkspaceOverflowDisappearsWhenRemovingALayoutFreesTheButtonSpace() => InWorkspace((window, owner, _) =>
    {
        var strip = window.FindControl<WorkspaceTabStrip>("LayoutTabList")!;
        var overflow = strip.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TabOverflow");
        owner.Layouts.Add(new LayoutDefinition { Name = "Plan_2", ActiveDrawingId = owner.ActiveDrawing!.Id });
        window.UpdateLayout();
        strip.MaxWidth = strip.Bounds.Width + 2;
        owner.Layouts.Add(new LayoutDefinition { Name = "Section", ActiveDrawingId = owner.ActiveDrawing.Id });
        window.UpdateLayout();
        Assert.True(overflow.IsVisible);
        Click(window, overflow);
        Dispatcher.UIThread.RunJobs();
        var menu = Assert.Single(window.GetVisualDescendants().OfType<MenuFlyoutPresenter>());
        var second = menu.GetVisualDescendants().OfType<MenuItem>().Single(i => AutomationProperties.GetName(i) == "Plan_2");
        Click(window, second);
        window.UpdateLayout();
        Assert.Same(owner.Layouts[1], owner.SelectedLayout);
        owner.Layouts.RemoveAt(2);
        window.UpdateLayout();
        Assert.False(overflow.IsVisible);
    });

    [Fact]
    public Task RibbonTabsSeparateKeyboardFocusFromActivation() => InWorkspace((window, owner, _) =>
    {
        var topics = window.FindControl<StackPanel>("RibbonTopics")!.Children.OfType<Button>().ToArray();
        Assert.Equal(["File", "Insert", "Modify", "Annotate", "Drafting", "View"], topics.Select(t => (string)t.CommandParameter!));
        Assert.All(topics, topic => Assert.Equal(31, topic.Bounds.Height));
        topics[0].Focus(NavigationMethod.Tab);
        Press(window, PhysicalKey.ArrowRight);
        Assert.True(topics[1].IsFocused);
        Assert.True(owner.IsFileRibbonTab);
        Press(window, PhysicalKey.Enter);
        Assert.True(owner.IsInsertRibbonTab);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfAccent"), topics[1].BorderBrush);
        Press(window, PhysicalKey.End);
        Assert.True(topics[^1].IsFocused);
        Press(window, PhysicalKey.Home);
        Assert.True(topics[0].IsFocused);
        Assert.True(owner.IsInsertRibbonTab);
    });

    [Fact]
    public Task RibbonGroupsFitAllTopicsPinnedAndFloatingInBothThemes() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Dispatcher.UIThread.RunJobs();
        var body = window.FindControl<Border>("RibbonContents")!;
        var topics = window.FindControl<StackPanel>("RibbonTopics")!.Children.OfType<Button>().ToArray();
        var toggle = window.FindControl<ToggleButton>("CollapseRibbon")!;
        foreach (var floating in new[] { false, true })
        {
            if (floating) Click(window, toggle);
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                Application.Current!.RequestedThemeVariant = theme;
                foreach (var topic in topics)
                {
                    Click(window, topic);
                    var name = (string)topic.CommandParameter!;
                    Assert.Equal(name, owner.SelectedRibbonTab);
                    Assert.Same(window.FindResource(theme, floating ? "DfHeader" : "DfChrome"), body.Background);
                    Assert.Equal(new CornerRadius(floating ? 7 : 0), body.CornerRadius);
                    var page = body.GetVisualDescendants().OfType<ScrollViewer>().Single(p => p.IsEffectivelyVisible);
                    Assert.True(page.Extent.Width <= page.Viewport.Width,
                        $"{name} ({theme}, floating={floating}) needs {page.Extent.Width} of {page.Viewport.Width} available");
                    var captions = page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("ribbon-group-label")).ToArray();
                    Assert.NotEmpty(captions);
                    Assert.Equal(captions.Length - 1, page.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("ribbon-divider")));
                    Assert.All(captions, caption =>
                    {
                        Assert.False(string.IsNullOrWhiteSpace(caption.Text));
                        Assert.Equal(10, caption.FontSize);
                        Assert.Equal(0.8, caption.LetterSpacing);
                        Assert.Same(window.FindResource(theme, "DfCaption"), caption.Foreground);
                    });
                    var commands = page.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("ribbon-command")).ToArray();
                    Assert.NotEmpty(commands);
                    foreach (var command in commands)
                    {
                        Assert.Equal(62, command.Bounds.Height);
                        Assert.NotNull(ToolTip.GetTip(command));
                        Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(command)));
                        if (command.Classes.Contains("expand"))
                        {
                            Assert.Equal(26, command.Bounds.Width);
                            Assert.Equal(0, command.BorderThickness.Left);
                            continue;
                        }
                        var label = command.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("ribbon-command-label"));
                        Assert.Equal(11, label.FontSize);
                        Assert.Same(command.Foreground, label.Foreground);
                        Assert.False(label.TextLayout.TextLines[0].HasOverflowed);
                    }
                }
            }
        }
    });

    [Fact]
    public Task ModifyRibbonFitsWiderLabelMetricsAtMinimumWidth() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.SelectedRibbonTab = "Modify";
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var page = window.FindControl<Border>("RibbonContents")!.GetVisualDescendants()
            .OfType<ScrollViewer>().Single(p => p.IsEffectivelyVisible && p.Classes.Contains("modify"));
        var labels = page.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("ribbon-command-label")).ToArray();
        Assert.NotEmpty(labels);
        // Exercise wider glyph advances without relying on an installed platform font.
        foreach (var label in labels) label.MinWidth = 7 * label.Text!.Length;
        window.UpdateLayout();
        Assert.True(page.Extent.Width <= page.Viewport.Width,
            $"Modify needs {page.Extent.Width} of {page.Viewport.Width} available");
        Assert.All(labels, label => Assert.False(label.TextLayout.TextLines[0].HasOverflowed, label.Text));
    });

    [Fact]
    public Task RibbonTracksTheCurrentToolAndItsOptionsThroughHoverAndPress() => InWorkspace((window, owner, _) =>
    {
        var body = window.FindControl<Border>("RibbonContents")!;
        foreach (var (page, tool, arrow) in new[]
        {
            ("Insert", "Arc", "ArcOrderButton"),
            ("Modify", "Rotate", "RotationPivotButton"),
            ("Modify", "Scale", "ScalePivotButton")
        })
        {
            owner.SelectedRibbonTab = page;
            owner.SelectToolCommand.Execute(tool);
            window.UpdateLayout();
            var active = body.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Classes.Contains("current"));
            Assert.Equal(tool, active.CommandParameter);
            var options = window.FindControl<Button>(arrow)!;
            var mark = active.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "StateMark");
            Assert.True(mark.IsVisible);
            Assert.Same(window.FindResource(window.ActualThemeVariant, "DfSelected"), active.Background);
            Assert.Same(active.Background, options.Background);
            var point = active.TranslatePoint(new Rect(active.Bounds.Size).Center, window)!.Value;
            window.MouseMove(point);
            Assert.Same(window.FindResource(window.ActualThemeVariant, "DfSelectedHover"), active.Background);
            window.MouseDown(point, MouseButton.Left);
            Assert.Same(window.FindResource(window.ActualThemeVariant, "DfPressed"), active.Background);
            Assert.True(mark.IsVisible);
            window.MouseUp(point, MouseButton.Left);
            window.MouseMove(default);
            owner.SelectToolCommand.Execute("Select");
            Assert.False(mark.IsVisible);
            Assert.DoesNotContain("active", options.Classes);
        }
    });

    [Fact]
    public Task WindowBarsKeepActionsAndToolVisibleWithLongFeedback() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        for (int i = 1; i <= 7; i++) owner.Layouts.Add(new LayoutDefinition { Name = $"Sheet {i}" });
        owner.StatusText = new string('W', 250);
        var title = window.FindControl<Border>("TitleBar")!;
        var status = window.FindControl<Border>("StatusBar")!;
        var message = window.FindControl<TextBlock>("StatusMessage")!;
        var tool = window.FindControl<TextBlock>("ActiveToolStatus")!;
        var maximize = window.FindControl<Button>("MaximizeButton")!;
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Same(window.FindResource(theme, "DfChrome"), title.Background);
            Assert.Same(title.Background, status.Background);
            Assert.Equal(36, title.Bounds.Height);
            Assert.True(message.TextLayout.TextLines[0].HasCollapsed);
            Assert.Equal(owner.StatusText, ToolTip.GetTip(message));
            Assert.Equal(owner.ToolStatus, tool.Text);
            Assert.Null(ToolTip.GetTip(tool));
            Assert.True(tool.Bounds.Bottom <= message.Bounds.Top);
            Assert.True(message.Bounds.Width > 100);
        }
        Assert.Equal("Maximize", AutomationProperties.GetName(maximize));
        window.WindowState = WindowState.Maximized;
        window.UpdateLayout();
        Assert.Equal("Restore", ToolTip.GetTip(maximize));
        window.WindowState = WindowState.Normal;
    });

    [Fact]
    public Task ScrollThumbAndSplitterShowInteractionAndKeepNativeResizing() => InWorkspace((window, owner, _) =>
    {
        for (int i = 0; i < 10; i++) owner.AddLayerCommand.Execute(null);
        window.UpdateLayout();
        var scroll = window.GetVisualDescendants().OfType<ScrollBar>()
            .First(b => b.IsEffectivelyVisible && b.Orientation == Orientation.Vertical && b.Maximum > 0);
        var thumb = scroll.GetVisualDescendants().OfType<Thumb>().Single();
        var surface = thumb.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>().Single();
        var host = window.FindControl<ViewportModuleHost>("ViewportModulesHost")!;
        var split = host.Children.OfType<GridSplitter>().First();
        Assert.Contains("LAYERS", AutomationProperties.GetName(split));
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.MouseMove(default);
            Application.Current!.RequestedThemeVariant = theme;
            window.UpdateLayout();
            Assert.Same(window.FindResource(theme, "DfMuted"), surface.Fill);
            var point = thumb.TranslatePoint(new Rect(thumb.Bounds.Size).Center, window)!.Value;
            window.MouseMove(point);
            Assert.Same(window.FindResource(theme, "DfLabel"), surface.Fill);
            window.MouseDown(point, MouseButton.Left);
            Assert.Same(window.FindResource(theme, "DfAccent"), surface.Fill);
            window.MouseMove(point + new Vector(0, 20));
            window.MouseUp(point + new Vector(0, 20), MouseButton.Left);
            Assert.True(scroll.Value > 0);
            point = split.TranslatePoint(new Rect(split.Bounds.Size).Center, window)!.Value;
            window.MouseMove(point);
            Assert.Same(window.FindResource(theme, "DfMuted"), split.Background);
            window.MouseDown(point, MouseButton.Left);
            Assert.Same(window.FindResource(theme, "DfAccent"), split.Background);
            window.MouseUp(point, MouseButton.Left);
        }
        thumb.FindAncestorOfType<ScrollViewer>()!.Focus();
        split.Focus(NavigationMethod.Tab);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfFocus"), split.Background);
        var before = host.ColumnDefinitions[0].ActualWidth;
        Press(window, PhysicalKey.ArrowRight);
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True(host.ColumnDefinitions[0].ActualWidth > before);
        Assert.Equal(host.ColumnDefinitions[0].ActualWidth, owner.ViewportModules[0].Definition.Size);
    });

    [Fact]
    public Task CursorReadoutFollowsThemeWithoutRecoloringTheDrawing() => InWorkspace((window, owner, _) =>
    {
        owner.SelectToolCommand.Execute("Line");
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Click(window, viewer);
        var center = viewer.TranslatePoint(new Rect(viewer.Bounds.Size).Center, window)!.Value;
        window.MouseMove(center + new Vector(35, 25));
        Assert.True(viewer.HasPointTarget);
        var coordinates = viewer.CursorPositionText;

        SkiaSharp.SKBitmap Capture(ThemeVariant theme)
        {
            Application.Current!.RequestedThemeVariant = theme;
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var stream = new MemoryStream();
            frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            return SkiaSharp.SKBitmap.Decode(stream.ToArray());
        }

        using var dark = Capture(ThemeVariant.Dark);
        using var light = Capture(ThemeVariant.Light);
        Assert.Equal(coordinates, viewer.CursorPositionText);
        var changed = 0;
        for (var y = (int)center.Y - 150; y < center.Y + 150; y++)
        {
            for (var x = (int)center.X - 200; x < center.X + 200; x++)
            {
                if (light.GetPixel(x, y).Red - dark.GetPixel(x, y).Red > 140) changed++;
            }
        }
        Assert.InRange(changed, 1000, 50000);
        Assert.Equal(dark.GetPixel((int)center.X, (int)center.Y), light.GetPixel((int)center.X, (int)center.Y));
    });

    [Fact]
    public Task ThemeRolesKeepTextAndControlEdgesLegible() => InWorkspace((window, _, _) =>
    {
        Assert.Equal(13, window.FontSize);
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            double Luminance(string role)
            {
                static double Linear(double channel) =>
                    channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
                var color = Assert.IsAssignableFrom<ISolidColorBrush>(window.FindResource(theme, "Df" + role)).Color;
                Assert.Equal(255, color.A);
                return 0.2126 * Linear(color.R / 255d) + 0.7152 * Linear(color.G / 255d) + 0.0722 * Linear(color.B / 255d);
            }

            void Check(string foreground, double minimum, params string[] surfaces)
            {
                var a = Luminance(foreground);
                foreach (var surface in surfaces)
                {
                    var b = Luminance(surface);
                    var contrast = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
                    Assert.True(contrast >= minimum, $"{theme} {foreground} on {surface} has contrast {contrast:F2}");
                }
            }

            foreach (var role in new[] { "Text", "Label", "Secondary", "Muted", "AccentText" })
                Check(role, 4.5, "Chrome", "Header", "Panel", "Control", "Input", "Hover", "Pressed", "Selected", "SelectedHover");
            Check("Caption", 4.5, "Header", "Panel", "Chrome", "Hover");
            Check("OnSolid", 4.5, "Primary", "PrimaryHover", "PrimaryPressed", "Danger", "DangerHover", "DangerPressed");
            Check("WarningText", 4.5, "WarningSurface");
            Check("Error", 4.5, "Panel", "ErrorSurface");
            Check("StrongBorder", 3, "Control", "Input", "Chrome", "Panel");
            Check("SelectedBorder", 3, "Selected", "SelectedHover");
            Check("Focus", 3, "Input", "Chrome", "Control", "Hover", "Selected", "SelectedHover");
        }
    });

    [Fact]
    public Task ScaledWorkspaceExposesClippedStatusAndNamesEveryFocusTarget() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        for (int i = 1; i <= 7; i++) owner.Layouts.Add(new LayoutDefinition { Name = $"Sheet {i}" });
        var message = window.FindControl<TextBlock>("StatusMessage")!;
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        foreach (var scale in new[] { 1.25, 1.5, 2 })
        {
            window.SetRenderScaling(scale);
            owner.StatusText = string.Concat(Enumerable.Repeat("Long message ", 12));
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(scale, window.RenderScaling);
            Assert.True(viewport.Bounds.Width >= 319);
            Assert.True(message.Bounds.Width > 100);
            Assert.True(message.Focus(NavigationMethod.Tab));
            Assert.True(ToolTip.GetIsOpen(message));
            Assert.Equal(owner.StatusText, ToolTip.GetTip(message));
            Press(window, PhysicalKey.Escape);
            Assert.False(ToolTip.GetIsOpen(message));
            Assert.True(message.IsFocused);
            Press(window, PhysicalKey.Tab);
            Assert.True(window.FindControl<DrawingAidsBar>("StatusAids")!.IsKeyboardFocusWithin);
            foreach (var control in window.GetVisualDescendants().OfType<Control>()
                .Where(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled))
            {
                var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(control);
                Assert.False(string.IsNullOrWhiteSpace(peer?.GetName()), $"Unnamed {control.GetType().Name} {control.Name}");
            }
            owner.StatusText = "Ready";
            window.UpdateLayout();
            Assert.False(message.Focusable);
            Assert.Null(ToolTip.GetTip(message));
        }
    });

    [Fact]
    public Task UnsavedButtonsSeparateDiscardAndKeepSaveAsDefault() => InWorkspace((window, _, _) =>
    {
        var dialog = new DatumForge.App.Views.UnsavedChangesDialog("Drawing 1");
        var result = dialog.ShowDialog<DatumForge.App.Views.UnsavedChangesChoice>(window);
        dialog.UpdateLayout();
        Button Find(string label) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == label);
        var discard = Find("Discard");
        var cancel = Find("Cancel");
        var save = Find("Save");
        Assert.True(cancel.IsCancel);
        Assert.True(save.IsDefault);
        Assert.Equal(36, save.MinHeight);
        Assert.Equal(14, save.Padding.Left);
        Assert.Equal(save.Bounds.Height, cancel.Bounds.Height);
        Assert.Equal(save.Bounds.Height, discard.Bounds.Height);
        double Left(Button button) => button.TranslatePoint(default, dialog)!.Value.X;
        Assert.Equal(8, Left(save) - Left(cancel) - cancel.Bounds.Width);
        Assert.True(Left(cancel) - Left(discard) - discard.Bounds.Width > 8);
        Assert.Same(dialog.FindResource(dialog.ActualThemeVariant, "DfPrimary"), save.Background);
        Assert.Same(dialog.FindResource(dialog.ActualThemeVariant, "DfControl"), discard.Background);
        var point = save.TranslatePoint(new Rect(save.Bounds.Size).Center, window)!.Value;
        window.MouseMove(point);
        Assert.Same(dialog.FindResource(dialog.ActualThemeVariant, "DfPrimaryHover"), save.Background);
        window.MouseDown(point, MouseButton.Left);
        Assert.Same(dialog.FindResource(dialog.ActualThemeVariant, "DfPrimaryPressed"), save.Background);
        window.MouseMove(new Point(1, 1), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(1, 1), MouseButton.Left);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(result.IsCompletedSuccessfully);
        Assert.Equal(DatumForge.App.Views.UnsavedChangesChoice.Save, result.GetAwaiter().GetResult());
    });

    [Fact]
    public Task CollapsedRibbonDisplaysTopicsOverTheWorkspaceAndPinsTheSelectedTab() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var toggle = window.FindControl<ToggleButton>("CollapseRibbon")!;
        var contents = window.FindControl<Border>("RibbonContents")!;
        var topics = window.FindControl<StackPanel>("RibbonTopics")!.Children.OfType<Button>().ToArray();
        var expanded = viewport.Bounds.Size;
        var chevron = Assert.IsType<IconPath>(toggle.Content);
        Assert.Same(window.FindResource("DfChevronUp"), chevron.Data);
        Assert.True(contents.IsEffectivelyVisible);
        Click(window, toggle);
        Assert.Same(window.FindResource("DfChevronDown"), chevron.Data);
        Assert.Same(toggle.Foreground, chevron.Stroke);
        Assert.True(owner.UserSettings.Window.IsRibbonCollapsed);
        Assert.Equal("Expand ribbon", AutomationProperties.GetName(toggle));
        Assert.False(contents.IsEffectivelyVisible);
        var collapsed = viewport.Bounds.Size;
        Assert.True(collapsed.Height > expanded.Height);
        foreach (var topic in topics)
        {
            Assert.True(topic.IsEffectivelyVisible);
            Click(window, topic);
            Assert.Equal(topic.CommandParameter, owner.SelectedRibbonTab);
            Assert.True(contents.IsEffectivelyVisible);
            Assert.Equal(collapsed, viewport.Bounds.Size);
            Assert.True(contents.Bounds.Width > 0 && contents.Bounds.Right <= window.Bounds.Width);
        }
        Click(window, topics[^1]);
        Assert.False(contents.IsEffectivelyVisible);
        Click(window, topics[1]);
        Click(window, toggle);
        Assert.False(owner.UserSettings.Window.IsRibbonCollapsed);
        Assert.True(contents.IsEffectivelyVisible);
        Assert.Equal("Insert", owner.SelectedRibbonTab);
        Assert.Equal(expanded, viewport.Bounds.Size);
        Assert.False(owner.HasUnsavedWork);
    });

    [Fact]
    public Task CollapsedRibbonDismissalPreservesDrawingInputAndSupportsSplitButtons() => InWorkspace((window, owner, _) =>
    {
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var contents = window.FindControl<Border>("RibbonContents")!;
        var insert = window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Insert");
        Click(window, window.FindControl<ToggleButton>("CollapseRibbon")!);
        Click(window, insert);
        var arc = window.FindControl<Button>("ArcOrderButton")!;
        Click(window, arc);
        Dispatcher.UIThread.RunJobs();
        Assert.True(contents.IsEffectivelyVisible);
        var menu = Assert.IsType<MenuFlyout>(arc.Flyout);
        Click(window, menu.Items.OfType<MenuItem>().Last());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Arc", owner.ActiveTool);
        Assert.False(contents.IsEffectivelyVisible);
        Click(window, insert);
        Click(window, contents.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Line"));
        Assert.Equal("Line", owner.ActiveTool);
        Assert.False(contents.IsEffectivelyVisible);
        Click(window, viewport);
        var anchor = owner.Commands.Anchor;
        Assert.NotNull(anchor);
        Click(window, insert);
        Press(window, PhysicalKey.Escape);
        Assert.False(contents.IsEffectivelyVisible);
        Assert.Equal(anchor, owner.Commands.Anchor);
        Click(window, insert);
        Click(window, viewport);
        Assert.False(contents.IsEffectivelyVisible);
        Assert.Equal(anchor, owner.Commands.Anchor);
        Click(window, insert);
        Press(window, PhysicalKey.F11);
        Assert.False(contents.IsEffectivelyVisible);
        Press(window, PhysicalKey.F11);
        Assert.False(contents.IsEffectivelyVisible);
        Assert.True(insert.IsEffectivelyVisible);
        Assert.Equal(anchor, owner.Commands.Anchor);
        Assert.False(owner.HasUnsavedWork);
    });

    [Fact]
    public Task NavigationRibbonAndZoomMenuDoNotModifyTheDrawing() => InWorkspace((window, owner, bar) =>
    {
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var drawing = owner.ActiveDrawing!;
        var circle = new DrawingEntity
        {
            LayerId = drawing.Layers[0].Id,
            Kind = EntityKind.Circle,
            Radius = 50,
            Points = [new(300, 400)]
        };
        drawing.Entities.Add(circle);
        var layout = owner.SelectedLayout!;
        Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "View"));
        Button Action(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Tag as string == name);
        Assert.False(Action("PreviousView").IsEffectivelyEnabled);
        Assert.False(Action("NextView").IsEffectivelyEnabled);
        Assert.False(Action("ZoomSelection").IsEffectivelyEnabled);
        Assert.Contains("Select one or more objects", Assert.IsType<CommandTip>(ToolTip.GetTip(Action("ZoomSelection"))).Description);
        Assert.Contains("Pan or zoom", Assert.IsType<CommandTip>(ToolTip.GetTip(Action("PreviousView"))).Description);
        Assert.Equal("Zoom to a box (Z)", ToolTip.GetTip(Action("ZoomWindow")));
        Click(window, Action("ZoomAll"));
        Assert.Equal(new CadPoint(-300, -400), layout.Pan);
        Assert.True(layout.Zoom > 1);
        Assert.True(viewport.IsFocused);
        Assert.True(Action("PreviousView").IsEffectivelyEnabled);
        Assert.IsType<string>(ToolTip.GetTip(Action("PreviousView")));
        Click(window, Action("PreviousView"));
        Assert.Equal(default, layout.Pan);
        Assert.True(Action("NextView").IsEffectivelyEnabled);
        Click(window, Action("NextView"));
        Assert.Equal(new CadPoint(-300, -400), layout.Pan);
        var menu = bar.FindControl<Button>("ZoomMenu")!;
        Click(window, menu);
        Dispatcher.UIThread.RunJobs();
        var flyout = Assert.IsType<MenuFlyout>(menu.Flyout);
        Click(window, flyout.Items.OfType<MenuItem>().Single(i => i.Tag as string == "200"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, layout.Zoom);
        Assert.Equal(new CadPoint(-300, -400), layout.Pan);
        Assert.Equal($"{2:P0}", owner.ZoomStatus);
        Assert.False(owner.HasUnsavedWork);
        Assert.False(owner.Commands.CanUndo);
    });

    [Fact]
    public Task FullScreenRestoresPanelsAndKeepsPendingPoints() => InWorkspace((window, owner, _) =>
    {
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var panel = window.GetVisualDescendants().OfType<LayersPanel>().Single(v => v.IsEffectivelyVisible);
        var size = viewport.Bounds.Size;
        var state = window.WindowState;
        var modules = owner.SelectedLayout!.ViewportModules.Select(m => (m.Kind, m.Size)).ToArray();
        owner.Commands.Execute("LINE");
        Click(window, viewport);
        var anchor = owner.Commands.Anchor;
        Assert.NotNull(anchor);
        Press(window, PhysicalKey.F11);
        window.UpdateLayout();
        Assert.Equal(WindowState.FullScreen, window.WindowState);
        Assert.False(panel.IsEffectivelyVisible);
        Assert.True(viewport.Bounds.Width > size.Width);
        Assert.True(viewport.Bounds.Height > size.Height);
        Assert.Equal(anchor, owner.Commands.Anchor);
        Click(window, window.FindControl<Button>("ExitFullScreen")!);
        Assert.Equal(state, window.WindowState);
        Assert.True(panel.IsEffectivelyVisible);
        Assert.Equal(modules, owner.SelectedLayout.ViewportModules.Select(m => (m.Kind, m.Size)));
        Assert.Equal(anchor, owner.Commands.Anchor);
        Assert.False(owner.HasUnsavedWork);
    });

    [Fact]
    public Task AngularDimensionsPickLinesAndPointsFromAnnotate() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.RunScript("LINE -330,-100 -30,-100\nLINE -330,-100 -80,150");
            owner.SelectedLayout!.SnappingAidsEnabled = false;
            window.UpdateLayout();
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            Click(window, ButtonFor("Annotate"));
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            void Pick(int x, int y)
            {
                var location = center + new Vector(x, -y);
                window.MouseMove(location);
                window.MouseDown(location, MouseButton.Left);
                window.MouseUp(location, MouseButton.Left);
            }
            var entities = owner.ActiveDrawing!.Entities;
            Click(window, ButtonFor("DimAngular"));
            Pick(-110, -103);
            Pick(-123, 108);
            window.MouseMove(center + new Vector(-160, 20));
            Assert.StartsWith("Place  45°", viewport.ToolHint);
            Assert.Equal(2, entities.Count);
            Pick(-160, -20);
            Assert.Equal(DimensionKind.Angular, entities[2].DimensionKind);
            Click(window, ButtonFor("DimAngular3P"));
            Pick(335, 0);
            Pick(165, 0);
            Pick(165, 170);
            window.MouseMove(center + new Vector(65, 75));
            Assert.StartsWith("Place  270°", viewport.ToolHint);
            Assert.Equal(3, entities.Count);
            Pick(65, -75);
            Assert.Equal(125, entities[3].Radius, 8);
            Press(window, PhysicalKey.Escape);
            window.MouseMove(new Point(455, 85));
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var stream = new MemoryStream();
            frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var image = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            Assert.Contains(Enumerable.Range(-1, 3), dy =>
                image.GetPixel((int)center.X + 165, (int)center.Y + 125 + dy).Red > 100);
            Pick(165, -125);
            Assert.Equal("Angular dimension", owner.PropertyEditor!.Title);
            owner.UndoCommand.Execute(null);
            Assert.Equal(3, entities.Count);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    private static void ClickDimensionLabel(Window window, DrawingViewport viewport, DrawingEntity dimension)
    {
        var label = viewport.PaintedLabels.Single(item => item.Entity.Id == dimension.Id);
        var mouse = viewport.TranslatePoint(label.Bounds.Center, window)!.Value;
        window.MouseMove(mouse);
        window.MouseDown(mouse, MouseButton.Left);
        window.MouseUp(mouse, MouseButton.Left);
    }

    [Fact]
    public Task RadialDimensionsPickCurvesPreviewAndPlaceFromAnnotate() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.RunScript("ARC START -180,-135 MID -305,-10 END -55,-10\nCIRCLE 155,-10 125");
            owner.SelectedLayout!.SnapToGrid = true;
            owner.SelectedLayout.GridSpacing = 25;
            window.UpdateLayout();
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            Click(window, ButtonFor("Annotate"));
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            void Pick(int x, int y)
            {
                var location = center + new Vector(x, -y);
                window.MouseMove(location);
                window.MouseDown(location, MouseButton.Left);
                window.MouseUp(location, MouseButton.Left);
            }
            var entities = owner.ActiveDrawing!.Entities;
            Click(window, ButtonFor("DimRadius"));
            Pick(-310, -10);
            window.MouseMove(center + new Vector(-300, -150));
            Assert.Equal("Place  R125 mm", viewport.ToolHint);
            Assert.Equal(2, entities.Count);
            Pick(-300, 150);
            Assert.Equal(DimensionKind.Radius, entities[2].DimensionKind);
            Click(window, ButtonFor("DimDiameter"));
            Pick(284, -10);
            window.MouseMove(center + new Vector(275, -150));
            Assert.Equal("Place  Ø250 mm", viewport.ToolHint);
            Assert.Equal(3, entities.Count);
            Pick(275, 150);
            Assert.Equal(DimensionKind.Diameter, entities[3].DimensionKind);
            Press(window, PhysicalKey.Escape);
            window.MouseMove(new Point(455, 85));
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var stream = new MemoryStream();
            frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var image = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            bool HasStroke(int x, int y) => Enumerable.Range(-1, 3).Any(dx =>
                image.GetPixel((int)center.X + x + dx, (int)center.Y - y).Red > 100);
            Assert.True(HasStroke(-210, 30));
            Assert.True(HasStroke(125, -50));
            ClickDimensionLabel(window, viewport, entities[3]);
            Assert.Equal("Diameter dimension", owner.PropertyEditor!.Title);
            owner.UndoCommand.Execute(null);
            Assert.Equal(3, entities.Count);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task AnnotateRibbonPlacesDimensionsWithoutChangingTheReferencePoints() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.RunScript("LINE -200,-150 200,150");
            owner.SelectedLayout!.SnappingAidsEnabled = false;
            window.UpdateLayout();
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            Click(window, ButtonFor("Annotate"));
            Assert.True(owner.IsAnnotateRibbonTab);
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            void Pick(int x, int y)
            {
                var location = center + new Vector(x, -y);
                window.MouseMove(location);
                window.MouseDown(location, MouseButton.Left);
                window.MouseUp(location, MouseButton.Left);
            }
            void Place(string tool, int x, int y, int length)
            {
                var entities = owner.ActiveDrawing!.Entities;
                var count = entities.Count;
                Click(window, ButtonFor(tool));
                Pick(-200, -150);
                Pick(200, 150);
                window.MouseMove(center + new Vector(x, -y));
                Assert.Equal(count, entities.Count);
                Assert.Contains($"{length} mm", viewport.ToolHint);
                Pick(x, y);
                Assert.Equal(count + 1, entities.Count);
                Assert.Equal(entities[0].Points, entities[^1].Points);
                Assert.True(DimensionGeometry.TryCreate(entities[^1], out var line));
                Assert.Equal(length, line.Length, 8);
            }
            Place("Dimension", -48, 64, 500);
            Place("DimHorizontal", 0, -210, 400);
            Place("DimVertical", 275, 0, 300);
            Press(window, PhysicalKey.Escape);
            window.MouseMove(new Point(455, 85));
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var stream = new MemoryStream();
            frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var image = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            Assert.True(image.GetPixel((int)center.X + 100, (int)center.Y + 210).Red > 70);
            Assert.True(image.GetPixel((int)center.X + 275, (int)center.Y - 100).Red > 70);
            ClickDimensionLabel(window, viewport, owner.ActiveDrawing!.Entities[^1]);
            Assert.Equal("Vertical dimension", owner.PropertyEditor!.Title);
            owner.UndoCommand.Execute(null);
            Assert.Equal(3, owner.ActiveDrawing!.Entities.Count);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task ChamferRibbonAcceptsTypedDistancesAndRestoresRectangleOnUndo() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.SelectedRibbonTab = "Modify";
            owner.RunScript("RECT 0,0 100,100\nSELECT LAST");
            window.UpdateLayout();
            Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Chamfer"));
            Assert.Equal("Chamfer", owner.ActiveTool);
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            var cursor = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            window.MouseMove(cursor);
            window.KeyTextInput("15");
            Press(window, PhysicalKey.Enter);
            Assert.Equal(new ChamferDistances(15, 15), owner.Commands.ChamferSize);
            Press(window, PhysicalKey.Escape);
            Assert.Null(owner.Commands.ChamferSize);
            window.KeyTextInput("20");
            Press(window, PhysicalKey.Tab);
            window.KeyTextInput("10");
            window.MouseDown(cursor, MouseButton.Left);
            window.MouseUp(cursor, MouseButton.Left);
            var outline = Assert.Single(owner.ActiveDrawing!.Entities);
            Assert.Equal(EntityKind.Polyline, outline.Kind);
            Assert.Equal(new CadPoint(0, 20), outline.Points[0]);
            Assert.Equal(new CadPoint(10, 0), outline.Points[1]);
            Assert.Equal("Select", owner.ActiveTool);
            Assert.False(owner.HasSelection);
            owner.UndoCommand.Execute(null);
            Assert.Equal(EntityKind.Rectangle, outline.Kind);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task FilletRibbonAcceptsRadiusWithTwoPreselectedLines() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.SelectedRibbonTab = "Modify";
            owner.RunScript("LINE 0,0 100,0\nLINE 0,0 0,100\nSELECT ALL");
            window.UpdateLayout();
            Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Fillet"));
            Assert.Equal("Fillet", owner.ActiveTool);
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            var cursor = center + new Vector(50, -50);
            window.MouseMove(cursor);
            window.KeyTextInput("15");
            Press(window, PhysicalKey.Enter);
            Assert.Equal(15, owner.Commands.FilletRadius);
            Press(window, PhysicalKey.Escape);
            Assert.Null(owner.Commands.FilletRadius);
            Assert.Equal(2, owner.EntityCount);
            window.KeyTextInput("20");
            window.MouseDown(cursor, MouseButton.Left);
            window.MouseUp(cursor, MouseButton.Left);
            Assert.Equal(20, owner.ActiveDrawing!.Entities[2].Radius, 9);
            Assert.Equal("Select", owner.ActiveTool);
            Assert.False(owner.HasSelection);
            owner.UndoCommand.Execute(null);
            Assert.Equal(2, owner.EntityCount);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task OffsetRibbonAcceptsTypedDistanceWithASelectedCircle() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.SelectedRibbonTab = "Modify";
            owner.RunScript("CIRCLE 0,0 50\nSELECT #001");
            window.UpdateLayout();
            Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Offset"));
            Assert.Equal("Offset", owner.ActiveTool);
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            window.MouseMove(center);
            window.KeyTextInput("12");
            Assert.Equal("12", owner.CoordinateInputText);
            Press(window, PhysicalKey.Enter);
            Assert.Equal(12, owner.Commands.OffsetDistance);
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Assert.Equal(38, owner.ActiveDrawing!.Entities[1].Radius);
            Assert.Equal("Select", owner.ActiveTool);
            Assert.False(owner.HasSelection);
            owner.UndoCommand.Execute(null);
            Assert.Equal(50, Assert.Single(owner.ActiveDrawing.Entities).Radius);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task ExtendRibbonProjectsThePickAndPreviewsOnlyTheAddedSegment() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.SelectedRibbonTab = "Modify";
            owner.RunScript("LINE -325,50 -90,50\nCIRCLE 200,50 100\nSELECT #001");
            owner.SelectedLayout!.SnapToGrid = true;
            owner.SelectedLayout.SnapToObjects = true;
            window.UpdateLayout();
            Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Extend"));
            Assert.Equal("Extend", owner.ActiveTool);
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            var cursor = center + new Vector(-120, -47);
            window.MouseMove(cursor);
            Assert.Equal("Extend", viewport.SnapModeText);
            Assert.Equal("Extend end to 100,50", viewport.ToolHint);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var stream = new MemoryStream();
            frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var image = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            var added = image.GetPixel((int)center.X + 30, (int)center.Y - 50);
            Assert.True(added.Green > added.Red);
            var line = owner.ActiveDrawing!.Entities[0];
            Assert.Equal(-90, line.Points[1].X);
            window.MouseDown(cursor, MouseButton.Left);
            window.MouseUp(cursor, MouseButton.Left);
            Assert.Equal(new CadPoint(100, 50), line.Points[1]);
            Assert.Equal("Select", owner.ActiveTool);
            Assert.False(owner.HasSelection);
            owner.UndoCommand.Execute(null);
            Assert.Equal(new CadPoint(-90, 50), line.Points[1]);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task TrimRibbonPreviewsAndRemovesThePickedSideNearAnIntersection() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.SelectedRibbonTab = "Modify";
            owner.RunScript("LINE -325,50 325,50\nCIRCLE 0,50 150\nSELECT #001");
            owner.SelectedLayout!.SnapToGrid = true;
            owner.SelectedLayout.SnapToObjects = true;
            window.UpdateLayout();
            Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Trim"));
            Assert.Equal("Trim", owner.ActiveTool);
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            var cursor = center + new Vector(-145, -47);
            window.MouseMove(cursor);
            Assert.Equal("Trim", viewport.SnapModeText);
            Assert.Equal("Click to remove the red portion", viewport.ToolHint);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var stream = new MemoryStream();
            frame.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            using var image = SkiaSharp.SKBitmap.Decode(stream.ToArray());
            var removed = image.GetPixel((int)center.X + 50, (int)center.Y - 50);
            var retained = image.GetPixel((int)center.X + 240, (int)center.Y - 50);
            Assert.True(removed.Red > removed.Green);
            Assert.True(retained.Green > retained.Red);
            var line = owner.ActiveDrawing!.Entities[0];
            Assert.Equal(325, line.Points[1].X);
            window.MouseDown(cursor, MouseButton.Left);
            window.MouseUp(cursor, MouseButton.Left);
            Assert.Equal(new CadPoint(-150, 50), line.Points[1]);
            Assert.Equal(new CadPoint(150, 50), owner.ActiveDrawing.Entities[1].Points[0]);
            Assert.Equal("Select", owner.ActiveTool);
            Assert.False(owner.HasSelection);
            owner.UndoCommand.Execute(null);
            Assert.Equal(new CadPoint(325, 50), line.Points[1]);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task SplitRibbonProjectsPointerAndCommitsOneEdit() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.SelectedRibbonTab = "Modify";
            owner.RunScript("LINE -100,7 100,7\nSELECT LAST");
            owner.SelectedLayout!.SnapToObjects = false;
            owner.SelectedLayout.SnapToGrid = true;
            window.UpdateLayout();
            var split = window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Split");
            Click(window, split);
            Assert.Equal("Split", owner.ActiveTool);
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            var cursor = center + new Vector(31, -10);
            window.MouseMove(cursor);
            Assert.Equal("On object", viewport.SnapModeText);
            Assert.Equal("Pick split point", viewport.ToolHint);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            Assert.Equal(1, owner.EntityCount);
            window.MouseDown(cursor, MouseButton.Left);
            window.MouseUp(cursor, MouseButton.Left);
            var entities = owner.ActiveDrawing!.Entities;
            Assert.Equal(2, owner.EntityCount);
            Assert.Equal("Select", owner.ActiveTool);
            Assert.False(owner.HasSelection);
            Assert.Equal(31, entities[0].Points[1].X, 0);
            Assert.Equal(7, entities[0].Points[1].Y);
            owner.UndoCommand.Execute(null);
            Assert.Equal(new CadPoint(100, 7), Assert.Single(entities).Points[1]);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task StretchRibbonUsesCrossingPreselectionAndClearsItAfterCommit() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.RunScript("LINE -60,0 0,0\nLINE 0,0 0,60\nLINE -60,-5 60,-5");
            window.UpdateLayout();
            var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
            var center = canvas.TranslatePoint(new Rect(canvas.Bounds.Size).Center, window)!.Value;
            var start = center + new Vector(15, -15);
            var end = center + new Vector(-15, 15);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Assert.Equal(3, owner.SelectedEntityCount);
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            Click(window, ButtonFor("Modify"));
            Click(window, ButtonFor("Stretch"));
            Assert.Equal("Stretch", owner.ActiveTool);
            Assert.Equal(2, owner.SelectedEntityCount);
            Assert.True(canvas.SubmitCoordinate("0,0").Success);
            Assert.True(canvas.SubmitCoordinate("@10,0").Success);
            Assert.False(owner.HasSelection);
            Assert.Equal("Select", owner.ActiveTool);
            var entities = owner.ActiveDrawing!.Entities;
            Assert.Equal(new CadPoint(10, 0), entities[0].Points[1]);
            Assert.Equal(new CadPoint(0, 60), entities[1].Points[1]);
            Assert.Equal(new CadPoint(-60, -5), entities[2].Points[0]);
            owner.UndoCommand.Execute(null);
            Assert.Equal(new CadPoint(0, 0), entities[0].Points[1]);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task PolygonRibbonConfiguresSidesAndModeDuringPlacement() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            window.UpdateLayout();
            var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            Click(window, ButtonFor("Insert"));
            window.UpdateLayout();
            var before = canvas.Bounds;
            Click(window, ButtonFor("Polygon"));
            window.UpdateLayout();
            Assert.Equal(before, canvas.Bounds);
            var options = window.FindControl<Border>("PolygonOptions")!;
            var picker = window.FindControl<ComboBox>("PolygonModePicker")!;
            var sides = window.FindControl<TextBox>("PolygonSidesInput")!;
            Assert.True(options.IsEffectivelyVisible);
            Assert.Equal(PolygonMode.Inscribed, picker.SelectedItem);
            Assert.Equal("6", sides.Text);
            sides.Text = "2";
            Assert.False(canvas.SubmitCoordinate("0,0").Success);
            sides.Text = "4";
            Assert.True(canvas.SubmitCoordinate("0,0").Success);
            picker.SelectedItem = PolygonMode.Circumscribed;
            Assert.Equal(new RegularPolygon(4, PolygonMode.Circumscribed), owner.Commands.Polygon);
            Assert.True(canvas.SubmitCoordinate("10,0").Success);
            var entity = Assert.Single(owner.ActiveDrawing!.Entities);
            Assert.Equal(EntityKind.Polyline, entity.Kind);
            Assert.Equal(5, entity.Points.Count);
            Assert.Equal(10, entity.Points[0].X, 9);
            Assert.Equal(-10, entity.Points[0].Y, 9);
            Click(window, ButtonFor("Modify"));
            Click(window, ButtonFor("Select"));
            Assert.False(options.IsVisible);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task ArrayRibbonChangesPatternCountsAndPlacementWithoutEditingTheSources() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        owner.NewTemporaryDrawing();
        try
        {
            owner.RunScript("LINE 10,0 20,0\nSELECT ALL");
            var drawing = owner.ActiveDrawing!;
            window.UpdateLayout();
            var canvas = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            Click(window, ButtonFor("Modify"));
            window.UpdateLayout();
            var before = canvas.Bounds;
            Click(window, ButtonFor("Array"));
            window.UpdateLayout();
            Assert.Equal(before, canvas.Bounds);
            var options = window.FindControl<Border>("ArrayOptions")!;
            var picker = window.FindControl<ComboBox>("PatternPicker")!;
            var count = window.FindControl<TextBox>("ArrayCountInput")!;
            var rows = window.FindControl<TextBox>("ArrayRowsInput")!;
            var sweep = window.FindControl<TextBox>("ArraySweepInput")!;
            Assert.True(options.IsEffectivelyVisible);
            Assert.Equal(ArrayMode.Linear, picker.SelectedItem);
            Assert.False(sweep.IsVisible);
            Assert.False(rows.IsVisible);
            picker.SelectedItem = ArrayMode.Rectangular;
            count.Text = "3";
            rows.Text = "2";
            Assert.True(rows.IsVisible);
            Assert.Equal(new ArrayPattern(ArrayMode.Rectangular, 3, 2), owner.Commands.Pattern);
            Assert.True(canvas.SubmitCoordinate("0,0").Success);
            Assert.True(canvas.SubmitCoordinate("@20,-10").Success);
            Assert.Equal(6, drawing.Entities.Count);
            Assert.Equal(new CadPoint(50, -10), drawing.Entities[^1].Points[0]);
            Assert.False(options.IsVisible);
            owner.UndoCommand.Execute(null);
            Assert.Single(drawing.Entities);
            owner.Commands.Execute("SELECT ALL");
            Click(window, ButtonFor("Array"));
            picker.SelectedItem = ArrayMode.Circular;
            window.UpdateLayout();
            Assert.Equal(before, canvas.Bounds);
            Assert.True(sweep.IsVisible);
            Assert.False(rows.IsVisible);
            sweep.Text = "0";
            Assert.False(canvas.SubmitCoordinate("0,0").Success);
            Assert.Single(drawing.Entities);
            sweep.Text = "-180";
            Assert.True(canvas.SubmitCoordinate("0,0").Success);
            Assert.Equal(3, drawing.Entities.Count);
            window.UpdateLayout();
            Assert.Equal(before, canvas.Bounds);
            Assert.Equal(-10, drawing.Entities[1].Points[0].Y, 8);
            Assert.Equal("Select", owner.ActiveTool);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task JoinAndExplodeRibbonCommandsSupportPreselectionAndConfirmation() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.RunScript("LINE -50,0 0,0\nLINE 0,0 50,0\nSELECT ALL");
            var drawing = owner.ActiveDrawing!;
            window.UpdateLayout();
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            Click(window, ButtonFor("Modify"));
            Click(window, ButtonFor("Join"));
            Assert.Equal(EntityKind.Polyline, Assert.Single(drawing.Entities).Kind);
            Assert.False(owner.HasSelection);
            Click(window, ButtonFor("Explode"));
            Assert.True(owner.Commands.IsSelectingTargets);
            Click(window, window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible));
            Assert.Equal(1, owner.SelectedEntityCount);
            Assert.Single(drawing.Entities);
            Press(window, PhysicalKey.Enter);
            Assert.Equal("Select", owner.ActiveTool);
            Assert.Equal(2, drawing.Entities.Count);
            Assert.All(drawing.Entities, e => Assert.Equal(EntityKind.Line, e.Kind));
            owner.UndoCommand.Execute(null);
            Assert.Equal(EntityKind.Polyline, Assert.Single(drawing.Entities).Kind);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task SelectAndItsDropdownShareOneEdgeAtEveryScale() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        owner.SelectedRibbonTab = "Modify";
        window.UpdateLayout();
        var select = window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Classes.Contains("ribbon-command") && AutomationProperties.GetName(b) == "Select");
        var dropdown = window.FindControl<Button>("SelectionOptionsButton")!;
        foreach (var scale in new[] { 1, 1.25, 1.5, 2 })
        {
            window.SetRenderScaling(scale);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(select.Bounds.Width > 0);
            Assert.Equal(select.Bounds.Right, dropdown.Bounds.Left, 6);
        }
    });

    [Fact]
    public Task QuickSelectionMenuAndCanvasShortcutsKeepFocusAndRespectEditors() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            var drawing = owner.ActiveDrawing!;
            var layer = drawing.Layers[0].Id;
            var line = new DrawingEntity { LayerId = layer, Points = [new(0, 0), new(10, 0)] };
            var second = new DrawingEntity { LayerId = layer, Points = [new(0, 10), new(10, 10)] };
            var circle = new DrawingEntity { LayerId = layer, Kind = EntityKind.Circle, Points = [new(5, 5)], Radius = 2 };
            drawing.Entities.AddRange([line, second, circle]);
            owner.SelectedRibbonTab = "Modify";
            window.UpdateLayout();
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
            var arrow = window.FindControl<Button>("SelectionOptionsButton")!;
            var menu = Assert.IsType<MenuFlyout>(arrow.Flyout);
            MenuItem Row(string name) => menu.Items.OfType<MenuItem>().Single(i => i.Header as string == name);
            void Shortcut(PhysicalKey key, bool shift = false)
            {
                var modifiers = RawInputModifiers.Control | (shift ? RawInputModifiers.Shift : RawInputModifiers.None);
                window.KeyPressQwerty(key, modifiers);
                window.KeyReleaseQwerty(key, modifiers);
            }

            Click(window, arrow);
            Assert.False(Row("Same type").IsEnabled);
            Assert.False(Row("Previous selection").IsEnabled);
            Assert.Equal(Key.A, Row("Select all visible").InputGesture?.Key);
            Click(window, Row("Select last object"));
            Dispatcher.UIThread.RunJobs();
            Assert.True(viewport.IsFocused);
            Assert.Equal(circle.Id, Assert.Single(owner.Commands.Selection));
            Shortcut(PhysicalKey.I);
            Assert.True(owner.Commands.Selection.SetEquals([line.Id, second.Id]));
            Assert.Equal(2, owner.SelectedEntityCount);
            Shortcut(PhysicalKey.A, shift: true);
            Assert.False(owner.HasSelection);
            Shortcut(PhysicalKey.P, shift: true);
            Assert.Equal(2, owner.SelectedEntityCount);
            Shortcut(PhysicalKey.A);
            Assert.Equal(3, owner.SelectedEntityCount);
            owner.UpdateSelection([line.Id]);
            Click(window, arrow);
            Assert.True(Row("Same type").IsEnabled);
            Click(window, Row("Same type"));
            Dispatcher.UIThread.RunJobs();
            Assert.True(owner.Commands.Selection.SetEquals([line.Id, second.Id]));
            var input = window.FindControl<TextBox>("CoordinateInput")!;
            input.Focus();
            input.Text = "draft";
            Shortcut(PhysicalKey.A);
            Assert.Equal("draft", input.SelectedText);
            Assert.Equal(2, owner.SelectedEntityCount);
            Assert.False(owner.HasUnsavedWork);
            Assert.False(owner.Commands.CanUndo);

            input.Text = "";
            window.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.I, KeyModifiers.Control),
                Command = owner.SelectToolCommand,
                CommandParameter = "Line"
            });
            Click(window, arrow);
            Assert.Null(Row("Invert selection").InputGesture);
            menu.Hide();
            Dispatcher.UIThread.RunJobs();
            viewport.Focus();
            Shortcut(PhysicalKey.I);
            Assert.Equal("Line", owner.ActiveTool);
            Assert.Equal(2, owner.SelectedEntityCount);
            Click(window, viewport);
            var start = owner.Commands.Anchor;
            Assert.NotNull(start);
            Shortcut(PhysicalKey.A);
            Assert.Equal(start, owner.Commands.Anchor);
            Assert.Equal(2, owner.SelectedEntityCount);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task ToolFirstRibbonUpdatesSelectionAndOnlyErasesOnConfirmation() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            var drawing = owner.ActiveDrawing!;
            var line = new DrawingEntity { LayerId = drawing.Layers[0].Id, Points = [new(-50, 0), new(50, 0)] };
            drawing.Entities.Add(line);
            window.UpdateLayout();
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            Click(window, ButtonFor("Modify"));
            Click(window, ButtonFor("Move"));
            Assert.True(owner.Commands.IsSelectingTargets);
            Click(window, viewport);
            Assert.Equal(1, owner.SelectedEntityCount);
            Assert.NotNull(owner.PropertyEditor);
            Assert.False(owner.HasUnsavedWork);
            Press(window, PhysicalKey.Space);
            Assert.False(owner.Commands.IsSelectingTargets);
            Assert.Equal("Pick base point", viewport.ToolHint);
            Press(window, PhysicalKey.Escape);
            Press(window, PhysicalKey.Escape);
            Assert.False(owner.HasSelection);

            Click(window, ButtonFor("Erase"));
            Click(window, viewport);
            Assert.Equal("Erase", owner.ActiveTool);
            Assert.Single(drawing.Entities);
            Assert.False(owner.HasUnsavedWork);
            Press(window, PhysicalKey.Escape);
            Assert.False(owner.HasSelection);
            Assert.Equal("Select", owner.ActiveTool);
            Assert.False(owner.Commands.CanUndo);
            Click(window, ButtonFor("Erase"));
            Click(window, viewport);
            Press(window, PhysicalKey.Enter);
            Assert.Empty(drawing.Entities);
            Assert.True(owner.HasUnsavedWork);
            Assert.Equal("Select", owner.ActiveTool);
            owner.UndoCommand.Execute(null);
            Assert.Equal(line.Id, Assert.Single(drawing.Entities).Id);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task GripPlacementUpdatesPropertiesAndDirtyStateOnlyAfterCommit() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            var drawing = owner.ActiveDrawing!;
            var circle = new DrawingEntity
            {
                Kind = EntityKind.Circle,
                LayerId = drawing.Layers[0].Id,
                Radius = 50,
                Points = [new(0, 0)]
            };
            drawing.Entities.Add(circle);
            owner.UpdateSelection([circle.Id]);
            window.UpdateLayout();
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
            var grip = center + new Point(50, 0);
            window.MouseMove(grip);
            window.MouseDown(grip, MouseButton.Left);
            window.MouseUp(grip, MouseButton.Left);
            window.KeyTextInput("72");
            Assert.Equal("72", owner.CoordinateInputText);
            Assert.False(owner.HasUnsavedWork);
            Assert.Equal(50, circle.Radius);
            Press(window, PhysicalKey.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.True(owner.HasUnsavedWork);
            Assert.Equal("", owner.CoordinateInputText);
            Assert.False(viewport.HasPointTarget);
            Assert.Equal(72, circle.Radius);
            Assert.Equal("144", owner.PropertyEditor!.Fields.Single(f => f.Property.Key == "DIAMETER").Property.Value);
            owner.UndoCommand.Execute(null);
            Assert.Equal(50, circle.Radius);
            Assert.True(owner.HasSelection);
            Assert.False(owner.Commands.CanUndo);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EscapeInPropertiesCancelsAnyEditBeforeThePendingMove(bool editRadius) => InWorkspace((window, owner, _) =>
    {
        var drawing = owner.ActiveDrawing!;
        var circle = new DrawingEntity
        {
            Kind = EntityKind.Circle,
            LayerId = drawing.Layers[0].Id,
            Points = [new(0, 0), new(50, 0)],
            Radius = 50
        };
        drawing.Entities.Add(circle);
        owner.UpdateSelection([circle.Id]);
        owner.SelectToolCommand.Execute("Move");
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Click(window, viewport);
        var anchor = owner.Commands.Anchor;
        Assert.NotNull(anchor);

        var radius = window.GetVisualDescendants().OfType<TextBox>()
            .Single(box => box.IsEffectivelyVisible && box.DataContext is PropertyInput input && input.Property.Key == "RADIUS");
        Click(window, radius);
        if (editRadius)
        {
            radius.SelectAll();
            window.KeyTextInput("72");
            Assert.True(owner.PropertyEditor!.Pending);
            Press(window, PhysicalKey.Escape);
            Assert.Equal("50", radius.Text);
            Assert.Equal(anchor, owner.Commands.Anchor);
        }

        Assert.True(radius.IsFocused);
        Assert.False(owner.PropertyEditor!.Pending);
        Press(window, PhysicalKey.Escape);
        Assert.False(owner.Commands.HasPendingInput);
        Assert.Equal("Move", owner.ActiveTool);
        Assert.False(owner.Commands.CanUndo);
    });

    [Fact]
    public Task PropertyPanelPreviewsExpressionsAndCommitsOnlyOnApply() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.NewTemporaryDrawing();
        try
        {
            var drawing = owner.ActiveDrawing!;
            var circle = new DrawingEntity
            {
                Kind = EntityKind.Circle,
                LayerId = drawing.Layers[0].Id,
                Points = [new(0, 0), new(50, 0)],
                Radius = 50
            };
            drawing.Entities.Add(circle);
            owner.UpdateSelection([circle.Id]);
            owner.Commands.Execute("LET pitch = 30");
            window.UpdateLayout();
            var panel = window.GetVisualDescendants().OfType<EntityPropertiesPanel>().Single(p => p.IsEffectivelyVisible);
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
            TextBox Field(string key) => panel.GetVisualDescendants().OfType<TextBox>()
                .Single(box => box.DataContext is PropertyInput input && input.Property.Key == key);
            var radius = Field("RADIUS");
            radius.Focus();
            radius.SelectAll();
            window.KeyTextInput("pitch * 3");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(90, Assert.Single(viewport.PropertyPreview!).Radius);
            Assert.Equal("180", Field("DIAMETER").Text);
            Assert.Equal(50, circle.Radius);
            Assert.False(owner.HasUnsavedWork);
            Assert.False(owner.Commands.CanUndo);
            OpenEditorMenu(window, radius);
            Press(window, PhysicalKey.Escape);
            Assert.False(radius.ContextFlyout!.IsOpen);
            Assert.Equal(90, Assert.Single(viewport.PropertyPreview!).Radius);
            Press(window, PhysicalKey.Escape);
            Assert.Empty(viewport.PropertyPreview!);
            Assert.Equal("50", radius.Text);
            Assert.True(owner.HasSelection);
            radius.Text = "-1";
            Press(window, PhysicalKey.Enter);
            Assert.NotNull(owner.PropertyEditor!.Error);
            Assert.Equal(owner.PropertyEditor.Error, AutomationProperties.GetHelpText(radius));
            Assert.Contains("invalid", radius.Classes);
            Assert.DoesNotContain("invalid", Field("DIAMETER").Classes);
            Assert.Equal(50, circle.Radius);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var scroll = radius.FindAncestorOfType<ScrollViewer>()!;
            Assert.InRange(radius.TranslatePoint(default, scroll)!.Value.Y, 0, scroll.Bounds.Height - radius.Bounds.Height);
            Assert.False(panel.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Apply").IsEffectivelyEnabled);
            radius.Text = "pitch + 5";
            Assert.DoesNotContain("invalid", radius.Classes);
            Press(window, PhysicalKey.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(35, circle.Radius);
            Assert.True(owner.HasUnsavedWork);
            Assert.True(owner.HasSelection);
            Assert.Equal("70", Field("DIAMETER").Text);
            Assert.Empty(viewport.PropertyPreview!);
            owner.UndoCommand.Execute(null);
            Assert.Equal(50, circle.Radius);
            window.UpdateLayout();
            Assert.Equal("50", Field("RADIUS").Text);
            Assert.True(viewport.PropertyPreview is null or { Count: 0 });
            owner.RedoCommand.Execute(null);
            Assert.Equal(35, circle.Radius);
            owner.UpdateSelection([]);
            Assert.Null(owner.PropertyEditor);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task PropertyPanelFollowsSelectionAndCancelsStalePreviews() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.RunScript("CIRCLE 0,0 20\nLAYER CREATE Other\nCIRCLE 40,0 10\nSELECT ALL");
            window.UpdateLayout();
            var editor = owner.PropertyEditor!;
            var radius = editor.Fields.Single(f => f.Property.Key == "RADIUS");
            Assert.Null(radius.Property.Value);
            Assert.Null(editor.Layer);
            radius.Value = "11";
            Assert.Equal(2, editor.Preview.Count);
            editor.Apply();
            var objects = owner.ActiveDrawing!.Entities;
            Assert.All(objects, e => Assert.Equal(11, e.Radius));
            owner.UpdateSelection([objects[0].Id]);
            var first = owner.PropertyEditor!;
            first.Layer = "Other";
            Assert.Equal(objects[1].LayerId, Assert.Single(first.Preview).LayerId);
            owner.UpdateSelection([objects[1].Id]);
            first.Apply();
            Assert.NotEqual(objects[0].LayerId, objects[1].LayerId);
            Assert.Equal("Other", owner.PropertyEditor!.Layer);
            Assert.Empty(owner.PropertyEditor.Preview);
            var module = owner.ViewportModules.Single(m => m.IsProperties);
            owner.RemoveViewportModuleCommand.Execute(module);
            Assert.Null(owner.PropertyEditor);
            owner.AddViewportModuleCommand.Execute("Properties");
            Assert.NotNull(owner.PropertyEditor);
            window.UpdateLayout();
            var panel = window.GetVisualDescendants().OfType<EntityPropertiesPanel>().Single(p => p.IsEffectivelyVisible);
            var picker = panel.FindControl<ComboBox>("LayerPicker")!;
            Assert.Equal("Other", picker.SelectedItem);
            picker.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Assert.True(owner.PropertyEditor.Pending);
            Click(window, panel.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Apply"));
            Assert.Equal(objects[0].LayerId, objects[1].LayerId);
            owner.Layers[0].IsLocked = true;
            owner.UpdateSelection([objects[0].Id]);
            window.UpdateLayout();
            Assert.False(owner.PropertyEditor!.Editable);
            Assert.False(picker.IsEffectivelyVisible);
            var inputs = panel.GetVisualDescendants().OfType<TextBox>().Where(b => b.DataContext is PropertyInput).ToArray();
            Assert.Equal(4, inputs.Length);
            Assert.All(inputs, b => Assert.False(b.IsEffectivelyEnabled));
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task InspectionReportDisplaysScriptResultsWithoutCreatingEdits() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var button = window.FindControl<Button>("ShowReport")!;
        Assert.False(button.IsVisible);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        input.Focus();
        input.Text = "MEASURE DISTANCE 0,0 3,4\nVALIDATE";
        Press(window, PhysicalKey.Enter);
        Dispatcher.UIThread.RunJobs();
        Assert.True(button.IsVisible);
        Assert.False(owner.HasUnsavedWork);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Click(window, button);
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        Assert.True(flyout.IsOpen);
        var content = Assert.IsType<StackPanel>(flyout.Content);
        var report = Assert.Single(content.Children.OfType<TextBox>());
        Assert.True(report.IsReadOnly);
        Assert.Contains("Line 1 · 5", report.Text);
        Assert.Contains("Line 2 · 0 entities", report.Text);
        report.Focus();
        report.SelectAll();
        var commands = OpenEditorMenu(window, report).GetVisualDescendants().OfType<MenuItem>().ToArray();
        Assert.True(commands.Single(i => i.InputGesture?.Key == Key.C).IsEffectivelyEnabled);
        Assert.DoesNotContain(commands, i => i.InputGesture?.Key is Key.X or Key.V && i.IsEffectivelyEnabled);
        Press(window, PhysicalKey.Escape);
        Assert.True(flyout.IsOpen);
        flyout.Hide();
        Assert.True(owner.TryExecuteTextCommand("LINE 0,0 2,2"));
        Assert.False(button.IsVisible);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task CommandBarCalculatesWithoutDirtyingAndAppliesExpressionsToPointerInput() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        void Submit(string text)
        {
            input.Focus();
            input.Text = text;
            Press(window, PhysicalKey.Enter);
            Dispatcher.UIThread.RunJobs();
        }

        Submit("POINT A = (0,0)");
        Submit("CALC MIDPOINT(A,(2,4))");
        Assert.Equal("(1,2)", owner.StatusText);
        Submit("LET span = 5 * 2");
        Submit("CALC span / 4");
        Assert.Equal("2.5", owner.StatusText);
        Submit("VARS");
        Assert.Contains("span = 10", owner.StatusText);
        Submit("LET span = 9\nCALC span * 3");
        Assert.StartsWith("27", owner.StatusText);
        Assert.False(owner.HasUnsavedWork);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Submit("LINE");
        Submit("A");
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        window.MouseMove(viewer.TranslatePoint(new Point(viewer.Bounds.Width * .75, viewer.Bounds.Height * .5), window)!.Value);
        Submit("span / 0");
        Assert.Contains("Division by zero", owner.StatusText);
        Assert.Equal("span / 0", input.Text);
        Submit("span / 2");
        var line = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(5, double.Hypot(line.Points[1].X, line.Points[1].Y), 10);
        Assert.True(owner.HasUnsavedWork);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task MultilineCommandBarRetainsTheWholeFailedScriptAndCommitsOnceOnRetry() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        input.Focus();
        window.Clipboard!.SetTextAsync("L 0,0 1,0\n# skip\nCIRCLE 0,0 -1\nSELECT LAST").GetAwaiter().GetResult();
        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.V, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("SELECT LAST", input.Text);
        Assert.False(owner.HasUnsavedWork);
        Press(window, PhysicalKey.Enter);
        Assert.Equal(0, owner.EntityCount);
        Assert.False(owner.HasUnsavedWork);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Assert.StartsWith("Line 3", owner.StatusText);
        Assert.False(owner.HasSelection);
        Assert.Equal("L 0,0 1,0\n# skip\nCIRCLE 0,0 -1\nSELECT LAST", input.Text);
        Assert.Equal("CIRCLE 0,0 -1", input.SelectedText);
        input.Text = input.Text!.Replace("-1", "5");
        Press(window, PhysicalKey.Enter);
        Assert.Empty(input.Text!);
        Assert.True(owner.HasSelection);
        Assert.Equal(2, owner.EntityCount);
        owner.UndoCommand.Execute(null);
        Assert.Equal(0, owner.EntityCount);
        Assert.False(owner.HasSelection);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Assert.True(owner.RedoCommand.CanExecute(null));
        owner.RedoCommand.Execute(null);
        Assert.Equal(2, owner.EntityCount);
        Assert.False(owner.RedoCommand.CanExecute(null));
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task ShiftEnterAddsALineAndScriptsCanRunWithoutAViewer() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        owner.RemoveViewportModuleCommand.Execute(owner.ViewportModules.Single(item => item.IsViewer));
        window.UpdateLayout();
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        input.Focus();
        input.Text = "L 0,0 1,1";
        input.CaretIndex = input.Text.Length;
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.Shift);
        Assert.EndsWith("\n", input.Text);
        Assert.Equal(0, owner.EntityCount);
        input.Text += "GRID OFF";
        Press(window, PhysicalKey.Enter);
        Assert.False(owner.GridVisible);
        Assert.Equal(1, owner.EntityCount);
        Assert.True(owner.TryExecuteTextCommand("SELECT ALL\nCOPY @1,2"));
        Assert.Equal(2, owner.EntityCount);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task ScriptEditorRollsBackOnFailureThenRefreshesTheWorkspaceOncePerTransaction() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        Click(window, window.FindControl<ToggleButton>("ScriptToggle")!);
        var panel = window.FindControl<ScriptPanel>("Scripts")!;
        var editor = panel.FindControl<TextBox>("Editor")!;
        var run = panel.FindControl<Button>("RunScript")!;
        var before = owner.ViewportRevision;
        var marker = panel.FindControl<IconPath>("UnsavedMarker")!;
        Assert.False(marker.IsVisible);
        editor.Text = "LAYER CREATE Compass\nC 0,0 5\nGRID OFF\nLAYER CREATE Edges\nBAD\nSELECT LAST";
        Click(window, run);
        Assert.True(marker.IsEffectivelyVisible);
        Assert.Same(window.FindResource("DfUnsaved"), marker.Data);
        Assert.False(owner.HasUnsavedWork);
        Assert.Equal(before, owner.ViewportRevision);
        Assert.True(owner.GridVisible);
        Assert.Single(owner.Layers);
        Assert.False(owner.HasSelection);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Assert.Equal("BAD", editor.SelectedText);
        Assert.Contains("invalid", editor.Classes);
        Assert.Equal(panel.FindControl<TextBlock>("Feedback")!.Text, AutomationProperties.GetHelpText(editor));
        Assert.False(panel.FindControl<Button>("ResumeScript")!.IsVisible);

        editor.SelectedText = "L 0,0 5,0";
        Assert.DoesNotContain("invalid", editor.Classes);
        Click(window, run);
        Assert.True(owner.HasUnsavedWork);
        Assert.Equal(before + 1, owner.ViewportRevision);
        Assert.Equal(3, owner.Layers.Count);
        Assert.Equal("Edges", owner.ActiveLayer!.Name);
        Assert.False(owner.GridVisible);
        Assert.Equal(2, owner.EntityCount);
        Assert.True(owner.EraseCommand.CanExecute(null));
        Assert.True(owner.UndoCommand.CanExecute(null));
        owner.UndoCommand.Execute(null);
        Assert.Equal(before + 2, owner.ViewportRevision);
        Assert.Same(owner.ActiveLayer, Assert.Single(owner.Layers));
        Assert.True(owner.GridVisible);
        Assert.False(owner.HasSelection);
        Assert.False(owner.EraseCommand.CanExecute(null));
        Assert.Equal(0, owner.EntityCount);
        Assert.True(owner.RedoCommand.CanExecute(null));
        owner.RedoCommand.Execute(null);
        Assert.Equal(before + 3, owner.ViewportRevision);
        Assert.Equal(2, owner.EntityCount);
        Assert.Equal("Edges", owner.ActiveLayer!.Name);
        Assert.False(owner.GridVisible);
        Assert.False(owner.HasSelection);
        editor.Text = "";
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task ScriptEditorSelectsErrorsAndResumesWithoutRepeatingEarlierLines() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var toggle = window.FindControl<ToggleButton>("ScriptToggle")!;
        var panel = window.FindControl<ScriptPanel>("Scripts")!;
        Assert.False(panel.IsVisible);
        Click(window, toggle);
        Assert.True(panel.IsVisible);
        var editor = panel.FindControl<TextBox>("Editor")!;
        var resume = panel.FindControl<Button>("ResumeScript")!;
        var singleUndo = panel.FindControl<CheckBox>("SingleUndo")!;
        Assert.True(singleUndo.IsChecked);
        Click(window, singleUndo);
        Assert.False(singleUndo.IsChecked);
        editor.Focus();
        editor.Text = "LET offset = 5 * 2\r\nLAYER CREATE Compass\r\nL Edge = 0,0 1,1\r\nBAD\r\nSELECT Edge\r\nCOPY @offset,0";
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        Assert.True(owner.HasUnsavedWork);
        Assert.Equal("Compass", owner.ActiveLayer!.Name);
        Assert.Equal(1, owner.EntityCount);
        Assert.Equal("BAD", editor.SelectedText);
        Assert.True(resume.IsVisible);
        Assert.Equal("Resume at line 4", resume.Content);
        editor.SelectedText = "C END(Edge) 3";
        Dispatcher.UIThread.RunJobs();
        Click(window, resume);
        Assert.Equal(3, owner.EntityCount);
        Assert.Equal(new CadPoint(1, 1), owner.ActiveDrawing!.Entities[1].Points[0]);
        Assert.Equal(new CadPoint(10, 0), owner.ActiveDrawing!.Entities[^1].Points[0]);
        Assert.False(resume.IsVisible);
        Assert.False(owner.HasSelection);
        Assert.StartsWith("3 commands completed", owner.StatusText);
        Click(window, toggle);
        Assert.False(panel.IsVisible);
        Assert.Contains("C END(Edge) 3", editor.Text);
        editor.Text = "";
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task UnsavedScriptCanBeKeptWhenOpeningAnotherFileOrClosingTheWindow() => InWorkspace((window, owner, _) =>
    {
        var panel = window.FindControl<ScriptPanel>("Scripts")!;
        var toggle = window.FindControl<ToggleButton>("ScriptToggle")!;
        Click(window, toggle);
        var editor = panel.FindControl<TextBox>("Editor")!;
        editor.Text = "C 0,0 65";
        void CancelPrompt()
        {
            Dispatcher.UIThread.RunJobs();
            var prompt = Assert.Single(window.GetVisualDescendants().OfType<DatumForge.App.Views.UnsavedChangesDialog>());
            prompt.Close(DatumForge.App.Views.UnsavedChangesChoice.Cancel);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("C 0,0 65", editor.Text);
            Assert.True(window.IsVisible);
            Assert.False(owner.HasUnsavedWork);
        }
        Click(window, panel.FindControl<Button>("OpenScript")!);
        CancelPrompt();
        Click(window, toggle);
        window.Close();
        CancelPrompt();
        editor.Text = "";
    });

    [Fact]
    public Task SingleLineCommandsUpdateTheActiveDrawingAndKeepErrorsEditable() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        void Submit(string text)
        {
            input.Focus();
            input.Text = text;
            Press(window, PhysicalKey.Enter);
            Dispatcher.UIThread.RunJobs();
        }

        Submit("circle 0,0 R-1");
        Assert.False(owner.HasUnsavedWork);
        Assert.Equal("circle 0,0 R-1", input.Text);
        Assert.Contains("positive", owner.StatusText);
        Submit("layer create \"Outer edges\" color #46D9F0");
        Assert.Equal("Outer edges", owner.ActiveLayer!.Name);
        Assert.Equal(2, owner.Layers.Count);
        Assert.True(owner.HasUnsavedWork);
        Submit("CIRCLE 0,0 R65");
        Assert.Empty(input.Text!);
        var circle = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(owner.ActiveLayer.Layer.Id, circle.LayerId);
        Assert.Equal(65, circle.Radius);
        Submit("select last");
        Assert.True(owner.EraseCommand.CanExecute(null));
        Assert.Equal(circle.Id, Assert.Single(viewer.CommandEngine!.Selection));
        viewer.ClearSelection();
        Assert.False(owner.HasSelection);
        Click(window, viewer);
        Submit("sel all");
        Submit("copy @180,0");
        Assert.Equal(2, owner.EntityCount);
        Assert.False(owner.HasSelection);
        Assert.Equal(new CadPoint(180, 0), owner.ActiveDrawing.Entities[1].Points[0]);
        owner.UndoCommand.Execute(null);
        Assert.Equal(1, owner.EntityCount);
        Submit("layer current \"Layer 0\"");
        Assert.Equal("Layer 0", owner.ActiveLayer.Name);
        Submit("text 0,75 \"Step 1\" height 9");
        Assert.Equal("Step 1", owner.ActiveDrawing.Entities[1].Text);
        Assert.Equal(9, owner.ActiveDrawing.Entities[1].TextHeight);
        Assert.Equal("Select", owner.ActiveTool);
        Assert.Null(viewer.ReferenceText);
        owner.RemoveViewportModuleCommand.Execute(owner.ViewportModules.Single(item => item.IsViewer));
        Submit("L -65,0 65,0");
        Assert.Equal(3, owner.EntityCount);
        Assert.True(owner.TryExecuteTextCommand("grid off"));
        Assert.False(owner.GridVisible);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task PolylineShortcutsInCommandBarOnlyActOnAnEmptyField() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        input.Focus();
        foreach (var value in new[] { "PL", "0,0", "10,0", "20,5" })
        {
            input.Text = value;
            Press(window, PhysicalKey.Enter);
        }
        input.Text = "x";
        input.CaretIndex = 1;
        Press(window, PhysicalKey.Backspace);
        Assert.Empty(input.Text!);
        Assert.Equal(3, owner.Commands.Vertices.Count);
        Press(window, PhysicalKey.Backspace);
        Assert.Equal(2, owner.Commands.Vertices.Count);
        input.Text = "@0,5";
        Press(window, PhysicalKey.Enter);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.Control);
        Assert.Equal([new CadPoint(0, 0), new(10, 0), new(10, 5), new(0, 0)],
            Assert.Single(owner.ActiveDrawing!.Entities).Points);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task CommandHistoryRestoresDraftAndKeepsScriptsLabelsAndTabsSeparate() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        void ToggleFocus()
        {
            window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control);
            window.KeyReleaseQwerty(PhysicalKey.L, RawInputModifiers.Control);
        }
        void Submit(string text)
        {
            input.Text = text;
            Press(window, PhysicalKey.Enter);
            Dispatcher.UIThread.RunJobs();
        }

        viewer.Focus();
        ToggleFocus();
        Assert.True(input.IsFocused);
        Submit("line 0,0 20,0");
        Submit("circle 5,5 R2");
        Submit("invalid");
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("circle 5,5 R2", input.Text);
        Assert.Equal(input.Text!.Length, input.CaretIndex);
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("line 0,0 20,0", input.Text);
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("invalid", input.Text);
        Assert.Equal(2, owner.EntityCount);
        input.Text = "line 0,0 5,5\nline 0,0 10,10";
        Press(window, PhysicalKey.ArrowUp);
        Assert.Contains('\n', input.Text!);
        Press(window, PhysicalKey.Enter);
        Submit("text");
        Submit("1,2");
        input.Text = "Label";
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("Label", input.Text);
        Press(window, PhysicalKey.Enter);
        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal("1,2", input.Text);
        input.Text = "";
        ToggleFocus();
        Assert.True(viewer.IsFocused);
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        input.Focus();
        Press(window, PhysicalKey.ArrowUp);
        Assert.Empty(input.Text!);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
        window.UpdateLayout();
        Click(window, window.FindControl<Button>("HistoryButton")!);
        Dispatcher.UIThread.RunJobs();
        var item = window.GetVisualDescendants().OfType<MenuItem>()
            .Single(i => i.Header is TextBlock { Text: "circle 5,5 R2" });
        Assert.Equal(input.FontFamily, Assert.IsType<TextBlock>(item.Header).FontFamily);
        Click(window, item);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("circle 5,5 R2", input.Text);
        Assert.True(input.IsFocused);
        Assert.Equal(5, owner.EntityCount);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task RibbonCanvasAndCommandBarShareOneSessionAndHistory() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        window.UpdateLayout();
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var input = window.FindControl<TextBox>("CoordinateInput")!;
        void Submit(string text)
        {
            input.Focus();
            input.Text = text;
            Press(window, PhysicalKey.Enter);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Same(owner.Commands, viewer.CommandEngine);
        owner.SelectToolCommand.Execute("Circle");
        Click(window, viewer);
        Assert.NotNull(owner.Commands.Anchor);
        Submit("-5");
        Assert.Equal("-5", input.Text);
        Assert.NotNull(owner.Commands.Anchor);
        Assert.False(owner.UndoCommand.CanExecute(null));
        Submit("65");
        Assert.Empty(input.Text!);
        Assert.Equal(65, Assert.Single(owner.ActiveDrawing!.Entities).Radius);
        Assert.True(owner.HasUnsavedWork);
        Submit("u");
        Assert.Empty(owner.ActiveDrawing.Entities);
        Assert.False(owner.UndoCommand.CanExecute(null));
        owner.RedoCommand.Execute(null);
        Assert.Single(owner.ActiveDrawing.Entities);
        Submit("t");
        Submit("10,20");
        Submit("undo");
        Assert.Equal("undo", owner.ActiveDrawing.Entities[1].Text);
        Assert.Equal(2, owner.EntityCount);
        Submit("pl");
        Submit("0,0");
        Submit("@0,10");
        Submit("");
        Assert.Equal(EntityKind.Polyline, owner.ActiveDrawing.Entities[2].Kind);
        Assert.Equal(3, owner.EntityCount);

        owner.RemoveViewportModuleCommand.Execute(owner.ViewportModules.Single(item => item.IsViewer));
        Submit("l");
        Submit("1,2");
        Press(window, PhysicalKey.Escape);
        Assert.Null(owner.Commands.Anchor);
        Assert.Equal("Line", owner.ActiveTool);
        Submit("2,3");
        Submit("@5,0");
        Assert.Equal([new CadPoint(2, 3), new(7, 3)], owner.ActiveDrawing.Entities[3].Points);
        owner.AddViewportModuleCommand.Execute("Viewer");
        window.UpdateLayout();
        var restored = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Assert.Same(owner.Commands, restored.CommandEngine);
        owner.UndoCommand.Execute(null);
        Assert.Equal(3, owner.EntityCount);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public async Task NewDrawingFromWelcomeOpensImmediatelyAndCtrlSFirstAsksForAFile()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch<bool>(async () =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.NewDrawing.");
            var store = new ProjectStore();
            var owner = new MainViewModel(store, new UserSettingsStore(directory.FullName));
            owner.UserSettings.Window.IsMaximized = false;
            var window = new DatumForge.App.Views.MainWindow { DataContext = owner };
            window.Show();
            try
            {
                var button = window.GetVisualDescendants().OfType<Button>()
                    .Single(b => AutomationProperties.GetName(b) == "New drawing");
                Click(window, button);
                Dispatcher.UIThread.RunJobs();
                Assert.Empty(window.OwnedWindows);
                var tab = Assert.Single(owner.DrawingTabs);
                Assert.True(tab.IsTemporary);
                Assert.Equal("Untitled 1", tab.Title);
                Assert.False(owner.HasUnsavedWork);
                Assert.Empty(owner.RecentDrawings);
                owner.AddLayerCommand.Execute(null);
                window.UpdateLayout();
                var marker = window.GetVisualDescendants().OfType<IconPath>()
                    .Single(p => AutomationProperties.GetName(p) == "Unsaved changes" && p.DataContext == tab);
                Assert.True(marker.IsEffectivelyVisible);
                Assert.NotNull(marker.Stroke);
                Assert.Equal("Untitled 1 (unsaved changes)", tab.Title);
                var item = marker.FindAncestorOfType<ListBoxItem>()!;
                Assert.Equal(tab.Title, ToolTip.GetTip(item));
                Assert.Equal(tab.Title, AutomationProperties.GetName(item));
                window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
                window.KeyReleaseQwerty(PhysicalKey.S, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                var dialog = window.GetVisualDescendants().OfType<DatumForge.App.Views.SaveDrawingDialog>().Single();
                var folder = dialog.FindControl<TextBox>("Folder")!;
                var create = dialog.FindControl<Button>("SaveFile")!;
                Assert.True(folder.IsEffectivelyVisible);
                folder.Text = "";
                Dispatcher.UIThread.RunJobs();
                Assert.False(create.IsEffectivelyEnabled);
                Assert.Contains("invalid", folder.Classes);
                Assert.DoesNotContain("invalid", dialog.FindControl<TextBox>("FileName")!.Classes);
                folder.Text = directory.FullName;
                dialog.FindControl<TextBox>("FileName")!.Text = "Sketch.dfdraw";
                Dispatcher.UIThread.RunJobs();
                Click(window, create);
                await owner.SaveCommand.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.True(owner.SelectedProjectTab!.IsLooseDrawings);
                Assert.False(owner.HasWarning);
                Assert.False(owner.HasUnsavedWork);
                Assert.Equal("Sketch", Assert.Single(owner.DrawingTabs).Title);
                Assert.False(marker.IsVisible);
                var saved = await store.LoadDrawingAsync(Path.Combine(directory.FullName, "Sketch.dfdraw"));
                Assert.Null(saved.ProjectId);
                Assert.Equal(owner.ActiveDrawing!.Id, saved.Id);
                Assert.Equal(2, saved.Layers.Count);
                Assert.Equal(saved.Layers[1].Id, saved.ActiveLayerId);
                Assert.False(tab.IsTemporary);
                Assert.Equal("Sketch", Assert.Single(owner.RecentDrawings).DisplayName);
                Assert.True(window.FindControl<Button>("AddDrawing")!.IsEffectivelyVisible);

                owner.SelectedProjectTab = owner.ProjectTabs[0];
                window.UpdateLayout();
                window.FindControl<RecentFilesPanel>("RecentFiles")!.FocusSearch();
                window.KeyTextInput("sket");
                Press(window, PhysicalKey.Enter);
                Assert.Same(tab, owner.SelectedDrawingTab);
                return true;
            }
            finally
            {
                window.Close();
                directory.Delete(true);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CancellingSaveAsDuringExitKeepsDrawingOpenUntilExplicitDiscard()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch<bool>(async () =>
        {
            var directory = Directory.CreateTempSubdirectory("DatumForge.Exit.");
            using var owner = new MainViewModel(new ProjectStore(), new UserSettingsStore(directory.FullName));
            var window = new DatumForge.App.Views.MainWindow { DataContext = owner };
            window.Show();
            try
            {
                owner.NewTemporaryDrawing();
                owner.AddLayerCommand.Execute(null);
                await owner.SaveRecoveryCopiesAsync();
                var draft = Assert.Single(Directory.GetFiles(Path.Combine(directory.FullName, "Temp"), "*.draft"));
                void TryExit(string choice)
                {
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                    var prompt = window.GetVisualDescendants().OfType<DatumForge.App.Views.UnsavedChangesDialog>().Single();
                    Click(window, prompt.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == choice));
                    Dispatcher.UIThread.RunJobs();
                }
                TryExit("Save");
                var saveAs = window.GetVisualDescendants().OfType<DatumForge.App.Views.SaveDrawingDialog>().Single();
                Click(window, saveAs.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Cancel"));
                Dispatcher.UIThread.RunJobs();
                Assert.True(window.IsVisible);
                Assert.True(owner.HasUnsavedWork);
                Assert.True(File.Exists(draft));
                TryExit("Discard");
                Assert.False(window.IsVisible);
                Assert.False(File.Exists(draft));
                return true;
            }
            finally
            {
                if (window.IsVisible) window.Close();
                owner.Dispose();
                directory.Delete(true);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public Task TemporaryDrawingClosePromptsOnlyAfterEditsAndRespectsCancellation() => InWorkspace((window, owner, _) =>
    {
        void CloseTab(string name)
        {
            window.UpdateLayout();
            Click(window, window.GetVisualDescendants().OfType<Button>()
                .Single(button => AutomationProperties.GetName(button) == $"Close {name}"));
            Dispatcher.UIThread.RunJobs();
        }

        void Choose(string choice)
        {
            var prompt = window.GetVisualDescendants().OfType<DatumForge.App.Views.UnsavedChangesDialog>().Single();
            Click(window, prompt.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == choice));
            Dispatcher.UIThread.RunJobs();
        }

        owner.NewTemporaryDrawing();
        CloseTab("Untitled 1");
        Assert.Empty(window.OwnedWindows);
        Assert.Single(owner.DrawingTabs);
        owner.NewTemporaryDrawing();
        owner.AddLayerCommand.Execute(null);
        CloseTab("Untitled 2");
        Choose("Cancel");
        Assert.Equal(2, owner.DrawingTabs.Count);
        CloseTab("Untitled 2");
        Choose("Save");
        var picker = window.GetVisualDescendants().OfType<DatumForge.App.Views.SaveDrawingDialog>().Single();
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(owner.HasUnsavedWork);
        Assert.Equal(2, owner.DrawingTabs.Count);
        CloseTab("Untitled 2");
        Choose("Discard");
        Assert.Single(owner.DrawingTabs);
        Assert.False(owner.HasUnsavedWork);
    });

    [Fact]
    public Task VertexButtonsUseThemedVectorChevronsAndNavigateThePolyline() => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            owner.RunScript("PL 0,0 45,35 90,0\nSELECT ALL");
            window.UpdateLayout();
            var panel = window.GetVisualDescendants().OfType<EntityPropertiesPanel>().Single(p => p.IsEffectivelyVisible);
            Button VertexButton(string name) => panel.GetVisualDescendants().OfType<Button>()
                .Single(b => AutomationProperties.GetName(b) == name);
            var previous = VertexButton("Previous vertex");
            var next = VertexButton("Next vertex");
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                Application.Current!.RequestedThemeVariant = theme;
                window.UpdateLayout();
                foreach (var button in new[] { previous, next })
                {
                    Assert.True(button.IsEffectivelyVisible);
                    Assert.Equal(AutomationProperties.GetName(button), ToolTip.GetTip(button));
                    var icon = Assert.IsType<IconPath>(button.Content);
                    Assert.Same(window.FindResource(button == previous ? "DfChevronLeft" : "DfChevronRight"), icon.Data);
                    Assert.Equal(new Size(16, 16), icon.Bounds.Size);
                    Assert.Equal(1.5, icon.StrokeThickness);
                    Assert.Equal(PenLineCap.Round, icon.StrokeLineCap);
                    Assert.Equal(PenLineJoin.Round, icon.StrokeJoin);
                    Assert.NotNull(icon.Stroke);
                    Assert.Same(button.Foreground, icon.Stroke);
                    var center = icon.TranslatePoint(icon.Data!.Bounds.Center, button)!.Value;
                    Assert.InRange(Math.Abs(center.X - button.Bounds.Width / 2), 0, 0.5);
                    Assert.InRange(Math.Abs(center.Y - button.Bounds.Height / 2), 0, 0.5);
                }
                Click(window, next);
                Assert.Equal(2, owner.PropertyEditor!.Vertex);
                Click(window, previous);
                Assert.Equal(1, owner.PropertyEditor.Vertex);
            }
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task ModuleAndLayoutIconsStayCenteredInTheirButtons() => InWorkspace((window, _, _) =>
    {
        var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToArray();
        foreach (var name in new[] { "Move module left", "Move module right", "Remove module", "Add layout" })
        {
            var matches = buttons.Where(button => AutomationProperties.GetName(button) == name).ToArray();
            Assert.NotEmpty(matches);
            foreach (var button in matches)
            {
                var icon = Assert.IsType<IconPath>(button.Content);
                Assert.NotNull(icon.Stroke);
                var center = icon.TranslatePoint(icon.Data!.Bounds.Center, button)!.Value;
                var expected = new Rect(button.Bounds.Size).Center;
                Assert.InRange(Math.Abs(center.X - expected.X), 0, 0.5);
                Assert.InRange(Math.Abs(center.Y - expected.Y), 0, 0.5);
            }
        }
    });

    [Fact]
    public Task RibbonIconsAlignWithTheirCommands() => InWorkspace((window, owner, _) =>
    {
        foreach (var tab in new[] { "File", "Insert", "Modify", "Annotate", "Drafting", "View" })
        {
            owner.SelectedRibbonTab = tab;
            window.UpdateLayout();
            var icons = window.GetVisualDescendants().OfType<IconPath>()
                .Where(icon => icon.IsEffectivelyVisible && icon.Classes.Contains("ribbon-icon")).ToArray();
            Assert.NotEmpty(icons);
            foreach (var icon in icons)
            {
                var button = icon.FindAncestorOfType<Button>()!;
                Assert.NotNull(icon.Stroke);
                Assert.Same(button.Foreground, icon.Stroke);
                Assert.Equal(new Size(24, 24), icon.Bounds.Size);
                Assert.Equal(1.6, icon.StrokeThickness);
                var center = icon.TranslatePoint(icon.Data!.Bounds.Center, button)!.Value;
                Assert.InRange(Math.Abs(center.X - button.Bounds.Width / 2), 0, 1);
                Assert.InRange(Math.Abs(icon.Data.Bounds.Center.Y - icon.Bounds.Height / 2), 0, 1);
                Assert.True(new Rect(icon.Bounds.Size).Contains(icon.Data.Bounds));
            }
        }
    });

    [Theory]
    [InlineData("Rotate", "RotationPivotButton", "Pick the rotation pivot", "-45", "Rotation  -45°")]
    [InlineData("Scale", "ScalePivotButton", "Pick the scaling pivot", "0.5", "Scale  0.5×")]
    public Task RotateAndScaleMenusPickASnappedCornerThenReturnToTheSelectionCenter(
        string tool, string menuButton, string prompt, string measurement, string hint) => InWorkspace((window, owner, _) =>
    {
        owner.NewTemporaryDrawing();
        try
        {
            window.UpdateLayout();
            var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
            Button ButtonFor(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => b.CommandParameter as string == name);
            void Pick(int x, int y)
            {
                var center = viewport.TranslatePoint(new Rect(viewport.Bounds.Size).Center, window)!.Value;
                var point = center + new Vector(x, -y);
                window.MouseMove(point);
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }
            void Choose(string label)
            {
                var button = window.FindControl<Button>(menuButton)!;
                Click(window, button);
                Dispatcher.UIThread.RunJobs();
                var menu = Assert.IsType<MenuFlyout>(button.Flyout);
                Click(window, menu.Items.OfType<MenuItem>().Single(item => item.Header as string == label));
            }

            Click(window, ButtonFor("Insert"));
            Click(window, ButtonFor("Rectangle"));
            Pick(-125, -100);
            Pick(125, 25);
            Click(window, ButtonFor("Modify"));
            Click(window, ButtonFor("Select"));
            Pick(-50, 25);
            var rectangle = Assert.Single(owner.ActiveDrawing!.Entities);
            var original = rectangle.Points.ToArray();
            Choose($"{tool} around point");
            Assert.Null(owner.Commands.Pivot);
            Pick(-123, -98);
            Assert.Equal(original[0], owner.Commands.Pivot);
            Assert.Equal("Pivot  (-125,-100)", viewport.ReferenceText);
            Assert.False(owner.Commands.CanMeasure);
            Press(window, PhysicalKey.Escape);
            Assert.Null(owner.Commands.Pivot);
            Assert.Equal(prompt, viewport.ToolHint);

            Pick(-123, -98);
            Pick(124, -101);
            Assert.Equal(original[1], owner.Commands.Anchor);
            Assert.True(owner.Commands.CanMeasure);
            window.KeyTextInput(measurement);
            Assert.Equal(hint, viewport.ToolHint);
            Choose($"{tool} around center");
            Assert.Equal(new CadPoint(0, -37.5), owner.Commands.Pivot);
            Assert.Null(owner.Commands.Anchor);
            Assert.True(string.IsNullOrEmpty(viewport.CommandText));
            Assert.Equal(original, rectangle.Points);

            Choose($"{tool} around point");
            Pick(-123, -98);
            Pick(124, -101);
            EntityTransformRequestedEventArgs? edit = null;
            viewport.TransformRequested += (_, args) => edit = args;
            if (tool == "Rotate")
            {
                Pick(-125, 150);
                Assert.Equal(original[0], edit!.RotationPivot);
                Assert.Equal(-125, rectangle.Points[1].X, 8);
                Assert.Equal(150, rectangle.Points[1].Y, 8);
            }
            else
            {
                Pick(250, -100);
                Assert.Equal(original[0], edit!.Pivot);
                Assert.Null(edit.RotationPivot);
                Assert.Equal(new CadPoint(250, 87.5), rectangle.Points[2]);
            }
            Assert.Equal(original[0], rectangle.Points[0]);
            Assert.Equal("Select", viewport.ActiveTool);
            Assert.False(owner.Commands.UsesPickedPivot);
            var transformed = rectangle.Points.ToArray();
            Button History(string name) => window.GetVisualDescendants().OfType<Button>()
                .Single(b => AutomationProperties.GetName(b) == name);
            Click(window, History("Undo"));
            Assert.Equal(original, rectangle.Points);
            Click(window, History("Redo"));
            Assert.Equal(transformed, rectangle.Points);
            if (tool == "Rotate") Pick(-125, 50);
            else Pick(0, -100);
            Click(window, ButtonFor(tool));
            Assert.Equal(tool == "Rotate" ? new CadPoint(-187.5, 25) : new CadPoint(62.5, -6.25), owner.Commands.Pivot);
        }
        finally { owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true); }
    });

    [Fact]
    public Task RotateIconStaysCenteredWithAnOddWidthLabel() => InWorkspace((window, owner, _) =>
    {
        owner.SelectedRibbonTab = "Modify";
        window.UpdateLayout();
        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.Classes.Contains("ribbon-command") && AutomationProperties.GetName(b) == "Rotate");
        var label = button.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("ribbon-command-label"));
        var icon = button.GetVisualDescendants().OfType<IconPath>().Single(i => i.Classes.Contains("ribbon-icon"));

        // Force both centering steps onto half pixels, independent of platform font metrics.
        label.Width = 33;
        window.UpdateLayout();
        var center = icon.TranslatePoint(icon.Data!.Bounds.Center, button)!.Value;
        Assert.InRange(Math.Abs(center.X - button.Bounds.Width / 2), 0, 1);
    });

    [Fact]
    public Task ProjectWarningIconStaysOnTheDrawingTabAfterDismissingTheBanner() => InWorkspace((window, owner, _) =>
    {
        var drawing = new DrawingDocument { Name = "Plan", ProjectId = Guid.NewGuid(), Layers = [new DrawingLayer()] };
        var tab = new DrawingTabViewModel(drawing, "Plan.dfdraw", true);
        owner.DrawingTabs.Add(tab);
        owner.SelectedDrawingTab = tab;
        window.UpdateLayout();
        IconPath[] Warnings() => window.GetVisualDescendants().OfType<IconPath>()
            .Where(icon => icon.IsEffectivelyVisible && icon.Classes.Contains("project-warning")).ToArray();
        Assert.Equal(2, Warnings().Length);
        var banner = window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("warning"));
        var text = banner.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("warning-text"));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(text));
        Assert.Equal(owner.WarningMessage, text.Text);
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            window.UpdateLayout();
            Assert.Same(window.FindResource(theme, "DfWarningSurface"), banner.Background);
            Assert.Same(window.FindResource(theme, "DfWarningText"), text.Foreground);
        }
        Assert.Equal("Plan", tab.Title);
        owner.DismissWarningCommand.Execute(null);
        window.UpdateLayout();
        Assert.Same(tab, Assert.Single(Warnings()).DataContext);
    });

    [Fact]
    public Task ImportSvgRibbonSelectsAndFramesNewGeometry() => InWorkspace((window, owner, _) =>
    {
        var host = Assert.IsType<DatumForge.App.Views.MainWindow>(window);
        var import = window.GetVisualDescendants().OfType<Button>()
            .Single(button => AutomationProperties.GetName(button) == "Import SVG");
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        window.UpdateLayout();
        Assert.True(import.IsEffectivelyEnabled);
        host.RequestSvgImportPathAsync = () => Task.FromResult<string?>(null);
        Click(window, import);
        Assert.Null(owner.ActiveDrawing);
        var path = Path.Combine(owner.UserDataDirectory, "test.svg");
        File.WriteAllText(path, "<svg width='100mm' height='80mm' viewBox='0 0 100 80'><rect x='10' y='20' width='40' height='10'/></svg>");
        host.RequestSvgImportPathAsync = () => Task.FromResult<string?>(path);
        Click(window, import);
        Assert.True(SpinWait.SpinUntil(() =>
        {
            Dispatcher.UIThread.RunJobs();
            return owner.EntityCount == 1;
        }, TimeSpan.FromSeconds(5)), owner.StatusText);
        Assert.Equal(1, owner.SelectedEntityCount);
        Assert.Equal(new CadPoint(-30, -55), owner.SelectedLayout!.Pan);
        Assert.Contains("test.svg", owner.StatusText);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing!.Entities);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
    });

    [Fact]
    public Task ExportSvgRibbonFollowsTheActiveDrawing() => InWorkspace((window, owner, _) =>
    {
        var export = window.GetVisualDescendants().OfType<Button>()
            .Single(button => AutomationProperties.GetName(button) == "Export SVG");
        Assert.True(owner.Commands.MeasureTextInEms!("WWW") > owner.Commands.MeasureTextInEms("iii"));
        Assert.True(export.IsEffectivelyVisible);
        Assert.True(export.IsEffectivelyEnabled);
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        window.UpdateLayout();
        Assert.False(export.IsEffectivelyEnabled);
        owner.NewTemporaryDrawing();
        owner.RunScript("RECT 0,0 10,8");
        string? suggested = null;
        owner.RequestSvgPathAsync = name =>
        {
            suggested = name;
            return Task.FromResult<string?>(null);
        };
        window.UpdateLayout();
        Assert.True(export.IsEffectivelyEnabled);
        Click(window, export);
        Assert.Equal(owner.ActiveDrawing!.Name + ".svg", suggested);
        owner.CloseStandaloneDrawing(owner.SelectedDrawingTab!, discard: true);
        window.UpdateLayout();
        Assert.True(export.IsEffectivelyEnabled);
    });

    [Fact]
    public Task ImportDrawingRequiresAnActiveProject() => InWorkspace((window, owner, _) =>
    {
        var import = window.GetVisualDescendants().OfType<Button>()
            .Single(button => AutomationProperties.GetName(button) == "Import drawing");
        Assert.True(import.IsEffectivelyVisible);
        Assert.False(import.IsEffectivelyEnabled);
        var workspace = new ProjectWorkspace("Workshop.dfproj", new ProjectDocument { Name = "Workshop" }, []);
        workspace.AddDrawing("Drawing 1");
        var project = new ProjectTabViewModel(workspace.Project.Name, workspace);
        owner.ProjectTabs.Add(project);
        owner.SelectedProjectTab = project;
        window.UpdateLayout();
        Assert.True(import.IsEffectivelyEnabled);
        owner.SelectedProjectTab = owner.ProjectTabs[0];
        window.UpdateLayout();
        Assert.False(import.IsEffectivelyEnabled);
    });

    [Fact]
    public Task NewDrawingDialogCreatesAndSwitchesProjectDrawingTabs() => InWorkspace((window, owner, _) =>
    {
        var add = window.FindControl<Button>("AddDrawing")!;
        Assert.True(add.IsEffectivelyVisible);
        var workspace = new ProjectWorkspace("Workshop.dfproj", new ProjectDocument { Name = "Workshop" }, []);
        var original = workspace.AddDrawing("Drawing 1");
        var project = new ProjectTabViewModel(workspace.Project.Name, workspace);
        owner.ProjectTabs.Add(project);
        owner.SelectedProjectTab = project;
        window.UpdateLayout();
        DrawingViewport Viewer() => window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var tabs = window.FindControl<ListBox>("DrawingTabList")!;
        Assert.True(add.IsEffectivelyVisible);
        Assert.Same(original, Viewer().Drawing);
        owner.SelectToolCommand.Execute("Line");
        Assert.True(Viewer().SubmitCoordinate("0,0").Success);
        window.KeyTextInput("50");
        Click(window, add);
        Dispatcher.UIThread.RunJobs();
        var dialog = window.GetVisualDescendants().OfType<DatumForge.App.Views.NewDrawingDialog>().Single();
        var name = dialog.FindControl<TextBox>("DrawingName")!;
        var create = dialog.FindControl<Button>("CreateDrawing")!;
        Assert.Equal("Drawing 2", name.Text);
        var projectOption = dialog.FindControl<RadioButton>("ProjectOption")!;
        var standaloneOption = dialog.FindControl<RadioButton>("StandaloneOption")!;
        Assert.True(projectOption.IsChecked);
        Assert.True(name.IsEffectivelyVisible);
        name.Text = " drawing 1 ";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("invalid", name.Classes);
        Assert.False(create.IsEffectivelyEnabled);
        Click(window, standaloneOption);
        Dispatcher.UIThread.RunJobs();
        Assert.False(name.IsEffectivelyVisible);
        Assert.True(create.IsEffectivelyEnabled);
        Click(window, projectOption);
        Assert.False(create.IsEffectivelyEnabled);
        name.Text = "Roof plan";
        Dispatcher.UIThread.RunJobs();
        Click(window, create);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(2, tabs.ItemCount);
        Assert.Equal(1, tabs.SelectedIndex);
        Assert.Equal("Roof plan", Viewer().Drawing!.Name);
        Assert.Equal(Viewer().Drawing!.Id, Viewer().Layout!.ActiveDrawingId);
        Assert.Equal("Select", owner.ActiveTool);
        Assert.Empty(owner.CoordinateInputText);
        Assert.Null(Viewer().ReferenceText);
        Click(window, tabs.ContainerFromIndex(0)!);
        Assert.Same(original, Viewer().Drawing);
        Assert.Equal(original.Id, Viewer().Layout!.ActiveDrawingId);
        Click(window, tabs.ContainerFromIndex(1)!);
        Assert.Equal("Roof plan", Viewer().Drawing!.Name);
        owner.SelectedProjectTab = owner.ProjectTabs.Single(tab => tab.IsLooseDrawings);
        window.UpdateLayout();
        Assert.True(add.IsEffectivelyVisible);
        Assert.Single(owner.DrawingTabs);
        owner.SelectedProjectTab = project;
        window.UpdateLayout();
        Assert.Equal(1, tabs.SelectedIndex);
        Assert.Equal("Roof plan", Viewer().Drawing!.Name);
    });

    private static void AssertActiveLayerMark(LayersPanel panel, LayerItemViewModel? active)
    {
        var marks = panel.GetVisualDescendants().OfType<Border>()
            .Where(b => b.Name == "StateMark" && b.IsEffectivelyVisible);
        if (active is null)
        {
            Assert.Empty(marks);
            return;
        }

        var mark = Assert.Single(marks);
        Assert.Same(active, mark.DataContext);
        var row = mark.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("list-row"));
        Assert.Contains("current", row.Classes);
        Assert.False(mark.IsHitTestVisible);
        Assert.Same(panel.FindResource(panel.ActualThemeVariant, "DfAccent"), mark.Background);
        Assert.Equal(3, mark.Width);
        Assert.Equal(Math.Clamp(row.Bounds.Height * 0.35, 16, 40), mark.Height);
        Assert.Equal(4, mark.TranslatePoint(default, row)!.Value.X);
        var center = mark.TranslatePoint(new Rect(mark.Bounds.Size).Center, row)!.Value;
        Assert.InRange(Math.Abs(center.Y - row.Bounds.Height / 2), 0, 1);
    }

    [Fact]
    public Task LayersPanelTargetsNewGeometryWithoutMovingExistingEntities() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        var panel = window.GetVisualDescendants().OfType<LayersPanel>().Single(p => p.IsEffectivelyVisible);
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Button Action(string name) => panel.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == name);
        var original = Assert.Single(owner.Layers);
        Assert.True(original.IsActive);
        Click(window, Action("Add layer"));
        var added = owner.Layers[1];
        Assert.True(added.IsActive);
        AssertActiveLayerMark(panel, added);
        owner.SelectToolCommand.Execute("Line");
        Click(window, viewer);
        window.KeyTextInput("50");
        Click(window, Action("Draw on Layer 0"));
        Assert.True(original.IsActive);
        Assert.False(added.IsActive);
        AssertActiveLayerMark(panel, original);
        Assert.Equal("50", owner.CoordinateInputText);
        var center = viewer.TranslatePoint(new Rect(viewer.Bounds.Size).Center, window)!.Value;
        window.MouseMove(center + new Vector(100, 0));
        Assert.True(viewer.IsFocused);
        Press(window, PhysicalKey.Enter);
        var line = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(original.Layer.Id, line.LayerId);
        Click(window, Action("Draw on Layer 1"));
        Assert.True(viewer.SubmitCoordinate("0,0").Success);
        Assert.True(viewer.SubmitCoordinate("5,5").Completed);
        Assert.Equal(added.Layer.Id, owner.ActiveDrawing.Entities[1].LayerId);
        Assert.Equal(original.Layer.Id, line.LayerId);
        Click(window, Action("Lock Layer 1"));
        Assert.True(added.IsLocked);
        Assert.True(original.IsActive);
        AssertActiveLayerMark(panel, original);
        Assert.False(Action("Draw on Layer 1").IsEffectivelyEnabled);
        Click(window, Action("Hide Layer 0"));
        Assert.Null(owner.ActiveLayer);
        AssertActiveLayerMark(panel, null);
        Assert.Contains(panel.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "None");
        Click(window, viewer);
        Assert.Null(viewer.ReferenceText);
        Assert.Contains("unlocked layer", viewer.ToolHint);
        Click(window, Action("Unlock Layer 1"));
        Assert.True(added.IsActive);
        AssertActiveLayerMark(panel, added);
        Click(window, Action("Show Layer 0"));
        Assert.True(added.IsActive);
    });

    [Fact]
    public Task DeleteLayerDialogDefaultsToKeepingObjectsAndRequiresConfirmation() => InWorkspace((window, owner, _) =>
    {
        var panel = window.GetVisualDescendants().OfType<LayersPanel>().Single(p => p.IsEffectivelyVisible);
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Button Delete(string name) => panel.GetVisualDescendants().OfType<Button>()
            .Single(button => AutomationProperties.GetName(button) == $"Delete {name}");
        DatumForge.App.Views.DeleteLayerDialog Open()
        {
            window.UpdateLayout();
            Click(window, Delete("Layer 1"));
            Dispatcher.UIThread.RunJobs();
            return window.GetVisualDescendants().OfType<DatumForge.App.Views.DeleteLayerDialog>().Single();
        }

        Assert.False(Delete("Layer 0").IsEffectivelyVisible);
        owner.AddLayerCommand.Execute(null);
        owner.Layers[0].IsLocked = true;
        Assert.False(Delete("Layer 0").IsEffectivelyEnabled);
        var help = Assert.IsType<CommandTip>(ToolTip.GetTip(Delete("Layer 0")));
        Assert.Equal("Unlock this layer before deleting it.", help.Description);
        Assert.Equal(help.Description, AutomationProperties.GetHelpText(Delete("Layer 0")));
        owner.Layers[0].IsLocked = false;
        Assert.Equal("Delete Layer 0", ToolTip.GetTip(Delete("Layer 0")));
        owner.SelectToolCommand.Execute("Line");
        Assert.True(viewer.SubmitCoordinate("-50,0").Success);
        Assert.True(viewer.SubmitCoordinate("50,0").Completed);
        var line = Assert.Single(owner.ActiveDrawing!.Entities);
        var sourceId = owner.Layers[1].Layer.Id;
        var dialog = Open();
        var confirm = dialog.FindControl<Button>("ConfirmDelete")!;
        Assert.False(confirm.IsDefault);
        Assert.Same(dialog.FindResource(dialog.ActualThemeVariant, "DfDanger"), confirm.Background);
        window.MouseMove(confirm.TranslatePoint(new Rect(confirm.Bounds.Size).Center, window)!.Value);
        Assert.Same(dialog.FindResource(dialog.ActualThemeVariant, "DfDangerHover"), confirm.Background);
        Assert.Same(owner.Layers[0], dialog.FindControl<ComboBox>("DestinationLayer")!.SelectedItem);
        Assert.False(dialog.FindControl<CheckBox>("RemoveObjects")!.IsChecked);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal(2, owner.Layers.Count);
        Assert.Equal(sourceId, line.LayerId);
        dialog = Open();
        Click(window, dialog.FindControl<Button>("ConfirmDelete")!);
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.IsVisible);
        Assert.Equal(Assert.Single(owner.Layers).Layer.Id, line.LayerId);
        Assert.False(Delete("Layer 0").IsEffectivelyVisible);
        owner.UndoCommand.Execute(null);
        Assert.Equal(sourceId, owner.ActiveLayer!.Layer.Id);
        Assert.Equal(sourceId, line.LayerId);
        dialog = Open();
        Click(window, dialog.FindControl<CheckBox>("RemoveObjects")!);
        Assert.False(dialog.FindControl<ComboBox>("DestinationLayer")!.IsEffectivelyEnabled);
        Click(window, dialog.FindControl<Button>("ConfirmDelete")!);
        Assert.Empty(owner.ActiveDrawing.Entities);
        Assert.Single(owner.Layers);
        owner.UndoCommand.Execute(null);
        Assert.Equal(sourceId, Assert.Single(owner.ActiveDrawing.Entities).LayerId);
        owner.RedoCommand.Execute(null);
        Assert.Single(owner.Layers);
        Assert.Empty(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task LayersPanelMovesTheSelectionWithoutSwitchingTheCurrentLayer() => InWorkspace((window, owner, _) =>
    {
        var panel = window.GetVisualDescendants().OfType<LayersPanel>().Single(p => p.IsEffectivelyVisible);
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var move = panel.FindControl<Button>("MoveToLayer")!;
        Assert.False(move.IsEffectivelyVisible);
        owner.AddLayerCommand.Execute(null);
        owner.Layers[1].IsLocked = true;
        owner.AddLayerCommand.Execute(null);
        owner.Layers[2].IsVisible = false;
        owner.AddLayerCommand.Execute(null);
        var source = owner.Layers[3];
        owner.SelectToolCommand.Execute("Line");
        Assert.True(viewer.SubmitCoordinate("-50,0").Success);
        Assert.True(viewer.SubmitCoordinate("50,0").Completed);
        var line = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(source.Layer.Id, line.LayerId);
        owner.SelectToolCommand.Execute("Select");
        Click(window, viewer);
        Assert.True(move.IsEffectivelyVisible);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfControl"), move.Background);
        Click(window, move);
        Dispatcher.UIThread.RunJobs();
        Button Destination(int index) => window.GetVisualDescendants().OfType<Button>()
            .Single(b => AutomationProperties.GetName(b) == $"Move selection to Layer {index}");
        Assert.False(Destination(1).IsEffectivelyEnabled);
        Assert.False(Destination(2).IsEffectivelyEnabled);
        Click(window, Destination(0));
        Assert.Equal(owner.Layers[0].Layer.Id, line.LayerId);
        Assert.Same(source, owner.ActiveLayer);
        Assert.False(move.IsEffectivelyVisible);
        Assert.False(move.Flyout!.IsOpen);
        Assert.Contains("Moved 1 object to Layer 0", owner.StatusText);
        window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(source.Layer.Id, line.LayerId);
        window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.Control);
        window.KeyReleaseQwerty(PhysicalKey.Y, RawInputModifiers.Control);
        Assert.Equal(owner.Layers[0].Layer.Id, line.LayerId);
    });

    [Fact]
    public Task LayerDialogPreviewsEditsAndOnlyAppliesOnConfirmation() => InWorkspace((window, owner, _) =>
    {
        var panel = window.GetVisualDescendants().OfType<LayersPanel>().Single(p => p.IsEffectivelyVisible);
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var layer = Assert.Single(owner.Layers);
        DatumForge.App.Views.LayerPropertiesDialog Edit()
        {
            Click(window, panel.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == $"Edit {layer.Name}"));
            Dispatcher.UIThread.RunJobs();
            return window.GetVisualDescendants().OfType<DatumForge.App.Views.LayerPropertiesDialog>().Single();
        }

        owner.SelectToolCommand.Execute("Line");
        Assert.True(viewer.SubmitCoordinate("-50,0").Success);
        Assert.True(viewer.SubmitCoordinate("50,0").Completed);
        owner.SelectToolCommand.Execute("Select");
        Click(window, viewer);
        Assert.Equal(1, owner.SelectedEntityCount);
        var dialog = Edit();
        dialog.FindControl<TextBox>("LayerName")!.Text = "Centerlines";
        dialog.FindControl<TextBox>("ColorInput")!.Text = "#123";
        var apply = dialog.FindControl<Button>("ApplyButton")!;
        Assert.Contains("invalid", dialog.FindControl<TextBox>("ColorInput")!.Classes);
        Assert.DoesNotContain("invalid", dialog.FindControl<TextBox>("WeightInput")!.Classes);
        Assert.False(apply.IsEffectivelyEnabled);
        Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "#46D9F0"));
        Click(window, dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == $"{0.70:0.00}"));
        Click(window, dialog.FindControl<ListBox>("LineTypesList")!.ContainerFromItem(CadLineType.Center)!);
        Dispatcher.UIThread.RunJobs();
        var presets = dialog.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("current")).ToArray();
        Assert.Equal(2, presets.Length);
        Assert.Contains(presets, b => AutomationProperties.GetName(b) == "#46D9F0");
        Assert.Contains(presets, b => b.Content as string == $"{0.70:0.00}");
        Assert.True(apply.IsEffectivelyEnabled);
        var stroke = dialog.GetVisualDescendants().OfType<LayerStroke>().Single(s => s.Weight == 0.70);
        Assert.Equal(Avalonia.Media.Color.Parse("#46D9F0"), stroke.Color);
        Assert.Equal(CadLineType.Center, stroke.LineType);
        Assert.Equal("Layer 0", layer.Name);
        Assert.Equal(CadLineType.Continuous, layer.Layer.LineType);
        Click(window, apply);
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.IsVisible);
        Assert.Equal("Centerlines", layer.Name);
        Assert.Equal("#46D9F0", layer.Color);
        Assert.Equal($"Center · {0.70:0.00} mm", layer.StyleSummary);
        Assert.Equal(1, viewer.LayerStyleRevision);
        Assert.Contains(panel.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Centerlines");
        Assert.Equal(1, owner.SelectedEntityCount);

        dialog = Edit();
        Assert.Equal(CadLineType.Center, dialog.FindControl<ListBox>("LineTypesList")!.SelectedItem);
        dialog.FindControl<TextBox>("LayerName")!.Text = "Cancelled";
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(dialog.IsVisible);
        Assert.Equal("Centerlines", layer.Name);
        Assert.Equal(1, viewer.LayerStyleRevision);
    });

    [Fact]
    public Task ArcMenuSelectsAndRemembersPointOrderForRibbonAndCommandBar() => InWorkspace((window, owner, _) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.SelectedRibbonTab = "Insert";
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        var button = window.FindControl<Button>("ArcOrderButton")!;
        Click(window, button);
        Dispatcher.UIThread.RunJobs();
        var items = ((MenuFlyout)button.Flyout!).Items.OfType<MenuItem>().ToArray();
        window.UpdateLayout();
        Assert.Equal(2, items.Length);
        foreach (var item in items)
        {
            var header = Assert.IsType<ContentControl>(item.Header);
            var arrows = header.GetVisualDescendants().OfType<IconPath>().ToArray();
            Assert.Equal(2, arrows.Length);
            Assert.All(arrows, arrow => Assert.NotNull(arrow.Stroke));
            Assert.Equal(item == items[0] ? new[] { "Start", "End", "Mid" } : new[] { "Start", "Mid", "End" },
                header.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        }
        static string? NumberAt(MenuItem item, string point) =>
            item.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == point).Text;
        Assert.Equal("2", NumberAt(items[0], "End"));
        Assert.Equal("3", NumberAt(items[0], "Mid"));
        Assert.Equal("2", NumberAt(items[1], "Mid"));
        Assert.Equal("3", NumberAt(items[1], "End"));
        Assert.True(items[0].IsChecked);
        Assert.False(items[1].IsChecked);
        AssertMenuMarks(items, adaptive: true);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfSelectedHover"), items[0].Background);
        Assert.Same(window.FindResource(window.ActualThemeVariant, "DfFocus"), items[0].BorderBrush);
        Click(window, items[1]);
        Assert.Equal("Arc", viewer.ActiveTool);
        Assert.Equal(ArcPointOrder.StartMidEnd, viewer.ArcOrder);
        owner.SaveUserSettings();
        var reopened = new MainViewModel(new ProjectStore(), new UserSettingsStore(owner.UserDataDirectory));
        Assert.Equal(ArcPointOrder.StartMidEnd, reopened.ArcOrder);

        owner.SelectToolCommand.Execute("Select");
        Click(window, window.FindControl<Button>("ArcTool")!);
        Assert.Equal("Arc", viewer.ActiveTool);
        Assert.Equal(ArcPointOrder.StartMidEnd, viewer.ArcOrder);
        owner.SelectToolCommand.Execute("Select");
        Assert.True(owner.TryExecuteTextCommand("arc"));
        Assert.Equal("Arc", viewer.ActiveTool);
        Assert.Equal(ArcPointOrder.StartMidEnd, viewer.ArcOrder);
        viewer.SubmitCoordinate("-20,0");
        viewer.SubmitCoordinate("20,0");
        Assert.Equal("Mid  (20,0)", viewer.ReferenceText);
        Click(window, button);
        Dispatcher.UIThread.RunJobs();
        Assert.False(items[0].IsChecked);
        Assert.True(items[1].IsChecked);
        AssertMenuMarks(items, adaptive: true);
        Click(window, items[0]);
        Assert.Equal(ArcPointOrder.StartEndMid, viewer.ArcOrder);
        Assert.Equal("End  (20,0)", viewer.ReferenceText);
    });

    [Fact]
    public Task ChangingPolarAtMinimumWindowWidthPreservesTypedLineInput() => InWorkspace((window, owner, bar) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        for (int i = 0; i < 10; i++) owner.Layouts.Add(new LayoutDefinition { Name = $"Layout {i}" });
        owner.TrySetGridSpacing(123.456789012);
        owner.TrySetPolarIncrement(22.34567891);
        Press(window, PhysicalKey.F10);
        window.MouseMove(new Point(2, 2));
        Assert.Equal(window.MinWidth, window.Bounds.Width);
        Assert.True(owner.PolarEnabled);
        Assert.True(bar.TranslatePoint(new Point(bar.Bounds.Width, 0), window)!.Value.X <= window.Bounds.Width);

        owner.SelectToolCommand.Execute("Line");
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Click(window, viewer);
        var panel = OpenSnappingSettings(window, bar);
        Click(window, panel.FindControl<Button>("PolarSettings")!);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("22.5");
        Press(window, PhysicalKey.Enter);
        Assert.Equal(22.5, owner.SelectedLayout!.PolarIncrementDegrees);
        Assert.True(bar.FindControl<Button>("SnappingSettings")!.Flyout!.IsOpen);
        var start = viewer.ReferenceText;
        Assert.NotNull(start);
        Press(window, PhysicalKey.Escape);
        Assert.False(bar.FindControl<Button>("SnappingSettings")!.Flyout!.IsOpen);
        Assert.Equal(start, viewer.ReferenceText);
        var center = viewer.TranslatePoint(new Rect(viewer.Bounds.Size).Center, window)!.Value;
        window.MouseMove(center + new Vector(95, -41));
        Assert.True(viewer.IsFocused);
        window.KeyTextInput("50");
        Press(window, PhysicalKey.Enter);
        var line = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(50 * Math.Cos(Math.PI / 8), line.Points[1].X, 6);
        Assert.Equal(50 * Math.Sin(Math.PI / 8), line.Points[1].Y, 6);
    });

    [Fact]
    public Task RectangleTabEntrySharesTheCommandBarAndCreatesOneUndoStep() => InWorkspace((window, owner, _) =>
    {
        owner.SelectToolCommand.Execute("Rectangle");
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Click(window, viewer);
        window.KeyTextInput("80");
        Press(window, PhysicalKey.Tab);
        Assert.Equal("80x", owner.CoordinateInputText);
        window.KeyTextInput("40");
        Assert.Equal("80x40", owner.CoordinateInputText);
        Assert.True(viewer.IsFocused);
        owner.CoordinateInputText = "80x42.5";
        Assert.Equal("W  80 mm    H  42.5 mm", viewer.ToolHint);
        Press(window, PhysicalKey.Enter);
        var rectangle = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(EntityKind.Rectangle, rectangle.Kind);
        Assert.Equal(80, rectangle.Points[2].X - rectangle.Points[0].X);
        Assert.Equal(42.5, rectangle.Points[2].Y - rectangle.Points[0].Y);
        Assert.Empty(owner.CoordinateInputText);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
        owner.RedoCommand.Execute(null);
        Assert.Single(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task TypedAngleOverridesPolarForOneLineWithoutChangingTheLayout() => InWorkspace((window, owner, bar) =>
    {
        var panel = OpenSnappingSettings(window, bar);
        Click(window, panel.FindControl<ToggleButton>("PolarToggle")!);
        Press(window, PhysicalKey.Escape);
        owner.SelectToolCommand.Execute("Line");
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Click(window, viewer);
        window.KeyTextInput("50");
        Press(window, PhysicalKey.Tab);
        Assert.Equal("50<", owner.CoordinateInputText);
        Assert.Contains("Length  50 mm", viewer.ToolHint);
        Assert.Equal("X: 50   Y: 0", viewer.CursorPositionText);
        window.KeyTextInput("30");
        Assert.Equal("50<30", owner.CoordinateInputText);
        var target = viewer.CursorPositionText;
        Press(window, PhysicalKey.Tab);
        Assert.True(viewer.IsFocused);
        Assert.Equal(target, viewer.CursorPositionText);
        Assert.Equal("50<30", owner.CoordinateInputText);
        window.KeyTextInput("75");
        Assert.Equal("75<30", owner.CoordinateInputText);
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("-90");
        Assert.Equal("75<-90", owner.CoordinateInputText);
        Assert.Equal("X: 0   Y: -75", viewer.CursorPositionText);
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("50");
        Press(window, PhysicalKey.Tab);
        window.KeyTextInput("30");
        Assert.Equal("50<30", owner.CoordinateInputText);
        Press(window, PhysicalKey.Enter);
        var line = Assert.Single(owner.ActiveDrawing!.Entities);
        Assert.Equal(25 * Math.Sqrt(3), line.Points[1].X, 10);
        Assert.Equal(25, line.Points[1].Y, 10);
        Assert.True(owner.PolarEnabled);
        Assert.Equal(45, owner.SelectedLayout!.PolarIncrementDegrees);
        Assert.Equal(string.Empty, owner.CoordinateInputText);
        owner.UndoCommand.Execute(null);
        Assert.Empty(owner.ActiveDrawing.Entities);
    });

    [Fact]
    public Task TooltipsShareThemeAndWrapSimpleAndExtendedContent() => InWorkspace((window, owner, bar) =>
    {
        owner.SelectedRibbonTab = "Modify";
        window.UpdateLayout();
        var extend = window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "Extend");
        var layer = window.GetVisualDescendants().OfType<LayersPanel>().Single(p => p.IsEffectivelyVisible).FindControl<Button>("AddLayer")!;
        var grid = bar.FindControl<ToggleButton>("GridToggle")!;
        Assert.Equal(PlacementMode.Right, ToolTip.GetPlacement(layer));
        Assert.Equal(PlacementMode.Bottom, ToolTip.GetPlacement(extend));
        Assert.Equal(PlacementMode.Top, ToolTip.GetPlacement(grid));
        Assert.Equal(500, ToolTip.GetShowDelay(grid));
        Assert.True(ToolTip.GetShowOnDisabled(extend));
        var help = Assert.IsType<CommandTip>(ToolTip.GetTip(extend));
        Assert.Equal("Extend", help.Title);
        ToolTip.SetIsOpen(extend, true);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var tip = window.GetVisualDescendants().OfType<ToolTip>().Single();
        Assert.Equal(new Thickness(12, 8), tip.Padding);
        Assert.Equal(new CornerRadius(7), tip.CornerRadius);
        Assert.Equal(new Thickness(1), tip.BorderThickness);
        Assert.InRange(tip.Bounds.Width, 100, 320);
        var lines = tip.GetVisualDescendants().OfType<TextBlock>().ToArray();
        Assert.Collection(lines, title =>
        {
            Assert.Equal(help.Title, title.Text);
            Assert.Equal(13, title.FontSize);
            Assert.Equal(FontWeight.SemiBold, title.FontWeight);
        }, description =>
        {
            Assert.Equal(help.Description, description.Text);
            Assert.Equal(12, description.FontSize);
            Assert.Equal(TextWrapping.Wrap, description.TextWrapping);
        });
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            Application.Current!.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(theme, tip.ActualThemeVariant);
            Assert.Same(window.FindResource(theme, "DfHeader"), tip.Background);
            Assert.Same(window.FindResource(theme, "DfBorder"), tip.BorderBrush);
            Assert.Same(window.FindResource(theme, "DfText"), tip.Foreground);
            Assert.Same(window.FindResource(theme, "DfSecondary"), lines[1].Foreground);
        }
        ToolTip.SetIsOpen(extend, false);
        ToolTip.SetTip(layer, new string('W', 120));
        ToolTip.SetIsOpen(layer, true);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var simple = window.GetVisualDescendants().OfType<ToolTip>().Single();
        Assert.InRange(simple.Bounds.Width, 100, 320);
        Assert.True(simple.Bounds.Height > 50);
        ToolTip.SetIsOpen(layer, false);
    });

    [Fact]
    public Task TooltipsFollowHoverAndDismissOnEscapeWithoutEndingDrawing() => InWorkspace((window, owner, bar) =>
    {
        owner.SelectToolCommand.Execute("Line");
        window.UpdateLayout();
        var viewport = window.GetVisualDescendants().OfType<DrawingViewport>().Single(p => p.IsEffectivelyVisible);
        viewport.Focus();
        var grid = bar.FindControl<ToggleButton>("GridToggle")!;
        ToolTip.SetShowDelay(grid, 0);
        var point = grid.TranslatePoint(new Rect(grid.Bounds.Size).Center, window)!.Value;
        window.MouseMove(point);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.True(ToolTip.GetIsOpen(grid));
        var tip = window.GetVisualDescendants().OfType<ToolTip>().Single();
        window.MouseMove(tip.TranslatePoint(new Rect(tip.Bounds.Size).Center, window)!.Value);
        Dispatcher.UIThread.RunJobs();
        Assert.True(ToolTip.GetIsOpen(grid), "Keep help open over the tip.");
        Press(window, PhysicalKey.Escape);
        Assert.False(ToolTip.GetIsOpen(grid));
        Assert.Equal("Line", owner.ActiveTool);
    });

    [Fact]
    public Task TooltipsStayClosedDuringDragAndWhileFlyoutIsOpen() => InWorkspace((window, _, bar) =>
    {
        var settings = bar.FindControl<Button>("SnappingSettings")!;
        var point = settings.TranslatePoint(new Rect(settings.Bounds.Size).Center, window)!.Value;
        var elsewhere = new Point(400, 400);
        ToolTip.SetShowDelay(settings, 0);
        window.MouseMove(elsewhere);
        window.MouseDown(elsewhere, MouseButton.Left);
        window.MouseMove(point, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        Assert.False(ToolTip.GetIsOpen(settings));
        Assert.Empty(window.GetVisualDescendants().OfType<ToolTip>());
        window.MouseUp(point, MouseButton.Left);
        window.MouseMove(elsewhere);
        settings.Flyout!.ShowAt(settings);
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(point);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.GetVisualDescendants().OfType<ToolTip>());
        settings.Flyout.Hide();
        window.MouseMove(elsewhere);
        window.MouseMove(point);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.GetVisualDescendants().OfType<ToolTip>());
        window.MouseMove(elsewhere);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.GetVisualDescendants().OfType<ToolTip>());
    });

    [Fact]
    public Task TooltipsDismissBeforePendingDrawingAndFollowKeyboardFocus() => InWorkspace((window, owner, bar) =>
    {
        owner.SelectToolCommand.Execute("Line");
        var grid = bar.FindControl<ToggleButton>("GridToggle")!;
        grid.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        Assert.True(ToolTip.GetIsOpen(grid));
        Assert.Contains(window.GetVisualDescendants().OfType<Border>(),
            b => b.BorderBrush == window.FindResource(window.ActualThemeVariant, "DfFocus") && b.Bounds.Size == grid.Bounds.Size);
        Press(window, PhysicalKey.Escape);
        Assert.False(ToolTip.GetIsOpen(grid));
        Assert.Equal("Line", owner.ActiveTool);
        Assert.True(grid.IsFocused);
        var settings = bar.FindControl<Button>("SnappingSettings")!;
        settings.Focus(NavigationMethod.Tab);
        Assert.True(ToolTip.GetIsOpen(settings));
        Press(window, PhysicalKey.Enter);
        Assert.False(ToolTip.GetIsOpen(settings));
        Assert.True(settings.Flyout!.IsOpen);
    });

    [Fact]
    public Task TooltipsStayAboveTheDrawingAidsAndLeaveButtonsClickable() => InWorkspace((window, owner, bar) =>
    {
        var targets = bar.GetVisualDescendants().OfType<Control>().Where(c => ToolTip.GetTip(c) is not null).ToArray();
        var grid = bar.FindControl<ToggleButton>("GridToggle")!;
        foreach (var target in targets)
        {
            var mouse = target.TranslatePoint(new Rect(target.Bounds.Size).Center, window)!.Value;
            window.MouseMove(mouse);
            ToolTip.SetIsOpen(target, true);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var tip = window.GetVisualDescendants().OfType<ToolTip>().Single();
            var bottom = tip.TranslatePoint(new Point(0, tip.Bounds.Height), window)!.Value.Y;
            var top = bar.TranslatePoint(default, window)!.Value.Y;
            Assert.True(bottom < top, $"{ToolTip.GetTip(target)} ends at {bottom}, bar starts at {top}");
            if (target == grid) Click(window, grid);
            ToolTip.SetIsOpen(target, false);
        }
        Assert.False(owner.GridVisible);
    });

    [Fact]
    public Task SplitButtonsPauseAndConfigureSnappingIndependently() => InWorkspace((window, owner, bar) =>
    {
        owner.SelectedRibbonTab = "View";
        Press(window, PhysicalKey.F8);
        var toggle = bar.FindControl<ToggleButton>("SnappingToggle")!;
        var ribbon = window.FindControl<ToggleButton>("RibbonSnappingToggle")!;
        Assert.Equal("Pause snapping aids", Assert.IsType<CommandTip>(ToolTip.GetTip(ribbon)).Title);
        Assert.Equal(ToolTip.GetTip(toggle), ToolTip.GetTip(ribbon));
        Assert.Null(bar.FindControl<ToggleButton>("OrthoToggle"));
        Assert.Null(bar.FindControl<ToggleButton>("PolarToggle"));
        Assert.Null(bar.FindControl<Button>("PolarSettings"));
        Assert.True(toggle.IsChecked);
        Click(window, toggle);
        Assert.False(ribbon.IsChecked);
        Assert.Equal("Resume snapping aids", Assert.IsType<CommandTip>(ToolTip.GetTip(ribbon)).Title);
        Assert.Equal(ToolTip.GetTip(toggle), ToolTip.GetTip(ribbon));
        Assert.Empty(window.GetVisualDescendants().OfType<SnappingAidsPanel>());
        Assert.True(owner.GridVisible);
        Assert.True(owner.OrthoEnabled);
        Assert.True(owner.ObjectSnapEnabled);
        Assert.True(owner.GridSnapEnabled);

        var panel = OpenSnappingSettings(window, bar);
        Assert.False(owner.SnappingAidsEnabled);
        Assert.Equal("Grid snap (F9)", Assert.IsType<CommandTip>(ToolTip.GetTip(panel.FindControl<ToggleButton>("GridSnapToggle")!)).Title);
        Click(window, panel.FindControl<ToggleButton>("GridSnapToggle")!);
        Click(window, panel.FindControl<ToggleButton>("PolarToggle")!);
        Assert.False(owner.SnappingAidsEnabled);
        Press(window, PhysicalKey.Escape);
        Click(window, ribbon);
        Assert.True(toggle.IsChecked);
        Assert.True(owner.SnappingAidsEnabled);
        Assert.True(owner.PolarEnabled);
        Assert.False(owner.OrthoEnabled);
        Assert.False(owner.GridSnapEnabled);
        Assert.True(owner.ObjectSnapEnabled);
        Assert.Empty(window.GetVisualDescendants().OfType<SnappingAidsPanel>());
    });

    [Fact]
    public Task RibbonAndStatusBarShareGridAndSnappingOptions() => InWorkspace((window, owner, bar) =>
    {
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        owner.SelectedRibbonTab = "View";
        var gridOptions = window.FindControl<Button>("RibbonGridOptions")!;
        var ribbonGrid = window.FindControl<ToggleButton>("RibbonGridToggle")!;
        var statusGrid = bar.FindControl<ToggleButton>("GridToggle")!;
        Assert.True(ribbonGrid.IsChecked);
        Click(window, ribbonGrid);
        Assert.False(statusGrid.IsChecked);
        Assert.DoesNotContain("active", gridOptions.Classes);
        Assert.Equal(ToolTip.GetTip(statusGrid), ToolTip.GetTip(ribbonGrid));
        Click(window, statusGrid);
        Assert.True(ribbonGrid.IsChecked);
        Assert.Contains("active", gridOptions.Classes);
        Click(window, gridOptions);
        Dispatcher.UIThread.RunJobs();
        Assert.True(owner.GridVisible);
        var editor = window.GetVisualDescendants().OfType<DrawingValueEditor>().Single();
        var opacity = editor.FindControl<Slider>("GridOpacity")!;
        Assert.Equal(20, opacity.Value);
        opacity.SetCurrentValue(Slider.ValueProperty, 38d);
        Click(window, editor.FindControl<CheckBox>("MinorGrid")!);
        Assert.Equal(.38, owner.SelectedLayout!.GridOpacity);
        Assert.False(owner.SelectedLayout.ShowMinorGrid);
        Assert.Equal(25, owner.SelectedLayout.GridSpacing);
        Click(window, editor.FindControl<ToggleButton>("ShowGrid")!);
        Assert.False(bar.FindControl<ToggleButton>("GridToggle")!.IsChecked);
        Assert.True(owner.GridSnapEnabled);
        Click(window, editor.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "50"));
        Assert.Equal(50, owner.SelectedLayout!.GridSpacing);

        var ribbon = window.FindControl<Button>("RibbonSnappingSettings")!;
        Click(window, ribbon);
        Dispatcher.UIThread.RunJobs();
        var panel = window.GetVisualDescendants().OfType<SnappingAidsPanel>().Single();
        static void AssertSnapMarks(SnappingAidsPanel menu)
        {
            foreach (var name in new[] { "GridSnapToggle", "ObjectSnapToggle" })
            {
                var button = menu.FindControl<ToggleButton>(name)!;
                var mark = button.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "StateMark");
                Assert.True(mark.IsVisible);
                Assert.Equal(new Size(3, 16), mark.Bounds.Size);
                Assert.Equal(4, mark.Bounds.Left);
                Assert.Equal(button.Bounds.Height / 2, mark.Bounds.Center.Y);
            }
        }
        AssertSnapMarks(panel);
        Click(window, panel.FindControl<ToggleButton>("GridSnapToggle")!);
        Assert.False(owner.GridSnapEnabled);
        var indicators = bar.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
            .Where(p => p.Classes.Contains("indicator")).ToArray();
        Assert.Equal(2, indicators.Length);
        Assert.NotEqual(indicators[0].Stroke, indicators[1].Stroke);
        Click(window, panel.FindControl<ToggleButton>("PolarToggle")!);
        Assert.True(owner.PolarEnabled);
        Click(window, panel.FindControl<Button>("PolarSettings")!);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("22.5");
        Press(window, PhysicalKey.Enter);
        Assert.Equal(22.5, owner.SelectedLayout.PolarIncrementDegrees);
        Assert.True(ribbon.Flyout!.IsOpen);
        static ToggleButton Mode(SnappingAidsPanel menu, string name) =>
            menu.GetVisualDescendants().OfType<ToggleButton>().Single(b => AutomationProperties.GetName(b) == name);
        string[] optional = ["Perpendicular", "Tangent", "Extension", "Parallel", "Nearest"];
        foreach (var name in optional)
        {
            var button = Mode(panel, name);
            Assert.False(button.IsChecked);
            Click(window, button);
            Assert.True(button.IsChecked);
        }
        Assert.True(owner.SnapPerpendicularEnabled);
        Assert.True(owner.SnapTangentEnabled);
        Assert.True(owner.SnapExtensionEnabled);
        Assert.True(owner.SnapParallelEnabled);
        Assert.True(owner.SnapNearestEnabled);
        Press(window, PhysicalKey.Escape);
        Assert.False(ribbon.Flyout.IsOpen);

        var statusPanel = OpenSnappingSettings(window, bar);
        Assert.False(statusPanel.FindControl<ToggleButton>("GridSnapToggle")!.IsChecked);
        foreach (var name in optional) Assert.True(Mode(statusPanel, name).IsChecked);
        Click(window, statusPanel.FindControl<ToggleButton>("GridSnapToggle")!);
        Assert.True(owner.GridSnapEnabled);
        AssertSnapMarks(statusPanel);
        Assert.False(owner.GridVisible);
        Assert.Equal(indicators[0].Stroke, indicators[1].Stroke);
        Press(window, PhysicalKey.Escape);
        Press(window, PhysicalKey.F3);
        Assert.False(owner.ObjectSnapEnabled);
        Assert.True(owner.SnapNearestEnabled);
        Assert.NotEqual(indicators[0].Stroke, indicators[1].Stroke);
        Press(window, PhysicalKey.F9);
        Assert.False(owner.GridSnapEnabled);
        Assert.Equal(indicators[0].Stroke, indicators[1].Stroke);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ClosingRibbonSnappingSettingsResumesTypedLineInput(bool collapsed) => InWorkspace((window, owner, _) =>
    {
        owner.SelectToolCommand.Execute("Line");
        var viewer = window.GetVisualDescendants().OfType<DrawingViewport>().Single(v => v.IsEffectivelyVisible);
        Click(window, viewer);
        window.KeyTextInput("12");
        if (collapsed) Click(window, window.FindControl<ToggleButton>("CollapseRibbon")!);
        Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b.CommandParameter as string == "View"));
        var ribbon = window.FindControl<Button>("RibbonSnappingSettings")!;
        Click(window, ribbon);
        Dispatcher.UIThread.RunJobs();
        var panel = window.GetVisualDescendants().OfType<SnappingAidsPanel>().Single();
        Click(window, panel.FindControl<ToggleButton>("GridSnapToggle")!);
        Press(window, PhysicalKey.Escape);
        Assert.False(ribbon.Flyout!.IsOpen);
        Assert.Equal(!collapsed, ribbon.IsEffectivelyVisible);
        var center = viewer.TranslatePoint(new Rect(viewer.Bounds.Size).Center, window)!.Value;
        window.MouseMove(center + new Vector(95, -41));
        Assert.True(viewer.IsFocused);
        Assert.Equal("12", owner.CoordinateInputText);
        window.KeyTextInput("5");
        Assert.Equal("125", owner.CoordinateInputText);
    });

    [Fact]
    public async Task DrawingAidsShareStateWithCommandsAndAllowDirectEditing()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(DrawingAidsBarTests));
        await session.Dispatch(() =>
        {
            var owner = new MainViewModel(new ProjectStore(),
                new UserSettingsStore(Path.Combine(Path.GetTempPath(), $"DatumForge.Aids.{Guid.NewGuid():N}")))
            {
                SelectedDrawingTab = new DrawingTabViewModel(new DrawingDocument(), "drawing.dfdraw", true)
            };
            var bar = new DrawingAidsBar
            {
                DataContext = owner,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            var window = new Window { Width = 800, Height = 600, Content = bar };
            window.Show();
            try
            {
                Click(window, bar.FindControl<Button>("GridSettings")!);
                Dispatcher.UIThread.RunJobs();
                var input = window.GetVisualDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Grid spacing");
                Assert.True(input.IsFocused);
                Assert.Equal(30, input.MinHeight);
                window.KeyTextInput("-1");
                Press(window, PhysicalKey.Enter);
                Assert.Equal("-1", input.SelectedText);
                Assert.Contains("invalid", input.Classes);
                window.KeyTextInput("12,5");
                Assert.DoesNotContain("invalid", input.Classes);
                Press(window, PhysicalKey.Enter);
                Assert.Equal(12.5, owner.SelectedLayout!.GridSpacing);
                Assert.True(owner.GridVisible);
                Click(window, bar.FindControl<ToggleButton>("GridToggle")!);
                Assert.False(owner.GridVisible);
                Assert.True(owner.GridSnapEnabled);

                var panel = OpenSnappingSettings(window, bar);
                var polar = panel.FindControl<ToggleButton>("PolarToggle")!;
                var ortho = panel.FindControl<ToggleButton>("OrthoToggle")!;
                Click(window, polar);
                Assert.True(owner.PolarEnabled);
                owner.ToggleOrthoCommand.Execute(null);
                Assert.False(polar.IsChecked);
                Assert.True(ortho.IsChecked);

                Click(window, panel.FindControl<Button>("PolarSettings")!);
                Dispatcher.UIThread.RunJobs();
                var thirty = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "30°");
                Click(window, thirty);
                Assert.Equal(30, owner.SelectedLayout.PolarIncrementDegrees);
                Assert.True(owner.OrthoEnabled);
                Assert.False(owner.PolarEnabled);

                Click(window, panel.FindControl<Button>("PolarSettings")!);
                Dispatcher.UIThread.RunJobs();
                window.KeyTextInput("181");
                Press(window, PhysicalKey.Enter);
                Assert.Equal(30, owner.SelectedLayout.PolarIncrementDegrees);
                var angleInput = window.GetVisualDescendants().OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == "Polar increment");
                Assert.True(angleInput.IsFocused);
                Press(window, PhysicalKey.Escape);
                Assert.False(angleInput.IsAttachedToVisualTree());

                Click(window, panel.FindControl<ToggleButton>("ObjectSnapToggle")!);
                var modes = panel.GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Classes.Contains("mode")).ToArray();
                Assert.Empty(panel.GetVisualDescendants().OfType<CheckBox>());
                Assert.Equal(Enum.GetValues<ObjectSnapKind>(), modes.Select(b => b.GetVisualDescendants().OfType<ObjectSnapIcon>().Single().Kind));
                for (int i = 1; i < modes.Length; i++)
                {
                    Assert.Equal(modes[0].Bounds.X, modes[i].Bounds.X);
                    Assert.True(modes[i].Bounds.Top >= modes[i - 1].Bounds.Bottom);
                }
                var nearest = modes.Single(b => AutomationProperties.GetName(b) == "Nearest");
                var endpoint = modes.Single(b => AutomationProperties.GetName(b) == "Endpoint");
                Assert.NotEqual(endpoint.Background, nearest.Background);
                Click(window, nearest);
                Assert.True(owner.SnapNearestEnabled);
                Assert.Same(window.FindResource(window.ActualThemeVariant, "DfSelectedHover"), nearest.Background);
                window.MouseMove(new Point(1, 1));
                Assert.Equal(endpoint.Background, nearest.Background);
                Click(window, endpoint);
                Assert.False(owner.SnapEndpointEnabled);
                owner.SnapMidpointEnabled = false;
                Assert.False(modes.Single(b => AutomationProperties.GetName(b) == "Midpoint").IsChecked);
                Assert.False(owner.ObjectSnapEnabled);
                owner.ToggleObjectSnapCommand.Execute(null);
                Assert.True(owner.SnapNearestEnabled);
                Assert.False(owner.SnapEndpointEnabled);
                Assert.True(owner.HasUnsavedWork);
            }
            finally { window.Close(); }
        }, CancellationToken.None);
    }
}
