// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Evaluates ordered answers and the thresholds between them.</summary>
/// <remarks>
/// <para>
/// Let a and b be the thresholds below and above a middle answer, and x the predictor. Its probability is
/// σ(b − x) − σ(a − x), where σ is the logistic function. The two values can be almost equal, so subtracting them can
/// lose every digit. Over a common denominator the difference becomes a product:
/// </para>
/// <para>σ(b − x) · σ(x − a) · (1 − exp(a − b)).</para>
/// <para>
/// All three factors are below one. Their logarithms have the same sign, so adding them loses nothing.
/// </para>
/// <para>
/// The last factor needs the gap g = b − a. The model has the gap itself, and b is a rounded sum. Reading g instead of
/// subtracting keeps the digits of a small gap. It also keeps the slope 1 / (exp(g) − 1) with the gap. In the slopes for a
/// and b this number would appear with opposite signs, and the slope for the first threshold, which moves both, would be
/// the small difference between two large numbers.
/// </para>
/// </remarks>
internal static class OrderedLogisticKernels
{
    /// <summary>
    /// Writes the running totals of one first threshold and the gaps after it, for each set. A gap too small to change
    /// the total gives NaN, which rejects the position.
    /// </summary>
    internal static void Thresholds(ReadOnlySpan<double> first, ReadOnlySpan<double> gaps, Span<double> output)
    {
        var length = output.Length / first.Length;
        for (var set = 0; set < first.Length; set++)
        {
            var values = output.Slice(set * length, length);
            var steps = gaps.Slice(set * (length - 1), length - 1);
            var total = new CompensatedSum(first[set]);
            values[0] = first[set];
            for (var i = 0; i < steps.Length; i++)
            {
                total.Add(steps[i]);
                values[i + 1] = total.Value > values[i] ? total.Value : double.NaN;
            }
        }
    }

    /// <summary>Adds the derivatives of <see cref="Thresholds"/>. A gap moves every threshold after it.</summary>
    internal static void AccumulateThresholdDerivatives(ReadOnlySpan<double> upstream, int sets, Span<double> first,
        Span<double> gaps)
    {
        var length = upstream.Length / sets;
        for (var set = 0; set < sets; set++)
        {
            var values = upstream.Slice(set * length, length);
            var total = new CompensatedSum();
            for (var i = length - 1; i > 0; i--)
            {
                total.Add(values[i]);
                if (!gaps.IsEmpty)
                {
                    gaps[(set * (length - 1)) + i - 1] += total.Value;
                }
            }

            if (!first.IsEmpty)
            {
                total.Add(values[0]);
                first[set] += total.Value;
            }
        }
    }

    /// <summary>Writes the log probability of the answer in each row.</summary>
    /// <param name="predictor">One value, or one for each row.</param>
    /// <param name="bounds">Every threshold and then every gap, whatever the rows.</param>
    /// <param name="below">The position of the threshold below each answer, or -1 for the lowest answer.</param>
    /// <param name="above">The position of the threshold above each answer, or -1 for the highest answer.</param>
    /// <param name="gaps">The position of the gap between those two thresholds, or -1 if an answer has only one.</param>
    /// <param name="output">One log probability for each row.</param>
    internal static void LogProbability(ReadOnlySpan<double> predictor, ReadOnlySpan<double> bounds,
        ReadOnlySpan<int> below, ReadOnlySpan<int> above, ReadOnlySpan<int> gaps, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var x = predictor[predictor.Length == 1 ? 0 : i];
            output[i] = below[i] < 0 ? LogLogistic(bounds[above[i]] - x)
                : above[i] < 0 ? LogLogistic(x - bounds[below[i]])
                : LogLogistic(bounds[above[i]] - x) + LogLogistic(x - bounds[below[i]])
                    + BinomialKernels.LogOneMinusExp(-bounds[gaps[i]]);
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogProbability"/>. An operand without parameters has an empty target.</summary>
    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> predictor,
        ReadOnlySpan<double> bounds, ReadOnlySpan<int> below, ReadOnlySpan<int> above, ReadOnlySpan<int> gaps,
        Span<double> dPredictor, Span<double> dBounds)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            var row = predictor.Length == 1 ? 0 : i;
            var x = predictor[row];
            var weight = upstream[i];
            if (below[i] < 0 || above[i] < 0)
            {
                // The lowest answer has the probability σ(c − x) and the highest σ(x − c).
                var isLowest = below[i] < 0;
                var index = isLowest ? above[i] : below[i];
                var distance = isLowest ? bounds[index] - x : x - bounds[index];
                var slope = weight * VariableDraws.Logistic(-distance);
                Add(dBounds, index, isLowest ? slope : -slope);
                Add(dPredictor, row, isLowest ? -slope : slope);
                continue;
            }

            var a = bounds[below[i]];
            var b = bounds[above[i]];
            var u = b - x;
            var v = a - x;
            Add(dBounds, above[i], weight * VariableDraws.Logistic(-u));
            Add(dBounds, below[i], -weight * VariableDraws.Logistic(v));
            Add(dBounds, gaps[i], weight / BinomialKernels.ExpMinusOne(bounds[gaps[i]]));
            Add(dPredictor, row, weight * PredictorSlope(u, v, RoundingError(b, x, u) + RoundingError(a, x, v)));
        }

        static void Add(Span<double> target, int index, double value)
        {
            if (!target.IsEmpty)
            {
                target[index] += value;
            }
        }
    }

    /// <summary>Writes the probability of each answer, from the lowest to the highest.</summary>
    internal static void Probabilities(double predictor, ReadOnlySpan<double> thresholds, Span<double> output)
    {
        output[0] = VariableDraws.Logistic(thresholds[0] - predictor);
        for (var k = 1; k < thresholds.Length; k++)
        {
            output[k] = VariableDraws.Logistic(thresholds[k] - predictor) * VariableDraws.Logistic(predictor - thresholds[k - 1])
                * -BinomialKernels.ExpMinusOne(thresholds[k - 1] - thresholds[k]);
        }

        output[^1] = VariableDraws.Logistic(predictor - thresholds[^1]);
    }

    /// <summary>Returns the position of the answer for a uniform value from 0 to 1, excluding 1.</summary>
    internal static int Draw(double predictor, ReadOnlySpan<double> thresholds, double uniform)
    {
        var position = 0;
        while (position < thresholds.Length && uniform >= VariableDraws.Logistic(thresholds[position] - predictor))
        {
            position++;
        }

        return position;
    }

    // The slope for the predictor is σ(v) − σ(−u), which is zero halfway between the thresholds. Write it as a product, so
    // that it keeps its digits there. The sum u + v decides the sign, so it includes the parts that u and v rounded away.
    private static double PredictorSlope(double u, double v, double remainder)
    {
        var sum = u + v + remainder;
        return sum < 0
            ? BinomialKernels.ExpMinusOne(sum) * VariableDraws.Logistic(-u) * VariableDraws.Logistic(-v)
            : -BinomialKernels.ExpMinusOne(-sum) * VariableDraws.Logistic(u) * VariableDraws.Logistic(v);
    }

    private static double RoundingError(double value, double subtracted, double difference) =>
        FloatingPointSummation<double>.RoundingError(value, -subtracted, difference);

    // The logarithm of σ(x).
    private static double LogLogistic(double x) => Math.Min(x, 0) - VectorFunctions.LogOnePlus(Math.Exp(-Math.Abs(x)));
}
