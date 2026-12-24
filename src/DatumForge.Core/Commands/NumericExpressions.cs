using System.Globalization;

namespace DatumForge.Core.Commands;

internal sealed class ExpressionError(string message) : Exception(message);

/// <summary>Scalar values for one command session or one script invocation.</summary>
internal sealed class NumericExpressions
{
    private const int MaxLength = 4096;
    private readonly Dictionary<string, double> _values = new(StringComparer.OrdinalIgnoreCase);

    public static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    public string Assign(string assignment)
    {
        var equals = assignment.IndexOf('=');
        if (equals < 1) throw new ExpressionError("Use LET name = expression.");
        var name = assignment[..equals].Trim();
        if (name.Length == 0 || !IsInitial(name[0]) || !name.All(IsIdentifier))
            throw new ExpressionError("Start a variable name with a letter or underscore, then use letters, digits or underscores.");
        if (Constant(name) is not null) throw new ExpressionError($"Cannot redefine constant '{name}'.");

        var value = Evaluate(assignment[(equals + 1)..]);
        _values[name] = value;
        return $"{name} = {Format(value)}";
    }

    public string Describe() => _values.Count == 0 ? "No variables defined."
        : string.Join(" · ", _values.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => $"{pair.Key} = {Format(pair.Value)}"));

    private static bool IsInitial(char c) => char.IsAsciiLetter(c) || c == '_';
    private static bool IsIdentifier(char c) => IsInitial(c) || char.IsAsciiDigit(c);
    private static double? Constant(string name) => name.ToUpperInvariant() switch
    {
        "PI" => Math.PI,
        "TAU" => Math.Tau,
        _ => null
    };

    public double Evaluate(string text)
    {
        if (text.Length > MaxLength) throw new ExpressionError($"Expression exceeds {MaxLength} characters.");
        if (DrawingCommandEngine.TryNumber(text, out var value)) return value;
        return new Parser(text, _values).Parse();
    }

    public bool HasRadiusPrefix(string input)
    {
        if (input is not ['R' or 'r', var next, ..]) return false;
        if (char.IsAsciiDigit(next) && StartsWithVariable(input)) return false;
        // Keep R65 and R(expression) distinct from radius, ROUND(...) and r+5.
        return char.IsAsciiDigit(next) || next is '.' or '(' or '$' ||
            (next is '+' or '-' && !_values.ContainsKey("r") && DrawingCommandEngine.TryNumber(input[1..], out _));
    }

    private bool StartsWithVariable(string input)
    {
        var end = 0;
        while (end < input.Length && IsIdentifier(input[end])) end++;
        return _values.ContainsKey(input[..end]);
    }

    // Reduce numeric fields to round-trip literals for the existing point and
    // measurement parsers. Commas in functions belong to the expression itself.
    public string ResolveInput(string input, bool rectangle = false)
    {
        var text = input.Trim();
        if (text.Length > 2 * MaxLength + 3) throw new ExpressionError("Coordinate or measurement is too long.");
        var relative = text.StartsWith('@');
        if (relative) text = text[1..].Trim();
        var prefix = relative ? "@" : "";
        var depth = 0;
        var sizeSeparator = -1;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '(') depth++;
            if (c == ')') depth--;
            if (depth != 0) continue;
            if (c == ',')
                return prefix + Scalar(text[..i]) + "," + Scalar(text[(i + 1)..]);
            if (c == '<')
                return prefix + (i == 0 ? "" : Scalar(text[..i])) + "<" + Angle(text[(i + 1)..]);
            if (rectangle && !relative && sizeSeparator < 0 && IsSizeSeparator(text, i)) sizeSeparator = i;
        }
        if (sizeSeparator >= 0)
        {
            var width = sizeSeparator == 0 ? "" : Scalar(text[..sizeSeparator]);
            var height = sizeSeparator == text.Length - 1 ? "" : Scalar(text[(sizeSeparator + 1)..]);
            return width + "x" + height;
        }
        return prefix + Angle(text);
    }

    private bool IsSizeSeparator(string text, int i)
    {
        if (text[i] == '×') return true;
        if (text[i] is not ('x' or 'X')) return false;
        if (i == 0) return text.Length > 1 && (char.IsAsciiDigit(text[1]) || text[1] is '.' or '(') && !StartsWithVariable(text);
        if (char.IsAsciiDigit(text[i - 1]) || text[i - 1] == ')') return true;
        return !_values.ContainsKey(text) && _values.ContainsKey(text[..i]) && _values.ContainsKey(text[(i + 1)..]);
    }

    private string Angle(string text) => text.EndsWith('°') ? Scalar(text[..^1]) + "°" : Scalar(text);
    private string Scalar(string text) => Format(Evaluate(text));

    // Only numeric fields enter this grammar. No command, text or file expansion.
    private sealed class Parser(string text, Dictionary<string, double> values)
    {
        private int _index;
        private char Current => _index < text.Length ? text[_index] : '\0';
        private ExpressionError Error(string message) => new($"{message} (expression column {_index + 1})");

        public double Parse()
        {
            var value = Sum(0);
            if (_index != text.Length) throw Error($"Unexpected '{Current}'.");
            return value;
        }

        private void SkipSpaces()
        {
            while (char.IsWhiteSpace(Current)) _index++;
        }

        private bool Take(char token)
        {
            SkipSpaces();
            if (Current != token) return false;
            _index++;
            return true;
        }

        private double Finite(double value) => double.IsFinite(value) ? value
            : throw Error("Result is outside the finite real numbers.");

        private double Sum(int depth)
        {
            var value = Product(depth);
            while (true)
            {
                if (Take('+')) value = Finite(value + Product(depth));
                else if (Take('-')) value = Finite(value - Product(depth));
                else return value;
            }
        }

        private double Product(int depth)
        {
            var value = Unary(depth);
            while (true)
            {
                if (Take('*')) value = Finite(value * Unary(depth));
                else if (Take('/'))
                {
                    var divisor = Unary(depth);
                    if (divisor == 0) throw Error("Division by zero.");
                    value = Finite(value / divisor);
                }
                else return value;
            }
        }

        // Powers associate right to left and bind more tightly than a leading sign.
        private double Unary(int depth)
        {
            if (depth >= 64) throw Error("Expression is nested too deeply.");
            if (Take('-')) return -Unary(depth + 1);
            if (Take('+')) return Unary(depth + 1);
            var value = Primary(depth);
            return Take('^') ? Finite(Math.Pow(value, Unary(depth + 1))) : value;
        }

        private double Primary(int depth)
        {
            if (Take('('))
            {
                var value = Sum(depth + 1);
                if (!Take(')')) throw Error("Expected ')'.");
                return value;
            }
            if (char.IsAsciiDigit(Current) || Current == '.') return Number();

            var variable = Take('$');
            if (!IsInitial(Current)) throw Error("Expected a number, variable or function.");
            var start = _index;
            while (IsIdentifier(Current)) _index++;
            var name = text[start.._index];
            if (!variable && Take('('))
            {
                var first = Sum(depth + 1);
                double? second = Take(',') ? Sum(depth + 1) : null;
                if (!Take(')')) throw Error($"Expected ')' after arguments to {name}.");
                return Function(name, first, second);
            }

            if (Constant(name) is { } constant) return constant;
            if (values.TryGetValue(name, out var number)) return number;
            throw Error($"Unknown variable '{name}'.");
        }

        private double Number()
        {
            var start = _index;
            while (char.IsAsciiDigit(Current)) _index++;
            if (Current == '.')
            {
                _index++;
                while (char.IsAsciiDigit(Current)) _index++;
            }
            if (Current is 'e' or 'E')
            {
                _index++;
                if (Current is '+' or '-') _index++;
                while (char.IsAsciiDigit(Current)) _index++;
            }
            if (!DrawingCommandEngine.TryNumber(text[start.._index], out var value))
                throw Error("Expected a finite decimal number.");
            return value;
        }

        private double Function(string name, double a, double? b)
        {
            var result = (name.ToUpperInvariant(), b) switch
            {
                ("SIN", null) => double.SinPi((a % 360) / 180),
                ("COS", null) => double.CosPi((a % 360) / 180),
                ("TAN", null) when Math.Abs(a % 180) == 90 => throw Error("TAN is undefined at this angle."),
                ("TAN", null) => double.TanPi((a % 180) / 180),
                ("ASIN", null) => double.AsinPi(a) * 180,
                ("ACOS", null) => double.AcosPi(a) * 180,
                ("ATAN", null) => double.AtanPi(a) * 180,
                ("ATAN2", { } x) => double.Atan2Pi(a, x) * 180,
                ("SQRT", null) when a < 0 => throw Error("SQRT needs a nonnegative argument."),
                ("SQRT", null) => Math.Sqrt(a),
                ("ABS", null) => Math.Abs(a),
                ("ROUND", null) => Math.Round(a),
                ("FLOOR", null) => Math.Floor(a),
                ("CEIL", null) => Math.Ceiling(a),
                ("MIN", { } x) => Math.Min(a, x),
                ("MAX", { } x) => Math.Max(a, x),
                ("HYPOT", { } x) => double.Hypot(a, x),
                ("POW", { } x) => Math.Pow(a, x),
                _ => throw Error($"Unknown function or incorrect argument count for '{name}'.")
            };
            return Finite(result);
        }
    }
}
