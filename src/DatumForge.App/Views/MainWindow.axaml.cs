using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using DatumForge.App.ViewModels;
using DatumForge.App.Controls;
using DatumForge.Core.Commands;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Views;

public partial class MainWindow : Window
{
    private bool _closeApproved;
    private bool _closePromptOpen;
    private WindowState? _beforeFullScreen;
    private Button? _openRibbonTopic;
    private readonly DispatcherTimer _recoveryTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    public MainWindow()
    {
        InitializeComponent();
        PointerPressed += ReleaseFieldFocus;
        RequestSvgImportPathAsync = PickSvgImportPathAsync;
        RibbonTopics.AddHandler(Button.ClickEvent, RibbonTopic_OnClick);
        RibbonContents.AddHandler(Button.ClickEvent, RibbonTool_OnClick, handledEventsToo: true);
        ViewActions.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsEffectivelyEnabledProperty) UpdateViewTips();
        };
        foreach (var button in ViewActions.Children.OfType<Button>())
            button.PropertyChanged += (_, e) =>
            {
                if (e.Property == IsEnabledProperty) UpdateViewTip(button);
            };
        Ribbon.PointerPressed += DismissRibbon_OnPointerPressed;
        TitleBar.AddHandler(PointerPressedEvent, DismissRibbon_OnPointerPressed, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => UpdateRibbon();
        StatusAids.NavigationRequested += Navigate;
        CoordinateInput.AddHandler(KeyDownEvent, CoordinateInput_OnKeyDown, RoutingStrategies.Tunnel);
        CoordinateInput.TextChanging += (_, _) => CommandError.Text = null;
        CoordinateInput.TextChanged += (_, _) => UpdateCommandHint();
        CoordinateInput.GotFocus += (_, _) => UpdateCommandHint();
        CoordinateInput.LostFocus += (_, _) => UpdateCommandHint();
        CommandError.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) UpdateCommandHint();
        };
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not MainViewModel owner) return;
            App.ApplyTheme(owner.UserSettings.Preferences.Theme);
            AppFonts.Apply(owner.UserSettings.Preferences.Typography);
        };
        _recoveryTimer.Tick += async (_, _) => await ViewModel.SaveRecoveryCopiesAsync();
        Opened += async (_, _) =>
        {
            ViewModel.Commands.Executed += RememberPlacement;
            RestoreWindowSettings();
            ApplyKeyBindings();
            ViewModel.RequestSavePathAsync = tab => new SaveDrawingDialog(ViewModel, tab).ShowDialog<string?>(this);
            ViewModel.ConfirmRestoredProjectCloseAsync = async name =>
                await new UnsavedChangesDialog($"{name} contains restored changes. Saving replaces the current project files.")
                    .ShowDialog<UnsavedChangesChoice>(this) switch
                {
                    UnsavedChangesChoice.Save => true,
                    UnsavedChangesChoice.Discard => false,
                    _ => null
                };
            ViewModel.RequestSvgPathAsync = PickSvgPathAsync;
            ViewModel.UseDesktopLettering();
            _recoveryTimer.Interval = TimeSpan.FromSeconds(ViewModel.UserSettings.Preferences.RecoverySeconds);
            _recoveryTimer.Start();
            try
            {
                var copies = await ViewModel.DiscoverRecoveryAsync();
                if (copies.Count > 0 && IsVisible && ActiveDialog is null)
                    await new RecoveryDialog(copies).ShowDialog(this);
            }
            catch (Exception ex) { ViewModel.StatusText = $"Could not show recovery copies: {ex.Message}"; }
        };
        Closed += (_, _) =>
        {
            McpSession.Stop();
            _recoveryTimer.Stop();
            ViewModel.Commands.Executed -= RememberPlacement;
            ViewModel.Dispose();
        };
        SizeChanged += (_, _) => CaptureNormalWindowSize();
        Closing += MainWindow_OnClosing;
    }

    internal Mcp.LocalMcpSession McpSession { get; } = new();
    internal ModalDialog? ActiveDialog => ModalCard.Child as ModalDialog;
    private IInputElement? _previousFocus;

    private void ReleaseFieldFocus(object? sender, PointerPressedEventArgs e)
    {
        // Only handle unused background presses. A canvas press can itself open and focus a note editor.
        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
            FocusManager?.GetFocusedElement() is not Control focused ||
            !IsValueField(focused) ||
            e.Source is not InputElement source ||
            source.GetSelfAndVisualAncestors().OfType<InputElement>().Any(element => element.Focusable)) return;

        if (ActiveDialog is { } dialog) dialog.Focus();
        else if (ViewportModulesHost.Canvas is { IsEffectivelyVisible: true } canvas) canvas.Focus();
        else FocusManager.Focus(null);
    }

    private static bool IsValueField(Control control) =>
        control is TextBox or ComboBox or Slider ||
        control.FindAncestorOfType<ListBox>(includeSelf: true)?.Classes.Contains("field") == true;

    internal void ShowModal(ModalDialog dialog)
    {
        _previousFocus = FocusManager?.GetFocusedElement();
        KeyBindings.Clear();
        EditorSurface.IsEnabled = false;
        ModalCard.Child = dialog;
        ModalOverlay.IsVisible = true;
        UpdateLayout();
        dialog.Focus();
    }

    private void ModalOverlay_OnTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source != ModalOverlay || ActiveDialog is not { } dialog) return;
        e.Handled = true;
        if (dialog.RequiresDecision)
            ModalFrame.Classes.Add("attention");
        else
            dialog.Close();
    }

    internal void HideModal()
    {
        ModalOverlay.IsVisible = false;
        ModalCard.Child = null;
        ModalFrame.Classes.Remove("attention");
        EditorSurface.IsEnabled = true;
        ApplyKeyBindings();
        var previous = _previousFocus;
        _previousFocus = null;
        previous?.Focus();
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext!;

    private void Minimize_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeRestore_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    private async void Settings_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var saved = await new SettingsWindow(ViewModel).ShowDialog<bool>(this);
        if (!saved) return;
        _recoveryTimer.Interval = TimeSpan.FromSeconds(ViewModel.UserSettings.Preferences.RecoverySeconds);
        ApplyKeyBindings();
        ViewModel.StatusText = "Settings saved";
    }

    private void ApplyKeyBindings()
    {
        KeyBindings.Clear();
        foreach (var definition in ShortcutCatalog.All)
        {
            var gestureText = ViewModel.UserSettings.KeyBindings.GetValueOrDefault(definition.Id, string.Empty);
            if (string.IsNullOrWhiteSpace(gestureText)) continue;

            var command = definition.Id switch
            {
                KeyBindingDefaults.Save => ViewModel.SaveCommand,
                KeyBindingDefaults.Undo => ViewModel.UndoCommand,
                KeyBindingDefaults.Redo => ViewModel.RedoCommand,
                KeyBindingDefaults.Erase => ViewModel.EraseCommand,
                KeyBindingDefaults.CommandBar => new RelayCommand(ToggleCommandFocus, () => ViewModel.HasDrawing),
                KeyBindingDefaults.ToggleGrid => ViewModel.ToggleGridCommand,
                KeyBindingDefaults.ToggleOrtho => ViewModel.ToggleOrthoCommand,
                KeyBindingDefaults.TogglePolar => ViewModel.TogglePolarCommand,
                KeyBindingDefaults.ToggleGridSnap => ViewModel.ToggleSnapCommand,
                KeyBindingDefaults.ToggleObjectSnap => ViewModel.ToggleObjectSnapCommand,
                _ when definition.CommandParameter is not null => ViewModel.SelectToolCommand,
                _ => null
            };
            if (command is null) continue;

            if (ShortcutCatalog.ParseGesture(gestureText) is not { } gesture)
            {
                ViewModel.StatusText = $"Ignored invalid shortcut for {definition.Name}: {gestureText}";
                continue;
            }
            var binding = new KeyBinding { Gesture = gesture, Command = command };
            if (definition.CommandParameter is not null) binding.CommandParameter = definition.CommandParameter;
            KeyBindings.Add(binding);
        }

        UpdateViewTips();
    }

    private void UpdateViewTips()
    {
        foreach (var button in ViewActions.Children.OfType<Button>()) UpdateViewTip(button);
    }

    private void UpdateViewTip(Button button)
    {
        if (button.Tag is not string action || DataContext is not MainViewModel owner) return;
        var title = AutomationProperties.GetName(button)!;
        if (DrawingViewport.ViewGesture(this, action) is { } gesture) title += $" ({gesture})";
        var help = action switch
        {
            _ when !owner.HasLayout => "Open a drawing to use view commands.",
            "ZoomAll" => "You can also double-click the middle mouse button.",
            "ZoomSelection" when !owner.HasSelection => "Select one or more objects to zoom to them.",
            "PreviousView" when !owner.CanGoBack => "Pan or zoom to create a previous view.",
            "NextView" when !owner.CanGoForward => "Return to a previous view first.",
            _ => null
        };
        ToolTip.SetTip(button, help is null ? title : new CommandTip(title, help));
        AutomationProperties.SetHelpText(button, help);
    }

    private async void MainWindow_OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (ActiveDialog is { } modal)
        {
            e.Cancel = true;
            modal.Close();
            return;
        }
        if (_closeApproved || (!ViewModel.HasUnsavedWork && !Scripts.HasUnsavedScript))
        {
            SaveWindowSettings();
            return;
        }

        e.Cancel = true;
        if (_closePromptOpen) return;

        _closePromptOpen = true;
        try
        {
            if (!await Scripts.ConfirmCloseAsync(this)) return;
            if (ViewModel.HasUnsavedWork)
            {
                var choice = await new UnsavedChangesDialog(ViewModel.UnsavedWorkSummary)
                    .ShowDialog<UnsavedChangesChoice>(this);
                if (choice == UnsavedChangesChoice.Cancel) return;
                if (choice == UnsavedChangesChoice.Save && !await ViewModel.SaveAllUnsavedWorkAsync()) return;
                if (choice == UnsavedChangesChoice.Discard) ViewModel.DiscardRecoveryCopies();
            }

            _closeApproved = true;
            Close();
        }
        finally
        {
            _closePromptOpen = false;
        }
    }

    private void RestoreWindowSettings()
    {
        if (DataContext is not MainViewModel viewModel) return;
        var settings = viewModel.UserSettings.Window;
        CollapseRibbon.IsChecked = settings.IsRibbonCollapsed;
        UpdateRibbon();
        if (double.IsFinite(settings.Width)) Width = Math.Clamp(settings.Width, MinWidth, 7680);
        if (double.IsFinite(settings.Height)) Height = Math.Clamp(settings.Height, MinHeight, 4320);
        if (settings.IsMaximized) WindowState = WindowState.Maximized;
    }

    private void CaptureNormalWindowSize()
    {
        if (DataContext is not MainViewModel viewModel || WindowState != WindowState.Normal) return;
        viewModel.UserSettings.Window.Width = Math.Max(MinWidth, ClientSize.Width);
        viewModel.UserSettings.Window.Height = Math.Max(MinHeight, ClientSize.Height);
    }

    private void SaveWindowSettings()
    {
        if (DataContext is not MainViewModel viewModel) return;
        CaptureNormalWindowSize();
        viewModel.UserSettings.Window.IsMaximized = (_beforeFullScreen ?? WindowState) == WindowState.Maximized;
        try { viewModel.SaveUserSettings(); }
        catch (Exception exception) { viewModel.StatusText = $"Could not save user settings: {exception.Message}"; }
    }

    private void CollapseRibbon_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.UserSettings.Window.IsRibbonCollapsed = CollapseRibbon.IsChecked == true;
        UpdateRibbon();
    }

    private void UpdateRibbon(Button? topic = null)
    {
        var collapsed = CollapseRibbon.IsChecked == true;
        var closingPopup = _openRibbonTopic is not null && topic is null;
        _openRibbonTopic = topic;
        RibbonDismissLayer.IsVisible = topic is not null;
        RibbonContents.Classes.Set("floating", collapsed);
        RibbonContents.IsVisible = Ribbon.IsVisible && (!collapsed || topic is not null);
        if (closingPopup && IsActive) ViewportModulesHost.Canvas?.Focus();
    }

    private void RibbonTopics_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not Button topic || e.KeyModifiers != KeyModifiers.None) return;
        var topics = RibbonTopics.Children;
        var index = e.Key switch
        {
            Key.Left => topics.IndexOf(topic) - 1,
            Key.Right => topics.IndexOf(topic) + 1,
            Key.Home => 0,
            Key.End => topics.Count - 1,
            _ => -1
        };
        if (index >= 0 && index < topics.Count)
            e.Handled = topics[index].Focus(NavigationMethod.Directional);
    }

    private void RibbonTopic_OnClick(object? sender, RoutedEventArgs e)
    {
        if (CollapseRibbon.IsChecked == true && e.Source is Button topic)
            UpdateRibbon(topic == _openRibbonTopic ? null : topic);
    }

    private void RibbonTool_OnClick(object? sender, RoutedEventArgs e)
    {
        // A preselected path or pair can take a measurement before the next canvas click.
        if (e.Source is Button { CommandParameter: "Offset" or "Fillet" or "Chamfer" or "Join" or "Explode" or "Array" or "Stretch" })
            ViewportModulesHost.Canvas?.Focus();
        if (_openRibbonTopic is null || e.Source is not Button button) return;
        if (button.Flyout is { } menu)
        {
            // Keep the anchor visible while a split button's own menu is in use.
            menu.Closed += RibbonMenu_OnClosed;
            return;
        }
        UpdateRibbon();
    }

    private void SelectionMenu_OnOpening(object? sender, EventArgs e)
    {
        if (sender is not MenuFlyout menu) return;
        var engine = ViewModel.Commands;
        var canvas = ViewportModulesHost.Canvas;
        var available = canvas?.CanQuickSelect ?? (ViewModel.HasDrawing && !engine.HasPendingInput);
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            if (item.Tag is string filter && ViewModel.ActiveDrawing is { } drawing)
            {
                var layers = drawing.Layers.Where(l => l.IsVisible).ToDictionary(l => l.Id, l => l.Name);
                if (filter == "View")
                {
                    item.Items.Clear();
                    var counts = drawing.Entities.Where(e => e.View != null && e.IsViewVisible && layers.ContainsKey(e.LayerId))
                        .CountBy(e => e.View!.Id).ToDictionary();
                    foreach (var view in drawing.Views.Where(v => counts.ContainsKey(v.Id)).OrderBy(v => v.Name))
                    {
                        var choice = new MenuItem { Header = $"{view.Name}  ({counts[view.Id]})" };
                        choice.Click += (_, _) =>
                        {
                            engine.SelectView(view.Id);
                            Dispatcher.UIThread.Post(() => canvas?.Focus());
                        };
                        item.Items.Add(choice);
                    }
                    item.IsEnabled = available && item.Items.Count > 0;
                    continue;
                }
                var groups = drawing.Entities.Where(entity => entity.IsViewVisible && layers.ContainsKey(entity.LayerId))
                    .GroupBy(entity => filter == "Type" ? entity.Kind.ToString() : layers[entity.LayerId]);
                item.Items.Clear();
                foreach (var group in groups.OrderBy(g => g.Key))
                {
                    var choice = new MenuItem { Header = $"{group.Key}  ({group.Count()})" };
                    var command = $"SELECT {filter} \"{group.Key.Replace("\"", "\"\"")}\"";
                    choice.Click += (_, _) =>
                    {
                        engine.Execute(command);
                        Dispatcher.UIThread.Post(() => canvas?.Focus());
                    };
                    item.Items.Add(choice);
                }
                item.IsEnabled = available && item.Items.Count > 0;
                continue;
            }
            if (item.Tag is not SelectionAction action) continue;
            item.InputGesture = DrawingViewport.SelectionGesture(this, action);
            item.IsEnabled = available && action switch
            {
                SelectionAction.SameType or SelectionAction.SameLayer or SelectionAction.Similar or SelectionAction.None => ViewModel.HasSelection,
                SelectionAction.Previous => engine.HasPreviousSelection,
                _ => true
            };
        }
    }

    private void SelectObjects_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: SelectionAction action }) return;
        if (ViewportModulesHost.Canvas is { } canvas)
        {
            canvas.SelectObjects(action);
            Dispatcher.UIThread.Post(() => canvas.Focus());
        }
        else ViewModel.Commands.SelectObjects(action);
    }

    private void RibbonMenu_OnClosed(object? sender, EventArgs e)
    {
        if (sender is FlyoutBase menu) menu.Closed -= RibbonMenu_OnClosed;
        UpdateRibbon();
    }

    private void DismissRibbon_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_openRibbonTopic is null) return;
        UpdateRibbon();
        if (sender == RibbonDismissLayer) e.Handled = true;
    }

    private void CoordinateInput_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None &&
            CoordinateInput.CaretIndex == CoordinateInput.Text?.Length &&
            CoordinateInput.SelectionStart == CoordinateInput.SelectionEnd &&
            CommandSuggestion().Completion is { } completion)
        {
            RecallEntry(completion);
            e.Handled = true;
            return;
        }
        if (ViewModel.Commands.Vertices.Count > 0 && string.IsNullOrEmpty(CoordinateInput.Text))
        {
            var canvas = ViewportModulesHost.Canvas;
            var result = (e.Key, e.KeyModifiers) switch
            {
                (Key.Back, KeyModifiers.None) => canvas?.RemoveLastPolylineVertex() ?? ViewModel.Commands.RemoveLastPolylineVertex(),
                (Key.Enter, KeyModifiers.Control) => canvas?.ClosePolyline() ?? ViewModel.Commands.ClosePolyline(),
                _ => null
            };
            if (result is not null)
            {
                CommandError.Text = result.Success ? null : result.Message;
                e.Handled = true;
                return;
            }
        }
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Up or Key.Down &&
            CurrentHistory?.Recall(ViewModel.CoordinateInputText, e.Key == Key.Up) is { } entry)
        {
            RecallEntry(entry);
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        SubmitCoordinate();
        e.Handled = true;
    }

    private void MainWindow_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (ActiveDialog != null) return;
        if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control && _openRibbonTopic is null &&
            ViewModel.IsWelcomeVisible && !ViewModel.HasNoRecentItems)
        {
            RecentFiles.FocusSearch();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F11 && e.KeyModifiers == KeyModifiers.None)
        {
            Navigate("FullScreen");
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Escape) return;
        if (_openRibbonTopic is not null)
        {
            UpdateRibbon();
            e.Handled = true;
            return;
        }
        if (ViewportModulesHost.HandleEscape())
        {
            e.Handled = true;
            return;
        }

        if (ViewModel.Commands.HasPendingInput)
        {
            var tool = ViewModel.ActiveTool;
            if (ViewModel.Commands.IsPlacingDraft) ViewModel.ActiveTool = "Select";
            else ViewModel.Commands.Cancel();
            ViewModel.CoordinateInputText = string.Empty;
            ViewModel.StatusText = $"Cancelled {tool} operation";
            e.Handled = true;
            return;
        }

        if (ViewModel.ActiveTool == "Select") return;
        ViewModel.SelectToolCommand.Execute("Select");
        e.Handled = true;
    }

    private void Navigate_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string action }) Navigate(action);
    }

    private void Navigate(string action)
    {
        var canvas = ViewportModulesHost.Canvas;
        if (action == "FullScreen" && _beforeFullScreen is { } previous)
        {
            WindowState = previous;
            _beforeFullScreen = null;
            ShowWorkspaceChrome(true);
        }
        else if (canvas is null || !canvas.IsEffectivelyVisible)
        {
            ViewModel.StatusText = "Open a drawing and show the Viewer from the View tab.";
            return;
        }
        else if (action == "FullScreen")
        {
            _beforeFullScreen = WindowState;
            ShowWorkspaceChrome(false);
            WindowState = WindowState.FullScreen;
        }
        else canvas.RequestNavigation(action);
        canvas?.Focus();
    }

    private void ShowWorkspaceChrome(bool visible)
    {
        TitleBar.IsVisible = Ribbon.IsVisible = ProjectStrip.IsVisible = DrawingStrip.IsVisible = visible;
        UpdateRibbon();
        ExitFullScreen.IsVisible = !visible;
        ViewportModulesHost.SetViewerOnly(!visible);
    }

    private void Workspace_OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        // Share the height left after the ribbon, command line and status bar are measured.
        Scripts.Height = Math.Clamp(Math.Floor(e.NewSize.Height * 0.4), 136, 224);
    }

    private void CoordinateSubmit_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SubmitCoordinate();

    private void RememberPlacement(CommandResult result)
    {
        if (result.ReplayCommand is { } command) CurrentHistory?.Remember(command);
    }

    private void SubmitCoordinate()
    {
        var input = ViewModel.CoordinateInputText;
        if (ViewModel.SubmitMultiline(input) is { } script)
        {
            CommandError.Text = script.Error is null ? null : script.Message;
            CoordinateInput.Focus();
            if (script.Error is { } error)
            {
                CoordinateInput.CaretIndex = error.Offset;
                CoordinateInput.SelectionStart = error.Offset;
                CoordinateInput.SelectionEnd = error.Offset + error.Line.Length;
            }
            return;
        }
        var history = CurrentHistory;
        var result = ViewportModulesHost.SubmitCoordinate(input) ?? ViewModel.Commands.Execute(input);
        CommandError.Text = result.Success ? null : result.Message;
        if (!result.Success) return;
        if (result.ReplayCommand is null && !ViewModel.Commands.IsPlacingDraft) history?.Remember(input);
        ViewModel.CoordinateInputText = string.Empty;
        // A coordinate submitted here keeps keyboard entry and history in this field.
        CoordinateInput.Focus();
    }

    private async void NewProject_OnClick(object? sender, RoutedEventArgs e) =>
        await new NewProjectDialog(ViewModel).ShowDialog(this);

    private async void History_OnClick(object? sender, RoutedEventArgs e)
    {
        try { await new VersionHistoryDialog(ViewModel).ShowDialog(this); }
        catch (Exception ex) { ViewModel.StatusText = ex.Message; }
    }

    private async void SheetOutput_OnClick(object? sender, RoutedEventArgs e)
    {
        try { await new SheetOutputDialog(ViewModel).ShowDialog(this); }
        catch (Exception ex) { ViewModel.StatusText = ex.Message; }
    }

    private async void OpenProject_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open DatumForge project",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("DatumForge project") { Patterns = [$"*{ProjectStore.ProjectExtension}"] }]
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path is null) return;

        try { await ViewModel.OpenProjectAsync(path); }
        catch (Exception exception) { ViewModel.StatusText = $"Could not open project: {exception.Message}"; }
    }

    private async void Holes_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.ActiveDrawing is not { } drawing) return;
        var dialog = new HoleFeaturesDialog(ViewModel.Commands, ViewportModulesHost.Canvas is { IsEffectivelyVisible: true });
        if (await dialog.ShowDialog<HoleFeaturesDialog.Result?>(this) is not { } result || ViewModel.ActiveDrawing != drawing) return;
        ViewModel.ActiveTool = "Select";
        if (result.Place)
        {
            ViewModel.CoordinateInputText = string.Empty;
            CommandError.Text = null;
            if (ViewModel.Commands.BeginHolePlacement(result.Command).Success) ViewportModulesHost.Canvas?.Focus();
            return;
        }
        if (result.Circles.Length > 0) ViewModel.Commands.SetSelection(result.Circles);
        if (ViewModel.Commands.Execute(result.Command).Success) CurrentHistory?.Remember(result.Command);
    }

    private async void Hatch_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.ActiveDrawing is not { } drawing) return;
        var dialog = new HatchDialog(ViewModel.Commands);
        if (await dialog.ShowDialog<HatchDialog.Result?>(this) is { } result && ViewModel.ActiveDrawing == drawing)
        {
            ViewModel.ActiveTool = "Select";
            ViewModel.Commands.SetSelection(result.Boundaries);
            if (ViewModel.Commands.Execute(result.Command).Success) CurrentHistory?.Remember(result.Command);
        }
    }

    private async void ObjectBrowser_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.ActiveDrawing is not { } drawing) return;
        var dialog = new ObjectBrowserDialog(ViewModel.Commands);
        if (await dialog.ShowDialog<ObjectBrowserDialog.Result?>(this) is not { } result || ViewModel.ActiveDrawing != drawing) return;
        ViewModel.ActiveTool = "Select";
        if (!ViewModel.Commands.SelectVisible(result.Ids).Success) return;
        if (result.Action == "Locate") ViewportModulesHost.Canvas?.Navigate("ZoomSelection");
        if (result.Action is "Link" or "Unlink")
        {
            var command = "DRAFT " + result.Action.ToUpperInvariant();
            if (ViewModel.Commands.Execute(command).Success) CurrentHistory?.Remember(command);
        }
    }

    private async void ViewManager_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.ActiveDrawing is not { } drawing) return;
        var dialog = new ViewManagerDialog(ViewModel.Commands);
        if (await dialog.ShowDialog<ViewManagerDialog.Result?>(this) is not { } result || ViewModel.ActiveDrawing != drawing) return;
        if (result.Action is "Edit" or "Create")
        {
            await ShowDraftAsync(new DrawingViewsDialog(ViewModel.Commands, result.ViewId, result.Action == "Create"));
            return;
        }
        ViewModel.ActiveTool = "Select";
        if (result.ViewId is { } id && ViewModel.Commands.SelectView(id).Success && result.Action == "Locate")
            ViewportModulesHost.Canvas?.Navigate("ZoomSelection");
    }

    private async void Draft_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.ActiveDrawing is null) return;
        var engine = ViewModel.Commands;
        var code = (sender as Button)?.Tag as string;
        DraftForm dialog = code switch
        {
            "VIEW" => new DrawingViewsDialog(engine),
            "PROJECT" or "ISO" or "SYNC" or "GUIDES" => new ProjectionDialog(engine, code),
            "SECTION" or "AXIAL" or "CUTMARK" => new SectionDialog(engine, code),
            "DETAIL" or "DETAILMARK" or "RELABEL" => new DetailDialog(engine, code),
            "DATUM" => new MechanicalSymbolsDialog(engine),
            "GEAR" => new GearGeneratorDialog(engine, ViewportModulesHost.Canvas is { IsEffectivelyVisible: true }),
            "SHEET" or "ROW" => new SheetDesignerDialog(engine, code),
            "TOLERANCE" => new AnnotationEditDialog(engine),
            _ => throw new InvalidOperationException($"Unknown drafting tool '{code}'.")
        };
        await ShowDraftAsync(dialog);
    }

    private async Task ShowDraftAsync(DraftForm dialog)
    {
        if (ViewModel.ActiveDrawing is not { } drawing) return;
        if (await dialog.ShowDialog<string?>(this) is { } command && ViewModel.ActiveDrawing == drawing)
        {
            ViewModel.ActiveTool = "Select";
            if (dialog is GearGeneratorDialog { PlaceInViewport: true })
            {
                ViewModel.CoordinateInputText = string.Empty;
                CommandError.Text = null;
                if (ViewModel.Commands.BeginGearPlacement(command).Success) ViewportModulesHost.Canvas?.Focus();
                return;
            }
            if (dialog.SourceViewId is { } id) ViewModel.Commands.SelectView(id);
            if (ViewModel.Commands.Execute(command).Success) CurrentHistory?.Remember(command);
        }
    }

    private async void DimensionStyle_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.ActiveDrawing is not { } drawing) return;
        var dialog = new DimensionStyleDialog(drawing.DimensionStyle);
        if (await dialog.ShowDialog<Core.Models.DimensionStyle?>(this) is { } style && ViewModel.ActiveDrawing == drawing)
            ViewModel.Commands.SetDimensionStyle(style);
    }

    private void OpenSample_OnClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.OpenSampleDrawing();
        UpdateLayout();
        if (ViewportModulesHost.Canvas is { IsEffectivelyVisible: true } canvas)
        {
            canvas.Navigate("ZoomAll");
            canvas.Focus();
        }
    }

    private async void NewDrawing_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var target = ViewModel.SelectedProjectTab;
        try
        {
            var template = await ViewModel.ReadTemplateAsync(ViewModel.DefaultTemplate);
            if (target == ViewModel.SelectedProjectTab && ActiveDialog == null)
                await StartDrawingAsync(template);
        }
        catch (Exception ex)
        {
            ViewModel.StatusText = $"Could not create drawing: {ex.Message}";
            if (ActiveDialog == null && target == ViewModel.SelectedProjectTab) await ChooseTemplateAsync();
        }
    }

    private async void Templates_OnClick(object? sender, RoutedEventArgs e) => await ChooseTemplateAsync();

    private async Task ChooseTemplateAsync()
    {
        var dialog = new DrawingTemplatesDialog(ViewModel);
        if (await dialog.ShowDialog<bool>(this)) await StartDrawingAsync(dialog.Selection);
    }

    private async Task StartDrawingAsync(DrawingTemplate? template)
    {
        if (ViewModel.HasProject)
        {
            if (!await new NewDrawingDialog(ViewModel, template).ShowDialog<bool>(this)) return;
        }
        else if (template == null) ViewModel.NewTemporaryDrawing();
        else ViewModel.CreateFromTemplate(template);
        if (template?.Drawing.Entities.Count > 0)
        {
            UpdateLayout();
            ViewportModulesHost.Canvas?.Navigate("ZoomAll");
        }
    }

    private async void SaveTemplate_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedDrawingTab is { } tab)
            await new SaveDrawingDialog(ViewModel, tab, template: true).ShowDialog(this);
    }

    private async void CloseDrawing_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: DrawingTabViewModel { IsStandalone: true } tab }) return;
        var choice = UnsavedChangesChoice.Cancel;
        if (tab.IsDirty)
        {
            choice = await new UnsavedChangesDialog($"{tab.Name} has unsaved changes.")
                .ShowDialog<UnsavedChangesChoice>(this);
            if (choice == UnsavedChangesChoice.Cancel) return;
            if (choice == UnsavedChangesChoice.Save && !await ViewModel.SaveStandaloneDrawingAsync(tab)) return;
        }
        ViewModel.CloseStandaloneDrawing(tab, discard: choice == UnsavedChangesChoice.Discard);
    }

    private static readonly FilePickerFileType SvgFile = new("Scalable Vector Graphics")
    {
        Patterns = ["*.svg"],
        MimeTypes = ["image/svg+xml"]
    };

    internal Func<Task<string?>> RequestSvgImportPathAsync { get; set; }

    private async Task<string?> PickSvgImportPathAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Import SVG",
            AllowMultiple = false,
            FileTypeFilter = [SvgFile]
        });
        using var file = files.FirstOrDefault();
        if (file is null) return null;
        return file.TryGetLocalPath() ?? throw new IOException("Choose a local SVG file.");
    }

    private async void ImportSvg_OnClick(object? sender, RoutedEventArgs e)
    {
        var target = ViewModel.ActiveDrawing;
        var project = ViewModel.SelectedProjectTab;
        try
        {
            if (await RequestSvgImportPathAsync() is not { } path) return;
            if (ViewModel.ActiveDrawing != target || ViewModel.SelectedProjectTab != project)
            {
                ViewModel.StatusText = "SVG import cancelled because the active drawing changed.";
                return;
            }
            if (!await ViewModel.ImportSvgAsync(path)) return;
            UpdateLayout();
            if (ViewportModulesHost.Canvas is { IsEffectivelyVisible: true } canvas)
            {
                var status = ViewModel.StatusText;
                var problem = canvas.Navigate("ZoomSelection");
                canvas.Focus();
                ViewModel.StatusText = problem is null ? status : $"{status} · {problem}";
            }
        }
        catch (Exception exception) { ViewModel.StatusText = $"Could not import SVG: {exception.Message}"; }
    }

    private async Task<string?> PickSvgPathAsync(string suggestedName)
    {
        using var file = await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Export drawing as SVG",
            SuggestedFileName = suggestedName,
            DefaultExtension = "svg",
            FileTypeChoices = [SvgFile],
            ShowOverwritePrompt = true
        });
        if (file is null) return null;
        return file.TryGetLocalPath() ?? throw new IOException("Choose a local SVG file.");
    }

    private async Task<string?> PickDrawingAsync(string title)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("DatumForge drawing") { Patterns = [$"*{ProjectStore.DrawingExtension}"] }]
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async void OpenDrawing_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (await PickDrawingAsync("Open DatumForge drawing") is { } path)
                await ViewModel.OpenDrawingAsync(path);
        }
        catch (Exception exception) { ViewModel.StatusText = $"Could not open drawing: {exception.Message}"; }
    }

    private async void ImportDrawing_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (ViewModel.SelectedProjectTab?.Workspace is not { } workspace) return;
        try
        {
            var path = await PickDrawingAsync($"Import standalone drawing into {workspace.Project.Name}");
            if (path is not null && ViewModel.SelectedProjectTab?.Workspace == workspace)
                await ViewModel.ImportDrawingAsync(path);
        }
        catch (Exception exception) { ViewModel.StatusText = $"Could not import drawing: {exception.Message}"; }
    }
}
