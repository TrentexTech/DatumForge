using DatumForge.Core.Commands;
using DatumForge.Core.Models;

namespace DatumForge.App.Controls;

public sealed partial class DrawingViewport
{
    private bool NeedsEditableLayer => Engine.NeedsEditableLayer;

    public CommandResult SubmitCoordinate(string? input)
    {
        if (_grip is not null)
        {
            if (!DrawingCommands.TrySplit(input, out _, out _)) return SubmitGrip(input);
            EndGrip();
        }
        var context = Engine.CanMeasure && !DrawingCommands.TrySplit(input, out _, out _)
            ? MeasurementInput(_lastPointerPosition is { } mouse ? ToWorld(mouse) : null, out _)
            : default;
        var placingDraft = Engine.IsPlacingDraft;
        var result = Engine.Execute(input, context);
        if (placingDraft && result.Success) SetCurrentValue(CommandTextProperty, string.Empty);
        return ProcessResult(result);
    }

    private void ProcessInputPoint(CadPoint point) => ProcessResult(Engine.SubmitPoint(point));

    private void FinishPolyline() => SubmitCoordinate("");

    internal CommandResult ClosePolyline() => ProcessResult(Engine.ClosePolyline());

    internal CommandResult RemoveLastPolylineVertex() => ProcessResult(Engine.RemoveLastPolylineVertex());

    private CommandResult ProcessResult(CommandResult result)
    {
        if (!result.Success) return result;
        _snapGuide = null;
        if (!Engine.IsAwaitingText) ClearMeasurement();
        if (CommandEngine is null && ActiveTool != Engine.Tool.ToString())
            SetCurrentValue(ActiveToolProperty, Engine.Tool.ToString());
        if (CommandEngine is null && result.Effect is CommandEffect.Drawing or CommandEffect.Script) RefreshFromModel();
        if (CommandEngine is null && result.Effect == CommandEffect.Properties) _spatialIndex?.OnDrawingChanged(Drawing);
        if (CommandEngine is null && result.Effect == CommandEffect.Selection)
            SelectionChanged?.Invoke(this, new EntitySelectionChangedEventArgs(Engine.Selection.ToArray()));
        if (Engine.IsAwaitingText && !result.Completed) TextEntryRequested?.Invoke(this, EventArgs.Empty);
        if (result.CreatedEntity is { } entity) EntityCreated?.Invoke(this, new EntityCreatedEventArgs(entity));
        if (result.Transform is { } transform)
            TransformRequested?.Invoke(this, new EntityTransformRequestedEventArgs(
                transform.Kind, transform.EntityIds, transform.Reference, transform.Target)
            { Pivot = transform.Pivot });
        RefreshPointerFeedback();
        InvalidateVisual();
        return result;
    }
}
