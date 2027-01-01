// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Benchmarking.Suite;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Numerics.SciPyComparison;

/// <summary>
/// Minimizes the chained Rosenbrock function inside bounds that keep it from its lowest point, with L-BFGS-B.
/// </summary>
internal sealed class BoundedMinimumCase : Case
{
    internal override string Name => "l-bfgs-b";

    internal override string Unit => "coordinates";

    internal override int[] Sizes => [10, 1_000];

    // The searches stop when the slope is below 1e-6, which leaves the point less exact than that.
    internal override double Tolerance => 1e-5;

    internal override Dictionary<string, double[]> Inputs(int size) => new()
    {
        ["start"] = new double[size],
        ["lower"] = [.. Enumerable.Repeat(-1.5, size)],
        ["upper"] = [.. Enumerable.Repeat(0.75, size)],
    };

    internal override Calculation Prepare(int size, Dictionary<string, double[]> inputs, int threads)
    {
        var (start, lower, upper) = (inputs["start"], inputs["lower"], inputs["upper"]);
        var options = new LbfgsOptions { HistorySize = 10, GradientTolerance = 1e-6 };
        return Calculation.Of(() => LbfgsB.Minimize(Rosenbrock, start, lower, upper, options), result => result.Converged
            ? [.. result.Point.Span, result.Value]
            : throw new InvalidOperationException($"The search stopped early: {result.Status}."));
    }

    private static double Rosenbrock(ReadOnlySpan<double> point, Span<double> gradient)
    {
        var sum = 0.0;
        gradient[0] = 0;
        for (var i = 0; i < point.Length - 1; i++)
        {
            var error = point[i + 1] - (point[i] * point[i]);
            var shift = point[i] - 1;
            sum += (100 * error * error) + (shift * shift);
            gradient[i] += (2 * shift) - (400 * point[i] * error);
            gradient[i + 1] = 200 * error;
        }

        return sum;
    }
}
