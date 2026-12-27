// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

public sealed class PairedScoreTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly NutsOptions s_options = new(57) { Chains = 1, Warmup = 30, Draws = 40 };

    [Fact]
    public void ObservationAndLabelColumnsShareAnOrdinalSnapshot()
    {
        string[] keys = ["A", "a", "last"];
        var target = new ObservationTarget("y", keys, "count", "known process");
        keys[1] = "changed";
        Assert.Equal(["A", "a", "last"], target.RowKeys);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)target.RowKeys)[0] = "changed");
        Assert.NotNull(ObservationKeys.Mismatch(target.RowKeys, keys));
        Assert.NotNull(ObservationKeys.Mismatch(target.RowKeys, ["A", "a"]));
        Assert.Null(ObservationKeys.Mismatch(target.RowKeys, ObservationKeys.Copy(["A", "a", "last"])));

        Assert.Throws<ArgumentException>(() => new ObservationTarget("y", [], "count", "known"));
        Assert.Throws<ArgumentException>(() => new ObservationTarget("y", ["a", "a"], "count", "known"));
        Assert.Throws<ArgumentException>(() => new ObservationTarget("y", ["a", " "], "count", "known"));
        Assert.Throws<ArgumentException>(() => new ObservationTarget("y", ["a", null!], "count", "known"));
        Assert.Throws<ArgumentException>(() => new ObservationTarget("y", ["a"], "", "known"));
        Assert.Throws<ArgumentException>(() => new ObservationTarget("y", ["a"], "count", " "));
        Assert.Throws<ArgumentException>(() => new ObservationTarget("y", ["a"], "count", "known", ""));
    }

    [Fact]
    public void ADeclarationIsPartOfTheFittedSnapshot()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), [2.0, 2.0]);
        var original = model.Compile();
        var oldFit = original.Sample(s_options, cancellationToken: Token);
        var target = new ObservationTarget("y", ["one", "two"], "cm", "new visit");
        Assert.Throws<ArgumentException>(() => model.IdentifyObservations(new ObservationTarget("missing", ["x"], "cm", "new visit")));
        Assert.Throws<ArgumentException>(() =>
            model.IdentifyObservations(new ObservationTarget("y", ["one"], "cm", "new visit")));
        var unkeyed = model.LogLikelihood(oldFit, "y", Token).Waic(Token);
        model.IdentifyObservations(target);
        Assert.Throws<InvalidOperationException>(() => model.IdentifyObservations(target));
        Assert.Throws<ArgumentException>(() => model.LogLikelihood(oldFit, "y", Token));
        var oldScore = original.LogLikelihood(oldFit, "y", Token).Waic(Token);
        var legacy = ModelComparison.Compare(unkeyed, oldScore);
        Assert.Null(legacy.Target);
        Assert.Throws<InvalidOperationException>(() => legacy.ByUnit());

        var fit = model.Sample(s_options, cancellationToken: Token);
        var score = model.LogLikelihood(fit, "y", Token).Waic(Token);
        RejectBothWays(unkeyed, score);
        var other = new Model();
        var slope = other.Parameter("slope", new Normal(0, 1));
        other.Observe("y", new Normal(slope * Expr.Constant([1, 2]), 1), [2.0, 2.0]);
        other.IdentifyObservations(new ObservationTarget("y", ["one", "two"], "cm", "new visit"));
        var candidate = other.LogLikelihood(other.Sample(s_options, cancellationToken: Token), "y", Token).Waic(Token);
        Assert.Equal(2, ModelComparison.Compare(score, candidate).ByUnit().Count);
    }

    [Fact]
    public void ScopedMultivariateRowsHaveOneKeyEach()
    {
        var model = new Model();
        var scope = model.Scope("measurements");
        var mu = scope.Parameter("mu", new Normal(0, 1));
        var distribution = MultivariateNormal.FromFactors(mu, [[1.0], [0.5]], Expr.Constant([1, 1]));
        scope.Observe("y", distribution, new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [2, 2]));
        Assert.Throws<ArgumentException>(() =>
            scope.IdentifyObservations(new ObservationTarget("y", ["a", "b", "c", "d"], "cm", "joint")));
        var target = new ObservationTarget("y", ["a", "b"], "cm", "joint");
        scope.IdentifyObservations(target);
        var fit = model.Sample(s_options, cancellationToken: Token);
        var score = model.LogLikelihood(fit, "measurements.y", Token).Waic(Token);
        var comparison = ModelComparison.Compare(score, score);
        Assert.Equal("measurements.y", comparison.Target!.Name);
        Assert.Equal("y", target.Name);
        Assert.Equal(["a", "b"], comparison.ByUnit().Select(row => row.RowKeys.Single()));
    }

    [Fact]
    public void EqualCountsCannotHideASwapOrADifferentQuestion()
    {
        var fit = TwoDraws();
        var target = new ObservationTarget("y", ["A", "a"], "count", "known", "one day");
        PointwiseLogLikelihood Supply(ObservationTarget identity, int trials = 10) =>
            PointwiseLogLikelihood.FromValues(fit, identity,
                new ReadOnlyTensorSpan<double>([-1, -2, -1, -4], [1, 2, 2]),
                Response.Binomial([5, 5], [10, trials]), []);

        var score = Supply(target).Waic(Token);
        var swapped = Supply(new ObservationTarget("y", ["a", "A"], "count", "known", "one day")).Waic(Token);
        RejectBothWays(score, swapped);
        for (var position = 0; position < 3; position++)
        {
            KeyValuePair<string, PredictiveScore>[] ranking = [new("first", score), new("second", score), new("third", score)];
            ranking[position] = new("swapped", swapped);
            Assert.Throws<ArgumentException>(() => ModelRanking.Create(ranking));
        }

        RejectBothWays(score, Supply(new ObservationTarget("y", ["A", "a"], "rate", "known", "one day")).Waic(Token));
        RejectBothWays(score, Supply(new ObservationTarget("y", ["A", "a"], "count", "new", "one day")).Waic(Token));
        RejectBothWays(score, Supply(new ObservationTarget("y", ["A", "a"], "count", "known", "two days")).Waic(Token));
        RejectBothWays(score, Supply(target, 11).Waic(Token));
        RejectBothWays(score, Supply(target).Loo(Token));
        Assert.Throws<ArgumentException>(() => Supply(new ObservationTarget("y", ["A"], "count", "known")));
        var extra = PointwiseLogLikelihood.FromValues(fit,
            new ObservationTarget("y", ["A", "a", "extra"], "count", "known", "one day"),
            new ReadOnlyTensorSpan<double>([-1, -2, -3, -1, -4, -3], [1, 2, 3]), Response.Binomial([5, 5, 5], 10), []);
        RejectBothWays(score, extra.Waic(Token));
    }

    [Fact]
    public void PairedGroupsKeepLocalKeysAndMatchTheOriginalComparisonInBothDirections()
    {
        var fit = TwoDraws();
        var identity = new ObservationTarget("y", ["a", "b", "c"], "count", "new participant");
        var values = new ReadOnlyTensorSpan<double>([-1, -2, -1, -4], [1, 2, 2]);
        var reference = PointwiseLogLikelihood.FromValues(fit, LikelihoodKind.Probability, identity,
            values, [1, 1, 1], [8, -4, 8]);
        var candidate = PointwiseLogLikelihood.FromValues(fit, LikelihoodKind.Probability, identity,
            values, [1, 1, 1], [91, 30, 91]);
        var different = PointwiseLogLikelihood.FromValues(fit, LikelihoodKind.Probability, identity,
            values, [1, 1, 1], [91, 30, 30]);
        var first = reference.Loo(Token);
        var second = candidate.Loo(Token).WithExactRefits(new Dictionary<int, double> { [30] = -2 });
        RejectBothWays(first, different.Loo(Token));
        var legacy = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Probability,
            values, [1, 1, 1], groups: [8, -4, 8]).Loo(Token);
        var expected = ModelComparison.Compare(legacy, legacy.WithExactRefits(new Dictionary<int, double> { [-4] = -2 }));

        var comparison = ModelComparison.Compare(first, second);
        var reverse = ModelComparison.Compare(second, first);
        Assert.Equal(expected.ElpdDifference, comparison.ElpdDifference);
        Assert.Equal(expected.StandardError, comparison.StandardError);
        Assert.Equal(-comparison.ElpdDifference, reverse.ElpdDifference);
        Assert.Equal(comparison.StandardError, reverse.StandardError);
        Assert.Equal(PredictiveCriterion.PsisLoo, comparison.Criterion);
        var pairs = comparison.ByUnit();
        Assert.Equal(["a", "c"], pairs[0].RowKeys);
        Assert.Equal(["b"], pairs[1].RowKeys);
        Assert.Equal(8, pairs[0].Reference.Unit);
        Assert.Equal(91, pairs[0].Candidate.Unit);
        Assert.True(pairs[1].Reference.HasWarning);
        Assert.Equal(double.PositiveInfinity, pairs[1].Reference.ParetoK);
        Assert.True(pairs[1].Candidate.IsExactRefit);
        Assert.Null(pairs[1].Candidate.ParetoK);
        Assert.False(pairs[1].Candidate.HasWarning);
        for (var i = 0; i < pairs.Count; i++)
        {
            Assert.Equal(first.Pointwise[i], pairs[i].Reference);
            Assert.Equal(second.Pointwise[i], pairs[i].Candidate);
            Assert.Equal(comparison.PointwiseDifferences[i], pairs[i].ElpdDifference);
            Assert.Equal(pairs[i].Candidate, reverse.ByUnit()[i].Reference);
            Assert.Equal(pairs[i].Reference, reverse.ByUnit()[i].Candidate);
            Assert.Equal(-pairs[i].ElpdDifference, reverse.ByUnit()[i].ElpdDifference);
        }

        var waic = ModelComparison.Compare(reference.Waic(Token), candidate.Waic(Token));
        Assert.Equal(PredictiveCriterion.Waic, waic.Criterion);
        Assert.True(waic.ByUnit()[1].Candidate.HasWarning);
        Assert.Null(waic.ByUnit()[1].Candidate.ParetoK);

        var predictor = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["c"] = 5, ["b"] = 2, ["a"] = 1 };
        Assert.Throws<ArgumentException>(() => comparison.ByUnit(predictor));
        var joined = comparison.ByUnit(predictor, x => x[1] - x[0]);
        Assert.Equal([4, 2], joined.Select(x => x.Predictor));
        Assert.Same(pairs[0], joined[0].Pair);
        predictor.Remove("c");
        Assert.Throws<ArgumentException>(() => comparison.ByUnit(predictor, x => x.Sum()));
        predictor["C"] = 9;
        Assert.Throws<ArgumentException>(() => comparison.ByUnit(predictor, x => x.Sum()));
        predictor["extra"] = 10;
        Assert.Throws<ArgumentException>(() => comparison.ByUnit(predictor, x => x.Sum()));
        Assert.Equal(4, joined[0].Predictor);
    }

    [Fact]
    public void OneUnitHasNoPairedErrorAndSavedValuesCannotAcquireKeys()
    {
        var fit = TwoDraws();
        var target = new ObservationTarget("y", ["one"], "count", "known");
        var rows = PointwiseLogLikelihood.FromValues(fit, LikelihoodKind.Probability, target,
            new ReadOnlyTensorSpan<double>([-1, -2], [1, 2, 1]), [1]);
        var first = rows.Waic(Token);
        var second = rows.ByGroup([18]).Waic(Token);
        var comparison = ModelComparison.Compare(first, second);
        Assert.True(double.IsNaN(comparison.StandardError));
        Assert.Equal(18, Assert.Single(comparison.ByUnit()).Candidate.Unit);

        using var file = new MemoryStream();
        fit.WithLogLikelihoods(rows).Save(file);
        file.Position = 0;
        var loaded = ParameterDraws.Load<Posterior>(file);
        var likelihood = loaded.LogLikelihood("y");
        var saved = likelihood.Waic(Token);
        Assert.Throws<InvalidOperationException>(() => PointwiseLogLikelihood.FromValues(loaded,
            likelihood.Kind, target, likelihood.AsTensorSpan(), [1]));
        Assert.Throws<InvalidOperationException>(() => ModelComparison.Compare(first, saved));
        Assert.Throws<InvalidOperationException>(() => ModelComparison.Compare(saved, saved));
    }

    private static void RejectBothWays(PredictiveScore first, PredictiveScore second)
    {
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(first, second));
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(second, first));
    }

    private static Posterior TwoDraws()
    {
        var model = new Model();
        model.Parameter("p", new Beta(1, 1));
        return model.Sample(new NutsOptions(29) { Chains = 1, Warmup = 10, Draws = 2 }, cancellationToken: Token);
    }
}
