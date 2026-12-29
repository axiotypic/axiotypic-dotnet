// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.MachineLearning.Explainability;

namespace Axiotypic.MachineLearning.Benchmarks;

// Compare the cost and accuracy of explanations on the same model and query, one worker at a time.
internal static class ShapComparison
{
    internal static void Run()
    {
        foreach (var width in new[] { 8, 64 })
        {
            var (model, reference, rows) = PermutationShapBenchmarks.CreateExample(width);
            foreach (var scale in new[] { ShapOutput.LogOdds, ShapOutput.Probability })
            {
                var expected = scale == ShapOutput.LogOdds
                    ? model.PredictLogOdds(rows)[0]
                    : model.PredictProbabilities(rows)[0];
                ShapResult? exact = null;
                if (width == 8)
                {
                    exact = Measure(limits => Shap.ExactBinary(model, reference, rows, scale, limits: limits), expected);
                }

                if (scale == ShapOutput.LogOdds)
                {
                    Measure(limits => Shap.LinearBinary(model, reference, rows, scale, limits: limits), expected, exact);
                }
                else
                {
                    foreach (var pairs in new[] { 8, 64 })
                    {
                        Measure(limits => Shap.PermutationBinary(model, reference, rows, scale, pairs, seed: 42,
                            limits: limits), expected, exact);
                    }
                }
            }
        }
    }

    private static ShapResult Measure(Func<ShapLimits, ShapResult> explain, double expected, ShapResult? exact = null)
    {
        var limits = new ShapLimits();
        var result = explain(limits);
        var values = result.GetValues(0).ToArray();
        if (!(Math.Abs(result.BaseValue + values.Sum() - expected) <= 1e-12))
        {
            throw new InvalidOperationException("The contributions do not reconstruct the prediction.");
        }

        var error = exact is null ? "-" : values.Select((v, i) => Math.Abs(v - exact.Values[0, i]))
            .Max().ToString("E3", CultureInfo.InvariantCulture);
        var errors = result.GetStandardErrors(0);
        var maximum = errors.IsEmpty ? "-" : errors.ToArray().Max().ToString("E3", CultureInfo.InvariantCulture);
        var bytes = ArrayBytes(explain, limits);

        // Warm up the same code path and choose a batch size before timing.
        var calls = 1;
        while (Batch().Microseconds < 100_000)
        {
            calls *= 2;
        }

        var samples = Enumerable.Range(0, 9).Select(_ => Batch()).ToArray();
        var time = samples.Select(x => x.Microseconds).Order().ElementAt(4) / calls;
        var allocated = samples.Select(x => x.Bytes).Order().ElementAt(4) / calls;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{result.InputCount} inputs, {result.Output} {result.Method}, {result.PairCount} pairs: " +
            $"{result.EvaluationCount} scores, {bytes} array bytes, {allocated} bytes allocated, " +
            $"{time:F2} us, max error {error}, max SE {maximum}"));
        return result;

        (double Microseconds, long Bytes) Batch()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < calls; i++)
            {
                explain(limits);
            }

            return (Stopwatch.GetElapsedTime(start).TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    // The call already succeeded at the default limits. Vary only MaxBytes to find the smallest
    // accepted budget for the result and all working arrays. Keep these probes outside the timed loop.
    private static long ArrayBytes(Func<ShapLimits, ShapResult> explain, ShapLimits limits)
    {
        long lower = 0, upper = limits.MaxBytes;
        while (upper - lower > 1)
        {
            var middle = lower + (upper - lower) / 2;
            try
            {
                explain(limits with { MaxBytes = middle });
                upper = middle;
            }
            catch (NotSupportedException)
            {
                lower = middle;
            }
        }

        return upper;
    }
}
