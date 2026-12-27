using static DatumForge.Core.Commands.DrawingCommandEngine;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private bool _editingFirstOfPair;
    private bool _replaceField;

    private bool HasMeasurementPair => CanEnterDirection || ActiveTool == "Rectangle" && _anchor is not null ||
        ActiveTool == "Chamfer" && !Engine.IsSelectingTargets;
    private bool HasSizeFields => ActiveTool is "Rectangle" or "Chamfer";

    // A separator normally puts input in the second field, including when
    // the command bar supplies the pair. Tab can return to the first field.
    private bool EditingSecondField => !_editingFirstOfPair && CommandText is { } text &&
        (SeparatorIndex(text) >= 0 || CanEnterDirection && text.EndsWith('°'));

    private int SeparatorIndex(string text) => HasSizeFields
        ? text.AsSpan().IndexOfAny('x', 'X', '×') : text.IndexOf('<');

    private (string First, string Second) MeasurementFields(string? input)
    {
        var text = input?.Trim() ?? "";
        var separator = SeparatorIndex(text);
        if (separator >= 0) return (text[..separator], text[(separator + 1)..]);
        return CanEnterDirection && text.EndsWith('°') ? ("", text) : (text, "");
    }

    private void SetMeasurementFields(string first, string second, bool editingSecond)
    {
        var separator = HasSizeFields ? "x" : "<";
        _editingFirstOfPair = !editingSecond && second.Length > 0;
        var text = editingSecond || second.Length > 0 ? first + separator + second : first;
        SetCurrentValue(CommandTextProperty, text);
        // Changing the active field can leave the command text unchanged.
        InvalidateVisual();
    }

    private void SwitchMeasurementField()
    {
        var (first, second) = MeasurementFields(CommandText);
        _replaceField = true;
        SetMeasurementFields(first, second, !EditingSecondField);
    }

    private bool EditMeasurementField(string text, bool backspace = false)
    {
        var characters = HasSizeFields ? RectangleCharacters : DirectionCharacters;
        if (text.AsSpan().IndexOfAnyExcept(characters) >= 0) return false;

        var (first, second) = MeasurementFields(EditingMeasurement ? CommandText : null);
        var editingSecond = EditingSecondField;
        if (SeparatorIndex(text) >= 0)
        {
            // A single separator moves to the second field. A complete pair
            // can also arrive in a single text input event.
            if (text.Length == 1)
            {
                _replaceField = true;
                SetMeasurementFields(first, second, true);
            }
            else
            {
                if (!IsMeasurementText(text)) return false;
                var pair = MeasurementFields(text);
                _replaceField = false;
                SetMeasurementFields(pair.First, pair.Second, true);
            }
            return true;
        }

        var field = editingSecond ? second : first;
        if (backspace)
        {
            if (field.Length == 0 && editingSecond && CanEnterDirection)
            {
                _replaceField = false;
                SetMeasurementFields(first, "", false);
                return true;
            }
            if (field.Length > 0) field = field[..^1];
        }
        else
            field = _replaceField ? text : field + text;
        if (field.StartsWith('e') || field.StartsWith('E')) return false;
        _replaceField = false;
        if (editingSecond) second = field;
        else first = field;
        SetMeasurementFields(first, second, editingSecond);
        return true;
    }
}
