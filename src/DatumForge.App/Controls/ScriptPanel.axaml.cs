using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DatumForge.App.ViewModels;
using DatumForge.App.Views;
using DatumForge.Core.Commands;
using DatumForge.Infrastructure.Persistence;

namespace DatumForge.App.Controls;

public partial class ScriptPanel : UserControl
{
    private static readonly FilePickerFileType ScriptType = new("DatumForge script")
    {
        Patterns = [$"*{CommandScriptFile.Extension}"]
    };

    private string _fileName = "Untitled.dfscript";
    private string _savedText = "";
    private string? _completedPrefix;
    private int _resumeLine;
    private Guid? _resumeDrawing;

    public ScriptPanel()
    {
        InitializeComponent();
        Editor.AddHandler(KeyDownEvent, Editor_OnKeyDown, RoutingStrategies.Tunnel);
        Editor.TextChanged += (_, _) => UpdateDraft();
        Editor.TextChanging += (_, _) =>
        {
            if (Field.GetError(Editor) is not null) ShowInstructions();
        };
        ShowInstructions();
        UpdateDraft();
        SingleUndo.IsCheckedChanged += (_, _) =>
        {
            ShowInstructions();
            UpdateResume();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && IsVisible) Editor.Focus();
        };
    }

    private string Script => Editor.Text ?? "";
    private bool Atomic => SingleUndo.IsChecked == true;
    internal bool HasUnsavedScript => Script != _savedText;

    private void ShowInstructions() => ShowFeedback(Atomic
        ? "Ctrl+Enter runs all commands. If a line fails, no changes are applied."
        : "Line-by-line mode keeps completed edits on error. Use Resume after correcting the failed line.");

    private void ShowFeedback(string message, bool invalid = false)
    {
        Feedback.Text = message;
        Feedback.Classes.Set("field-error", invalid);
        Field.SetError(Editor, invalid ? message : null);
    }

    private void UpdateDraft()
    {
        FileName.Text = _fileName;
        UnsavedMarker.IsVisible = HasUnsavedScript;
        var title = HasUnsavedScript ? $"{_fileName} (unsaved changes)" : _fileName;
        ToolTip.SetTip(FileName, new CommandTip(title, "Use Save as to save the script separately from the drawing."));
        UpdateResume();
    }

    private void Editor_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.Control) return;
        e.Handled = true;
        Run(1);
    }

    private void Run_OnClick(object? sender, RoutedEventArgs e) => Run(1);

    private bool CanResume => !Atomic && _completedPrefix is { } prefix && Script.StartsWith(prefix, StringComparison.Ordinal)
        && DataContext is MainViewModel owner && owner.ActiveDrawing?.Id == _resumeDrawing;

    private void UpdateResume() => ResumeScript.IsVisible = CanResume;

    private void Resume_OnClick(object? sender, RoutedEventArgs e)
    {
        if (CanResume) Run(_resumeLine);
        else
        {
            UpdateResume();
            ShowFeedback("The drawing or earlier lines changed. Review the script before running it again.");
        }
    }

    private void Run(int startLine)
    {
        if (DataContext is not MainViewModel owner) return;
        var script = Script;
        var result = owner.RunScript(script, startLine, Atomic ? ScriptExecutionMode.Atomic : ScriptExecutionMode.LineByLine);
        ShowFeedback(result.Message, result.Error is not null);
        _completedPrefix = null;
        if (result.Error is { } error)
        {
            Editor.Focus();
            Editor.CaretIndex = error.Offset;
            Editor.SelectionStart = error.Offset;
            Editor.SelectionEnd = error.Offset + error.Line.Length;
            if (!Atomic && (result.CommandsCompleted > 0 || startLine > 1))
            {
                _completedPrefix = script[..error.Offset];
                _resumeLine = error.LineNumber;
                _resumeDrawing = owner.ActiveDrawing?.Id;
                ResumeScript.Content = $"Resume at line {_resumeLine}";
            }
        }
        UpdateResume();
    }

    internal async Task<bool> ConfirmCloseAsync(Window host)
    {
        if (!HasUnsavedScript) return true;
        var choice = await new UnsavedChangesDialog($"Script {_fileName} has unsaved changes.")
            .ShowDialog<UnsavedChangesChoice>(host);
        return choice switch
        {
            UnsavedChangesChoice.Save => await SaveAsAsync(host),
            UnsavedChangesChoice.Discard => true,
            _ => false
        };
    }

    private async void Open_OnClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window host || !await ConfirmCloseAsync(host)) return;
        try
        {
            IsEnabled = false;
            var files = await host.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "Open drawing script",
                FileTypeFilter = [ScriptType],
                AllowMultiple = false
            });
            using var file = files.FirstOrDefault();
            if (file is null) return;
            var path = file.TryGetLocalPath() ?? throw new IOException("Choose a local script file.");
            Editor.Text = await CommandScriptFile.ReadAsync(path);
            _savedText = Script;
            Editor.CaretIndex = 0;
            _completedPrefix = null;
            _fileName = file.Name;
            UpdateDraft();
            ShowFeedback("Review the script, then press Ctrl+Enter to run it on the active drawing.");
        }
        catch (Exception exception) { ShowFeedback($"Could not open script: {exception.Message}"); }
        finally { IsEnabled = true; }
    }

    private async void Save_OnClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window host) await SaveAsAsync(host);
    }

    private async Task<bool> SaveAsAsync(Window host)
    {
        try
        {
            IsEnabled = false;
            using var file = await host.StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Save drawing script",
                SuggestedFileName = _fileName,
                DefaultExtension = CommandScriptFile.Extension.TrimStart('.'),
                FileTypeChoices = [ScriptType],
                ShowOverwritePrompt = true
            });
            if (file is null) return false;
            var path = file.TryGetLocalPath() ?? throw new IOException("Choose a local script file.");
            await CommandScriptFile.SaveAsync(path, Script);
            _fileName = file.Name;
            _savedText = Script;
            UpdateDraft();
            ShowFeedback($"Saved {file.Name}");
            return true;
        }
        catch (Exception exception)
        {
            var message = $"Could not save script: {exception.Message}";
            ShowFeedback(message);
            if (DataContext is MainViewModel owner) owner.StatusText = message;
            return false;
        }
        finally { IsEnabled = true; }
    }
}
