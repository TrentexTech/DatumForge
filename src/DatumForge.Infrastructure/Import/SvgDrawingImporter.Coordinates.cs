using System.Globalization;
using System.Xml.Linq;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Import;

public sealed partial class SvgDrawingImporter
{
    private const double MmPerPixel = 25.4 / 96;
    private double _viewportWidth;
    private double _viewportHeight;

    // Affine composition uses SVG's column-vector order. Keep doubles throughout for model coordinates.
    private readonly record struct Matrix(double A, double B, double C, double D, double X, double Y)
    {
        public static Matrix Identity => new(1, 0, 0, 1, 0, 0);
        public static Matrix Translate(double x, double y) => new(1, 0, 0, 1, x, y);
        public CadPoint Map(CadPoint p) => new(A * p.X + C * p.Y + X, B * p.X + D * p.Y + Y);
        public double ScaleX => double.Hypot(A, B);
        public double ScaleY => double.Hypot(C, D);
        public double Scale => Math.Sqrt(Math.Abs(A * D - B * C));
        public bool Uniform => Math.Abs(ScaleX - ScaleY) <= ScaleX * 1e-10 &&
            Math.Abs(A * C + B * D) <= ScaleX * ScaleY * 1e-10;

        public static Matrix operator *(Matrix m, Matrix n) => new(
            m.A * n.A + m.C * n.B, m.B * n.A + m.D * n.B,
            m.A * n.C + m.C * n.D, m.B * n.C + m.D * n.D,
            m.A * n.X + m.C * n.Y + m.X, m.B * n.X + m.D * n.Y + m.Y);
    }

    private Matrix Viewport(XElement root, double? nativeMm)
    {
        var mm = _drawing.Units.MillimetersPerUnit();
        var box = Numbers((string?)root.Attribute("viewBox"), 4);
        var width = PageLength((string?)root.Attribute("width"));
        var height = PageLength((string?)root.Attribute("height"));
        if (box.Length == 0)
        {
            _viewportWidth = width / MmPerPixel ?? 300;
            _viewportHeight = height / MmPerPixel ?? 150;
            return new(MmPerPixel / mm, 0, 0, -MmPerPixel / mm, 0, (height ?? 0) / mm);
        }
        if (box.Length != 4 || box[2] <= 0 || box[3] <= 0) throw new InvalidDataException("Invalid SVG viewBox.");
        _viewportWidth = box[2];
        _viewportHeight = box[3];

        // A DatumForge page is cropped around its drawing. The page margin must not move the CAD origin.
        if (nativeMm is { } unit) return new(unit / mm, 0, 0, -unit / mm, 0, 0);
        var sx = width / box[2] ?? height / box[3] ?? MmPerPixel;
        var sy = height / box[3] ?? sx;
        if (_native) return new(sx / mm, 0, 0, -sy / mm, 0, 0);
        var w = width ?? sx * box[2];
        var h = height ?? sy * box[3];
        var align = (string?)root.Attribute("preserveAspectRatio") ?? "xMidYMid meet";
        if (!align.StartsWith("none", StringComparison.Ordinal))
            sx = sy = align.Contains("slice", StringComparison.Ordinal) ? Math.Max(sx, sy) : Math.Min(sx, sy);
        _viewportWidth = w / sx;
        _viewportHeight = h / sy;
        var left = (w - box[2] * sx) * (align.Contains("xMax") ? 1 : align.Contains("xMid") ? .5 : 0);
        var top = (h - box[3] * sy) * (align.Contains("YMax") ? 1 : align.Contains("YMid") ? .5 : 0);
        return new(sx / mm, 0, 0, -sy / mm, (left - box[0] * sx) / mm, (h - top + box[1] * sy) / mm);
    }

    private double Coordinate(XElement element, string key, double fallback = 0)
    {
        var value = ((string?)element.Attribute(key))?.Trim();
        if (value is null || !value.EndsWith('%')) return Length(value, fallback);
        var basis = key switch
        {
            "width" or "x" or "x1" or "x2" or "cx" or "rx" or "dx" => _viewportWidth,
            "height" or "y" or "y1" or "y2" or "cy" or "ry" or "dy" => _viewportHeight,
            _ => double.Hypot(_viewportWidth, _viewportHeight) / Math.Sqrt(2)
        };
        return Length(value[..^1]) / 100 * basis;
    }

