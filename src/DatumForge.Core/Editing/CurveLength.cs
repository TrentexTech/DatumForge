namespace DatumForge.Core.Editing;

internal static class CurveLength
{
    // Adaptive Simpson integration of the speed along one parameter interval.
    public static double Integrate(Func<double, double> speed, double start, double end)
    {
        return Refine(start, end, speed(start), speed((start + end) / 2), speed(end), 16);

        double Refine(double left, double right, double a, double m, double b, int depth)
        {
            var center = (left + right) / 2;
            var p = speed((left + center) / 2);
            var q = speed((center + right) / 2);
            var fine = (a + 4 * p + 2 * m + 4 * q + b) / 12;
            var coarse = (a + 4 * m + b) / 6;
            if (!double.IsFinite(fine)) return fine;
            if (depth == 0 || Math.Abs(fine - coarse) <= 1e-10 * fine)
                return (right - left) * (fine + (fine - coarse) / 15);
            return Refine(left, center, a, p, m, depth - 1) + Refine(center, right, m, q, b, depth - 1);
        }
    }
}
