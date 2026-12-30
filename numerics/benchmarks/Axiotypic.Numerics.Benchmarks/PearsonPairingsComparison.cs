// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

namespace Axiotypic.Numerics.Benchmarks;

// Run all methods in one process. The seed and the replicate number determine the shuffle on every call.
internal static class PearsonPairingsComparison
{
    private const ulong Seed = 729;
    private const AlternativeHypothesis Upper = AlternativeHypothesis.Greater;
    private const AlternativeHypothesis Lower = AlternativeHypothesis.Less;

    internal static void Run()
    {
        Console.WriteLine($".NET {Environment.Version}, {Environment.ProcessorCount} logical processors");
        foreach (var last in new[] { 100_000, 1_000_000, 10_000_000, 1_000_000_000 })
        {
            double[] x = [0, 1, 2, 3, 4, last];
            Compare($"double {last}", x, x, 720);
        }

        double[] repeated = [0, 1, 1, 3, 4, 1e9];
        Compare("double repeated", repeated, repeated, 720);
        Compare("double zero", [0d, 1, 2, 3, 4, 10], [4d, 1, 0, 3, 5, 2], 720);
        Compare("double limits", [-double.MaxValue, double.MaxValue, 0, double.Epsilon, -double.Epsilon],
            [double.MaxValue, double.MaxValue, double.Epsilon, -double.Epsilon, 0], 120);
        Compare<int>("int tenths", [0, 1, 2], [1, 3, 2], 6);
        Compare<long>("long tenths", [0, 1, 2], [1, 3, 2], 6);
        Compare<decimal>("decimal tenths", [0, 1, 2], [1, 3, 2], 6);
        Compare<decimal>("decimal fractions", [0, 1, 2], [0.1m, 0.30m, 0.2m], 6);
        Compare<double>("double fractions", [0, 1, 2], [0.1, 0.3, 0.2], 6);
        long[] adjacent = [9007199254740992L, 9007199254740993L, 9007199254740994L];
        Compare("long adjacent", adjacent, adjacent, 6);
        var rounded = Array.ConvertAll(adjacent, v => (double)v);
        Compare("double rounded", rounded, rounded, 6);

        var data = new Pcg64Dxsm(438);
        var a = new double[128];
        var b = new double[a.Length];
        data.Fill(a);
        data.Fill(b);
        Compare("double uniform", a, b, 999);
        Compare("double offset", Array.ConvertAll(a, v => 1e12 + v), Array.ConvertAll(b, v => 1e12 + v), 999);
        var centered = Enumerable.Range(0, a.Length).Select(i => i - 63.5).ToArray();
        var squares = Array.ConvertAll(centered, v => v * v);
        squares[0] += 1.0 / 1024;
        Compare("double near zero", centered, squares, 999);
        Compare("int binary", Array.ConvertAll(a, v => (int)(2 * v)), Array.ConvertAll(b, v => (int)(2 * v)), 999);
        var u = Array.ConvertAll(a, v => (int)(v * 2000) - 1000);
        var v = Array.ConvertAll(b, v => (int)(v * 2000) - 1000);
        Compare("int scores", u, v, 999);
        var offsetX = Array.ConvertAll(u, i => 9007199254740992L + i);
        var offsetY = Array.ConvertAll(v, i => 9007199254740992L + i);
        var decimalX = Array.ConvertAll(u, i => i / 1000m);
        var decimalY = Array.ConvertAll(v, i => i / 1000m);
        Compare("long offset", offsetX, offsetY, 999);
        Compare("decimal scores", decimalX, decimalY, 999);
        var wide = Array.ConvertAll(u, i => (long)i);
        wide[0] = long.MinValue;
        wide[1] = long.MaxValue;
        Compare("long limits", wide, wide, 999);
        var mixed = (decimal[])decimalX.Clone();
        mixed[0] = 1e-28m;
        Compare("decimal mixed", mixed, decimalY, 999);

        CompareBudgets("double uniform", a, b, 4, 16, 32, 64);
        CompareBudgets("int scores", u, v, 1, 4, 8, 16, 32);
        CompareBudgets("long offset", offsetX, offsetY, 1, 4, 8, 16, 32);
        CompareBudgets("decimal scores", decimalX, decimalY, 1, 4, 8, 16, 32);

        foreach (var length in new[] { 1_024, 4_096, 65_536 })
        {
            var uniform = new Pcg64Dxsm(438);
            var first = new double[length];
            var second = new double[length];
            uniform.Fill(first);
            uniform.Fill(second);
            CompareBudgets($"uniform, {length} pairs", first, second, 64, 128);
            if (length == 65_536)
            {
                first[0] = double.Epsilon;
                CompareBudgets($"wide, {length} pairs", first, second, 64, 128);
            }
        }
    }

