// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.DifferentialEquations;

internal static class OdeInterpolation
{
    // Four polynomial coefficients and a time multiplier per component.
    internal const int Width = 5;

    // Scale the differences by a power of two to keep the polynomial coefficients finite
    // even when large, oppositely signed slopes have a difference outside the double range.
    private const double Scale = 128;

    internal static void Prepare(OdeMethod method, ReadOnlySpan<double> stages, Span<double> coefficients)
    {
        var n = coefficients.Length / Width;
        var count = method switch
        {
            OdeMethod.Euler => 1,
            OdeMethod.Midpoint => 2,
            OdeMethod.RK45 => 7,
            _ => 4,
        };
        for (var i = 0; i < n; i++)
        {
            var (up, down) = Ode.SlopeFactors(stages, n, i, count);
            var first = stages[i] * up;
            var quadratic = 0.0;
            var cubic = 0.0;
            var quartic = 0.0;
            if (method == OdeMethod.Midpoint)
            {
                quadratic = Difference(first, stages[n + i] * up);
            }
            else if (method != OdeMethod.Euler)
            {
                // Cubic determined by the increment, the first slope and the last stage.
                // For RK23 and RK45 the last stage is the slope at the endpoint.
                // Work relative to k1 so constant derivatives give an exact straight line.
                double excess;
                double slopeChange;
                if (method == OdeMethod.RK45)
                {
                    var d3 = Difference(first, stages[2 * n + i] * up);
                    var d4 = Difference(first, stages[3 * n + i] * up);
                    var d5 = Difference(first, stages[4 * n + i] * up);
                    var d6 = Difference(first, stages[5 * n + i] * up);
                    slopeChange = Difference(first, stages[6 * n + i] * up);
                    excess = (500.0 / 1113) * d3 + (125.0 / 192) * d4
                        - (2187.0 / 6784) * d5 + (11.0 / 84) * d6;

                    // Shampine's continuous extension for Dormand–Prince 5(4) adds
                    // s²(1 - s)² times this combination, preserving both endpoint slopes.
                    quartic = (87487479700.0 / 32700410799) * d3
                        - (10690763975.0 / 1880347072) * d4
                        + (701980252875.0 / 199316789632) * d5
                        - (1453857185.0 / 822651844) * d6
                        + (69997945.0 / 29380423) * slopeChange;
                }
                else
                {
                    var d2 = Difference(first, stages[n + i] * up);
                    var d3 = Difference(first, stages[2 * n + i] * up);
                    slopeChange = Difference(first, stages[3 * n + i] * up);
                    excess = method == OdeMethod.RK23
                        ? d2 / 3 + (4.0 / 9) * d3
                        : d2 / 3 + d3 / 3 + slopeChange / 6;
                }

                quadratic = 3 * excess - slopeChange + quartic;
                cubic = slopeChange - 2 * (excess + quartic);
            }

            coefficients[Width * i] = first;
            coefficients[Width * i + 1] = quadratic;
            coefficients[Width * i + 2] = cubic;
            coefficients[Width * i + 3] = quartic;
            coefficients[Width * i + 4] = down;
        }
    }

    internal static void Evaluate(double offset, double h, ReadOnlySpan<double> y,
        ReadOnlySpan<double> coefficients, Span<double> destination)
    {
        var fraction = offset / h;
        for (var i = 0; i < y.Length; i++)
        {
            var j = Width * i;
            var tail = coefficients[j + 2] + fraction * coefficients[j + 3];
            tail = coefficients[j + 1] + fraction * tail;
            var slope = Math.FusedMultiplyAdd(Scale * fraction, tail, coefficients[j]);
            var step = offset * coefficients[j + 4];
            // A short offset can keep the increment finite even when the average slope overflows.
            if (!double.IsFinite(slope))
            {
                slope = Math.FusedMultiplyAdd(fraction, tail, coefficients[j] / Scale);
                step *= Scale;
            }

            destination[i] = Math.FusedMultiplyAdd(step, slope, y[i]);
        }
    }

    private static double Difference(double first, double value) => value / Scale - first / Scale;
}
