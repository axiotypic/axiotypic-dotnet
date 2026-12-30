// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

public sealed class OutcomePermutationTests
{
    private const double Tolerance = 1e-9;
    private static readonly FitOptions s_options = new() { Seed = 42, MaxDegreeOfParallelism = 1 };
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ValidationScore SquaredError(BestScore best) => new("MeanSquaredError", MeanSquaredError, best);

    private static double MeanSquaredError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
    {
        var sum = 0.0;
        for (var i = 0; i < targets.Length; i++)
        {
            sum += (targets[i] - predictions[i]) * (targets[i] - predictions[i]);
        }

        return sum / targets.Length;
    }

    private static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);

    // Each fold is predicted by the mean of the other two rows. With pairs (a, b) and (c, d), the mean squared error is
    // ((a − b)² / 2 + (c − d)² / 2 + (a + b − c − d)²) / 4. For the outcomes 1 to 4, it is 1.25 if 1 is paired with 4,
    // 2 if it is paired with 3, and 4.25 if it is paired with 2. Eight of the 24 orders give each pairing.
    [Theory]
    [InlineData(new double[] { 1, 4, 2, 3 }, 1.25, BestScore.Smallest, 8)]
    [InlineData(new double[] { 1, 4, 2, 3 }, 1.25, BestScore.Largest, 24)]
    [InlineData(new double[] { 1, 3, 2, 4 }, 2, BestScore.Smallest, 16)]
    [InlineData(new double[] { 1, 3, 2, 4 }, 2, BestScore.Largest, 16)]
    [InlineData(new double[] { 1, 2, 3, 4 }, 4.25, BestScore.Smallest, 24)]
    [InlineData(new double[] { 1, 2, 3, 4 }, 4.25, BestScore.Largest, 8)]
    public void AFixedPlanMatchesEnumerationByHandInBothDirectionsWithTies(double[] y, double observed, BestScore best,
        int asFavorable)
    {
        var score = SquaredError(best);
        var test = Validation.TestPermutedOutcomes(score, y, OutcomeExchange.BetweenRows, (outcomes, run, token) =>
            Validation.CrossValidate(new ValidationScores(score), Regressors.Mean(), Column(0, 0, 0, 0), outcomes,
                Splits.FromAssignments([0, 0, 1, 1]), run, token).PooledScore, permutations: 24, s_options, Token);

        Assert.True(test.IsExact);
        Assert.Equal(24, test.Permutations);
        Assert.Equal(observed, test.ObservedScore);
        Assert.Equal(asFavorable, test.AsFavorable);
        Assert.Equal(asFavorable / 24.0, test.PValue);
        Assert.Equal((test.PValue, test.PValue), (test.LowerBound, test.UpperBound));
        Assert.Equal([8, 8, 8], new[] { 1.25, 2, 4.25 }.Select(value => test.PermutedScores.Count(x => x == value)));
        Assert.Equal(42UL, test.Seed);
        Assert.Same(score, test.Score);
        Assert.Same(OutcomeExchange.BetweenRows, test.Exchange);
        Assert.Equal("Rows exchange outcomes", test.Exchange.ToString());
        Assert.Empty(test.Failures);

        // Every order occurs once, and the first is the original one.
        Assert.Equal([0, 1, 2, 3], test.SourceRows(0));
        Assert.Equal(24, Enumerable.Range(0, 24).Select(i => string.Join(' ', test.SourceRows(i))).Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>("permutation", () => test.SourceRows(24));
        Assert.Throws<ArgumentOutOfRangeException>("permutation", () => test.SourceRows(-1));
    }

    [Theory]
    [InlineData(BestScore.Smallest, 24)]
    [InlineData(BestScore.Largest, 24)]
    [InlineData(BestScore.Smallest, 23)]
    [InlineData(BestScore.Largest, 23)]
    public void AScoreThatNeverChangesGivesOne(BestScore best, int permutations)
    {
        var test = Validation.TestPermutedOutcomes(SquaredError(best), [1, 2, 3, 4], OutcomeExchange.BetweenRows,
            (_, _, _) => 0.7, permutations, s_options, Token);
        Assert.Equal(permutations == 24, test.IsExact);
        Assert.Equal((permutations, permutations), (test.Permutations, test.AsFavorable));
        Assert.Equal(1, test.PValue);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void NoneOf99ShufflesFitsALineAsWell(int workers)
    {
        // The F# test makes the same call and expects the same rows.
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        var y = Array.ConvertAll(x, value => 2 * value + 1);
        var test = Validation.TestPermutedOutcomes(ValidationScore.RootMeanSquaredError, y, OutcomeExchange.BetweenRows,
            (outcomes, run, token) => Validation.CrossValidate(Regressors.OrdinaryLeastSquares(), Column(x), outcomes,
                Splits.KFold(3), run, token).PooledScore,
            permutations: 99, s_options with { MaxDegreeOfParallelism = workers }, Token);

        Assert.False(test.IsExact);
        Assert.Equal((99, 0), (test.Permutations, test.AsFavorable));
        Assert.Equal(0.01, test.PValue);
        Assert.True(test.ObservedScore < Tolerance);
        Assert.True(test.PermutedScores.Min() > 1);

        // Permutation 98 takes the draws of child 98 of operation 261, swapping row j with a row up to j.
        var random = new Philox(((UInt128)261 << 96) | 42, 98);
        int[] order = [.. Enumerable.Range(0, 12)];
        for (var j = 1; j < 12; j++)
        {
            var other = j - random.NextInt32(j + 1);
            (order[j], order[other]) = (order[other], order[j]);
        }

        Assert.Equal([2, 10, 6, 9, 1, 5, 4, 7, 0, 3, 11, 8], order);
        Assert.Equal(order, test.SourceRows(98));
    }

    [Fact]
    public void RepeatingTheSearchMatchesAnExplicitLoopAndDiffersFromKeepingTheWinner()
    {
        double[] x = [1, 2, 3, 4, 5, 6];
        double[] y = [2, 1, 6, 3, 4, 7];
        IRegressor<IRegressionModel>[] plans = [Regressors.OrdinaryLeastSquares(), Regressors.Mean()];
        var split = Splits.FromAssignments([0, 1, 2, 0, 1, 2]);
        var winners = new ConcurrentDictionary<int, int>();
        var score = SquaredError(BestScore.Smallest);
        var full = Validation.TestPermutedOutcomes(score, y, OutcomeExchange.BetweenRows, (outcomes, run, token) =>
        {
            var choice = Validation.SelectBest(new ValidationScores(score), plans, Column(x), outcomes, split, run, token);
            winners.AddOrUpdate(choice.BestIndex, 1, (_, count) => count + 1);
            return choice.Scores[choice.BestIndex].PooledScore;
        }, permutations: 720, s_options with { MaxDegreeOfParallelism = 3 }, Token);
        var kept = Validation.TestPermutedOutcomes(score, y, OutcomeExchange.BetweenRows, (outcomes, run, token) =>
            Validation.CrossValidate(new ValidationScores(score), plans[0], Column(x), outcomes, split, run, token).PooledScore,
            permutations: 720, s_options, Token);

        // The loop fits both plans to every order. It shares only the fits with the code under test.
        var observed = plans.Select(plan => HeldOutError(plan, y)).ToArray();
        Assert.True(observed[0] < observed[1]);
        var (best, first, changed) = (0, 0, 0);
        foreach (var outcomes in Orders(y))
        {
            var line = HeldOutError(plans[0], outcomes);
            var mean = HeldOutError(plans[1], outcomes);
            best += Math.Min(line, mean) <= observed[0] + Tolerance ? 1 : 0;
            first += line <= observed[0] + Tolerance ? 1 : 0;
            changed += mean < line - Tolerance ? 1 : 0;
        }

        // A separate calculation with exact fractions in Python gives the same three counts.
        Assert.Equal((216, 102, 536), (best, first, changed));
        Assert.True(full.IsExact);
        Assert.Equal(720, full.Permutations);
        Assert.Equal(observed[0], full.ObservedScore, Tolerance);
        Assert.Equal(best, full.AsFavorable);
        Assert.Equal(216 / 720.0, full.PValue);
        Assert.Equal(first, kept.AsFavorable);
        Assert.Equal(102 / 720.0, kept.PValue);
        Assert.Equal(changed, winners[1]);

        double HeldOutError(IRegressor<IRegressionModel> plan, double[] outcomes)
        {
            var predictions = new double[6];
            for (var fold = 0; fold < 3; fold++)
            {
                int[] train = [.. Enumerable.Range(0, 6).Where(i => i % 3 != fold)];
                var model = plan.Fit(Column(Array.ConvertAll(train, i => x[i])), Array.ConvertAll(train, i => outcomes[i]),
                    s_options, Token);
                var held = model.Predict(Column(x[fold], x[fold + 3]));
                (predictions[fold], predictions[fold + 3]) = (held[0], held[1]);
            }

            return MeanSquaredError(outcomes, predictions);
        }
    }

    [Fact]
    public void AChildKeepsOneOutcomeWhileTheSplitAndThresholdFollowTheShuffle()
    {
        // Six children have two visits each. Three of them have the diagnosis.
        int[] child = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
        double[] diagnosis = [1, 1, 1, 0, 0, 0, 1, 1, 1, 0, 0, 0];
        var x = Column(5, 6, 3, 4, 2, 1, 6, 5, 2, 3, 1, 2);
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), 1, 2));
        IBinaryClassifier<LogisticClassificationModel>[] plans = [Classifiers.Logistic(0.1), Classifiers.Logistic(10)];
        var original = Splits.StratifiedGroupKFold(3, child, diagnosis);
        var seen = new ConcurrentBag<double[]>();
        var thresholds = new ConcurrentDictionary<double, bool>();
        var unbalanced = 0;
        var test = Validation.TestPermutedOutcomes(search.Objective, diagnosis, OutcomeExchange.BetweenGroups(child), Search,
            permutations: 720, s_options with { MaxDegreeOfParallelism = 4 }, Token);

        Assert.True(test.IsExact);
        Assert.Equal(720, test.Permutations);
        Assert.Equal("Whole groups exchange outcomes", test.Exchange.ToString());
        Assert.Empty(test.Failures);

        // The original order runs once, and its score stands for permutation 0.
        Assert.Equal(720, seen.Count);
        Assert.All(seen, outcomes =>
        {
            Assert.Equal(outcomes[..6], outcomes[6..]);
            Assert.Equal(3, outcomes[..6].Sum());
        });
        Assert.True(unbalanced > 0, "The original split suits every shuffle, so this data cannot show the difference.");
        Assert.True(thresholds.Count > 1, "Every shuffle chose the same threshold.");

        // Shuffle the children by hand and rebuild the split from their new outcomes. There are 20 distinct results.
        var asFavorable = Orders(diagnosis[..6]).GroupBy(outcomes => string.Join(' ', outcomes))
            .Where(equal => Score([.. equal.First(), .. equal.First()]) <= test.ObservedScore).Sum(equal => equal.Count());
        Assert.Equal(asFavorable, test.AsFavorable);
        Assert.Equal(asFavorable / 720.0, test.PValue);
        Assert.InRange(asFavorable, 1, 719);

        double Search(double[] outcomes, FitOptions run, CancellationToken token)
        {
            seen.Add([.. outcomes]);
            var split = Splits.StratifiedGroupKFold(3, child, outcomes);

            // Each fold holds out one child with the diagnosis and one without.
            Assert.All(split.Draw(run.Seed!.Value).Folds, fold => Assert.Equal([2, 2], fold.TestClassCounts));
            var folds = original.Draw(run.Seed!.Value).FoldAssignments;
            if (Enumerable.Range(0, 3).Any(fold => Enumerable.Range(0, 12).Where(i => folds[i] == fold).Sum(i => outcomes[i]) != 2))
            {
                Interlocked.Increment(ref unbalanced);
            }

            var choice = Validation.SelectThreshold(plans, x, outcomes, split, search, run, token);
            thresholds.TryAdd(choice.LabelRule.Threshold, true);
            return choice.Scores[choice.BestIndex].PooledScore;
        }

        double Score(double[] outcomes)
        {
            var choice = Validation.SelectThreshold(plans, x, outcomes, Splits.StratifiedGroupKFold(3, child, outcomes),
                search, s_options, Token);
            return choice.Scores[choice.BestIndex].PooledScore;
        }
    }

    [Fact]
    public void TheReadmeExampleGivesTheSameResultAsInFSharp()
    {
        int[] child = [0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 2, 3, 4, 5, 6, 7];
        double[] diagnosis = [1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0];
        var visits = Column(7, 2, 5, 4, 8, 1, 6, 3, 6, 3, 4, 5, 9, 2, 7, 1);
        double[] penalties = [0.1, 1, 10];
        var plans = penalties.Select(penalty => Classifiers.Logistic(penalty)).ToArray();
        var score = ValidationScore.BrierScore;
        var test = Validation.TestPermutedOutcomes(score, diagnosis, OutcomeExchange.BetweenGroups(child),
            (outcomes, run, token) =>
            {
                var split = Splits.StratifiedGroupKFold(4, child, outcomes);
                var choice = Validation.SelectBest(new ValidationScores(score), plans, visits, outcomes, split, run, token);
                return choice.Scores[choice.BestIndex].PooledScore;
            }, permutations: 999, s_options with { MaxDegreeOfParallelism = 4 }, Token);
        Assert.Equal(0.120814550146, test.ObservedScore, Tolerance);
        Assert.Equal((999, 46, 0), (test.Permutations, test.AsFavorable, test.Failures.Count));
        Assert.Equal(0.047, test.PValue);
    }

    [Fact]
    public void ANestedSearchTriesTheSameSettingsInEveryPermutationForAnyWorkers()
    {
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8, 9];
        double[] y = [2, 1, 4, 3, 7, 5, 6, 9, 8];
        var space = SearchSpace.Sample(4, random => random.NextInt32(1, 100));
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
        var settings = new ConcurrentBag<string>();
        var folds = new ConcurrentBag<string>();
        var one = Run(1);
        var several = Run(4);
        Assert.Equal(one.PermutedScores, several.PermutedScores);
        Assert.Equal((one.ObservedScore, one.AsFavorable, one.PValue), (several.ObservedScore, several.AsFavorable, several.PValue));
        Assert.Equal(60, settings.Count);
        Assert.Single(settings.Distinct());
        Assert.Single(folds.Distinct());

        // The report has all that a caller needs to repeat one permutation.
        var shuffled = one.SourceRows(7).Select(row => y[row]).ToArray();
        Assert.NotEqual(y, shuffled);
        Assert.Equal(one.PermutedScores[7], Search(shuffled, new FitOptions { Seed = one.Seed }, Token));

        OutcomePermutationTest Run(int workers) => Validation.TestPermutedOutcomes(scores.Primary, y,
            OutcomeExchange.BetweenRows, Search, permutations: 29, s_options with { MaxDegreeOfParallelism = workers }, Token);

        double Search(double[] outcomes, FitOptions run, CancellationToken token)
        {
            Assert.Equal((42UL, 1), (run.Seed!.Value, run.MaxDegreeOfParallelism));
            var report = Validation.EvaluateSelection(scores, space, p => Regressors.Ridge(p), Column(x), outcomes,
                Splits.KFold(3), _ => Splits.KFold(2), run, token);
            settings.Add(string.Join(' ', report.Settings));
            folds.Add(string.Join(' ', report.Result.Outer.FoldAssignments));
            return report.Result.Outer.PooledScore;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void FailedPermutationsKeepTheirPlaceInTheDenominator(int workers)
    {
        // Each contiguous fold trains on the other one, so both need both labels. Two of the six ways to place the two
        // positive labels put them in one fold. That is 8 of the 24 orders.
        double[] y = [0, 1, 0, 1];
        var options = s_options with { MaxDegreeOfParallelism = workers };
        var test = Validation.TestPermutedOutcomes(ValidationScore.BrierScore, y, OutcomeExchange.BetweenRows,
            (outcomes, run, token) => Validation.CrossValidate(new ValidationScores(ValidationScore.BrierScore),
                Classifiers.PositiveShare(), Column(1, 2, 3, 4), outcomes, Splits.KFold(2, shuffle: false), run, token).PooledScore,
            permutations: 24, options, Token);

        Assert.Equal(24, test.Permutations);
        Assert.Equal(8, test.Failures.Count);
        int[] expected = [.. Enumerable.Range(0, 24).Where(i => test.SourceRows(i) is var rows && y[rows[0]] == y[rows[1]])];
        Assert.Equal(expected, test.Failures.Select(failure => failure.Index));
        Assert.All(test.Failures, failure =>
        {
            Assert.IsType<ArgumentException>(failure.Error);
            Assert.True(double.IsNaN(test.PermutedScores[failure.Index]));
        });

        // Every other order predicts one half, so it ties with the original one.
        Assert.Equal(16, test.AsFavorable);
        Assert.Equal(double.NaN, test.PValue);
        Assert.Equal((16 / 24.0, 1.0), (test.LowerBound, test.UpperBound));
    }

    [Fact]
    public void AnUndefinedScoreIsAFailureInARandomDrawToo()
    {
        var test = Validation.TestPermutedOutcomes(ValidationScore.RSquared, [1, 2, 3, 4, 5], OutcomeExchange.BetweenRows,
            (outcomes, _, _) => outcomes[0] switch { 1 => 0.5, 2 => double.NaN, 3 => throw new ArithmeticException(), _ => 0 },
            permutations: 99, s_options, Token);
        var first = Enumerable.Range(0, 99).Select(i => test.SourceRows(i)[0]).ToArray();
        Assert.False(test.IsExact);
        Assert.Equal(99, test.Permutations);
        Assert.Equal(first.Count(row => row == 0), test.AsFavorable);
        Assert.Equal(Enumerable.Range(0, 99).Where(i => first[i] is 1 or 2), test.Failures.Select(failure => failure.Index));
        Assert.All(test.Failures, failure => Assert.Equal(first[failure.Index] == 1, failure.Error is null));
        Assert.NotEmpty(test.Failures);
        Assert.Equal(double.NaN, test.PValue);
        Assert.Equal((test.AsFavorable + 1) / 100.0, test.LowerBound);
        Assert.Equal((test.AsFavorable + test.Failures.Count + 1) / 100.0, test.UpperBound);
    }

    [Fact]
    public void TheOriginalOutcomesNeedAScore()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Run((_, _, _) => throw new ArithmeticException("Lost.")));
        Assert.IsType<ArithmeticException>(error.InnerException);
        Assert.Contains("Lost.", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<InvalidOperationException>(() => Run((_, _, _) => double.NaN));
        Assert.Contains("RSquared", error.Message, StringComparison.Ordinal);

        static OutcomePermutationTest Run(OutcomeProcedure procedure) => Validation.TestPermutedOutcomes(
            ValidationScore.RSquared, [1, 2, 3], OutcomeExchange.BetweenRows, procedure, 6, s_options, Token);
    }

    [Theory]
    [InlineData(BestScore.Smallest, AlternativeHypothesis.Less)]
    [InlineData(BestScore.Largest, AlternativeHypothesis.Greater)]
    public void TiesAndPValuesMatchThePermutationTestInStatistics(BestScore best, AlternativeHypothesis tail)
    {
        // These decimals have sums that differ only by rounding.
        double[] y = [1000.2, 1000.5, 1000.7, 1000.4, 1000.3, 1000.5];
        double[] x = [0.1, 0.1, 0.1, -0.1, -0.1, -0.1];
        static double Difference(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
        {
            var sum = 0.0;
            for (var i = 0; i < a.Length; i++)
            {
                sum += a[i] * b[i];
            }

            return sum;
        }

        var expected = PermutationTest.Pairings<double>(x, y, Difference, 720, new Philox(1), tail);
        var actual = Validation.TestPermutedOutcomes(SquaredError(best), y, OutcomeExchange.BetweenRows,
            (outcomes, _, _) => Difference(x, outcomes), 720, s_options, Token);
        Assert.True(expected.IsExact && actual.IsExact);
        Assert.Equal(expected.PValue, actual.PValue);

        // Without an allowance, rounding would break ties.
        var strict = actual.PermutedScores.Count(score =>
            best == BestScore.Smallest ? score <= actual.ObservedScore : score >= actual.ObservedScore);
        Assert.NotEqual(strict, actual.AsFavorable);

        // In tenths, the sum of three outcomes counts the ties without rounding.
        int[] tenths = [2, 5, 7, 4, 3, 5];
        var observed = tenths[..3].Sum();
        var asFavorable = Orders(tenths).Count(order =>
            best == BestScore.Smallest ? order[..3].Sum() <= observed : order[..3].Sum() >= observed);
        Assert.Equal(asFavorable, actual.AsFavorable);
    }

    [Theory]
    [InlineData(BestScore.Smallest, 6)]
    [InlineData(BestScore.Largest, 24)]
    public void AnInfiniteScoreHasAnOrder(BestScore best, int asFavorable)
    {
        var test = Validation.TestPermutedOutcomes(SquaredError(best), [1, 2, 3, 4], OutcomeExchange.BetweenRows,
            (outcomes, _, _) => outcomes[0] == 1 ? 0.25 : double.PositiveInfinity, 24, s_options, Token);
        Assert.Equal((asFavorable, asFavorable / 24.0), (test.AsFavorable, test.PValue));

        var worst = Validation.TestPermutedOutcomes(SquaredError(best), [1, 2, 3, 4], OutcomeExchange.BetweenRows,
            (outcomes, _, _) => outcomes[0] == 1 ? double.PositiveInfinity : 0.25, 24, s_options, Token);
        Assert.Equal(30 - asFavorable, worst.AsFavorable);
    }

    [Fact]
    public void OutcomesStayWithinTheirBlock()
    {
        // Children 0 and 2 attend one clinic, and children 1, 3 and 4 the other. That leaves 2! × 3! orders.
        int[] child = [0, 1, 1, 2, 3, 4, 0];
        string[] clinic = ["A", "B", "B", "A", "B", "B", "A"];
        double[] y = [10, 20, 20, 11, 21, 22, 10];
        var exchange = OutcomeExchange.BetweenGroups(child).Within(clinic);
        Assert.Equal((true, true), (exchange.KeepsGroups, exchange.HasBlocks));
        Assert.Equal("Whole groups exchange outcomes within blocks", exchange.ToString());
        var seen = new List<string>();
        var test = Validation.TestPermutedOutcomes(SquaredError(BestScore.Largest), y, exchange, (outcomes, _, _) =>
        {
            Assert.Equal((outcomes[0], outcomes[1]), (outcomes[6], outcomes[2]));
            Assert.Equal([10, 11], new[] { outcomes[0], outcomes[3] }.Order());
            Assert.Equal([20, 21, 22], new[] { outcomes[1], outcomes[4], outcomes[5] }.Order());
            seen.Add(string.Join(' ', outcomes));
            return outcomes[0];
        }, permutations: 12, s_options, Token);
        Assert.Equal((true, 12, 12), (test.IsExact, test.Permutations, seen.Distinct().Count()));
        Assert.Equal(1, test.PValue);

        var sampled = Validation.TestPermutedOutcomes(SquaredError(BestScore.Largest), y, exchange,
            (outcomes, _, _) => outcomes[0], permutations: 11, s_options, Token);
        Assert.False(sampled.IsExact);
        for (var i = 0; i < 11; i++)
        {
            var rows = sampled.SourceRows(i);
            Assert.All(rows, (source, row) => Assert.Equal(clinic[row], clinic[source]));
            Assert.Equal((rows[0], rows[1]), (rows[6], rows[2]));
        }

        var rowsOnly = OutcomeExchange.BetweenRows.Within(clinic);
        Assert.Equal("Rows exchange outcomes within blocks", rowsOnly.ToString());
    }

    [Fact]
    public void UnsupportedDesignsAreRejectedBeforeTheProcedureRuns()
    {
        int[] child = [0, 1, 0, 1];
        var children = OutcomeExchange.BetweenGroups(child);
        var error = Rejects("outcomes", [1, 0, 0, 0], children);
        Assert.StartsWith("Rows 0 and 2 are in the same group but have different outcomes.", error.Message, StringComparison.Ordinal);
        Rejects("outcomes", [1, double.NaN, 0, 0], OutcomeExchange.BetweenRows);
        Rejects("outcomes", [1, double.PositiveInfinity, 0, 0], OutcomeExchange.BetweenRows);
        Rejects("exchange", [1, 0, 1], children);
        Rejects("exchange", [1, 0, 1], OutcomeExchange.BetweenRows.Within(child));
        Rejects("exchange", [], OutcomeExchange.BetweenRows);
        Rejects("exchange", [1], OutcomeExchange.BetweenRows);
        Rejects("exchange", [1, 1], OutcomeExchange.BetweenGroups([5, 5]));
        Rejects("exchange", [1, 0, 1, 0], children.Within(child));

        Assert.Throws<ArgumentException>("blocks", () => children.Within([0, 0, 1, 0]));
        Assert.Throws<ArgumentException>("blocks", () => children.Within([0, 0]));
        Assert.Throws<ArgumentException>("blocks", () => children.Within(["a", null!, "a", "b"]));
        Assert.Throws<ArgumentException>("groups", () => OutcomeExchange.BetweenGroups(Array.Empty<int>()));
        Assert.Throws<InvalidOperationException>(() => children.Within([0, 0, 0, 0]).Within([0, 0, 0, 0]));
        Assert.Throws<ArgumentOutOfRangeException>("permutations", () => Validation.TestPermutedOutcomes(
            ValidationScore.RSquared, [1, 2], OutcomeExchange.BetweenRows, Never, 0, s_options, Token));

        static ArgumentException Rejects(string parameter, double[] outcomes, OutcomeExchange exchange) =>
            Assert.Throws<ArgumentException>(parameter, () => Validation.TestPermutedOutcomes(
                ValidationScore.RSquared, outcomes, exchange, Never, 99, s_options, Token));

        static double Never(double[] outcomes, FitOptions run, CancellationToken token) =>
            throw new InvalidOperationException("The procedure ran.");
    }

    [Fact]
    public void AProcedureCannotChangeTheOutcomesOfAnotherCall()
    {
        double[] y = [1, 2, 3, 4];
        var test = Validation.TestPermutedOutcomes(SquaredError(BestScore.Largest), y, OutcomeExchange.BetweenRows,
            (outcomes, _, _) =>
            {
                var first = outcomes[0];
                Array.Clear(outcomes);
                Array.Clear(y);
                return first;
            }, permutations: 24, s_options, Token);
        Assert.Equal((1, 1), (test.ObservedScore, test.PValue));
        Assert.Equal([6, 6, 6, 6], Enumerable.Range(1, 4).Select(value => test.PermutedScores.Count(score => score == value)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationBeforeEntrySkipsTheCopyAndGrouping(bool pairs)
    {
        var outcomes = new double[65536];
        var exchange = pairs
            ? OutcomeExchange.BetweenRows.Within(Enumerable.Range(0, outcomes.Length).Select(i => i / 2).ToArray())
            : OutcomeExchange.BetweenRows;
        var token = new CancellationToken(canceled: true);
        var calls = 0;
        double Procedure(double[] y, FitOptions run, CancellationToken cancellationToken) => ++calls;

        Assert.Throws<ArgumentOutOfRangeException>("permutations", () => Validation.TestPermutedOutcomes(
            ValidationScore.RSquared, outcomes, exchange, Procedure, 0, s_options, token));
        Assert.Throws<ArgumentOutOfRangeException>(() => Validation.TestPermutedOutcomes(ValidationScore.RSquared,
            outcomes, exchange, Procedure, 8, s_options with { MaxDegreeOfParallelism = 0 }, token));

        var before = AllocationCounter.Start();
        var error = Assert.Throws<OperationCanceledException>(() => Validation.TestPermutedOutcomes(
            ValidationScore.RSquared, outcomes, exchange, Procedure, 8, s_options, token));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(token, error.CancellationToken);
        Assert.Equal(0, calls);
        Assert.True(allocated < outcomes.Length * sizeof(double), $"Allocated {allocated} bytes before stopping.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AProcedureThatCancelsAndThrowsWithoutATokenStillStopsWithTheCallersToken(int stop)
    {
        using var source = new CancellationTokenSource();
        var calls = 0;
        var error = Assert.Throws<OperationCanceledException>(() => Validation.TestPermutedOutcomes(
            ValidationScore.RSquared, [1, 2], OutcomeExchange.BetweenRows, (_, _, _) =>
            {
                if (++calls == stop)
                {
                    source.Cancel();
                    throw new OperationCanceledException();
                }

                return 1;
            }, 2, s_options, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(stop, calls);
    }

    [Fact]
    public void CancellationOfAnUnrelatedTokenStillCountsAsAProcedureFailure()
    {
        var other = new CancellationToken(canceled: true);
        var test = Validation.TestPermutedOutcomes(ValidationScore.RSquared, [1, 2], OutcomeExchange.BetweenRows,
            (values, _, _) => values[0] == 1 ? 1 : throw new OperationCanceledException(other), 2, s_options, Token);

        var failure = Assert.Single(test.Failures);
        Assert.Equal(1, failure.Index);
        Assert.Equal(other, Assert.IsType<OperationCanceledException>(failure.Error).CancellationToken);
        Assert.Equal([1, double.NaN], test.PermutedScores);
        Assert.Equal((0.5, 1.0), (test.LowerBound, test.UpperBound));
    }

    [Fact]
    public void PreparationStopsWithinEachPassOverInterleavedGroupsAndBlocks()
    {
        // Each group has two visits. The first and second halves of the group labels share blocks in pairs.
        var groups = Enumerable.Range(0, 2048).Select(i => i % 1024).ToArray();
        var outcomes = Array.ConvertAll(groups, group => (double)group);
        var exchange = OutcomeExchange.BetweenGroups(groups).Within(Array.ConvertAll(groups, group => group % 512));
        foreach (var step in new[] { OutcomeStep.CheckOutcome, OutcomeStep.FindFirstRow, OutcomeStep.CheckGroup,
            OutcomeStep.CountUnits, OutcomeStep.StartBlock, OutcomeStep.PlaceUnit })
        {
            StopAt(step, outcomes, exchange, calls: 0);
        }

        StopAt(OutcomeStep.ExpandRow, outcomes, exchange, calls: 1);
    }

    [Fact]
    public void ShufflingStopsWithinOneBlockAndAcrossSmallBlocks()
    {
        var outcomes = Enumerable.Range(0, 1536).Select(i => (double)i).ToArray();
        StopAt(OutcomeStep.PlaceUnit, outcomes, OutcomeExchange.BetweenRows, calls: 0);
        StopAt(OutcomeStep.Swap, outcomes, OutcomeExchange.BetweenRows, calls: 1);

        // Two swaps per block. The next swap check comes before the next block check.
        var triples = OutcomeExchange.BetweenRows.Within(Enumerable.Range(0, outcomes.Length).Select(i => i % 512).ToArray());
        StopAt(OutcomeStep.Swap, outcomes, triples, calls: 1);

        // Only the first block has a swap. Stop as the first singleton starts.
        var singletons = OutcomeExchange.BetweenRows.Within(Enumerable.Range(0, outcomes.Length)
            .Select(i => i % (outcomes.Length - 1)).ToArray());
        StopAt(OutcomeStep.ShuffleBlock, outcomes, singletons, calls: 1, request: 2);
    }

    [Fact]
    public void CancellationOnTheLastRowPreventsTheNextSearch()
    {
        // Only two groups can move, so the orders are exact even with many rows to expand.
        var groups = Enumerable.Range(0, 513).Select(i => i % 2).ToArray();
        StopAt(OutcomeStep.ExpandRow, Array.ConvertAll(groups, group => (double)group),
            OutcomeExchange.BetweenGroups(groups), calls: 1, request: 513, visits: 513);
    }

    private static void StopAt(OutcomeStep step, double[] outcomes, OutcomeExchange exchange, int calls,
        int request = 1, int visits = 256)
    {
        using var source = new CancellationTokenSource();
        var started = new List<double[]>();
        var seen = 0;
        var error = Assert.Throws<OperationCanceledException>(() => Validation.TestPermutedOutcomesCore(
            ValidationScore.RSquared, outcomes, exchange, (values, _, _) =>
            {
                started.Add(values);
                return 0;
            }, 2, s_options, current =>
            {
                if (current == step && ++seen == request)
                {
                    source.Cancel();
                }
            }, source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal((step, visits, calls), (step, seen, started.Count));
        if (calls == 1)
        {
            Assert.Equal(outcomes, Assert.Single(started));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void CancellationStopsTheTest(int workers)
    {
        using var source = new CancellationTokenSource();
        var calls = 0;
        var active = 0;
        var seen = new ConcurrentBag<CancellationToken>();
        var error = Assert.ThrowsAny<OperationCanceledException>(() => Validation.TestPermutedOutcomes(ValidationScore.RSquared,
            [1, 2, 3, 4, 5, 6, 7], OutcomeExchange.BetweenRows, (_, _, token) =>
            {
                Interlocked.Increment(ref active);
                try
                {
                    seen.Add(token);
                    var call = Interlocked.Increment(ref calls);
                    if (call == 5)
                    {
                        source.Cancel();
                    }
                    else if (call > 5)
                    {
                        // The fifth call can pause before it cancels. Without this wait, the other workers would go on.
                        token.WaitHandle.WaitOne();
                    }

                    token.ThrowIfCancellationRequested();
                    return 0;
                }
                finally
                {
                    Interlocked.Decrement(ref active);
                }
            }, permutations: 1000, s_options with { MaxDegreeOfParallelism = workers }, source.Token));
        Assert.Equal(0, active);
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.All(seen, token => Assert.Equal(source.Token, token));
        Assert.InRange(calls, 5, 5 + workers);
    }

    [Fact]
    public void AGeneratedSeedReplaysTheTest()
    {
        var first = Run(null);
        var again = Run(new FitOptions { Seed = first.Seed });
        Assert.Equal(first.PermutedScores, again.PermutedScores);
        Assert.NotEqual(first.Seed, Run(null).Seed);

        static OutcomePermutationTest Run(FitOptions? options) => Validation.TestPermutedOutcomes(
            SquaredError(BestScore.Largest), [1, 2, 3, 4, 5, 6, 7, 8], OutcomeExchange.BetweenRows,
            (outcomes, run, _) => outcomes[0] + 10 * outcomes[1] + run.Seed!.Value % 7, 50, options, Token);
    }

    // Every order of the values, built without the code under test. Equal values at different places count separately.
    private static IEnumerable<T[]> Orders<T>(T[] values)
    {
        if (values.Length == 0)
        {
            yield return [];
            yield break;
        }

        for (var i = 0; i < values.Length; i++)
        {
            foreach (var rest in Orders<T>([.. values[..i], .. values[(i + 1)..]]))
            {
                yield return [values[i], .. rest];
            }
        }
    }
}
