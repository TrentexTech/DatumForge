using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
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
                    Header = new TextBlock { Text = entry, MaxWidth = 440, TextTrimming = TextTrimming.CharacterEllipsis }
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
