// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace MetropolisTrial;

internal static class Targets
{
    // Standard normal prior, one observation equal to 1 with precision 3.
    internal static double Normal(ReadOnlySpan<double> x)
        => -0.5 * (x[0] * x[0] + 3 * (x[0] - 1) * (x[0] - 1));

    internal static double Correlated(ReadOnlySpan<double> x)
    {
        const double r = 0.9;
        var residual = x[1] - r * x[0];
        return -0.5 * (x[0] * x[0] + residual * residual / (1 - r * r));
    }

    // Beta(2, 5) in log odds. The Jacobian p(1-p) raises both exponents by one.
    internal static double LogitBeta(ReadOnlySpan<double> x)
    {
        var z = x[0];
        return (z < 0 ? 2 * z : -5 * z) - 7 * double.LogP1(Math.Exp(-Math.Abs(z)));
    }

    internal static double Probability(double z) => 1 / (1 + Math.Exp(-z));

    // Equal mixture of unit normals eight standard deviations either side of zero.
    internal static double Separated(ReadOnlySpan<double> x)
    {
        var distance = Math.Abs(x[0]);
        return -0.5 * (distance - 8) * (distance - 8) + double.LogP1(Math.Exp(-16 * distance));
    }

    // A discrete simulator with a uniform rate on [0, 2]. A step cannot remove more material than remains.
    internal static double Depletion(ReadOnlySpan<double> x)
    {
        var rate = x[0];
        if (rate < 0 || rate > 2)
        {
            return double.NegativeInfinity;
        }

        var remaining = 1.0;
        var sum = 0.0;
        ReadOnlySpan<double> readings = [0.65, 0.52, 0.42];
        foreach (var reading in readings)
        {
            remaining -= rate * remaining * remaining;
            if (remaining < 0)
            {
                return double.NegativeInfinity;
            }

            var residual = (remaining - reading) / 0.1;
            sum += residual * residual;
        }

        return -0.5 * sum;
    }
}