    private static double? PageLength(string? text)
    {
        if (text is null or "auto" || text.TrimEnd().EndsWith('%')) return null;
        var mm = Length(text) * MmPerPixel;
        return mm > 0 && double.IsFinite(mm) ? mm : throw new InvalidDataException("Invalid SVG page size.");
    }

    private static double Length(string? value, double fallback = 0)
    {
        if (value is null) return fallback;
        var input = new Scanner(value);
        var n = input.Number();
        return input.Rest.Trim().ToLowerInvariant() switch
        {
            "" or "px" => n,
            "mm" => n / MmPerPixel,
            "cm" => n * 10 / MmPerPixel,
            "in" => n * 96,
            "pt" => n * 96 / 72,
            "pc" => n * 16,
            "q" => n * .25 / MmPerPixel,
            _ => throw new InvalidDataException("Unsupported SVG length unit.")
        };
    }

    private static Matrix Transform(string? value)
    {
        var result = Matrix.Identity;
        if (string.IsNullOrWhiteSpace(value)) return result;
        var rest = value.AsSpan().Trim();
        while (!rest.IsEmpty)
        {
            var open = rest.IndexOf('(');
            var close = rest.IndexOf(')');
            if (open <= 0 || close <= open) throw new InvalidDataException("Invalid SVG transform.");
            var args = Numbers(rest[(open + 1)..close].ToString(), 6);
            var (sin, cos) = double.SinCosPi(args.Length == 0 ? 0 : args[0] / 180);
            var rotation = new Matrix(cos, sin, -sin, cos, 0, 0);
            result *= rest[..open].Trim().ToString() switch
            {
                "translate" when args.Length is 1 or 2 => Matrix.Translate(args[0], args.Length == 2 ? args[1] : 0),
                "scale" when args.Length is 1 or 2 => new Matrix(args[0], 0, 0, args[^1], 0, 0),
                "matrix" when args.Length == 6 => new Matrix(args[0], args[1], args[2], args[3], args[4], args[5]),
                "rotate" when args.Length == 1 => rotation,
                "rotate" when args.Length == 3 => Matrix.Translate(args[1], args[2]) * rotation * Matrix.Translate(-args[1], -args[2]),
                "skewX" when args.Length == 1 => new Matrix(1, 0, sin / cos, 1, 0, 0),
                "skewY" when args.Length == 1 => new Matrix(1, sin / cos, 0, 1, 0, 0),
                _ => throw new InvalidDataException("Unsupported SVG transform or invalid arguments.")
            };
            rest = rest[(close + 1)..].TrimStart().TrimStart(',').TrimStart();
        }
        return result;
    }

    private static double[] Numbers(string? text, int limit)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var input = new Scanner(text);
        var values = new List<double>();
        while (input.More)
        {
            if (values.Count >= limit) throw new InvalidDataException("Too many SVG values.");
            values.Add(input.Number());
        }
        return values.ToArray();
    }

    // Path numbers can be adjacent, including after an exponent. Arc flags consume exactly one digit.
    private sealed class Scanner(string text)
    {
        private int _i;
        public string Rest => text[_i..];
        public bool More
        {
            get
            {
                while (_i < text.Length && (char.IsWhiteSpace(text[_i]) || text[_i] == ',')) _i++;
                return _i < text.Length;
            }
        }

        public char? Command() => More && char.IsAsciiLetter(text[_i]) ? text[_i++] : null;

        public bool Flag()
        {
            if (!More || text[_i] is not ('0' or '1')) throw new InvalidDataException("Invalid SVG arc flag.");
            return text[_i++] == '1';
        }

        public double Number()
        {
            if (!More) throw new InvalidDataException("Missing SVG number.");
            var start = _i;
            Sign();
            Digits();
            if (_i < text.Length && text[_i] == '.') { _i++; Digits(); }
            if (_i < text.Length && text[_i] is 'e' or 'E') { _i++; Sign(); Digits(); }
            if (!double.TryParse(text.AsSpan(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
                || !double.IsFinite(n)) throw new InvalidDataException("Invalid SVG number.");
            return n;
        }

        private void Sign()
        {
            if (_i < text.Length && text[_i] is '+' or '-') _i++;
        }

        private void Digits()
        {
            while (_i < text.Length && char.IsAsciiDigit(text[_i])) _i++;
        }
    }
}
