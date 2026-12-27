namespace DatumForge.Core.Editing;

internal static class PolynomialRoots
{
    // Derivative roots separate monotone intervals. Test the separators themselves
    // for tangencies, which would otherwise be missed by sign-change tests.
    internal static IEnumerable<double> InInterval(double[] coefficients, double minimum = -1)
    {
        var degree = coefficients.Length - 1;
        if (degree == 0) yield break;
        double Evaluate(double t)
        {
            var value = coefficients[degree];
            for (var i = degree - 1; i >= 0; i--) value = value * t + coefficients[i];
            return value;
        }

        var derivative = new double[degree];
        for (var i = 1; i <= degree; i++) derivative[i - 1] = i * coefficients[i];
        const double epsilon = 2e-14;
        var left = minimum;
        var previous = Evaluate(left);
        if (Math.Abs(previous) <= epsilon) yield return left;
        foreach (var right in InInterval(derivative, minimum).Where(t => t > minimum && t < 1).Append(1d))
        {
            var value = Evaluate(right);
            if (Math.Abs(value) <= epsilon) yield return right;
            else if (Math.Abs(previous) > epsilon && (previous < 0) != (value < 0))
            {
                var low = left;
                var high = right;
                for (var i = 0; i < 56; i++)
                {
                    var mid = (low + high) / 2;
                    if ((Evaluate(mid) < 0) == (previous < 0)) low = mid;
                    else high = mid;
                }
                yield return (low + high) / 2;
            }
            left = right;
            previous = value;
        }
    }
}
