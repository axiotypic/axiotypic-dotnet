// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Distributions;

/// <summary>A positive function with a single peak, given by its natural logarithm.</summary>
internal interface ILogIntegrand
{
    /// <summary>Gets the logarithm of the function, which is minus infinity where the function is zero.</summary>
    double GetLogValue(double x);
}

/// <summary>
/// Integrates a function with a single peak over the whole line. It works with logarithms, so the integral can be far too
/// small for a <see cref="double"/>.
/// </summary>
/// <remarks>
/// It adds values at equal steps, which halve until the sums agree. If the function is smooth and falls quickly on both
/// sides, the error falls faster than any power of the step. See Trefethen and Weideman,
/// <see href="https://doi.org/10.1137/130932132">The exponentially convergent trapezoidal rule</see> (2014).
/// </remarks>
internal static class LogConcaveIntegral
{
    // Halving the step at least squares the relative error, so the last sum is much closer than the agreement. Two sums
    // can agree by chance, which the change before the last one shows.
    private const double Agreement = 1e-9;
    private const double EarlierAgreement = 1e-4;

    // The logarithm of a value that does not change the last digit of a sum.
    private const double Negligible = -42.0;

    // The last digit of a larger logarithm is worth more than one, so the sum would be only rounding. The peak alone has
    // all the digits there are.
    private const double LargestLogarithm = 1e16;

    /// <summary>Gets the logarithm of the integral.</summary>
    /// <param name="integrand">The function.</param>
    /// <param name="start">A point where the function is not zero.</param>
    /// <param name="step">A first guess at the width of the peak.</param>
    public static double GetLogIntegral<T>(T integrand, double start, double step)
        where T : struct, ILogIntegrand
    {
        var peak = FindPeak(integrand, ref start, ref step);
        if (Math.Abs(peak) > LargestLogarithm)
        {
            return peak;
        }

        var sum = 1.0;
        var below = Extend(-step);
        var above = Extend(step);
        var integral = step * sum;
        var change = double.PositiveInfinity;

        // A large logarithm has few digits after the point, and the sums cannot agree better than those.
        var agreement = Math.Max(Agreement, Math.Abs(peak) * 1e-14);

        for (var level = 0; level < 10; level++)
        {
            var middles = 0.0;
            for (var i = -below; i < above; i++)
            {
                middles += Math.Exp(integrand.GetLogValue(start + ((i + 0.5) * step)) - peak);
            }

            var (previous, earlierChange) = (integral, change);
            integral = 0.5 * (integral + (step * middles));
            step *= 0.5;
            below *= 2;
            above *= 2;
            change = Math.Abs(integral - previous);

            if (change <= agreement * integral && earlierChange <= Math.Max(EarlierAgreement, agreement) * integral)
            {
                break;
            }
        }

        return peak + Math.Log(integral);

        // Adds values in one direction until they stop counting.
        int Extend(double signedStep)
        {
            for (var count = 1; ; count++)
            {
                var value = integrand.GetLogValue(start + (count * signedStep)) - peak;
                sum += Math.Exp(value);
                if (value < Negligible)
                {
                    return count;
                }
            }
        }
    }

    /// <summary>
    /// Moves to within a step of the peak, and changes the step until the function falls by a factor of up to about seven
    /// in one step.
    /// </summary>
    private static double FindPeak<T>(T integrand, ref double x, ref double step)
        where T : struct, ILogIntegrand
    {
        const double LargestDrop = 2.0;
        const double SmallestDrop = 0.25;

        var value = integrand.GetLogValue(x);
        var hasShrunk = false;

        // Each move doubles the step or each check halves it, so this many reach any peak.
        for (var i = 0; i < 300; i++)
        {
            var right = integrand.GetLogValue(x + step);
            var left = integrand.GetLogValue(x - step);

            if (right > value || left > value)
            {
                (x, value) = right > left ? (x + step, right) : (x - step, left);
                step *= hasShrunk ? 1.0 : 2.0;
                continue;
            }

            // The rounding of a large logarithm looks like a drop at any step, however small.
            var drop = value - Math.Min(left, right);
            if (drop > LargestDrop + (Math.Abs(value) * 1e-14))
            {
                step *= 0.5;
                hasShrunk = true;
            }
            else if (drop < SmallestDrop && !hasShrunk)
            {
                step *= 2.0;
            }
            else
            {
                break;
            }
        }

        return value;
    }
}
