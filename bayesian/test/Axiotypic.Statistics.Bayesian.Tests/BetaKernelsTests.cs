// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Runs the kernels that take several rows at once over the cases of <see cref="DistributionReferenceTests"/>. Rows that
/// need different formulas are side by side, and no row may depend on the others or on its place.
/// </summary>
public sealed class BetaKernelsTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("distributions.json");
    private static readonly Case[] s_counts = Read("betaBinomial");
    private static readonly Case[] s_shapes = Read("betaShapes");

    private static int LongestRun => (2 * Vector<double>.Count) + 1;

    [Fact]
    public void CountsMatchForEveryNumberOfRows()
    {
        // Some of the shapes are outside the range of the vector kernel.
        Assert.Contains(s_counts, c => c.Inputs[2..].Any(x => x is < 1e-100 or > 1e100));
        CheckEveryRun(s_counts, rows =>
        {
            var result = new Counts(rows);
            return [.. rows.Select((_, i) => new[] { result.Values[i], result.Alpha[i], result.Beta[i] })];
        });
    }

    [Fact]
    public void ShapesMatchForEveryNumberOfRows()
    {
        CheckEveryRun(s_shapes, rows =>
        {
            var values = new double[rows.Length];
            var (logits, scales) = (new double[rows.Length], new double[rows.Length]);
            BetaShapes.FromLogit(Column(rows, 0), Column(rows, 1), values);
            BetaShapes.AccumulateDerivatives(Column(rows, 2), Column(rows, 0), values, logits, scales);
            return [.. rows.Select((_, i) => new[] { values[i], logits[i], scales[i] })];
        });
    }

    [Fact]
    public void OneValueForAllRowsGivesTheSameResultsAsACopyInEachRow()
    {
        for (var start = 0; start < s_counts.Length; start++)
        {
            for (var length = 1; length <= LongestRun; length++)
            {
                var rows = Take(s_counts, start, length);
                var (alpha, beta) = (rows[0].Inputs[2], rows[0].Inputs[3]);
                Case[] commonAlpha = [.. rows.Select(r => r with { Inputs = [.. r.Inputs[..2], alpha, r.Inputs[3]] })];
                Case[] commonBeta = [.. rows.Select(r => r with { Inputs = [.. r.Inputs[..3], beta] })];
                Case[] both = [.. rows.Select(r => r with { Inputs = [.. r.Inputs[..2], alpha, beta] })];
                Check(new Counts(commonAlpha), new Counts(commonAlpha, [alpha]));
                Check(new Counts(commonBeta), new Counts(commonBeta, beta: [beta]));
                Check(new Counts(both), new Counts(both, [alpha], [beta]));
            }
        }

        static void Check(Counts separate, Counts common)
        {
            Assert.Equal(separate.Values, common.Values);
            Assert.Equal(common.Alpha.Length == 1 ? [Add(separate.Alpha)] : separate.Alpha, common.Alpha);
            Assert.Equal(common.Beta.Length == 1 ? [Add(separate.Beta)] : separate.Beta, common.Beta);
        }

        // The sum of a shared derivative takes the rows in order.
        static double Add(double[] values) => values.Aggregate(0.0, (sum, value) => sum + value);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(1, 0)]
    [InlineData(1, -1e-200)]
    [InlineData(1, double.NaN)]
    [InlineData(1, double.PositiveInfinity)]
    [InlineData(1e308, 1e308)]
    public void AShapeThatRejectsThePositionChangesNoOtherRow(double alpha, double beta)
    {
        var rows = Take(s_counts, 0, LongestRun);
        var expected = new Counts(rows).Values;
        for (var i = 0; i < rows.Length; i++)
        {
            Case[] changed = [.. rows];
            changed[i] = changed[i] with { Inputs = [3, 10, alpha, beta] };
            var actual = new Counts(changed).Values;
            Assert.True(double.IsNaN(actual[i]));
            actual[i] = expected[i];
            Assert.Equal(expected, actual);
        }
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(0.3, 0.1)]
    [InlineData(1e-200, 1e200)]
    public void ARowWithoutTrialsAddsExactlyZero(double alpha, double beta)
    {
        var rows = Take(s_counts, 0, LongestRun);
        var expected = new Counts(rows);
        for (var i = 0; i < rows.Length; i++)
        {
            Case[] changed = [.. rows];
            changed[i] = changed[i] with { Inputs = [0, 0, alpha, beta] };
            var actual = new Counts(changed);
            Assert.Equal((0, 0, 0), (actual.Values[i], actual.Alpha[i], actual.Beta[i]));
            (actual.Values[i], actual.Alpha[i], actual.Beta[i]) =
                (expected.Values[i], expected.Alpha[i], expected.Beta[i]);
            Assert.Equal(expected.Values, actual.Values);
            Assert.Equal(expected.Alpha, actual.Alpha);
            Assert.Equal(expected.Beta, actual.Beta);
        }
    }

    // The terms of most of these rows cancel only up to rounding.
    [Fact]
    public void RowsWithoutTrialsAddExactlyZeroForManyShapes()
    {
        Case[] rows =
            [.. Enumerable.Range(1, 400).Select(i => s_counts[0] with { Inputs = [0, 0, i / 7.0, (i % 29) + 0.3] })];
        var actual = new Counts(rows);
        double[] zeros = new double[rows.Length];
        Assert.Equal(zeros, actual.Values);
        Assert.Equal(zeros, actual.Alpha);
        Assert.Equal(zeros, actual.Beta);
    }

    [Fact]
    public void OneExpressionForBothShapesReceivesBothDerivatives()
    {
        for (var start = 0; start < s_counts.Length; start++)
        {
            for (var length = 1; length <= LongestRun; length++)
            {
                var rows = Take(s_counts, start, length);
                Case[] equal = [.. rows.Select(r => r with { Inputs = [.. r.Inputs[..3], r.Inputs[2]] })];
                var separate = new Counts(equal);
                Assert.Equal(separate.Alpha.Zip(separate.Beta, (x, y) => x + y), Accumulate(separate, Column(equal, 2)));

                // One value for all rows takes both derivatives of a row before those of the next row.
                var shape = rows[0].Inputs[2];
                separate = new Counts([.. rows.Select(r => r with { Inputs = [.. r.Inputs[..2], shape, shape] })]);
                var sum = 0.0;
                for (var i = 0; i < length; i++)
                {
                    sum = sum + separate.Alpha[i] + separate.Beta[i];
                }

                Assert.Equal([sum], Accumulate(separate, [shape]));
            }
        }

        static double[] Accumulate(Counts rows, double[] shapes)
        {
            var target = new double[shapes.Length];
            BetaKernels.AccumulateProbabilityDerivatives(
                rows.Ones, rows.Successes, rows.Failures, shapes, shapes, target, target);
            return target;
        }
    }

    // With equal shapes the probability of one success in one trial is 1/2 for every shape, so the slope is zero. For these
    // shapes the two derivatives of a row are exact opposites. Adding one of them for several rows first would round.
    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e-21)]
    public void DerivativesThatCancelInEveryRowLeaveNothing(double shape)
    {
        for (var length = 1; length <= LongestRun; length++)
        {
            double[] weights = [.. Enumerable.Range(1, length).Select(i => 1.0 / i)];
            double[] successes = [.. weights.Select(_ => 1.0)];
            double[] shapes = [shape];
            var target = new double[1];
            BetaKernels.AccumulateProbabilityDerivatives(
                weights, successes, new double[length], shapes, shapes, target, target);
            Assert.Equal(0, target[0]);
        }
    }

    // The derivatives for the shared shape are -1e20 and 1e20 in two rows and -1 in the last one. The sum keeps the last
    // only if it comes after the other two.
    [Fact]
    public void ARowOutsideTheRangeKeepsItsPlaceInTheSumOfASharedDerivative()
    {
        foreach (var empty in Enumerable.Range(0, Vector<double>.Count))
        {
            double[] before = new double[empty];
            double[] successes = [.. before, 1, 0, 0];
            double[] failures = [.. before, 0, 1, 1];
            double[] beta = [.. before.Select(_ => 1.0), 1e20, 1e-200, 1];
            double[] ones = [.. beta.Select(_ => 1.0)];
            var target = new double[1];
            BetaKernels.AccumulateProbabilityDerivatives(
                ones, successes, failures, [1e-20], beta, target, new double[beta.Length]);
            Assert.Equal(-1, target[0]);
        }
    }

    // A tiny divisor of a log probability gives an infinite upstream derivative. The row still has nothing to add.
    [Theory]
    [InlineData(2)]
    [InlineData(1e-200)]
    public void ARowWithoutTrialsAddsNothingToAnInfiniteUpstreamDerivative(double shape)
    {
        for (var length = 1; length <= LongestRun; length++)
        {
            double[] zeros = new double[length];
            double[] upstream = [.. zeros.Select(_ => double.PositiveInfinity)];
            double[] shapes = [.. zeros.Select(_ => shape)];
            var (alpha, beta, shared) = (new double[length], new double[length], new double[1]);
            BetaKernels.AccumulateProbabilityDerivatives(upstream, zeros, zeros, shapes, shapes, alpha, beta);
            BetaKernels.AccumulateProbabilityDerivatives(upstream, zeros, zeros, [shape], [shape], shared, shared);
            Assert.Equal(zeros, alpha);
            Assert.Equal(zeros, beta);
            Assert.Equal(0, shared[0]);
        }
    }

    [Fact]
    public void TheKernelsDoNotAllocate()
    {
        var counts = new Counts(Take(s_counts, 0, s_counts.Length + 1));
        var (logits, scales) = (Column(s_shapes, 0), Column(s_shapes, 1));
        var shapes = new double[logits.Length];
        Run();
        var before = AllocationCounter.Start();
        Run();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run()
        {
            counts.Evaluate();
            BetaShapes.FromLogit(logits, scales, shapes);
            BetaShapes.AccumulateDerivatives(scales, logits, shapes, shapes, []);
        }
    }

    // Compares every run of neighboring cases with the reference values, and each row with the same row on its own.
    private static void CheckEveryRun(Case[] cases, Func<Case[], double[][]> evaluate)
    {
        var alone = Array.ConvertAll(cases, c => evaluate([c])[0]);
        for (var i = 0; i < cases.Length; i++)
        {
            for (var j = 0; j < alone[i].Length; j++)
            {
                Assert.True(Math.Abs(alone[i][j] - cases[i].Expected[j]) <= cases[i].Tolerances[j],
                    $"Result {j} of {cases[i].Name} is {alone[i][j]:R}. "
                    + $"Expected {cases[i].Expected[j]:R} within {cases[i].Tolerances[j]:R}.");
            }
        }

        for (var start = 0; start < cases.Length; start++)
        {
            for (var length = 1; length <= LongestRun; length++)
            {
                var results = evaluate(Take(cases, start, length));
                for (var i = 0; i < length; i++)
                {
                    Assert.Equal(alone[(start + i) % cases.Length], results[i]);
                }
            }
        }
    }

    private static Case[] Take(Case[] cases, int start, int length) =>
        [.. Enumerable.Range(start, length).Select(i => cases[i % cases.Length])];

    private static double[] Column(Case[] rows, int column) => [.. rows.Select(r => r.Inputs[column])];

    private static Case[] Read(string group) =>
    [
        .. s_data.GetProperty(group).EnumerateArray().Select(c => new Case(c.GetProperty("name").GetString()!,
            ReferenceFile.Doubles(c.GetProperty("inputs")),
            [c.GetProperty("value").GetDouble(), .. ReferenceFile.Doubles(c.GetProperty("gradient"))],
            [c.GetProperty("tolerance").GetDouble(), .. ReferenceFile.Doubles(c.GetProperty("gradientTolerance"))])),
    ];

    // The density comes first in the expected results, and then its derivatives.
    private sealed record Case(string Name, double[] Inputs, double[] Expected, double[] Tolerances);

    private sealed class Counts
    {
        private readonly double[] _alpha;
        private readonly double[] _beta;
        private readonly double[] _terms;

        internal Counts(Case[] rows, double[]? alpha = null, double[]? beta = null)
        {
            (_alpha, _beta) = (alpha ?? Column(rows, 2), beta ?? Column(rows, 3));
            Successes = Column(rows, 0);
            Failures = [.. rows.Select(r => r.Inputs[1] - r.Inputs[0])];
            _terms = [.. Successes.Zip(Failures, BetaKernels.CountTerm)];
            Ones = [.. Enumerable.Repeat(1.0, rows.Length)];
            Values = new double[rows.Length];
            (Alpha, Beta) = (new double[_alpha.Length], new double[_beta.Length]);
            Evaluate();
        }

        internal double[] Successes { get; }

        internal double[] Failures { get; }

        internal double[] Ones { get; }

        internal double[] Values { get; }

        internal double[] Alpha { get; }

        internal double[] Beta { get; }

        internal void Evaluate()
        {
            BetaKernels.LogProbability(Successes, Failures, _terms, _alpha, _beta, Values);
            BetaKernels.AccumulateProbabilityDerivatives(Ones, Successes, Failures, _alpha, _beta, Alpha, Beta);
        }
    }
}
