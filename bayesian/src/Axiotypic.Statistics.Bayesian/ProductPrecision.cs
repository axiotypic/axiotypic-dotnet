// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Two-sample jackknife over independent chains. Each deletion keeps the other study intact.</summary>
internal static class ProductPrecision
{
    private readonly record struct Summary(double Positive, double Lower, double Upper);

    /// <summary>One number about the change, and its simulation error or why there is none.</summary>
    public readonly record struct Estimate(double Value, double Error, PrecisionFailure? Failure);

    /// <summary>The mean of every difference, the share above zero and the two ends of the interval.</summary>
    public sealed record Change(double Mean, Estimate Positive, Estimate Lower, Estimate Upper);

    public static StudyPrecision Calculate(VariableDraws original, VariableDraws replication, StudyPrecisionPlan plan)
    {
        var change = Measure(original, replication, 0, plan.Tail);
        return StudyPrecision.Change(plan, change.Mean,
            new(change.Positive.Value, change.Positive.Error, change.Positive.Failure, StudyPrecision.ProbabilityUnit, plan.ProbabilityTolerance),
            Endpoint(change.Lower), Endpoint(change.Upper));

        StudyError Endpoint(Estimate end) => new(end.Value, end.Error, end.Failure, StudyPrecision.EndpointUnit, plan.EndpointTolerance);
    }

    /// <summary>Subtracts every draw of an element in the first study from every draw of that element in the second.</summary>
    public static Change Measure(VariableDraws original, VariableDraws replication, int element, double tail)
    {
        var first = original.ByChain(element);
        var second = replication.ByChain(element);
        var a = original.Draws(element);
        var b = replication.Draws(element);
        Array.Sort(a);
        Array.Sort(b);
        var full = Summarize(a, b, tail);
        var enough = original.Chains >= 2 && replication.Chains >= 2 && original.DrawsPerChain >= 12 && replication.DrawsPerChain >= 12;
        Summary[] left = enough ? [.. OmittingEach(first).Select(sample => Summarize(sample, b, tail))] : [];
        Summary[] right = enough ? [.. OmittingEach(second).Select(sample => Summarize(a, sample, tail))] : [];
        return new(b.Average() - a.Average(),
            Error(x => x.Positive, 0, Math.Min(full.Positive, 1 - full.Positive), true),
            Error(x => x.Lower, full.Lower, tail, false),
            Error(x => x.Upper, full.Upper, tail, false));

        Estimate Error(Func<Summary, double> select, double threshold, double share, bool probability)
        {
            var value = select(full);
            if (!enough)
            {
                return new(value, double.NaN, PrecisionFailure.InsufficientDraws);
            }

            // A product of n and m draws does not supply n*m independent observations. Require support
            // in both simulations, on the raw scale and for their conditional CDFs in original chain order.
            var size = Math.Min(Information(first, b, threshold, true), Information(second, a, threshold, false));
            if (!double.IsFinite(size) || share * size < 5 ||
                (!probability && HasAtom(a, b, threshold, share, size)))
            {
                return new(value, double.NaN, probability ? PrecisionFailure.InsufficientEvents : PrecisionFailure.UnresolvedQuantile);
            }

            var error = Math.Sqrt(Variance(left, select) + Variance(right, select));
            return new(value, error, error == 0 ? PrecisionFailure.NoVariation : null);
        }
    }

    // Sum the two delete-one variance estimates. A paired deletion would introduce a covariance that depends
    // on an arbitrary ordering of the two sets of chains.
    private static double Variance(Summary[] samples, Func<Summary, double> select)
    {
        var mean = samples.Average(select);
        var squares = 0.0;
        foreach (var sample in samples)
        {
            var residual = select(sample) - mean;
            squares += residual * residual;
        }

        return squares * (samples.Length - 1) / samples.Length;
    }

    private static IEnumerable<double[]> OmittingEach(IReadOnlyList<double[]> chains)
    {
        for (var i = 0; i < chains.Count; i++)
        {
            var remaining = chains.Where((_, index) => index != i).SelectMany(chain => chain).ToArray();
            Array.Sort(remaining);
            yield return remaining;
        }
    }

    // For each retained step, average the indicator of B - A <= threshold over the opposite sample.
    private static double Information(IReadOnlyList<double[]> chains, double[] other, double threshold, bool original)
    {
        var values = new double[chains.Count * chains[0].Length];
        var index = 0;
        foreach (var chain in chains)
        {
            foreach (var draw in chain)
            {
                var low = 0;
                var high = other.Length;
                while (low < high)
                {
                    var mid = low + (high - low) / 2;
                    if (original ? other[mid] - draw <= threshold : draw - other[mid] > threshold)
                    {
                        low = mid + 1;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                values[index++] = (original ? low : other.Length - low) / (double)other.Length;
            }
        }

        var size = ChainDiagnostics.PrecisionSize(new ReadOnlyTensorSpan<double>(values, [chains.Count, chains[0].Length]));
        return Math.Min(values.Length, size);
    }

    // A jump wider than the local probability error makes a continuous endpoint approximation unreliable.
    private static bool HasAtom(double[] a, double[] b, double threshold, double tail, double size) =>
        (Count(a, b, threshold) - Count(a, b, Math.BitDecrement(threshold))) / ((double)a.Length * b.Length)
        >= Math.Sqrt(tail * (1 - tail) / size);

    private static Summary Summarize(double[] a, double[] b, double tail)
    {
        var total = (long)a.Length * b.Length;
        return new((total - Count(a, b, 0)) / (double)total, Quantile(tail), Quantile(1 - tail));

        double Quantile(double p)
        {
            var rank = (total - 1) * p;
            var index = (long)rank;
            var lower = Select(a, b, index);
            return rank == index ? lower : lower + (rank - index) * (Select(a, b, index + 1) - lower);
        }
    }

    // Count the suffix of A for each B, comparing the actual rounded differences. The suffix can only shrink.
    private static long Count(double[] a, double[] b, double threshold)
    {
        long count = 0;
        var first = 0;
        foreach (var value in b)
        {
            while (first < a.Length && value - a[first] > threshold)
            {
                first++;
            }

            count += a.Length - first;
        }

        return count;
    }

    // Binary search the ordered floating-point values. This uses linear space even for 64 million differences.
    private static double Select(double[] a, double[] b, long rank)
    {
        var low = Ordered(BitConverter.DoubleToInt64Bits(b[0] - a[^1]));
        var high = Ordered(BitConverter.DoubleToInt64Bits(b[^1] - a[0]));
        while (low < high)
        {
            var mid = low + (long)(((Int128)high - low) / 2);
            if (Count(a, b, BitConverter.Int64BitsToDouble(Ordered(mid))) <= rank)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        return BitConverter.Int64BitsToDouble(Ordered(low));

        static long Ordered(long bits) => bits < 0 ? bits ^ long.MaxValue : bits;
    }
}
