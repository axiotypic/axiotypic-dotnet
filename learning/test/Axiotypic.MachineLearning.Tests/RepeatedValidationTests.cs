// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class RepeatedValidationTests
{
    private static readonly FitOptions s_options = new() { Seed = 42, MaxDegreeOfParallelism = 3 };
    private static readonly double[] s_values = [1, 4, 2, 1, 3, 5, 2, 3, 6, 1, 3, 7];
    private static Tensor<double> Dense => Tensor.Create(s_values, [12, 1]);
    private static SparseMatrix<double> Sparse => SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(s_values, [12, 1]));
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachRepetitionMatchesAnOrdinarySeededRunBitForBit(bool holdout)
    {
        var rule = holdout ? Splits.Holdout(0.25) : Splits.KFold(3);
        var repeats = holdout ? 4 : 2;
        var sequence = Splits.Repeat(rule, repeats);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3));
        var options = s_options with { MaxDegreeOfParallelism = 1 };
        var parallel = Validation.CrossValidateRepeated(plan, Dense, s_values, sequence,
            options: s_options, cancellationToken: Token);
        var serial = Validation.CrossValidateRepeated(plan, Dense, s_values, sequence,
            options: options, cancellationToken: Token);
        Assert.Equal(42UL, parallel.Seed);
        Assert.Equal(serial.Predictions, parallel.Predictions);
        Assert.Equal(serial.TestCounts, parallel.TestCounts);
        Assert.Equal(repeats, parallel.Repetitions.Count);
        var totals = new int[s_values.Length];
        for (var r = 0; r < repeats; r++)
        {
            var seed = r == 0 ? 42UL : PhiloxStreams.Create(42, RandomStreamOperation.LearningSplit, 2, r).NextUInt64();
            var expected = Validation.CrossValidate(plan, Dense, s_values, rule, options with { Seed = seed }, Token);
            var run = parallel.Repetitions[r];
            Assert.Equal(seed, run.Seed);
            Assert.Equal(rule.Folds, run.Splits.Count);
            AssertBits(expected.PooledScore, run.PooledScore);
            AssertBits(expected.MeanFoldScore, run.MeanFoldScore);
            AssertBits(serial.Repetitions[r].PooledScore, run.PooledScore);
            Assert.Empty(run.FoldModels);
            Assert.Empty(run.Timings);
            for (var i = 0; i < rule.Folds; i++)
            {
                var rows = Enumerable.Range(0, s_values.Length).ToArray();
                Assert.Equal(rows.Where(row => expected.FoldAssignments[row] != i), run.Splits[i].TrainingRows);
                Assert.Equal(rows.Where(row => expected.FoldAssignments[row] == i), run.Splits[i].TestRows);
                AssertBits(expected.FoldScores[i], run.Metrics[0].FoldScores[i].Value);
                var predictions = parallel.Predictions.Where(p => p.Repetition == r && p.Split == i).ToArray();
                Assert.Equal(run.Splits[i].TestRows, predictions.Select(p => p.Row));
                foreach (var prediction in predictions)
                {
                    totals[prediction.Row]++;
                    AssertBits(expected.Predictions[prediction.Row], prediction.Value);
                }
            }
        }

        Assert.Equal(totals, parallel.TestCounts);
        Assert.Equal(parallel.Repetitions.Average(run => run.PooledScore), parallel.MeanPooledScore, 12);
        Assert.Equal(parallel.Repetitions.Average(run => run.MeanFoldScore), parallel.MeanFoldScore, 12);
        if (holdout)
        {
            Assert.Contains(0, totals);
            Assert.Contains(1, totals);
            Assert.Contains(totals, n => n > 1);
        }
        else
        {
            Assert.Equal(6, parallel.Repetitions.Sum(run => run.Splits.Count));
            Assert.All(totals, n => Assert.Equal(2, n));
            Assert.Equal(24, parallel.Predictions.Count);
            Assert.NotEqual(parallel.Repetitions[0].Splits[0].TestRows, parallel.Repetitions[1].Splits[0].TestRows);
        }
    }

    [Fact]
    public void NeitherAnOmittedRowNorAChangeToTheInputListsAffectsTheFit()
    {
        int[] training = [0, 1];
        int[] test = [3];
        RowSplit[] splits = [new(5, training, test)];
        var sequence = Splits.FromRows(splits);
        training[0] = 4;
        test[0] = 2;
        splits[0] = new RowSplit(5, [3], [0]);
        var request = new ValidationScores(ValidationScore.RootMeanSquaredError, ValidationScore.MeanAbsoluteError)
        {
            IncludeTrainingScores = true,
            IncludeTimings = true,
            KeepModels = true,
        }.WithWeights([1, 3, 900, 2, 900]);
        foreach (var changed in new[] { 0, 2, 4 })
        {
            double[] y = [0, 4, 1000, 8, -2000];
            if (changed != 0)
            {
                y[changed] = 1e20;
            }

            var result = Validation.CrossValidateRepeated(Regressors.Mean(), Tensor.Create(y, [5, 1]), y,
                sequence, request, s_options, Token);
            Assert.Equal([0, 0, 0, 1, 0], result.TestCounts);
            Assert.Equal(new TestPrediction(0, 0, 3, 3), Assert.Single(result.Predictions));
            var run = Assert.Single(result.Repetitions);
            var split = Assert.Single(run.Splits);
            Assert.Equal([0, 1], split.TrainingRows);
            Assert.Equal([3], split.TestRows);
            Assert.Equal(3, Assert.Single(run.FoldModels).Mean);
            Assert.Single(run.Timings);
            Assert.Equal(5, result.MeanPooledScore);
            Assert.Equal(1.5, Assert.Single(run.Metrics[1].TrainingScores).Value);
            Assert.Equal(2, Assert.Single(run.Metrics[0].TrainingScores).SampleCount);
            Assert.Equal(1, Assert.Single(run.Metrics[0].FoldScores).SampleCount);
        }
    }

    [Fact]
    public void EachPredictionSurvivesAndPooledScoresCountASourceRowOnce()
    {
        var sequence = Splits.FromRows([new RowSplit(5, [1, 0], [3, 2]), new RowSplit(5, [4], [3])]);
        var result = Validation.CrossValidateRepeated(Regressors.Mean(), Tensor.Create(new double[5], [5, 1]),
            [0, 4, 10, 8, 12], sequence, options: s_options, cancellationToken: Token);
        Assert.Equal([new TestPrediction(0, 0, 3, 2), new TestPrediction(0, 0, 2, 2), new TestPrediction(0, 1, 3, 12)],
            result.Predictions);
        Assert.Equal([0, 0, 1, 2, 0], result.TestCounts);
        // Row 2 has error 8. Row 3 has error 1 after averaging its predictions of 2 and 12.
        Assert.Equal(Math.Sqrt(32.5), result.MeanPooledScore, 12);
        Assert.Equal((Math.Sqrt(50) + 4) / 2, result.MeanFoldScore, 12);
        Assert.Equal(2, result.Repetitions[0].Metrics[0].PooledScore.SampleCount);
    }

    [Fact]
    public void GroupedClassifierFitsAndScoresUseTheSameSourceWeightsAsOrdinaryValidation()
    {
        int[] people = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
        double[] y = [7, 7, 7, 7, 7, 7, 0, 0, 0, 0, 0, 0];
        var plan = Classifiers.PositiveShare(new LabelRule(7, 0));
        var rule = Splits.StratifiedGroupKFold(3, people, y);
        var sequence = Splits.Repeat(rule, 2);
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.AreaUnderRocCurve)
        {
            IncludeTrainingScores = true,
        }.WithWeights(s_values);
        var dense = Validation.CrossValidateRepeated(plan, Dense, y, sequence, scores, s_options, Token);
        var sparse = Validation.CrossValidateRepeated(plan, Sparse, y, sequence, scores, s_options, Token);
        Assert.Equal(dense.Predictions, sparse.Predictions);
        foreach (var run in dense.Repetitions)
        {
            var expected = Validation.CrossValidate(scores, plan, Dense, y, rule, s_options with { Seed = run.Seed }, Token);
            foreach (var split in run.Splits)
            {
                Assert.Empty(split.TrainingRows.Select(row => people[row]).Intersect(split.TestRows.Select(row => people[row])));
            }

            for (var i = 0; i < scores.All.Count; i++)
            {
                var reference = expected.Metrics[i];
                AssertBits(reference.PooledScore.Value, run.Metrics[i].PooledScore.Value);
                for (var j = 0; j < rule.Folds; j++)
                {
                    AssertBits(reference.FoldScores[j].Value, run.Metrics[i].FoldScores[j].Value);
                    AssertBits(reference.TrainingScores[j].Value, run.Metrics[i].TrainingScores[j].Value);
                }
            }
        }
    }

    [Fact]
    public void RepeatingAFixedSplitBindsSourceIndicesAndCountsOnlyCompletedFits()
    {
        var rows = new RowSplit(12, [9, 0, 4], [3, 8]);
        var sequence = Splits.FromRows([rows], repetitions: 3);
        var monitor = new ValidationProgress();
        var request = new ValidationScores(ValidationScore.MeanAbsoluteError) { Progress = monitor };
        var plan = new CheckRows();
        var report = Validation.CrossValidateRepeated(plan, Dense, s_values, sequence, request, s_options, Token);
        Assert.Equal(3, report.Repetitions.Count);
        Assert.Equal(3, monitor.Read().FoldCount);
        Assert.Equal(3, monitor.Read().CompletedFolds);
        Assert.Equal(report.Repetitions.Select(r => r.Seed).Order(), plan.Seeds.Order());
        Assert.Equal(3, plan.Seeds.Distinct().Count());
        Assert.Equal(3, report.TestCounts[8]);
    }

    [Fact]
    public void OnlyTrainingRowsCanSupplyAClassOrWeight()
    {
        double[] y = [0, 0, 1, 1, 1];
        var x = Tensor.Create(y, [5, 1]);
        var splits = Splits.FromRows([new RowSplit(5, [0, 1], [3])]);
        var error = Assert.Throws<ArgumentException>("split", () =>
            Validation.CrossValidateRepeated(Classifiers.PositiveShare(), x, y, splits, cancellationToken: Token));
        Assert.Contains("split 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("class 1", error.Message, StringComparison.Ordinal);
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
        Assert.Throws<ArgumentException>("weights", () => Validation.CrossValidateRepeated(Regressors.Mean(), x, y,
            splits, scores.WithWeights([0, 0, 1, 0, 1]), s_options, Token));
        var result = Validation.CrossValidateRepeated(Regressors.Mean(), x, y, splits,
            scores.WithWeights([1, 1, 1, 0, 1]), s_options, Token);
        Assert.True(double.IsNaN(result.MeanPooledScore));
        Assert.True(double.IsNaN(result.MeanFoldScore));
        Assert.NotNull(result.Repetitions[0].Metrics[0].PooledScore.UndefinedReason);
    }

    [Fact]
    public void SparseAndTextFitsMatchTheSameExplicitTrainingSubset()
    {
        string[] documents = ["red blue", "blue", "red", "green", "green red", "red", "red", "blue", "green",
            "red", "blue", "red"];
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge(1));
        var split = Splits.FromRows([new RowSplit(12, [2, 0, 1], [3, 4])]);
        var result = Validation.CrossValidateRepeated(plan, documents, s_values, split,
            options: s_options, cancellationToken: Token);
        var expected = plan.Fit(["red", "red blue", "blue"], [2, 1, 4], s_options, Token);
        Assert.Equal(expected.Predict(["green", "green red"]), result.Predictions.Select(p => p.Value));

        var ordinary = Validation.CrossValidate(Regressors.SparseRidge(1), Sparse, s_values, Splits.KFold(3),
            options: s_options, cancellationToken: Token);
        var repeated = Validation.CrossValidateRepeated(Regressors.SparseRidge(1), Sparse, s_values,
            Splits.Repeat(Splits.KFold(3), 1), options: s_options, cancellationToken: Token);
        AssertBits(ordinary.PooledScore, repeated.MeanPooledScore);
    }

    [Fact]
    public void AGeneratedSeedReplaysEveryDrawAndCancellationStopsBeforeFitting()
    {
        var rule = Splits.Repeat(Splits.Holdout(0.5), 3);
        var first = Validation.CrossValidateRepeated(Regressors.Mean(), Dense, s_values, rule, cancellationToken: Token);
        var second = Validation.CrossValidateRepeated(Regressors.Mean(), Dense, s_values, rule,
            options: s_options with { Seed = first.Seed }, cancellationToken: Token);
        Assert.Equal(first.Predictions, second.Predictions);
        Assert.Throws<OperationCanceledException>(() => Validation.CrossValidateRepeated(Regressors.Mean(), Dense,
            s_values, rule, cancellationToken: new CancellationToken(canceled: true)));
    }

    [Fact]
    public void InvalidSidesAreRejectedBeforeFitting()
    {
        Assert.Throws<ArgumentOutOfRangeException>("rowCount", () => new RowSplit(1, [0], [0]));
        foreach (int[] bad in new int[][] { [], [-1], [4], [1, 1] })
        {
            Assert.Throws<ArgumentException>("trainingRows", () => new RowSplit(4, bad, [0]));
            Assert.Throws<ArgumentException>("testRows", () => new RowSplit(4, [0], bad));
        }

        Assert.Throws<ArgumentException>("testRows", () => new RowSplit(4, [0, 1], [1, 3]));
        Assert.Throws<ArgumentException>("splits", () => Splits.FromRows([]));
        Assert.Throws<ArgumentException>("splits", () => Splits.FromRows([null!]));
        Assert.Throws<ArgumentException>("splits", () => Splits.FromRows([new(4, [0], [1]), new(3, [0], [1])]));
        var fixedRows = Splits.FromRows([new RowSplit(4, [3], [1])]);
        Assert.Throws<ArgumentException>("rowCount", () => fixedRows.Draw(5, 42));
        Assert.Throws<ArgumentOutOfRangeException>("repetition", () => fixedRows.Draw(4, 42, 1));
        Assert.Throws<ArgumentOutOfRangeException>("repetitions", () => Splits.Repeat(Splits.KFold(2), 0));
        Assert.Throws<ArgumentOutOfRangeException>("repetitions", () => Splits.Repeat(Splits.KFold(2), int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>("rowCount", () => Splits.Repeat(Splits.KFold(2), 1).Draw(int.MaxValue, 42));
        Assert.Throws<ArgumentException>("split", () => Validation.CrossValidateRepeated(Regressors.Mean(), Dense,
            s_values, fixedRows, cancellationToken: Token));
    }

    [Fact]
    public void FixedTestCountsThatExceedTheResultLimitFailBeforeTheFirstFit()
    {
        int[] groups = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
        int[] classes = [0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1];
        ValidationSplit[] rules = [Splits.KFold(2), Splits.Holdout(0.5), Splits.StratifiedHoldout(0.5, classes),
            Splits.StratifiedGroupKFold(2, groups, classes)];
        foreach (var rule in rules)
        {
            // The splits fit in a list, but the predictions do not.
            var sequence = Splits.Repeat(rule, Array.MaxLength / 2);
            Assert.Throws<ArgumentException>("split", () => Validation.CrossValidateRepeated(new UnexpectedFit(), Dense,
                s_values, sequence, options: s_options, cancellationToken: Token));
        }
    }

    [Fact]
    public void GroupHoldoutCountsTheRowsOfEachDraw()
    {
        int[] groups = [0, 0, 0, 0, 0, 1, 1, 1, 2, 2, 3, 3];
        var sequence = Splits.Repeat(Splits.GroupHoldout(0.5, groups), 12);
        var result = Validation.CrossValidateRepeated(Regressors.Mean(), Dense, s_values, sequence,
            options: s_options, cancellationToken: Token);
        var sizes = result.Repetitions.Select(run => Assert.Single(run.Splits).TestRows.Count).ToArray();
        Assert.True(sizes.Min() < sizes.Max());
        Assert.Equal(sizes, result.Predictions.GroupBy(p => p.Repetition).Select(group => group.Count()));
    }

    private sealed class UnexpectedFit : IRegressor<MeanRegressionModel>
    {
        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("Unexpected fit.");
    }

    private static void AssertBits(double expected, double actual) =>
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));

    private sealed class CheckRows : IRegressor<MeanRegressionModel>, IRowSubsetRegressor<MeanRegressionModel>
    {
        internal ConcurrentBag<ulong> Seeds { get; } = [];

        public IRegressor<MeanRegressionModel> ForRows(int sourceCount, int[] rows)
        {
            Assert.Equal(12, sourceCount);
            Assert.Equal([9, 0, 4], rows);
            return new Bound(Seeds);
        }

        public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("Bind the rows first.");

        private sealed class Bound(ConcurrentBag<ulong> seeds) : IRegressor<MeanRegressionModel>
        {
            public MeanRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
                CancellationToken cancellationToken = default)
            {
                Assert.Equal(1, options!.MaxDegreeOfParallelism);
                Assert.Equal([1.0, 1.0, 3.0], targets);
                seeds.Add(options.Seed!.Value);
                return Regressors.Mean().Fit(features, targets, options, cancellationToken);
            }
        }
    }
}
