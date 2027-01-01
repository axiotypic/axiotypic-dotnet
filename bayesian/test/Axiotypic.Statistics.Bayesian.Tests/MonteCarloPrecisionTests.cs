// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Statistics.Bayesian;

public sealed class MonteCarloPrecisionTests
{
    [Fact]
    public void FixedChainsMatchArviZ()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "ReferenceValues", "precision.json")));
        foreach (var item in document.RootElement.GetProperty("cases").EnumerateArray())
        {
            var chains = item.GetProperty("chains").EnumerateArray()
                .Select(row => row.EnumerateArray().Select(n => n.GetDouble() / 10000).ToArray()).ToArray();
            var variable = Variable(chains);
            var summary = variable.Summary(0, 0.9, TestContext.Current.CancellationToken);
            var above = variable.ProbabilityPrecision(x => x > 0.5);
            var median = variable.QuantilePrecision(0.5);
            var sd = variable.StandardDeviationPrecision();

            Check("aboveHalf", above);
            Check("lower", variable.QuantilePrecision(0.1));
            Check("median", median);
            Check("upper", variable.QuantilePrecision(0.9));
            Check("sd", sd);
            Assert.Equal(variable.Probability(x => x > 0.5), above.Estimate);
            Assert.Equal(variable.Quantile(0.5), median.Estimate);
            Assert.Equal(summary.StandardDeviation, sd.Estimate, 12);
            Assert.Equal(summary, variable.Summary(0, 0.9, TestContext.Current.CancellationToken));

            void Check(string name, MonteCarloPrecision actual)
            {
                var expected = item.GetProperty(name);
                Assert.Null(actual.Failure);
                Assert.Equal(expected[0].GetDouble(), actual.Estimate, 1e-12);
                var size = expected[1].GetDouble();
                Assert.Equal(size, actual.EffectiveSampleSize, 1e-10 * size);
                Assert.Equal(expected[2].GetDouble(), actual.MonteCarloStandardError, 1e-12);
                Assert.True(actual.MeetsTolerance(actual.MonteCarloStandardError));
                Assert.False(actual.MeetsTolerance(double.BitDecrement(actual.MonteCarloStandardError)));
            }
        }
    }

    [Fact]
    public void FiveExpectedDrawsAreEnoughInEitherTailButAnyFewerAreNot()
    {
        var values = Enumerable.Range(0, 50).Select(i => (7 * i % 50) / 50.0).ToArray();
        var x = Variable([values[..25], values[25..]]);
        Assert.Null(x.QuantilePrecision(0.1).Failure);
        Assert.Null(x.QuantilePrecision(0.9).Failure);
        Missing(PrecisionFailure.UnresolvedQuantile, x.QuantilePrecision(double.BitDecrement(0.1)));
        Missing(PrecisionFailure.UnresolvedQuantile, x.QuantilePrecision(double.BitIncrement(0.9)));
    }

    [Fact]
    public void IndicatorChainsKeepTheirOrderAndCountEachDrawOnce()
    {
        // Four runs of sixteen or fast alternation in every half. The marginal counts are identical.
        var slow = Pattern(i => (i / 16) % 2);
        var fast = Pattern(i => i % 2);
        var calls = 0;
        var first = slow.ProbabilityPrecision(x =>
        {
            calls++;
            return x > 0;
        });
        var second = fast.ProbabilityPrecision(x => x > 0);
        Assert.Equal(slow.Chains * slow.DrawsPerChain, calls);
        Assert.Equal(0.5, first.Estimate);
        Assert.Equal(first.Estimate, second.Estimate);
        Assert.True(first.EffectiveSampleSize < second.EffectiveSampleSize);
        Assert.True(first.MonteCarloStandardError > second.MonteCarloStandardError);
        Assert.Equal(Math.Sqrt(0.25 * calls / (calls - 1) / first.EffectiveSampleSize),
            first.MonteCarloStandardError, 1e-13);
    }

    [Fact]
    public void VectorPrecisionUsesOnlyTheRequestedElement()
    {
        var vector = new VariableDraws(2, 128, "x", 2, null, null, false);
        for (var c = 0; c < vector.Chains; c++)
        {
            for (var d = 0; d < vector.DrawsPerChain; d++)
            {
                vector.Store(c, d, [0, Value((128 * c) + d)], ParameterTransform.Identity);
            }
        }

        var scalar = Pattern(Value);
        Missing(PrecisionFailure.NoVariation, vector.StandardDeviationPrecision(0));
        Same(scalar.StandardDeviationPrecision(), vector.StandardDeviationPrecision(1));
        Same(scalar.ProbabilityPrecision(x => x > 100), vector.ProbabilityPrecision(x => x > 100, 1));
        Same(scalar.QuantilePrecision(0.5), vector.QuantilePrecision(0.5, 1));

        static double Value(int i) => (37 * i) % 257;

        static void Same(MonteCarloPrecision expected, MonteCarloPrecision actual)
        {
            Assert.Null(expected.Failure);
            Assert.Equal(expected.Estimate, actual.Estimate);
            Assert.Equal(expected.EffectiveSampleSize, actual.EffectiveSampleSize);
            Assert.Equal(expected.MonteCarloStandardError, actual.MonteCarloStandardError);
        }
    }

    [Fact]
    public void TailsAndTiesCannotClaimSpuriousPrecision()
    {
        var draws = Pattern(i => i);
        var rare = draws.ProbabilityPrecision(x => x < 2);
        Assert.Equal(2.0 / (draws.DrawsPerChain * draws.Chains), rare.Estimate);
        Missing(PrecisionFailure.InsufficientEvents, rare);
        Missing(PrecisionFailure.InsufficientEvents, draws.ProbabilityPrecision(x => x >= 0));
        Missing(PrecisionFailure.UnresolvedQuantile, draws.QuantilePrecision(0));
        Missing(PrecisionFailure.UnresolvedQuantile, draws.QuantilePrecision(0.999));
        Missing(PrecisionFailure.UnresolvedQuantile, Pattern(i => i % 2).QuantilePrecision(0.5));
        Missing(PrecisionFailure.UnresolvedQuantile, Pattern(_ => 4).QuantilePrecision(0.5));
        Missing(PrecisionFailure.NoVariation, Pattern(_ => 4).StandardDeviationPrecision());
        Missing(PrecisionFailure.NoVariation, Pattern(i => i % 2).StandardDeviationPrecision());
        Missing(PrecisionFailure.NoVariation, Pattern(i => i / 128).ProbabilityPrecision(x => x > 0));
    }

    [Fact]
    public void NoOrderedChainsMeansNoPrecision()
    {
        var variable = Pattern(i => i);
        var weighted = variable.WithEstimation(Enumerable.Repeat(1.0 / 256, 256).ToArray(), RowOrder.Steps);
        Check(weighted, PrecisionFailure.WeightedDraws);
        Check(variable.WithEstimation(null, RowOrder.SelectedAcrossChains), PrecisionFailure.UnorderedDraws);
        Check(variable.WithEstimation(null, RowOrder.SelectedWithinChains), PrecisionFailure.UnorderedDraws);
        Check(Variable([new double[100]]), PrecisionFailure.InsufficientDraws);
        Check(Variable([new double[11], new double[11]]), PrecisionFailure.InsufficientDraws);
        variable.MarkExcluded(1, 0);
        Check(variable, PrecisionFailure.NumericalFailure);

        static void Check(VariableDraws draws, PrecisionFailure failure)
        {
            Missing(failure, draws.ProbabilityPrecision(x => x > 0));
            Missing(failure, draws.QuantilePrecision(0.5));
            Missing(failure, draws.StandardDeviationPrecision());
        }
    }

    [Fact]
    public void StandardDeviationUsesTheUnitsOfTheDrawsEvenWhenTheFourthMomentWouldOverflow()
    {
        var baseline = Pattern(i => i % 13).StandardDeviationPrecision();
        Assert.Null(baseline.Failure);
        foreach (var shift in new[] { -900, 900 })
        {
            var other = Pattern(i => Math.ScaleB((i % 13) + 1024, shift)).StandardDeviationPrecision();
            Assert.Equal(baseline.EffectiveSampleSize, other.EffectiveSampleSize, 9);
            Assert.Equal(baseline.Estimate, Math.ScaleB(other.Estimate, -shift), 12);
            Assert.Equal(baseline.MonteCarloStandardError, Math.ScaleB(other.MonteCarloStandardError, -shift), 12);
        }
    }

    [Fact]
    public void ArgumentsAreCheckedEvenWhenPrecisionIsUnavailable()
    {
        var x = Variable([new double[4]]);
        Assert.Throws<ArgumentNullException>("predicate", () => x.ProbabilityPrecision(null!));
        Assert.Throws<ArgumentOutOfRangeException>("element", () => x.StandardDeviationPrecision(1));
        Assert.Throws<ArgumentOutOfRangeException>("element", () => x.QuantilePrecision(0.5, -1));
        Assert.Throws<ArgumentOutOfRangeException>("element", () => x.ProbabilityPrecision(_ => true, 1));
        foreach (var invalid in new[] { double.NaN, -1, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("probability", () => x.QuantilePrecision(invalid));
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => x.StandardDeviationPrecision().MeetsTolerance(invalid));
        }
    }

    private static void Missing(PrecisionFailure failure, MonteCarloPrecision result)
    {
        Assert.Equal(failure, result.Failure);
        Assert.True(double.IsNaN(result.EffectiveSampleSize));
        Assert.True(double.IsNaN(result.MonteCarloStandardError));
        Assert.False(result.MeetsTolerance(double.MaxValue));
    }

    private static VariableDraws Pattern(Func<int, double> value) =>
        Variable([.. Enumerable.Range(0, 2).Select(c => Enumerable.Range(c * 128, 128).Select(value).ToArray())]);

    private static VariableDraws Variable(double[][] chains)
    {
        var result = new VariableDraws(chains.Length, chains[0].Length, "x", 1, null, null, false);
        for (var c = 0; c < chains.Length; c++)
        {
            for (var d = 0; d < chains[c].Length; d++)
            {
                result.Store(c, d, chains[c].AsSpan(d, 1), ParameterTransform.Identity);
            }
        }

        return result;
    }
}
