using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using DatumForge.App.ViewModels;
using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App.Views;

public partial class MainWindow
{
    private readonly ConditionalWeakTable<DrawingDocument, CommandHistory> _histories = new();

    private CommandHistory? CurrentHistory =>
        ViewModel.ActiveDrawing is { } drawing && !ViewModel.Commands.IsAwaitingText &&
        ViewModel.CoordinateInputText.AsSpan().IndexOfAny('\r', '\n') < 0
            ? _histories.GetOrCreateValue(drawing)
            : null;

    private static readonly string[] CommandWords = Enum.GetNames<DrawingCommand>().Select(n => n.ToUpperInvariant()).ToArray();

    private (string? Completion, string? Hint) CommandSuggestion()
    {
        if (DataContext is not MainViewModel owner || owner.Commands.IsAwaitingText ||
            CoordinateInput.Text is not { Length: > 0 } text || text.AsSpan().IndexOfAny('\r', '\n') >= 0)
            return default;
        var words = text.TrimStart().Split(' ');
        if (words[0].Length == 0) return default;
        var command = words[0].ToUpperInvariant();
        if (command == "DRAFT" && words.Length > 1 && MechanicalDialog.Usage(words[1]) is { } usage)
            return (words.Length == 2 ? $"DRAFT {words[1].ToUpperInvariant()} " : null, usage);
        if (command == "HATCH" && words.Length > 1)
            return (null, "HATCH  spacing  angle  [pattern  originX  originY  On|Off]");
        IEnumerable<string> options;
        if (words.Length == 1) options = CommandWords;
        else if (command == "DRAFT" && words.Length == 2) options = MechanicalDialog.Codes;
        else if (command == "SELECT" && words.Length == 2)
            options = ["TYPE", "LAYER", "VIEW", "ALL", "EDITABLE", "LAST", "NONE", "INVERT", "PREVIOUS", "SIMILAR", "SAME TYPE", "SAME LAYER"];
        else if (command == "SELECT" && words.Length == 3 && words[1].Equals("TYPE", StringComparison.OrdinalIgnoreCase))
            options = Enum.GetNames<EntityKind>();
        else return default;

        var matches = options.Where(s => s.StartsWith(words[^1], StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0) return default;
        var exact = matches.FirstOrDefault(s => s.Equals(words[^1], StringComparison.OrdinalIgnoreCase));
        if (matches.Length > 1 && exact == null)
            return (null, string.Join("  ·  ", matches.Take(6)) + (matches.Length > 6 ? "  …" : ""));
        words[^1] = exact ?? matches[0];
        var value = string.Join(' ', words);
        return (value + " ", $"Tab  ·  {value}");
    }

    private void UpdateCommandHint()
    {
        CommandHint.Text = CoordinateInput.IsKeyboardFocusWithin && string.IsNullOrEmpty(CommandError.Text)
            ? CommandSuggestion().Hint : null;
        CommandHint.IsVisible = !string.IsNullOrEmpty(CommandHint.Text);
    }

    private void ToggleCommandFocus()
    {
        if (CoordinateInput.IsKeyboardFocusWithin) ViewportModulesHost.Canvas?.Focus();
        else CoordinateInput.Focus();
    }

    private void RecallEntry(string value)
    {
        ViewModel.CoordinateInputText = value;
        CoordinateInput.Focus();
        CoordinateInput.SelectionStart = CoordinateInput.SelectionEnd = CoordinateInput.CaretIndex = value.Length;
    }

    private void CommandHistory_OnClick(object? sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedRight };
        if (CurrentHistory is not { Entries.Count: > 0 } history)
        {
            menu.Items.Add(new MenuItem
            {
                Header = CurrentHistory is null ? "History is available for single commands" : "No recent commands",
                IsEnabled = false
            });
        }
        else
        {
            foreach (var (index, entry) in history.Entries.Index())
            {
                var item = new MenuItem
                {
                    Header = new TextBlock
                    {
                        Classes = { "command-source" },
                        Text = entry,
                        MaxWidth = 440,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                item.Click += (_, _) => Dispatcher.UIThread.Post(() =>
                {
                    if (CurrentHistory == history)
                        RecallEntry(history.Pick(ViewModel.CoordinateInputText, index));
                });
                menu.Items.Add(item);
            }
        }
        menu.ShowAt(HistoryButton);
    }
}
