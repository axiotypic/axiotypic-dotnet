// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class WeightedValidationTests
{
    private static readonly FitOptions s_options = new() { Seed = 7 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(WeightUse.FitAndScore)]
    [InlineData(WeightUse.FitOnly)]
    [InlineData(WeightUse.ScoreOnly)]
    public void EachFoldUsesTheWeightsOfItsOwnRows(WeightUse use)
    {
        var (features, targets, weights) = Example(20);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(0.5));
        var split = Splits.KFold(4);
        var result = Validation.CrossValidateWeighted(plan, Matrix(features), targets, weights, split, weightUse: use,
            options: s_options, cancellationToken: Token);
        double[] ones = [.. weights.Select(_ => 1.0)];
        var fitWeights = use == WeightUse.ScoreOnly ? ones : weights;
        var scoreWeights = use == WeightUse.FitOnly ? ones : weights;
        var predictions = new double[20];
        for (var fold = 0; fold < 4; fold++)
        {
            int[] train = [.. Enumerable.Range(0, 20).Where(row => result.FoldAssignments[row] != fold)];
            int[] test = [.. Enumerable.Range(0, 20).Where(row => result.FoldAssignments[row] == fold)];
            var model = plan.FitWeighted(Matrix(Take(features, train)), Take(targets, train), Take(fitWeights, train),
                cancellationToken: Token);
            var held = model.Predict(Matrix(Take(features, test)));
            Assert.Equal(Metrics.RootMeanSquaredError(Take(targets, test), held, Take(scoreWeights, test)), result.FoldScores[fold]);
            for (var i = 0; i < test.Length; i++)
            {
                predictions[test[i]] = held[i];
            }
        }

        Assert.Equal(predictions, result.Predictions);
        Assert.Equal(Metrics.RootMeanSquaredError(targets, predictions, scoreWeights), result.PooledScore);
        Assert.Equal(result.FoldScores.Average(), result.MeanFoldScore, 1e-14);
    }

    [Fact]
    public void TheFoldsAreThoseOfCrossValidateAndWeightsOfOneChangeNothing()
    {
        var (features, targets, weights) = Example(20);
        double[] ones = [.. weights.Select(_ => 1.0)];
        foreach (var split in new ValidationSplit[] { Splits.KFold(3), Splits.Holdout(0.25) })
        {
            var expected = Validation.CrossValidate(Regressors.Ridge(1), Matrix(features), targets, split,
                Metrics.MeanAbsoluteError, s_options, Token);
            foreach (var use in Enum.GetValues<WeightUse>())
            {
                var actual = Validation.CrossValidateWeighted(Regressors.Ridge(1), Matrix(features), targets, ones, split,
                    Metrics.MeanAbsoluteError, use, s_options, Token);
                Assert.Equal(expected.Seed, actual.Seed);
                Assert.Equal(expected.FoldAssignments, actual.FoldAssignments);
                Assert.Equal(expected.Predictions, actual.Predictions);
                Assert.Equal(expected.FoldScores, actual.FoldScores);
                Assert.Equal(expected.PooledScore, actual.PooledScore);
                Assert.Equal(expected.FoldAssignments, Validation.CrossValidateWeighted(Regressors.Ridge(1), Matrix(features),
                    targets, weights, split, weightUse: use, options: s_options, cancellationToken: Token).FoldAssignments);
            }
        }
    }

    [Fact]
    public void AHoldoutScoresOnlyItsOwnRows()
    {
        var (features, targets, weights) = Example(20);
        var result = Validation.CrossValidateWeighted(Regressors.Mean(), Matrix(features), targets, weights,
            Splits.Holdout(0.25), options: s_options, cancellationToken: Token);
        int[] test = [.. Enumerable.Range(0, 20).Where(row => result.FoldAssignments[row] == 0)];
        Assert.Equal(5, test.Length);
        Assert.Equal(Assert.Single(result.FoldScores), result.PooledScore);
        Assert.Equal(Metrics.RootMeanSquaredError(Take(targets, test), Take([.. result.Predictions], test), Take(weights, test)),
            result.PooledScore);
    }

    [Fact]
    public void ManyWorkersGiveTheSameBits()
    {
        var (features, targets, weights) = Example(60);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.OrdinaryLeastSquares());
        var serial = Validation.CrossValidateWeighted(plan, Matrix(features), targets, weights, Splits.KFold(6),
            options: s_options, cancellationToken: Token);
        var parallel = Validation.CrossValidateWeighted(plan, Matrix(features), targets, weights, Splits.KFold(6),
            options: s_options with { MaxDegreeOfParallelism = 4 }, cancellationToken: Token);
        Assert.Equal(serial.Predictions, parallel.Predictions);
        Assert.Equal(serial.FoldScores, parallel.FoldScores);
        Assert.Equal(serial.PooledScore, parallel.PooledScore);
    }

    [Fact]
    public void APlanWithoutSupportCanOnlyBeScored()
    {
        var (features, targets, weights) = Example(12);
        var plan = new Unweighted();
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(plan);
        foreach (var use in (WeightUse[])[WeightUse.FitAndScore, WeightUse.FitOnly])
        {
            foreach (var error in (Exception[])
            [
                Assert.Throws<NotSupportedException>(() => Validation.CrossValidateWeighted(plan, Matrix(features), targets,
                    weights, Splits.KFold(3), weightUse: use, cancellationToken: Token)),
                Assert.Throws<NotSupportedException>(() => Validation.CrossValidateWeighted(pipeline, Matrix(features), targets,
                    weights, Splits.KFold(3), weightUse: use, cancellationToken: Token)),
            ])
            {
                Assert.Equal("The regressor 'Unweighted' does not support row weights.", error.Message);
            }
        }

        Assert.Equal(0, plan.Fits);
        var result = Validation.CrossValidateWeighted(plan, Matrix(features), targets, weights, Splits.KFold(3),
            weightUse: WeightUse.ScoreOnly, options: s_options, cancellationToken: Token);
        Assert.Equal(3, plan.Fits);
        Assert.Equal(Metrics.RootMeanSquaredError(targets, new double[12], weights), result.PooledScore);
    }

    [Fact]
    public void AFoldWithoutWeightHasNoScore()
    {
        var split = Splits.FromAssignments([0, 0, 1, 1, 2, 2]);
        double[] targets = [1, 2, 3, 4, 5, 6];
        double[] weights = [1, 1, 0, 0, 1, 3];
        var features = Matrix([1, 2, 3, 4, 5, 6]);
        var calls = 0;
        var result = Validation.CrossValidateWeighted(Regressors.Mean(), features, targets, weights, split,
            (actual, predicted, scored) =>
            {
                calls++;
                return Metrics.MeanAbsoluteError(actual, predicted, scored);
            }, cancellationToken: Token);

        // The training means are 23 / 4, 26 / 6 and 3 / 2. The metric never sees weights that are all 0.
        Assert.Equal([4.25, double.NaN, 4.25], result.FoldScores);
        Assert.Equal(double.NaN, result.MeanFoldScore);
        Assert.Equal(25.5 / 6, result.PooledScore, 1e-14);
        Assert.Equal(26.0 / 6, result.Predictions[2], 1e-14);
        Assert.Equal(3, calls);

        // With weights only in the fits, every held-out row counts once.
        var unscored = Validation.CrossValidateWeighted(Regressors.Mean(), features, targets, weights, split,
            Metrics.MeanAbsoluteError, WeightUse.FitOnly, cancellationToken: Token);
        Assert.Equal(26.0 / 6 - 3.5, unscored.FoldScores[1], 1e-14);

        // If the only held-out rows have no weight, there is no score at all.
        var holdout = Validation.CrossValidateWeighted(Regressors.Mean(), features, targets, weights,
            Splits.FromAssignments([-1, -1, 0, 0, -1, -1]), cancellationToken: Token);
        Assert.Equal(double.NaN, holdout.PooledScore);
    }

    [Fact]
    public void AFoldThatCannotBeFittedIsNamed()
    {
        // Only the rows that fold 1 holds out have a weight.
        double[] weights = [0, 0, 2, 1, 0, 0];
        var features = Matrix([1, 2, 3, 4, 5, 6]);
        double[] targets = [1, 2, 3, 4, 5, 6];
        var split = Splits.FromAssignments([0, 0, 1, 1, 2, 2]);
        foreach (var workers in (int[])[1, 3])
        {
            var error = Assert.Throws<ArgumentException>("weights", () => Validation.CrossValidateWeighted(Regressors.Mean(),
                features, targets, weights, split, options: new() { MaxDegreeOfParallelism = workers },
                cancellationToken: Token));
            Assert.StartsWith("Every training row of fold 1 has weight 0.", error.Message, StringComparison.Ordinal);
        }

        // Without weights in the fits, the same data give a score for the one fold with weights.
        var result = Validation.CrossValidateWeighted(Regressors.Mean(), features, targets, weights, split,
            weightUse: WeightUse.ScoreOnly, cancellationToken: Token);
        Assert.Equal(Math.Sqrt(0.5 * 0.5), result.PooledScore, 1e-15);
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        var features = Matrix([1, 2, 3, 4]);
        double[] targets = [1, 2, 3, 4];
        var split = Splits.KFold(2);
        var plan = Regressors.Mean();
        CheckError([1, 2, -1, 1], "The weight at row 2 must be finite and not negative.");
        CheckError([1, 2, 1, double.NaN], "The weight at row 3 must be finite and not negative.");
        CheckError([0, 0, 0, 0], "At least one weight must be above 0.");
        CheckError([1, 2, 3], "Supply one weight for each row.");
        Assert.Throws<ArgumentNullException>("weights",
            () => Validation.CrossValidateWeighted(plan, features, targets, null!, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("plan",
            () => Validation.CrossValidateWeighted<MeanRegressionModel>(null!, features, targets, targets, split,
                cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("weightUse",
            () => Validation.CrossValidateWeighted(plan, features, targets, targets, split, weightUse: (WeightUse)3,
                cancellationToken: Token));
        _ = Assert.Throws<ArgumentException>("targets",
            () => Validation.CrossValidateWeighted(plan, features, [1, 2, double.NaN, 4], [1, 1, 0, 1], split,
                cancellationToken: Token));
        using var source = new CancellationTokenSource();
        source.Cancel();
        _ = Assert.Throws<OperationCanceledException>(
            () => Validation.CrossValidateWeighted(plan, features, targets, targets, split, cancellationToken: source.Token));

        void CheckError(double[] weights, string message)
        {
            foreach (var use in Enum.GetValues<WeightUse>())
            {
                var error = Assert.Throws<ArgumentException>(nameof(weights),
                    () => Validation.CrossValidateWeighted(plan, features, targets, weights, split, weightUse: use,
                        cancellationToken: Token));
                Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
            }
        }
    }

    private static (double[] Features, double[] Targets, double[] Weights) Example(int rows)
    {
        var random = new Philox(446);
        double[] features = [.. Enumerable.Range(0, rows).Select(_ => 10 * random.NextDouble())];
        double[] targets = [.. features.Select(value => 2 * value + random.NextDouble())];
        double[] weights = [.. features.Select((_, row) => row % 5 == 0 ? 0 : 3 * random.NextDouble())];
        return (features, targets, weights);
    }

    private static double[] Take(double[] values, int[] rows) => [.. rows.Select(row => values[row])];

    private static Tensor<double> Matrix(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private sealed class Unweighted : Regressor<MeanRegressionModel>
    {
        public int Fits { get; private set; }

        protected override MeanRegressionModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            Fits++;
            return new((int)features.Lengths[1], 0);
        }
    }
}
