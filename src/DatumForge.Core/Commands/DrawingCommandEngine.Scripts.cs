using DatumForge.Core.Editing;

namespace DatumForge.Core.Commands;

public enum ScriptExecutionMode { Atomic, LineByLine }

public sealed record ScriptError(int LineNumber, int Offset, string Line, string Message);

public sealed record ScriptResult(int CommandsCompleted, ScriptError? Error)
{
    public bool Success => Error is null;
    public bool RolledBack { get; init; }
    public string Message => Error is { } error
        ? $"Line {error.LineNumber}: {error.Message} · " + (RolledBack ? "No changes applied" : $"{CommandsCompleted} completed")
        : CommandsCompleted switch
        {
            0 => "No commands to run.",
            1 => "1 command completed.",
            _ => $"{CommandsCompleted} commands completed."
        };
}

public sealed partial class DrawingCommandEngine
{
    /// <summary>
    /// Execute complete commands starting at a one-based line number. Atomic runs
    /// publish one result after validation. LineByLine keeps every successful prefix.
    /// </summary>
    public ScriptResult ExecuteScript(string script, int startLine = 1, ScriptExecutionMode mode = ScriptExecutionMode.Atomic)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentOutOfRangeException.ThrowIfLessThan(startLine, 1);
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (mode == ScriptExecutionMode.LineByLine || Drawing is null || Anchor is not null)
            return RunLines(script, startLine, mode);

        var batch = new DrawingEditJournal.ScriptBatch(Drawing, Layout);
        var staged = new DrawingCommandEngine(batch.Drawing, batch.Journal)
        {
            Layout = batch.Layout,
            ArcOrder = ArcOrder,
            Tool = Tool
        };
        staged.SetSelection(Selection);
        var result = staged.RunLines(script, startLine, mode);
        if (!result.Success)
        {
            result = result with { RolledBack = true };
            Publish(CommandResult.Failure(result.Message));
            return result;
        }
        if (result.CommandsCompleted == 0) return result;

        var changed = batch.CommitTo(Journal, result.CommandsCompleted);
        var sessionChanged = Tool != staged.Tool || !_selection.SetEquals(staged.Selection);
        Tool = staged.Tool;
        SetSelection(staged.Selection);
        UpdatePivot();
        var effect = changed ? CommandEffect.Script : sessionChanged ? CommandEffect.Selection : CommandEffect.None;
        Publish(new(true, true, result.Message, effect));
        return result;
    }

    private ScriptResult RunLines(string script, int startLine, ScriptExecutionMode mode)
    {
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

            if (++lineNumber < startLine) continue;
            var input = (lineNumber == 1 ? line.TrimStart('\uFEFF') : line).Trim();
            if (input.Length == 0 || input[0] is '#' or ';' || input.StartsWith("//", StringComparison.Ordinal))
                continue;

            var result = ExecuteScriptLine(input, mode);
            if (!result.Success)
                return new(completed, new(lineNumber, start, line, result.Message));
            completed++;
        }
        return new(completed, null);
    }

    private CommandResult ExecuteScriptLine(string input, ScriptExecutionMode mode)
    {
        if (Drawing is null)
            return Publish(CommandResult.Failure("Open a drawing first."));
        if (Anchor is not null)
            return Publish(CommandResult.Failure("Finish or cancel the current operation before running a script."));
        if (!DrawingCommands.TrySplit(input, out var command, out var arguments))
            return Publish(CommandResult.Failure($"Unknown command '{input.Split((char[]?)null, 2)[0]}'."));
        if (mode == ScriptExecutionMode.Atomic && command is DrawingCommand.Undo or DrawingCommand.Redo)
            return Publish(CommandResult.Failure("UNDO and REDO require line-by-line mode."));
        if (arguments.Length == 0 && DrawingCommands.IsTool(command) && command != DrawingCommand.Select)
            return Publish(CommandResult.Failure($"Supply all arguments for {command} on one line."));

        return ExecuteCommand(command, arguments);
    }
}