    private static void CompareBudgets<T>(string name, T[] x, T[] y, params int[] budgets)
        where T : struct, INumberBase<T>
    {
        foreach (var budget in budgets)
        {
            Compare($"{name}, {budget} {(budget == 1 ? "draw" : "draws")}", x, y, budget);
        }
    }

    private static void Compare<T>(string name, T[] x, T[] y, int budget)
        where T : struct, INumberBase<T>
    {
        PermutationTestResult Callback(AlternativeHypothesis tail) =>
            PermutationTest.Pairings(x, y, Stats.PearsonCorrelation<T, T, double>, budget, Seed, 1, tail);

        // Time the public call for the method it selects. Force the other method on the same inputs.
        var reduce = PermutationTest.ShouldReduceProducts<T>(x.Length, budget);
        PermutationTestResult Test(AlternativeHypothesis tail, bool tryReduce, int workers = 1) =>
            tryReduce == reduce
                ? PermutationTest.PearsonPairings(x, y, budget, Seed, workers, tail)
                : PermutationTest.RunPearson<T>(x, y, budget, tail, tryReduce, null, Seed, workers);

        var lower = Test(Lower, false);
        var upper = Test(Upper, false);
        var coefficient = Stats.PearsonCorrelation<T, T, double>(x, y);
        if (!double.IsFinite(coefficient) || lower.Statistic != coefficient || upper.Statistic != coefficient)
        {
            throw new InvalidOperationException($"Wrong coefficient for {name}.");
        }

        var below = Count(lower);
        var above = Count(upper);
        var ties = below + above - upper.Permutations;
        foreach (var expected in new[] { lower, upper, Test(AlternativeHypothesis.TwoSided, false) })
        {
            if (Test(expected.Alternative, true) != expected || Test(expected.Alternative, true, 3) != expected
                || Test(expected.Alternative, false, 3) != expected)
            {
                throw new InvalidOperationException($"Mismatch for {name}, {expected}.");
            }
        }

        var fits = PermutationTest.ReduceProducts(x, y, out _, out _).HasValue;
        var callbackLower = Count(Callback(Lower));
        var callbackUpper = Count(Callback(Upper));
        var measurements = Measure(() => Callback(Upper), () => Test(Upper, false), () => Test(Upper, true));
        var path = !reduce ? "short" : fits ? "128" : "wide";
        Console.WriteLine(FormattableString.Invariant(
            $"| {name} | {below}/{ties}/{above} | {callbackLower}/{callbackUpper} | {measurements} | {path} |"));
    }

    // Undo the extra count for sampled tests. A tie contributes to both inclusive tails.
    private static int Count(PermutationTestResult result)
    {
        var adjustment = result.IsExact ? 0 : 1;
        var total = result.Permutations + adjustment;
        var count = (int)Math.Round(result.PValue * total);
        if (count < adjustment || count > total || (double)count / total != result.PValue)
        {
            throw new InvalidOperationException($"Invalid tail probability {result.PValue}.");
        }

        return count - adjustment;
    }

    private static string Measure(params Func<PermutationTestResult>[] methods)
    {
        const int rounds = 9;
        var calls = Array.ConvertAll(methods, WarmUp);
        var samples = Array.ConvertAll(methods, _ => new (double Time, long Bytes)[rounds]);
        for (var round = 0; round < rounds; round++)
        {
            // Each method goes first, second and last equally often.
            for (var i = 0; i < methods.Length; i++)
            {
                var index = (round + i) % methods.Length;
                samples[index][round] = Batch(methods[index], calls[index]);
            }
        }

        return string.Join(" | ", samples.Select((results, index) =>
        {
            var time = results.Select(s => s.Time).Order().ElementAt(rounds / 2) / calls[index];
            var bytes = results.Select(s => s.Bytes).Order().ElementAt(rounds / 2) / calls[index];
            return string.Create(CultureInfo.InvariantCulture, $"{time:F2} / {bytes}");
        }));

        static int WarmUp(Func<PermutationTestResult> run)
        {
            var count = 1;
            var start = Stopwatch.GetTimestamp();
            do
            {
                if (Batch(run, count).Time < 30_000)
                {
                    count *= 2;
                }
            }
            while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 150);
            return count;
        }

        static (double Time, long Bytes) Batch(Func<PermutationTestResult> run, int count)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < count; i++)
            {
                run();
            }

            var elapsed = Stopwatch.GetElapsedTime(start);
            return (elapsed.TotalMicroseconds, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }
}
