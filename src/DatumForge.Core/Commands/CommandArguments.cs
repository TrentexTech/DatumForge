using System.Text;

namespace DatumForge.Core.Commands;

internal static class CommandArguments
{
    // One CAD command, with double quotes for names and text. No script separators.
    public static bool TryRead(DrawingCommand command, string input, out string[] arguments, out string error)
    {
        arguments = [];
        error = "";
        var words = new List<string>();
        var index = 0;
        while (index < input.Length)
        {
            if (char.IsWhiteSpace(input[index]))
            {
                index++;
                continue;
            }

            if (input[index] != '"')
            {
                var start = index;
                var literal = words.Count == 1 && command is DrawingCommand.Text or DrawingCommand.Layer;
                var depth = 0;
                while (index < input.Length && (depth > 0 || !char.IsWhiteSpace(input[index])))
                {
                    if (!literal && input[index] == '(') depth++;
                    if (input[index] == ')' && depth > 0) depth--;
                    if (input[index] == '"')
                    {
                        error = "Separate quoted arguments with spaces.";
                        return false;
                    }
                    index++;
                }
                words.Add(input[start..index]);
                continue;
            }

            index++;
            var text = new StringBuilder();
            while (index < input.Length)
            {
                if (input[index] == '"')
                {
                    if (index + 1 == input.Length || input[index + 1] != '"') break;
                    index++;
                }
                text.Append(input[index++]);
            }
            if (index == input.Length)
            {
                error = "Missing closing quote.";
                return false;
            }
            index++;
            if (index < input.Length && !char.IsWhiteSpace(input[index]))
            {
                error = "Separate quoted arguments with spaces.";
                return false;
            }
            words.Add(text.ToString());
        }
        arguments = words.ToArray();
        return true;
    }
}
