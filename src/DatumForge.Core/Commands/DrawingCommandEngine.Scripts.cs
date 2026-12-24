namespace DatumForge.Core.Commands;

public sealed record ScriptError(int LineNumber, int Offset, string Line, string Message);

public sealed record ScriptResult(int CommandsCompleted, ScriptError? Error)
{
    public bool Success => Error is null;
    public string Message => Error is { } error
        ? $"Line {error.LineNumber}: {error.Message} · {CommandsCompleted} completed"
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
    /// Execute complete commands in order, stopping at the first error. Earlier edits
    /// retain their individual journal entries. Line numbers are one-based.
    /// </summary>
    public ScriptResult ExecuteScript(string script, int startLine = 1)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentOutOfRangeException.ThrowIfLessThan(startLine, 1);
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

            var result = ExecuteScriptLine(input);
            if (!result.Success)
                return new(completed, new(lineNumber, start, line, result.Message));
            completed++;
        }
        return new(completed, null);
    }

    private CommandResult ExecuteScriptLine(string input)
    {
        if (Drawing is null)
            return Publish(CommandResult.Failure("Open a drawing first."));
        if (Anchor is not null)
            return Publish(CommandResult.Failure("Finish or cancel the current operation before running a script."));
        if (!DrawingCommands.TrySplit(input, out var command, out var arguments))
            return Publish(CommandResult.Failure($"Unknown command '{input.Split((char[]?)null, 2)[0]}'."));
        if (arguments.Length == 0 && DrawingCommands.IsTool(command) && command != DrawingCommand.Select)
            return Publish(CommandResult.Failure($"Supply all arguments for {command} on one line."));

        return ExecuteCommand(command, arguments);
    }
}
