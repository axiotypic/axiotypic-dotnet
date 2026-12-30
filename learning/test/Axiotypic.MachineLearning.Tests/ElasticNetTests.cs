// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class ElasticNetTests
{
    private static readonly JsonElement s_problems = ReferenceFile.Load("elastic_net.json").GetProperty("problems");

    // Each fit in the file.
    public static TheoryData<string, double> Fits
    {
        get
        {
            var fits = new TheoryData<string, double>();
            foreach (var problem in s_problems.EnumerateArray())
            {
                foreach (var fit in problem.GetProperty("fits").EnumerateArray())
                {
                    fits.Add(problem.GetProperty("name").GetString()!, fit.GetProperty("ratio").GetDouble());
                }
            }

            return fits;
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The centered features are −2, 0 and 2, and the centered targets −4, −1 and 5. So Σxy = 18 and Σx² = 8. The lasso moves
    // Σxy towards zero by the penalty, and stops at zero. The other penalty adds to Σx².
    [Theory]
    [InlineData(2, 1, 2)] // (18 − 2) / 8
    [InlineData(17, 1, 0.125)] // (18 − 17) / 8
    [InlineData(18, 1, 0)]
    [InlineData(40, 1, 0)]
    [InlineData(4, 0.5, 1.6)] // (18 − 2) / (8 + 2)
    [InlineData(10, 0, 1)] // 18 / (8 + 10)
    public void OneColumnMatchesAFitByHand(double penalty, double ratio, double slope)
    {
        foreach (var sign in (int[])[1, -1])
        {
            double[] targets = [6 * sign, 9 * sign, 15 * sign];
            var model = Regressors.ElasticNet(penalty, ratio).Fit(Column([1, 3, 5]), targets, cancellationToken: Token);
            Assert.Equal(sign * slope, model.Slopes[0], 1e-14);
            Assert.Equal(sign * (10 - 3 * slope), model.Intercept, 1e-14);
            Assert.Equal(slope == 0, model.Slopes[0] == 0);
            Assert.Equal(sign * (10 + 4 * slope), Assert.Single(model.Predict(Column([7]))), 1e-13);
            Assert.Equal((1, penalty, ratio), (model.FeatureCount, model.Penalty, model.L1Ratio));
            Assert.InRange(model.ErrorBound, 0, 1e-7);
        }
    }

    // The bound must hold for a loose tolerance, where the error is far larger than rounding, and for a strict one.
    [Theory]
    [MemberData(nameof(Fits))]
    public void TheErrorIsWithinTheReportedBound(string name, double ratio)
    {
        var (features, targets, penalty, fit) = Read(name, ratio);
        var slopes = ReferenceFile.Doubles(fit.GetProperty("slopes"));
        var exact = Predict(features, fit.GetProperty("intercept").GetDouble(), slopes);
        var loss = fit.GetProperty("loss").GetDouble();
        var spread = TensorPrimitives.StdDev<double>(targets);

        // A fit with no slopes would predict the mean everywhere. It must be far outside the bounds below.
        var mean = targets.Average();
        Assert.True(RootMeanSquare(exact, [.. targets.Select(_ => mean)]) > 0.1 * spread);

        foreach (var tolerance in (double[])[1e-1, 1e-3, 1e-6])
        {
            var model = Regressors.ElasticNet(penalty, ratio, tolerance).Fit(features, targets, cancellationToken: Token);
            Assert.InRange(model.ErrorBound, 0, tolerance);
            Assert.InRange(model.Iterations, 1, 10_000);

            // Allow for rounding in the predictions, which are about 40.
            var limit = model.ErrorBound * spread + 1e-12;
            Assert.InRange(RootMeanSquare(exact, model.Predict(features)), 0, limit);

            // The bound is √(2 × the excess loss / Σ(y − ȳ)²), so it limits the loss too.
            var excess = Loss(features, targets, penalty, ratio, model) - loss;
            Assert.InRange(excess, -1e-11, limit * limit * targets.Length / 2 + 1e-11);

            // With a penalty on the squares, the same argument bounds the slopes: ‖w − w*‖² ≤ 2 × the excess loss / λ(1 − ρ).
            if (ratio < 1)
            {
                Assert.InRange(TensorPrimitives.Distance(slopes, model.Slopes), 0,
                    limit * Math.Sqrt(targets.Length / (penalty * (1 - ratio))));
            }
        }
    }

    // A slope is zero in the exact fit if its gradient stays inside the penalty. That decides the pattern of the zeros.
    [Theory]
    [MemberData(nameof(Fits))]
    public void TheSameSlopesAreZeroAsInTheExactFit(string name, double ratio)
    {
        var (features, targets, penalty, fit) = Read(name, ratio);
        var expected = ReferenceFile.Doubles(fit.GetProperty("slopes"));
        var model = Regressors.ElasticNet(penalty, ratio).Fit(features, targets, cancellationToken: Token);
        if (fit.GetProperty("unique").GetBoolean())
        {
            Assert.Equal(expected.Select(Math.Sign), model.Slopes.ToArray().Select(Math.Sign));
        }
        else
        {
            // Two columns are the same, so only the sum of their slopes is fixed.
            Assert.Equal("a repeated column and a multiple of another", name);
            Assert.Equal(expected[0] + expected[3], model.Slopes[0] + model.Slopes[3], 1e-4);
            Assert.True(model.Slopes[0] * model.Slopes[3] >= 0);
        }

        // The conditions for the best fit. For a slope of zero, Σxr is at most λρ. For the others, it is λρ × the sign of the
        // slope + λ(1 − ρ) × the slope.
        var absolute = penalty * ratio;
        double[] residual = [.. model.Predict(features).Select((p, i) => targets[i] - p)];
        for (var j = 0; j < expected.Length; j++)
        {
            double[] column = [.. Enumerable.Range(0, targets.Length).Select(i => features[i, j])];
            var mean = column.Average();
            var gradient = column.Select((x, i) => (x - mean) * residual[i]).Sum() - penalty * (1 - ratio) * model.Slopes[j];

            // The predictions have an error of up to the tolerance times the spread, and so does the residual.
            var limit = 1e-6 * TensorPrimitives.StdDev<double>(targets) * column.Length
                * (TensorPrimitives.StdDev<double>(column) + Math.Sqrt(penalty)) + 1e-9;
            if (model.Slopes[j] == 0)
            {
                Assert.InRange(Math.Abs(gradient), 0, absolute + limit);
            }
            else
            {
                Assert.Equal(absolute * Math.Sign(model.Slopes[j]), gradient, limit);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Fits))]
    public void HeldOutPredictionsMatchExactFits(string name, double ratio)
    {
        var (features, targets, penalty, fit) = Read(name, ratio);
        var split = Splits.KFold(ReferenceFile.Find(s_problems, name).GetProperty("folds").GetInt32(), shuffle: false);
        var plan = Regressors.ElasticNet(penalty, ratio);
        var report = Validation.CrossValidate(plan, features, targets, split, cancellationToken: Token);
        var standardized = Validation.CrossValidate(Pipeline.Start(Transforms.Standardize()).Then(plan), features, targets,
            split, cancellationToken: Token);
        var expected = ReferenceFile.Doubles(fit.GetProperty("held_out"));
        var expectedStandardized = ReferenceFile.Doubles(fit.GetProperty("scaled_held_out"));
        for (var row = 0; row < targets.Length; row++)
        {
            // The tolerance covers the training rows only, so allow more than 10⁻⁶ × the spread.
            Assert.Equal(expected[row], report.Predictions[row], 1e-4);
            Assert.Equal(expectedStandardized[row], standardized.Predictions[row], 1e-4);
        }

        Assert.True(RootMeanSquare(expected, expectedStandardized) > 1e-2);
        Assert.Equal(Metrics.RootMeanSquaredError(targets, expected), report.PooledScore, 1e-4);
    }

    // The two designs keep different numbers, so use shapes for both.
    [Theory]
    [InlineData(40, 12)]
    [InlineData(12, 40)]
    [InlineData(20, 20)]
    [InlineData(2, 1)]
    public void ARatioOfZeroIsRidgeRegression(int rows, int columns)
    {
        var (features, targets) = Correlated(rows, columns, 0.9);
        foreach (var penalty in (double[])[0.01, 1, 100])
        {
            var expected = Regressors.Ridge(penalty).Fit(features, targets, cancellationToken: Token);
            var actual = Regressors.ElasticNet(penalty, 0).Fit(features, targets, cancellationToken: Token);
            var limit = 1e-6 * TensorPrimitives.StdDev<double>(targets);
            Assert.InRange(RootMeanSquare(expected.Predict(features), actual.Predict(features)), 0, limit);
            Assert.InRange(TensorPrimitives.Distance(expected.Slopes, actual.Slopes), 0, limit * Math.Sqrt(rows / penalty));
            Assert.DoesNotContain(0.0, actual.Slopes.ToArray());
        }
    }

    [Fact]
    public void TheLassoIsTheElasticNetWithARatioOfOne()
    {
        var (features, targets) = Correlated(30, 8, 0.5);
        var lasso = Regressors.Lasso(2, 1e-5, 500);
        Assert.Equal((2, 1, 1e-5, 500), (lasso.Penalty, lasso.L1Ratio, lasso.Tolerance, lasso.MaxIterations));
        var net = Regressors.ElasticNet(2, 1, 1e-5, 500);
        var (first, second) = (lasso.Fit(features, targets, cancellationToken: Token),
            net.Fit(features, targets, cancellationToken: Token));
        Assert.Equal<double[]>([first.Intercept, .. first.Slopes], [second.Intercept, .. second.Slopes]);
        Assert.Equal(1e-6, Regressors.Lasso(2).Tolerance);
        Assert.Equal(Regressors.Lasso(2).MaxIterations, Regressors.ElasticNet(2, 0.5).MaxIterations);
    }

    [Fact]
    public void AllSlopesAreZeroFromTheLargestProductOnwards()
    {
        var (features, targets) = Correlated(30, 8, 0.5);
        var mean = targets.Average();
        var largest = Enumerable.Range(0, 8).Max(j =>
        {
            var center = Enumerable.Range(0, 30).Average(i => features[i, j]);
            return Math.Abs(Enumerable.Range(0, 30).Sum(i => (features[i, j] - center) * (targets[i] - mean)));
        });
        foreach (var ratio in (double[])[0.25, 1])
        {
            var limit = largest / ratio;
            var none = Regressors.ElasticNet(limit * (1 + 1e-9), ratio).Fit(features, targets, cancellationToken: Token);
            Assert.All(none.Slopes.ToArray(), slope => Assert.Equal(0, slope));
            Assert.Equal(mean, none.Intercept, 1e-13);
            Assert.Equal(0, none.Iterations);
            var one = Regressors.ElasticNet(limit * 0.99, ratio).Fit(features, targets, cancellationToken: Token);
            Assert.Single(one.Slopes.ToArray(), slope => slope != 0);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e9)] // Without a separate rule, rounding could give this column a slope.
    [InlineData(double.MaxValue)]
    public void AConstantColumnGetsNoSlope(double constant)
    {
        double[] x = [1, 0, 3, 0, 2], targets = [0.3, 0.1, 0.7, 0.2, 0.4];
        foreach (var ratio in (double[])[0, 0.5, 1])
        {
            var plan = Regressors.ElasticNet(1e-6, ratio);
            var alone = plan.Fit(Column(x), targets, cancellationToken: Token);
            var model = plan.Fit(Tensor.Create([.. x.SelectMany(v => (double[])[constant, v, 0])], [5, 3]), targets,
                cancellationToken: Token);
            Assert.Equal((0, 0), (model.Slopes[0], model.Slopes[2]));
            Assert.Equal(alone.Slopes[0], model.Slopes[1], 1e-14);
            Assert.Equal(alone.Intercept, model.Intercept, 1e-14);

            // More columns than rows, so that the other design takes them.
            var wide = plan.Fit(Tensor.Create([.. x.SelectMany(v => (double[])[constant, v, 0, 0, 0, 0])], [5, 6]), targets,
                cancellationToken: Token);
            Assert.Equal((0, 0), (wide.Slopes[0], wide.Slopes[2]));
            Assert.Equal(alone.Slopes[0], wide.Slopes[1], 1e-14);
        }
    }

    [Fact]
    public void EqualTargetsOrConstantColumnsNeedNoIterations()
    {
        var model = Regressors.Lasso(1e-3).Fit(Tensor.Create([1.0, 0, 2, 5], [2, 2]), [0.1, 0.1], cancellationToken: Token);
        Assert.Equal((0.1, 0, 0.0), (model.Intercept, model.Iterations, model.ErrorBound));
        Assert.Equal<double[]>([0, 0], model.Slopes.ToArray());

        var constant = Regressors.ElasticNet(1, 0.5).Fit(Column([3, 3]), [1, 4], cancellationToken: Token);
        Assert.Equal((2.5, 0, 0.0), (constant.Intercept, constant.Iterations, constant.ErrorBound));
        Assert.Equal(0, constant.Slopes[0]);
        var single = Regressors.Lasso(1).Fit(Column([3]), [4], cancellationToken: Token);
        Assert.Equal((4.0, 0.0), (single.Intercept, single.Slopes[0]));
    }

    // Multiply the features by c. The slopes are then divided by c, if the penalty on the absolute slopes is multiplied by c
    // and the other by c². So both penalties have the same share again only if the ratio is 0 or 1.
    [Theory]
    [InlineData(1, 510, 0)] // The squares of these features overflow.
    [InlineData(1, -530, 0)] // The squares of these are subnormal.
    [InlineData(1, 0, 900)]
    [InlineData(1, 0, -900)]
    [InlineData(1, 510, 500)]
    [InlineData(0, 510, 0)]
    [InlineData(0, -530, 0)]
    [InlineData(0, 0, 900)]
    [InlineData(0, 510, 600)]
    public void PowersOfTwoScaleTheFitExactly(double ratio, int featureExponent, int targetExponent)
    {
        // Three columns and five rows for one design, and five columns and three rows for the other.
        double[] data = [1, 0, 3, 0, 2, 0, 0, 1, 4, 5, 0, 1, 2, 2, 7];
        double[] response = [1.5, -2, 0.25, 7, 3];
        foreach (var columns in (int[])[3, 5])
        {
            var targets = response.AsSpan(0, 15 / columns).ToArray();
            var model = Regressors.ElasticNet(0.75, ratio).Fit(Tensor.Create(data, [targets.Length, columns]), targets,
                cancellationToken: Token);
            var penalty = Math.ScaleB(0.75, ratio == 1 ? featureExponent + targetExponent : 2 * featureExponent);
            var scaled = Regressors.ElasticNet(penalty, ratio).Fit(
                Tensor.Create([.. data.Select(x => Math.ScaleB(x, featureExponent))], [targets.Length, columns]),
                [.. targets.Select(y => Math.ScaleB(y, targetExponent))], cancellationToken: Token);
            Assert.Equal(Math.ScaleB(model.Intercept, targetExponent), scaled.Intercept);
            Assert.Equal<double[]>(
                [.. model.Slopes.ToArray().Select(w => Math.ScaleB(w, targetExponent - featureExponent))],
                scaled.Slopes.ToArray());
            Assert.Equal((model.Iterations, model.ErrorBound), (scaled.Iterations, scaled.ErrorBound));
        }
    }

    [Theory]
    [InlineData(1e6)]
    [InlineData(1e12)] // Doubles of this size are 0.0001 apart, so the mean needs more than one of them.
    public void ALargeOffsetInAColumnChangesOnlyTheIntercept(double offset)
    {
        // Seven rows, so that the means need rounding. The features and their sums with the offset do not.
        double[] data = [0.125, 1, 0.5, 0, 0.75, 0, 0.25, 3, 1, 0, 0.375, 2, 0.625, 1];
        double[] targets = [0.3, 0.1, 0.7, 0.2, 0.4, 0.9, 0.5];
        double[] shifted = [.. data.Select((x, i) => i % 2 == 0 ? x + offset : x)];
        var plan = Regressors.ElasticNet(1e-2, 0.5);
        var model = plan.Fit(Tensor.Create(data, [7, 2]), targets, cancellationToken: Token);
        var moved = plan.Fit(Tensor.Create(shifted, [7, 2]), targets, cancellationToken: Token);
        Assert.Equal(model.Slopes[0], moved.Slopes[0], 1e-9);
        Assert.Equal(model.Slopes[1], moved.Slopes[1], 1e-9);

        var expected = model.Predict(Tensor.Create(data, [7, 2]));
        var actual = moved.Predict(Tensor.Create(shifted, [7, 2]));
        for (var i = 0; i < 7; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-9);
        }
    }

    // Doubles are 1/4 apart above 2⁵⁰ and 1 apart above 2⁵². The mean of the targets falls between two of them, so a prediction
    // needs the part of it that one double loses.
    [Theory]
    [InlineData(50, 0.125)]
    [InlineData(52, 0.5)]
    public void ALargeOffsetInTheTargetsCostsOneRoundingOnly(int exponent, double halfSpacing)
    {
        var offset = Math.ScaleB(1, exponent);
        double[] targets = [1, 4, 2, 9, 5, 7, 3];
        var features = Column([1, 3, 2, 7, 4, 6, 5]);
        var plan = Regressors.Lasso(1);
        var expected = plan.Fit(features, targets, cancellationToken: Token).Predict(features);
        var actual = plan.Fit(features, [.. targets.Select(y => y + offset)], cancellationToken: Token).Predict(features);
        for (var i = 0; i < targets.Length; i++)
        {
            Assert.InRange(Math.Abs(actual[i] - offset - expected[i]), 0, halfSpacing + 1e-9);
        }
    }

    // Σxy = 1.5 and Σx² = 0.5, so the slope is (1.5 − 1) / 0.5 and the exact predictions are 2⁵² + 2 and 2⁵² + 3.
    [Fact]
    public void LargeFeaturesAndTargetsGiveExactPredictions()
    {
        var offset = Math.ScaleB(1, 52);
        var features = Column([offset - 1, offset]);
        var model = Regressors.Lasso(1).Fit(features, [offset + 1, offset + 4], cancellationToken: Token);
        Assert.Equal(1, model.Slopes[0], 1e-14);
        Assert.Equal([offset + 2, offset + 3], model.Predict(features));

        // The mean of the targets is 2⁵² + 2.5, and one double cannot hold it. The second value cancels, so it takes the exact path.
        var function = new CenteredLinearFunction(offset + 2, [offset - 0.5], [1], 0.5);
        Assert.Equal(3, function.Intercept);
        Assert.Equal(3, function.Evaluate([0]));
    }

    // Large slopes offset each other here. The bound must not suffer from their rounding, and a column that leaves must not
    // come back at once with a tiny slope. Otherwise some of these fits need more than 100,000 iterations.
    [Theory]
    [InlineData(1e-2)]
    [InlineData(1e-4)]
    public void ColumnsThatAreAlmostEqualNeedFewIterations(double difference)
    {
        for (var trial = 0; trial < 400; trial++)
        {
            var (features, targets) = AlmostEqual(3 + trial % 7, 2 + trial % 9, difference, seed: trial);
            var penalty = targets.Length * Math.Pow(10, -2 - trial % 4);
            var rough = Regressors.Lasso(penalty, tolerance: 1e-3).Fit(features, targets, cancellationToken: Token);
            var close = Regressors.Lasso(penalty, maxIterations: 1000).Fit(features, targets, cancellationToken: Token);
            var error = RootMeanSquare(close.Predict(features), rough.Predict(features));
            var deviation = RootMeanSquare(targets, [.. Enumerable.Repeat(targets.Average(), targets.Length)]);
            Assert.InRange(error / deviation, 0, rough.ErrorBound + close.ErrorBound + 1e-10);
        }
    }

    // In these four problems, columns that enter together all leave again. If the same ones enter in every round, or if the
    // other slopes stay as rough as they are, the bound stays above 0.1. The seeds come from a search of 60,000.
    [Theory]
    [InlineData(18286, 7, 8)]
    [InlineData(22551, 8, 6)]
    [InlineData(24501, 6, 6)]
    [InlineData(40051, 8, 5)]
    public void ColumnsThatEnterAndLeaveTogetherDoNotStopTheFit(int seed, int rows, int columns)
    {
        var (features, targets) = AlmostEqual(rows, columns, 1e-3, seed);
        var model = Regressors.Lasso(1e-5 * rows, maxIterations: 1000).Fit(features, targets, cancellationToken: Token);
        Assert.InRange(model.ErrorBound, 0, 1e-6);
    }

    [Fact]
    public void ASearchMatchesAnExplicitLoopThatScalesWithTrainingRowsOnly()
    {
        const int Rows = 45;
        const int Columns = 12;
        var (features, targets) = Correlated(Rows, Columns, 0.9);
        for (var i = 0; i < Rows; i++)
        {
            for (var j = 0; j < Columns; j++)
            {
                features[i, j] = 5 + features[i, j] * Math.Pow(10, j % 4 - 2);
            }
        }

        var grid = SearchSpace.Grid<double>([0.3, 3, 30]).Cross([0.5, 1], (penalty, ratio) => (penalty, ratio));
        var folds = Enumerable.Range(0, Rows).Select(i => i * 7 % 5).ToArray();
        var search = Validation.SelectBest(new ValidationScores(ValidationScore.RootMeanSquaredError), grid,
            setting => Pipeline.Start(Transforms.Standardize()).Then(Regressors.ElasticNet(setting.penalty, setting.ratio)),
            features, targets, Splits.FromAssignments(folds), new() { MaxDegreeOfParallelism = 2 }, Token);

        var scores = new double[search.Settings.Count];
        for (var s = 0; s < scores.Length; s++)
        {
            var (penalty, ratio) = search.Settings[s];
            var predictions = new double[Rows];
            for (var fold = 0; fold < 5; fold++)
            {
                int[] train = [.. Enumerable.Range(0, Rows).Where(i => folds[i] != fold)];
                int[] test = [.. Enumerable.Range(0, Rows).Where(i => folds[i] == fold)];
                var (fit, held) = Scale(features, train, test);
                var model = Regressors.ElasticNet(penalty, ratio).Fit(fit, [.. train.Select(i => targets[i])],
                    cancellationToken: Token);
                var output = model.Predict(held);
                for (var k = 0; k < test.Length; k++)
                {
                    predictions[test[k]] = output[k];
                }
            }

            scores[s] = Metrics.RootMeanSquaredError(targets, predictions);
            Assert.Equal(scores[s], search.Result.Scores[s].PooledScore, 1e-5);
        }

        // The settings give scores that differ by far more than the tolerance, so both must choose the same one.
        Assert.True(scores.Order().ElementAt(1) - scores.Min() > 1e-3);
        Assert.Equal(scores.IndexOf(scores.Min()), search.Result.BestIndex);
        int[] all = [.. Enumerable.Range(0, Rows)];
        var (scaled, _) = Scale(features, all, all);
        var (best, share) = search.Settings[search.Result.BestIndex];
        var refit = Regressors.ElasticNet(best, share).Fit(scaled, targets, cancellationToken: Token);
        for (var j = 0; j < Columns; j++)
        {
            Assert.Equal(refit.Slopes[j], search.Result.Model.Model.Slopes[j], 1e-4);
        }
    }

    [Fact]
    public void AStridedViewGivesTheSameModelAsItsCopy()
    {
        double[] padded = [1, 9, 2, 9, double.NaN, 0, 9, 1, 9, double.NaN, 3, 9, 1, 9, double.NaN, 2, 9, 5, 9, double.NaN];
        double[] targets = [0, 1, 4, 0];
        var view = new ReadOnlyTensorSpan<double>(padded, 0, [4, 2], [5, 2]);
        var dense = Tensor.Create(new double[] { 1, 2, 0, 1, 3, 1, 2, 5 }, [4, 2]);
        var plan = Regressors.ElasticNet(0.1, 0.5);
        var strided = plan.FitSpan(view, targets, cancellationToken: Token);
        var copy = plan.Fit(dense, targets, cancellationToken: Token);
        Assert.Equal(copy.Slopes, strided.Slopes);
        Assert.Equal(copy.Intercept, strided.Intercept);
        var output = new double[4];
        strided.PredictInto(view, output);
        Assert.Equal(copy.Predict(dense), output);

        // More columns than rows, so that the other design reads them.
        var wide = new ReadOnlyTensorSpan<double>(padded, 0, [2, 3], [5, 1]);
        var values = Tensor.Create<double>([1, 9, 2, 0, 9, 1], [2, 3]);
        Assert.Equal(Regressors.Lasso(0.1).Fit(values, [0, 1], cancellationToken: Token).Slopes,
            Regressors.Lasso(0.1).FitSpan(wide, [0, 1], cancellationToken: Token).Slopes);
    }

    [Theory]
    [InlineData(200, 60)]
    [InlineData(60, 200)]
    public void AFitThatMissesItsToleranceFails(int rows, int columns)
    {
        var (features, targets) = Correlated(rows, columns, 0.99);
        var limited = Assert.Throws<InvalidOperationException>(
            () => Regressors.Lasso(0.01, maxIterations: 3).Fit(features, targets, cancellationToken: Token));
        Assert.Matches("^The elastic net fit did not reach its tolerance of 1E-06[.] The error bound was 0[.][0-9]+ at " +
            "iteration 3[.]", limited.Message);

        // Without a penalty on the squares, the bound is the square root of a sum whose terms have a rounding error near
        // 10⁻¹⁶. The fit must stop at the limit, and must not move away from the solution before then.
        var hidden = Assert.Throws<InvalidOperationException>(
            () => Regressors.Lasso(1, 1e-12, 3000).Fit(features, targets, cancellationToken: Token));
        Assert.Matches("was [0-9.]+E-(0[789]|1[0-9]) at iteration 3000[.]", hidden.Message);
        Assert.InRange(Regressors.ElasticNet(1, 0.5, 1e-12).Fit(features, targets, cancellationToken: Token).ErrorBound, 0, 1e-12);

        var iterations = Regressors.Lasso(0.1).Fit(features, targets, cancellationToken: Token).Iterations;
        Assert.InRange(iterations, 2, 100_000);
        Assert.Equal(iterations, Regressors.Lasso(0.1, maxIterations: iterations)
            .Fit(features, targets, cancellationToken: Token).Iterations);

        // The fit aims for half the tolerance, so one iteration fewer can still be enough.
        Assert.Throws<InvalidOperationException>(() => Regressors.Lasso(0.1, maxIterations: iterations / 2)
            .Fit(features, targets, cancellationToken: Token));
    }

    // In these problems, rounding can raise the bound above the tolerance again after an iteration that met it. The penalty is
    // tiny beside large features, or the columns are almost equal.
    [Fact]
    public void ALargerIterationLimitDoesNotMakeAFitFail()
    {
        const int Problems = 600;
        int[] limits = [.. Enumerable.Range(1, 40), 60, 100, 1000];
        var fitted = 0;
        for (var problem = 0; problem < Problems; problem++)
        {
            var (features, targets, plan) = HardToFit(problem);
            var first = 0;
            foreach (var limit in limits)
            {
                try
                {
                    Regressors.ElasticNet(plan.Penalty, plan.L1Ratio, maxIterations: limit).Fit(features, targets,
                        cancellationToken: Token);
                    first = first == 0 ? limit : first;
                }
                catch (InvalidOperationException)
                {
                    Assert.True(first == 0, $"Problem {problem} can be fitted in {first} iterations but fails with a limit of {limit}.");
                }
            }

            fitted += first > 0 ? 1 : 0;
        }

        Assert.InRange(fitted, Problems * 9 / 10, Problems);
    }

    // Rounding limits the bound in these problems, so a few fits fail: 102 when this test was written. If the fit checks its
    // slopes again at a bound that has just failed a check, it stays with coordinate descent, and 149 fail.
    [Fact]
    public void FewFitsFailBecauseOfRounding()
    {
        const int Problems = 4000;
        var failed = 0;
        for (var seed = 0; seed < Problems; seed++)
        {
            var (features, targets) = AlmostEqual(3 + seed % 6, 2 + seed / 6 % 9, 1e-5, seed);
            try
            {
                Regressors.Lasso(targets.Length * Math.Pow(10, -3 - seed % 5), maxIterations: 3000).Fit(features, targets,
                    cancellationToken: Token);
            }
            catch (InvalidOperationException)
            {
                failed++;
            }
        }

        Assert.InRange(failed, 0, Problems * 3 / 100);
    }

    [Fact]
    public void ASearchReportsTheSettingThatMissesItsTolerance()
    {
        var (features, targets) = Correlated(40, 60, 0.99);
        ElasticNetRegressor[] plans = [Regressors.Lasso(50), Regressors.Lasso(0.01, maxIterations: 3)];
        var error = Assert.ThrowsAny<Exception>(() => Validation.SelectBest(plans, features, targets, Splits.KFold(4),
            Metrics.RootMeanSquaredError, BestScore.Smallest, cancellationToken: Token));
        Assert.Contains("index 1", error.Message, StringComparison.Ordinal);
        Assert.Contains("did not reach its tolerance", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(300, 300)]
    [InlineData(200, 400)]
    public async Task CancellationStopsAFitThatHasStarted(int rows, int columns)
    {
        // Rounding error stays above this tolerance, so without the token the fit would not end.
        var (features, targets) = Correlated(rows, columns, 0.99);
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(100), token =>
            Assert.Throws<OperationCanceledException>(() => Regressors.ElasticNet(1e-3, 0.5, 1e-19, int.MaxValue).Fit(
                features, targets, cancellationToken: token)));
    }

    // The limit that the design has to meet: a quarter more than the training data, and one mebibyte.
    [Theory]
    [InlineData(100, 200)]
    [InlineData(400, 400)]
    [InlineData(2000, 20)]
    [InlineData(300, 600)]
    public void AFitAllocatesLittleMoreThanACopyOfTheFeatures(int rows, int columns)
    {
        var (features, targets) = Correlated(rows, columns, 0.5);
        var plan = Regressors.Lasso(5, 1e-3);
        var token = Token;
        var before = AllocationCounter.Start();
        var model = plan.Fit(features, targets, cancellationToken: token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Contains(model.Slopes.ToArray(), slope => slope != 0);
        Assert.InRange(allocated, 0, 1.25 * sizeof(double) * rows * columns + (1 << 20));
    }

    // Every slope is nonzero and every column has a mean, so the intercept adds up 20,000 products.
    [Fact]
    public void AFitThatKeepsEverySlopeMeetsTheSameLimit()
    {
        const int Rows = 50, Columns = 20_000;
        var data = new double[Rows * Columns];
        var targets = new double[Rows];
        for (var i = 0; i < Rows; i++)
        {
            data.AsSpan(i * Columns, Columns).Fill(1 + i % 2);
            targets[i] = 100_000 * (i % 2);
        }

        var features = Tensor.Create(data, [Rows, Columns]);
        var plan = Regressors.ElasticNet(500_000, 0.5);
        var token = Token;
        var before = AllocationCounter.Start();
        var model = plan.Fit(features, targets, cancellationToken: token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.DoesNotContain(0, model.Slopes.ToArray());
        Assert.InRange(allocated, 0, 1.25 * sizeof(double) * Rows * Columns + (1 << 20));
    }

    [Fact]
    public void PredictionsAndSlopesOutsideTheRangeThrow()
    {
        // The first column has a tiny effect on the predictions, but its slope would be about 10³⁰⁹.
        var uneven = Tensor.Create(new double[] { 1e-20, 1, 2e-20, -1, 4e-20, 2, 3e-20, 5 }, [4, 2]);
        Assert.Throws<InvalidOperationException>(() => Regressors.ElasticNet(1e-23, 0).Fit(uneven, [1e306, -2e306, 3e306, 5e306],
            cancellationToken: Token));

        var small = Math.ScaleB(1, -300);
        Assert.Throws<InvalidOperationException>(() => Regressors.ElasticNet(Math.ScaleB(1, -600), 0).Fit(
            Column([-small, small]), [-double.MaxValue, double.MaxValue], cancellationToken: Token));

        // Σxy = 3 and Σx² = 2, so the slope is (3 − 1) / 2.
        var model = Regressors.Lasso(1).Fit(Column([-1, 0, 1]), [1, 4, 4], cancellationToken: Token);
        Assert.Equal(1, model.Slopes[0], 1e-14);
        const double Large = double.MaxValue / 2;
        Assert.Equal(Large, model.Predict(Column([Large]))[0], Large * 1e-14);
        var steep = Regressors.Lasso(1).Fit(Column([-1, 0, 1]), [1, 40, 40], cancellationToken: Token);
        Assert.Throws<OverflowException>(() => steep.Predict(Column([double.MaxValue])));
    }

    [Fact]
    public void RefusesInvalidSettingsAndInputs()
    {
        foreach (var value in (double[])[0, -1, double.NaN, double.PositiveInfinity])
        {
            Assert.Throws<ArgumentOutOfRangeException>("penalty", () => Regressors.ElasticNet(value, 0.5));
            Assert.Throws<ArgumentOutOfRangeException>("penalty", () => Regressors.Lasso(value));
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Regressors.ElasticNet(1, 0.5, value));
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Regressors.Lasso(1, value));
        }

        foreach (var value in (double[])[-0.1, 1.1, double.NaN])
        {
            Assert.Throws<ArgumentOutOfRangeException>("l1Ratio", () => Regressors.ElasticNet(1, value));
        }

        Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Regressors.Lasso(1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("maxIterations", () => Regressors.Lasso(1, maxIterations: 0));

        var plan = Regressors.ElasticNet(1, 0.5);
        var x = Tensor.Create([1.0, 0, 2, 3], [2, 2]);
        var bad = Tensor.Create([1.0, 0, 2, double.NegativeInfinity], [2, 2]);
        Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!, [1, 2], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, [1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, [1, double.NaN], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(bad, [1, 2], cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(x, [1, 2], cancellationToken: new(canceled: true)));

        // The fit has no rule for row weights yet, so it must not ignore them.
        Assert.False(plan.AcceptsWeights);
        Assert.Throws<NotSupportedException>(() => plan.FitWeighted(x, [1, 2], [1, 2], cancellationToken: Token));

        var model = plan.Fit(x, [1, 2], cancellationToken: Token);
        Assert.Throws<ArgumentException>("features", () => model.Predict(Column([1, 2])));
        Assert.Throws<ArgumentException>("features", () => model.Predict(bad));
    }

    [Fact]
    public void AFittedPipelineSaysThatItCannotSaveTheModel()
    {
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Lasso(0.1))
            .Fit(Column([1, 2, 4]), [1, 2, 3], cancellationToken: Token);
        using var stream = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() => pipeline.Save(stream));
        Assert.Contains("ElasticNetRegressionModel", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
    }

    private static (Tensor<double> Features, double[] Targets, double Penalty, JsonElement Fit) Read(string name, double ratio)
    {
        var problem = ReferenceFile.Find(s_problems, name);
        var targets = ReferenceFile.Doubles(problem.GetProperty("targets"));
        var features = Tensor.Create(ReferenceFile.Doubles(problem.GetProperty("features")),
            [targets.Length, problem.GetProperty("columns").GetInt32()]);
        var fit = problem.GetProperty("fits").EnumerateArray().Single(f => f.GetProperty("ratio").GetDouble() == ratio);
        return (features, targets, problem.GetProperty("penalty").GetDouble(), fit);
    }

    // Blocks of three columns share a source, so that any two of them have about this correlation. One column in four has a
    // slope of ±1.
    // Columns that differ only a little, and targets that have nothing to do with them.
    private static (Tensor<double> Features, double[] Targets) AlmostEqual(int rows, int columns, double difference, int seed)
    {
        var random = new Pcg64Dxsm((ulong)seed);
        var features = Tensor.CreateFromShape<double>([rows, columns]);
        var targets = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            var shared = random.NextDouble();
            targets[i] = random.NextDouble();
            for (var j = 0; j < columns; j++)
            {
                features[i, j] = shared + difference * random.NextDouble();
            }
        }

        return (features, targets);
    }

    private static (Tensor<double> Features, double[] Targets, ElasticNetRegressor Plan) HardToFit(int seed)
    {
        if (seed == 0)
        {
            return (Column([1e12, 3e12, 5e12]), [6, 9, 15], Regressors.ElasticNet(1, 0.5));
        }

        var random = new Pcg64Dxsm((ulong)seed);
        int rows = 2 + seed % 7, columns = 1 + seed / 7 % 7;
        var ratio = (seed % 4) switch { 0 => 1, 1 => 0.5, 2 => 0.01, _ => 0 };
        if (seed % 3 == 0)
        {
            var (almostEqual, responses) = AlmostEqual(rows, columns, 1e-4, seed);
            return (almostEqual, responses, Regressors.ElasticNet(Math.Pow(10, -7 * random.NextDouble()), ratio));
        }

        var size = Math.Pow(10, 9 + seed % 4);
        var features = Tensor.CreateFromShape<double>([rows, columns]);
        var targets = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            targets[i] = random.NextDouble();
            for (var j = 0; j < columns; j++)
            {
                features[i, j] = size * random.NextDouble();
            }
        }

        return (features, targets, Regressors.ElasticNet(1, ratio));
    }

    private static (Tensor<double> Features, double[] Targets) Correlated(int rows, int columns, double correlation)
    {
        var random = new Pcg64Dxsm(1502);
        double Next() => random.NextDouble() + random.NextDouble() - random.NextDouble() - random.NextDouble();
        var features = Tensor.CreateFromShape<double>([rows, columns]);
        var targets = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            var shared = 0.0;
            targets[i] = 10 + Next();
            for (var j = 0; j < columns; j++)
            {
                shared = j % 3 == 0 ? Next() : shared;
                features[i, j] = Math.Sqrt(correlation) * shared + Math.Sqrt(1 - correlation) * Next();
                targets[i] += j % 4 == 0 ? features[i, j] * (j % 8 == 0 ? 1 : -1) : 0;
            }
        }

        return (features, targets);
    }

    // Subtracts the mean of the training rows from both sets of rows, and divides by their population standard deviation.
    private static (Tensor<double> Train, Tensor<double> Test) Scale(Tensor<double> features, int[] train, int[] test)
    {
        var columns = (int)features.Lengths[1];
        var results = new[] { train, test }.Select(rows => Tensor.CreateFromShape<double>([rows.Length, columns])).ToArray();
        for (var j = 0; j < columns; j++)
        {
            double[] values = [.. train.Select(i => features[i, j])];
            var (mean, scale) = (values.Average(), TensorPrimitives.StdDev<double>(values));
            foreach (var (rows, result) in new[] { train, test }.Zip(results))
            {
                for (var i = 0; i < rows.Length; i++)
                {
                    result[i, j] = (features[rows[i], j] - mean) / scale;
                }
            }
        }

        return (results[0], results[1]);
    }

    private static double Loss(Tensor<double> features, double[] targets, double penalty, double ratio,
        ElasticNetRegressionModel model)
    {
        var slopes = model.Slopes.ToArray();
        return targets.Zip(model.Predict(features), (y, p) => (y - p) * (y - p)).Sum() / 2
            + penalty * (ratio * slopes.Sum(Math.Abs) + (1 - ratio) * slopes.Sum(w => w * w) / 2);
    }

    private static double[] Predict(Tensor<double> features, double intercept, double[] slopes)
    {
        var predictions = new double[features.Lengths[0]];
        for (var i = 0; i < predictions.Length; i++)
        {
            predictions[i] = intercept + slopes.Select((w, j) => w * features[i, j]).Sum();
        }

        return predictions;
    }

    private static double RootMeanSquare(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual) =>
        TensorPrimitives.Distance(expected, actual) / Math.Sqrt(expected.Length);

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);
}
