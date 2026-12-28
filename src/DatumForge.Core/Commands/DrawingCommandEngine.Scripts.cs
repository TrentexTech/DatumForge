using System.Text;
using DatumForge.Core.Editing;

namespace DatumForge.Core.Commands;

public enum ScriptExecutionMode { Atomic, LineByLine }

public sealed record ScriptError(int LineNumber, int Offset, string Line, string Message);

public sealed record ScriptResult(int CommandsCompleted, ScriptError? Error)
{
    public bool Success => Error is null;
    public bool RolledBack { get; init; }
    public string? LastOutput { get; init; }
    public string? Report { get; init; }
    public string Message => Error is { } error
        ? $"Line {error.LineNumber}: {error.Message} · " + (RolledBack ? "No changes applied" : $"{CommandsCompleted} completed")
        : LastOutput is null ? Summary : $"{LastOutput} · {Summary}";

    private string Summary => CommandsCompleted switch
    {
        0 => "No commands to run.",
        1 => "1 command completed.",
        _ => $"{CommandsCompleted} commands completed."
    };
}

public sealed partial class DrawingCommandEngine
{
    private sealed record ResumeState(int Line, string Prefix, CommandExpressions Expressions);
    private ResumeState? _resume;

    /// <summary>
    /// Execute complete commands starting at a one-based line number. Atomic runs
    /// publish one result after validation. LineByLine keeps every successful prefix.
    /// </summary>
    public ScriptResult ExecuteScript(string script, int startLine = 1, ScriptExecutionMode mode = ScriptExecutionMode.Atomic)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentOutOfRangeException.ThrowIfLessThan(startLine, 1);
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (mode == ScriptExecutionMode.LineByLine || Drawing is null || HasPendingInput || IsSelectingTargets)
            return RunLines(script, startLine, mode);

        var batch = new DrawingEditJournal.ScriptBatch(Drawing, Layout);
        var staged = new DrawingCommandEngine(batch.Drawing, batch.Journal)
        {
            Layout = batch.Layout,
            MeasureTextInEms = MeasureTextInEms,
            LineHeightInEms = LineHeightInEms,
            ArcOrder = ArcOrder,
            Tool = Tool,
            UsesPickedPivot = UsesPickedPivot
        };
        staged.SetSelection(Selection);
        staged._previousSelection = _previousSelection;
        var result = staged.RunLines(script, startLine, mode);
        if (!result.Success)
        {
            result = result with
            {
                RolledBack = true,
                Report = result.Report is null ? null : $"Script rolled back. Results refer to the discarded drawing.{Environment.NewLine}{result.Report}"
            };
            Publish(CommandResult.Failure(result.Message) with { Report = result.Report });
            return result;
        }
        if (result.CommandsCompleted == 0) return result;

        var changed = batch.CommitTo(Journal, result.CommandsCompleted);
        var sessionChanged = Tool != staged.Tool || !_selection.SetEquals(staged.Selection);
        Tool = staged.Tool;
        UsesPickedPivot = staged.UsesPickedPivot;
        SetSelection(staged.Selection);
        _previousSelection = staged._previousSelection;
        UpdateTransformSources();
        var effect = changed ? CommandEffect.Script : sessionChanged ? CommandEffect.Selection : CommandEffect.None;
        Publish(new(true, true, result.Message, effect) { Report = result.Report });
        return result;
    }

    private ScriptResult RunLines(string script, int startLine, ScriptExecutionMode mode)
    {
        var resume = mode == ScriptExecutionMode.LineByLine && _resume is { } saved &&
            saved.Line == startLine && script.StartsWith(saved.Prefix, StringComparison.Ordinal) ? saved : null;
        _resume = null;
        var expressions = resume?.Expressions ?? new CommandExpressions(Drawing);
        string? lastOutput = null;
        StringBuilder? report = null;
        var completed = 0;
        var lineNumber = 0;
        var offset = 0;
        using var reader = new StringReader(script);
        while (reader.ReadLine() is { } line)
        {
            var start = offset;
            offset += line.Length;
            if (offset < script.Length && script[offset] == '\r') offset++;
            if (offset < script.Length && script[offset] == '\n') offset++;

            lineNumber++;
            var input = (lineNumber == 1 ? line.TrimStart('\uFEFF') : line).Trim();
            if (input.Length == 0 || input[0] is '#' or ';' || input.StartsWith("//", StringComparison.Ordinal))
                continue;

            // A live resume keeps the original entity IDs and computed point values.
            // A fresh start at a later line can reconstruct pure assignments only.
            if (lineNumber < startLine)
            {
                if (resume is null && DrawingCommands.TrySplit(input, out var previous, out var arguments) &&
                    previous is DrawingCommand.Let or DrawingCommand.Point)
                {
                    try { expressions.Assign(arguments, previous == DrawingCommand.Point); }
                    catch (ExpressionError error) { return new(0, new(lineNumber, start, line, error.Message)); }
                }
                continue;
            }

            var result = ExecuteScriptLine(input, mode, expressions, out var command);
            if (result.Report is { } details)
            {
                report ??= new();
                const int limit = 65536;
                if (report.Length < limit)
                {
                    if (report.Length > 0) report.AppendLine();
                    report.Append($"Line {lineNumber} · ").Append(details);
                    if (report.Length >= limit)
                    {
                        report.Length = limit;
                        report.AppendLine().Append("Report truncated.");
                    }
                }
            }
            if (!result.Success)
            {
                if (mode == ScriptExecutionMode.LineByLine && lineNumber > 1)
                    _resume = new(lineNumber, script[..start], expressions);
                return new(completed, new(lineNumber, start, line, result.Message)) { Report = report?.ToString() };
            }
            if (command is DrawingCommand.Calc or DrawingCommand.Vars || result.Report is not null) lastOutput = result.Message;
            completed++;
        }
        return new(completed, null) { LastOutput = lastOutput, Report = report?.ToString() };
    }

    private CommandResult ExecuteScriptLine(string input, ScriptExecutionMode mode, CommandExpressions expressions,
        out DrawingCommand command)
    {
        var recognized = DrawingCommands.TrySplit(input, out command, out var arguments);
        if (Drawing is null)
            return Publish(CommandResult.Failure("Open a drawing first."));
        if (HasPendingInput || IsSelectingTargets)
            return Publish(CommandResult.Failure("Finish or cancel the current operation before running a script."));
        if (!recognized)
            return Publish(CommandResult.Failure($"Unknown command '{input.Split((char[]?)null, 2)[0]}'."));
        if (mode == ScriptExecutionMode.Atomic && command is DrawingCommand.Undo or DrawingCommand.Redo)
            return Publish(CommandResult.Failure("UNDO and REDO require line-by-line mode."));
        if (arguments.Length == 0 && DrawingCommands.UsesSelectionOnly(command)) return Publish(Edit(command));
        if (arguments.Length == 0 && Selection.Count > 0 && command is DrawingCommand.CenterMark or DrawingCommand.Centerline)
            return Publish(AnnotateCenters(command));
        if (arguments.Length == 0 && DrawingCommands.IsTool(command) && command != DrawingCommand.Select)
            return Publish(CommandResult.Failure($"Supply all arguments for {command} on one line."));

        return ExecuteCommand(command, arguments, expressions);
    }
}
