using DatumForge.Core.Editing;
using DatumForge.Core.Models;

namespace DatumForge.Core.Commands;

public sealed partial class DrawingCommandEngine
{
    private readonly record struct GearSpec(int Teeth, double Module, double Pressure, double Bore, CadPoint Center, double Degrees)
    {
        public double TipRadius => (Teeth / 2d + 1) * Module;

        public string? PlacementProblem(CadPoint center, double clearance, double tolerance)
        {
            var precision = Math.Max(GeometryTolerance.Resolution(center.X), GeometryTolerance.Resolution(center.Y));
            if (!IsFinite(center) || !double.IsFinite(2 * TipRadius) || Module <= Math.Max(precision, tolerance) * 1000)
                return "Gear size out of range. Change the module or move the center closer to the origin.";
            if (Bore < 0 || Bore > 0 && (Bore / 2 <= precision || Bore >= clearance - 4 * precision))
                return $"Use 0 for no bore or a positive bore diameter below {clearance:G8} that fits at this center.";
            return null;
        }
    }

    private static GearSpec ReadGear(string[] args)
    {
        if (args.Length is not (3 or 4 or 5 or 7 or 8))
            throw new ExpressionError("Use DRAFT GEAR teeth module [pressureAngle [boreDiameter [centerX centerY [rotation]]]].");
        var count = DraftNumber(args[1]);
        if (!double.IsInteger(count) || count is < 6 or > 256)
            throw new ExpressionError("Enter a whole number from 6 to 256 for the tooth count.");
        var teeth = (int)count;
        var module = DraftNumber(args[2], true);
        var pressure = args.Length >= 4 ? DraftNumber(args[3]) : 20;
        if (pressure is < 10 or > 30)
            throw new ExpressionError("Choose a pressure angle from 10° to 30°.");
        var bore = args.Length >= 5 ? DraftNumber(args[4]) : 0;
        var center = args.Length >= 7 ? new CadPoint(DraftNumber(args[5]), DraftNumber(args[6])) : default;
        return new(teeth, module, pressure, bore, center, args.Length == 8 ? DraftNumber(args[7]) : 0);
    }

    private DrawingEntity[] SpurGear(string[] args, out string summary) => BuildGear(ReadGear(args), out summary, out _);

    private DrawingEntity[] BuildGear(GearSpec gear, out string summary, out double clearance)
    {
        var (teeth, module, pressure, bore, center, degrees) = gear;
        var rotation = double.DegreesToRadians(degrees % 360);

        // Work in multiples of the module until placing the profile on the sheet.
        var alpha = double.DegreesToRadians(pressure);
        var pitch = teeth / 2d;
        var baseRadius = pitch * Math.Cos(alpha);
        var root = pitch - 1.25;
        var tip = pitch + 1;
        var step = Math.Tau / teeth;

        // At the pitch circle the tooth spans half a pitch. Sample each side of
        // that circle separately to retain the exact pitch points on both flanks.
        static double Involute(double roll) => roll - Math.Atan(roll);
        double Roll(double radius) => Math.Sqrt(Math.Pow(radius / baseRadius, 2) - 1);
        var pitchRoll = Math.Tan(alpha);
        var halfBase = step / 4 + Involute(pitchRoll);
        var flank = new List<(double Radius, double HalfAngle)>();
        if (root < baseRadius) flank.Add((root, halfBase));
        Sample(Roll(Math.Max(root, baseRadius)), pitchRoll, 0);
        Sample(pitchRoll, Roll(tip), 1);
        var tipHalf = flank[^1].HalfAngle;
        var gap = step - 2 * flank[0].HalfAngle;
        if (tipHalf <= 0 || gap <= 0)
            throw new ExpressionError("The teeth overlap or come to a point. Change the pressure angle or tooth count.");

        // Keep the bore inside the chords of the sampled root arc.
        const int arcSteps = 6;
        clearance = 2 * root * module * Math.Cos(gap / (2 * arcSteps));
        if (gear.PlacementProblem(center, clearance, DistanceTolerance) is { } problem) throw new ExpressionError(problem);

        var points = new List<CadPoint>();
        for (var i = 0; i < teeth; i++)
        {
            var axis = rotation + i * step;
            foreach (var (radius, offset) in flank) Add(radius, axis - offset);
            Arc(tip, axis - tipHalf, 2 * tipHalf);
            for (var j = flank.Count - 1; j >= 0; j--) Add(flank[j].Radius, axis + flank[j].HalfAngle);
            Arc(root, axis + flank[0].HalfAngle, gap);
        }
        points.Add(points[0]);

        summary = $"{teeth} teeth · Pitch Ø{2 * pitch * module:G8} · Base Ø{2 * baseRadius * module:G8} · " +
            $"Tip Ø{2 * tip * module:G8} · Root Ø{2 * root * module:G8}";
        if (teeth * Math.Pow(Math.Sin(alpha), 2) < 2 - 1e-12)
            summary += " · Risk of undercut. This profile omits cutter undercut.";
        var outline = new DrawingEntity { Kind = EntityKind.Polyline, Points = points };
        if (bore == 0) return [outline];
        return [outline, new() { Kind = EntityKind.Circle, Radius = bore / 2, Points = [center, new(center.X + bore / 2, center.Y)] }];

        void Sample(double start, double end, int first)
        {
            const int steps = 8;
            for (var i = first; i <= steps; i++)
            {
                var roll = double.Lerp(start, end, (double)i / steps);
                flank.Add((baseRadius * Math.Sqrt(1 + roll * roll), halfBase - Involute(roll)));
            }
        }

        void Add(double radius, double angle)
        {
            var (sin, cos) = Math.SinCos(angle);
            points.Add(new(center.X + module * radius * cos, center.Y + module * radius * sin));
        }

        void Arc(double radius, double start, double sweep)
        {
            // Both endpoints are supplied by the flanks.
            for (var i = 1; i < arcSteps; i++) Add(radius, start + sweep * i / arcSteps);
        }
    }
}
