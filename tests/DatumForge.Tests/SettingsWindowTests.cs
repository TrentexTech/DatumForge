using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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
            var window = new SettingsWindow(owner);
            window.Show();
            try { test(window, owner, (SettingsViewModel)window.DataContext!); }
            finally
            {
                window.Close();
                directory.Delete(true);
            }
        }, CancellationToken.None);
    }

    private static void Click(Window window, Control control)
    {
        window.UpdateLayout();
        var mouse = control.TranslatePoint(new Rect(control.Bounds.Size).Center, window)!.Value;
        window.MouseMove(mouse);
        window.MouseDown(mouse, MouseButton.Left);
        window.MouseUp(mouse, MouseButton.Left);
        window.UpdateLayout();
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        window.UpdateLayout();
    }

    [Fact]
    public Task SettingsShortcutCaptureHandlesCancelConflictsAndReset() => InSettings((window, owner, settings) =>
    {
        Button Action(string name) => window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);
        var undo = settings.Shortcuts.Single(item => item.Id == KeyBindingDefaults.Undo);
        var save = window.FindControl<Button>("SaveSettings")!;
        Click(window, Action("Undo"));
        Assert.True(undo.IsCapturing);
        Press(window, PhysicalKey.Escape);
        Assert.True(window.IsVisible);
        Assert.False(undo.IsCapturing);
        Assert.False(settings.HasChanges);
        Click(window, Action("Undo"));
        Press(window, PhysicalKey.S, RawInputModifiers.Control);
        Assert.True(settings.HasValidationMessage);
        Assert.Equal(2, settings.Shortcuts.Count(item => item.HasError));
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
        window.KeyTextInput("undo");
        Assert.Equal("Undo", Assert.Single(settings.Shortcuts, item => item.MatchesFilter).Name);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(window.IsVisible);
        Assert.True(owner.IsArcEndSecond);
        Assert.Equal(10, owner.UserSettings.Preferences.RecentItemLimit);
    });
}
