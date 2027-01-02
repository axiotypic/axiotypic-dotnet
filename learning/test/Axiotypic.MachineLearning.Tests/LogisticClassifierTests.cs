// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class LogisticClassifierTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("logistic.json");
    private static readonly JsonElement s_problems = s_reference.GetProperty("problems");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void FitsAndPredictsAnExampleSolvedByHand()
    {
        // The rows mirror each other, so the intercept is zero. A slope of ln 3 gives the probabilities 1/4 and 3/4. The
        // gradient of the summed log loss is then −(1/4 + 1/4), and the penalty times the slope must balance it.
        var model = Classifiers.Logistic(0.5 / Math.Log(3)).Fit(Column([-1, 1]), [0, 1], cancellationToken: Token);
        Assert.Equal(0, model.Intercept, 1e-8);
        Assert.Equal(1.0986122886681098, model.Slopes[0], 1e-7);
        Assert.Equal((1, 0.5 / Math.Log(3)), (model.FeatureCount, model.Penalty));
        Assert.Equal(new LabelRule(), model.LabelRule);
        Assert.InRange(model.ErrorBound, 0, 1e-8);
        Assert.InRange(model.Iterations, 1, 10);

        var x = Column([-1, 1, 0, 2]);
        double[] logOdds = model.PredictLogOdds(x), probabilities = model.PredictProbabilities(x);
        double[] expected = [0.25, 0.75, 0.5, 0.9];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(Math.Log(expected[i] / (1 - expected[i])), logOdds[i], 3e-7);
            Assert.Equal(expected[i], probabilities[i], 3e-8);
        }

        Assert.Equal([0, 1], model.PredictLabels(Column([-1, 1])));
        Assert.Empty(model.PredictProbabilities(Column([])));
    }

    // The bound must hold for a loose tolerance, where the error is far larger than rounding, and for a strict one.
    [Theory]
    [MemberData(nameof(Problems))]
    public void TheErrorIsWithinTheReportedBound(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var (features, targets, penalty) = Read(problem);
        var slopes = ReferenceFile.Doubles(problem.GetProperty("slopes"));
        var exact = ReferenceFile.Doubles(problem.GetProperty("probabilities"));

        // A fit with no slopes would give every row the share of positive rows. That must be far outside the bounds.
        var share = targets.Average();
        Assert.True(RootMeanSquare(exact, [.. targets.Select(_ => share)]) > 0.05);

        var iterations = 0;
        var errors = new List<double>();
        foreach (var tolerance in (double[])[1e-1, 1e-4, 1e-8, 1e-12])
        {
            var model = Classifiers.Logistic(penalty, tolerance: tolerance).Fit(features, targets, cancellationToken: Token);
            Assert.InRange(model.ErrorBound, 0, tolerance);
            Assert.InRange(model.Iterations, iterations, 200);
            iterations = model.Iterations;
            errors.Add(RootMeanSquare(exact, model.PredictProbabilities(features)));

            // Allow for rounding in the probabilities.
            Assert.InRange(errors[^1], 0, model.ErrorBound + 1e-14);

            // The same argument bounds the slopes: ‖w − w*‖ ≤ 4 √(n / λ) × bound.
            var limit = 4 * Math.Sqrt(targets.Length / penalty) * (model.ErrorBound + 1e-14);
            Assert.InRange(TensorPrimitives.Distance(slopes, model.Slopes), 0, limit);
        }

        Assert.True(iterations > 1);
        Assert.True(errors[0] > 1e-6);
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void HeldOutProbabilitiesMatchExactFits(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var (features, targets, penalty) = Read(problem);
        var split = Splits.KFold(problem.GetProperty("folds").GetInt32(), shuffle: false);
        var plan = Classifiers.Logistic(penalty, tolerance: 1e-11);
        var report = Validation.CrossValidate(plan, features, targets, split, cancellationToken: Token);
        var standardized = Validation.CrossValidate(Pipeline.Start(Transforms.Standardize()).Then(plan), features, targets,
            split, cancellationToken: Token);
        var expected = ReferenceFile.Doubles(problem.GetProperty("held_out"));
        var expectedStandardized = ReferenceFile.Doubles(problem.GetProperty("standardized_held_out"));
        for (var row = 0; row < targets.Length; row++)
        {
            Assert.Equal(expected[row], report.Predictions[row], 1e-8);
            Assert.Equal(expectedStandardized[row], standardized.Predictions[row], 1e-8);
        }

        Assert.True(RootMeanSquare(expected, expectedStandardized) > 1e-6);
        Assert.Equal(Metrics.RootMeanSquaredError(targets, expected), report.PooledScore, 1e-8);
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void ExchangingTheLabelsTurnsEachProbabilityIntoOneMinusIt(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var (features, targets, penalty) = Read(ReferenceFile.Find(s_problems, name));
        double[] labels = [.. targets.Select(t => t == 1 ? 7.0 : 2.0)];
        var model = Classifiers.Logistic(penalty, new(7, 2)).Fit(features, labels, cancellationToken: Token);
        var exchanged = Classifiers.Logistic(penalty, new(2, 7)).Fit(features, labels, cancellationToken: Token);
        Assert.Equal(-model.Intercept, exchanged.Intercept);
        Assert.Equal([.. model.PredictLogOdds(features).Select(x => -x)], exchanged.PredictLogOdds(features));
        Assert.All(model.PredictProbabilities(features).Zip(exchanged.PredictProbabilities(features)),
            pair => Assert.Equal(1 - pair.First, pair.Second, 4e-16)); // Each of the two probabilities rounds.

        // Both say which label is more likely, and they agree.
        Assert.Equal(model.PredictLabels(features), exchanged.PredictLabels(features));
        Assert.Contains(7, model.PredictLabels(features));
        Assert.Contains(2, model.PredictLabels(features));
    }

    // The smaller the penalty, the steeper the slope. Without one it would be infinite.
    [Theory]
    [InlineData(100)]
    [InlineData(1)]
    [InlineData(1e-3)]
    [InlineData(1e-9)]
    [InlineData(1e-100)]
    public void LabelsThatALineSeparatesGiveFiniteCoefficients(double penalty)
    {
        double[] x = [1, 2, 3, 4, 5, 6];
        var model = Classifiers.Logistic(penalty).Fit(Column(x), [0, 0, 0, 1, 1, 1], cancellationToken: Token);
        var steeper = Classifiers.Logistic(penalty / 10).Fit(Column(x), [0, 0, 0, 1, 1, 1], cancellationToken: Token);
        Assert.InRange(model.Slopes[0], 1e-3, 1000);
        Assert.InRange(steeper.Slopes[0], model.Slopes[0] * 1.001, 1000);

        // The rows mirror each other around 3.5.
        Assert.Equal(-3.5 * model.Slopes[0], model.Intercept, 1e-6 * model.Slopes[0]);
        Assert.Equal([0, 0, 0, 1, 1, 1], model.PredictLabels(Column(x)));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e9, 1)] // Without a separate rule, rounding would give this column a slope.
    [InlineData(0.1, 1e-6)]
    [InlineData(double.MaxValue, 1)]
    public void AConstantColumnGetsNoSlope(double constant, double penalty)
    {
        double[] data = [constant, 1, 0, constant, 0, 0, constant, 3, 0, constant, 0, 0, constant, 2, 0];
        double[] targets = [0, 1, 1, 0, 0];
        var model = Classifiers.Logistic(penalty).Fit(Tensor.Create(data, [5, 3]), targets, cancellationToken: Token);
        var alone = Classifiers.Logistic(penalty).Fit(Column([1, 0, 3, 0, 2]), targets, cancellationToken: Token);
        Assert.Equal((0, 0), (model.Slopes[0], model.Slopes[2]));
        Assert.NotEqual(0, model.Slopes[1]);
        Assert.Equal(alone.Slopes[0], model.Slopes[1], 1e-14 * Math.Abs(alone.Slopes[0]));
        Assert.Equal(alone.Intercept, model.Intercept, 1e-14 * Math.Abs(alone.Intercept));
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(0.1, 1)]
    [InlineData(double.MaxValue, 1e-40)] // The penalty is zero on the scale of the feature.
    public void OnlyConstantColumnsGiveTheShareOfPositiveRows(double constant, double penalty)
    {
        double[] x = [.. Enumerable.Repeat(constant, 12)], y = [0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0];
        var model = Classifiers.Logistic(penalty).Fit(Column(x), y, cancellationToken: Token);
        Assert.Equal((0, 0.0), (model.Iterations, model.ErrorBound));
        Assert.Equal(-1.0986122886681098, model.Intercept, 1e-15);
        Assert.Equal(0.25, Assert.Single(model.PredictProbabilities(Column([9]))), 1e-16);
    }

    [Fact]
    public void ALargeOffsetInAColumnChangesOnlyTheIntercept()
    {
        // The features and their sums with the offset are exact.
        const double Offset = 1L << 40;
        double[] x = [0.125, 0.5, 0.75, 0.25, 1, 0.375, 0.625], y = [0, 1, 0, 0, 1, 0, 1];
        var model = Classifiers.Logistic(1e-2).Fit(Column(x), y, cancellationToken: Token);
        double[] shifted = [.. x.Select(value => value + Offset)];
        var moved = Classifiers.Logistic(1e-2).Fit(Column(shifted), y, cancellationToken: Token);
        Assert.Equal(model.Slopes[0], moved.Slopes[0], 1e-3 * model.Slopes[0]);
        Assert.Equal(model.Intercept - Offset * moved.Slopes[0], moved.Intercept, 1e-3 * Offset);

        // The intercept alone is about 10¹³, so adding the slope times a feature to it would leave three digits.
        var probabilities = model.PredictProbabilities(Column(x));
        Assert.All(probabilities.Zip(moved.PredictProbabilities(Column(shifted))),
            pair => Assert.Equal(pair.First, pair.Second, 1e-4));
    }

    [Theory]
    [InlineData(1e-150)]
    [InlineData(1e-5)]
    [InlineData(1e150)]
    public void MultiplyingAFeatureAndItsPenaltyToMatchKeepsTheProbabilities(double scale)
    {
        // A feature that is s times as large needs a slope that is s times as small, and so a penalty of s² times.
        double[] x = [-1.7, 0.4, -0.3, 1.1, 0.8, -0.9], y = [0, 1, 1, 1, 0, 0];
        var scaled = Column([.. x.Select(value => value * scale)]);
        var expected = Classifiers.Logistic(0.5).Fit(Column(x), y, cancellationToken: Token);
        var model = Classifiers.Logistic(0.5 * scale * scale).Fit(scaled, y, cancellationToken: Token);
        Assert.Equal(expected.Slopes[0], model.Slopes[0] * scale, 1e-7);
        Assert.All(expected.PredictProbabilities(Column(x)).Zip(model.PredictProbabilities(scaled)),
            pair => Assert.Equal(pair.First, pair.Second, 1e-8));
    }

    [Fact]
    public void FeaturesNearTheEndsOfTheDoubleRangeGiveAFit()
    {
        const double Largest = double.MaxValue;
        double[] x = [-Largest, Largest, -Largest / 2, Largest / 2];
        var model = Classifiers.Logistic(1).Fit(Column(x), [0, 1, 0, 1], cancellationToken: Token);
        Assert.InRange(model.Slopes[0], double.Epsilon, 1e-300);
        Assert.Equal([0, 1, 0, 1], model.PredictLabels(Column(x)));

        // This penalty is zero on the scale of the features, so only a gradient of zero gives a finite bound.
        double[] mirrored = [-Largest, Largest, -Largest, Largest];
        var level = Classifiers.Logistic(1e-40).Fit(Column(mirrored), [0, 1, 1, 0], cancellationToken: Token);
        Assert.Equal((0, 0.0, 0.0), (level.Iterations, level.Slopes[0], level.Intercept));

        // Here the penalty on the scaled slope is above the range of a double. No slope could change a probability.
        var tiny = Classifiers.Logistic(10).Fit(Column([1e-308, -1e-308, 5e-324, 0]), [1, 0, 1, 1], cancellationToken: Token);
        Assert.Equal(0, tiny.Slopes[0]);
        Assert.Equal(0.75, Assert.Single(tiny.PredictProbabilities(Column([1e-308]))), 1e-15);
    }

    // The distant row gets log odds far above 700, where the exponential of a step would overflow.
    [Fact]
    public void ARowFarFromTheOthersDoesNotStopTheFit()
    {
        double[] x = [1, 2, 3, 4, 5, 6, 1e5], y = [0, 0, 0, 1, 1, 1, 1];
        var model = Classifiers.Logistic(1e-6).Fit(Column(x), y, cancellationToken: Token);
        var without = Classifiers.Logistic(1e-6).Fit(Column(x[..6]), y[..6], cancellationToken: Token);
        Assert.True(model.PredictLogOdds(Column([1e5]))[0] > 1e6);
        Assert.Equal([1], model.PredictProbabilities(Column([1e5])));

        // A row that is certain to be positive has no say in where the others are divided.
        Assert.Equal(without.Slopes[0], model.Slopes[0], 1e-3);
        Assert.Equal(without.Intercept, model.Intercept, 1e-3);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(17)]
    public void OppositeFeaturesKeepTheInterceptWhenCenteringRoundsAwayTheMeans(int width)
    {
        // Identical columns have equal slopes, so the two opposite inputs leave just the intercept.
        // Subtracting the means of 1 first rounds both differences back to the inputs.
        var x = Tensor.Create(new double[2 * width], [2, width]);
        x[1, 0] = x[1, width - 1] = 2;
        var model = Classifiers.Logistic(1).Fit(x, [0, 1], cancellationToken: Token);
        Assert.Equal(model.Slopes[0], model.Slopes[^1]);
        Assert.True(model.Intercept < -0.5);
        var large = Math.ScaleB(1, 60);
        var query = Tensor.Create(new double[width], [1, width]);
        query[0, 0] = large;
        query[0, width - 1] = -large;
        Assert.Equal(model.Intercept, Assert.Single(model.PredictLogOdds(query)));
        Assert.Equal(0, Assert.Single(model.PredictLabels(query)));
    }

    [Fact]
    public void APredictionThatOverflowsOnTheWayIsExact()
    {
        // Slopes of about 10 make each product overflow. The two in the first row cancel, because the slopes are equal.
        var steep = Classifiers.Logistic(1e-9).Fit(Tensor.Create([-1.0, -1, 1, 1], [2, 2]), [0, 1], cancellationToken: Token);
        Assert.Equal(steep.Slopes[0], steep.Slopes[1]);
        Assert.True(steep.Slopes[0] > 5);
        var logOdds = steep.PredictLogOdds(Tensor.Create([1e308, -1e308, 1e308, 1e308, -1e308, -1e308], [3, 2]));
        Assert.Equal(steep.Intercept, logOdds[0], 1e-15);
        Assert.Equal([double.PositiveInfinity, double.NegativeInfinity], logOdds[1..]);
        Assert.Equal([1, 0], steep.PredictProbabilities(Tensor.Create([1e308, 1e308, -1e308, -1e308], [2, 2])));
    }

    [Fact]
    public void AStridedViewGivesTheSameModelAsItsCopy()
    {
        double[] padded = [1, 9, 2, 9, double.NaN, 0, 9, 1, 9, double.NaN, 3, 9, 1, 9, double.NaN, 2, 9, 5, 9, double.NaN];
        double[] targets = [0, 1, 1, 0];
        var view = new ReadOnlyTensorSpan<double>(padded, 0, [4, 2], [5, 2]);
        var plan = Classifiers.Logistic(0.1);
        var strided = plan.FitSpan(view, targets, cancellationToken: Token);
        var dense = Tensor.Create(new double[] { 1, 2, 0, 1, 3, 1, 2, 5 }, [4, 2]);
        var copy = plan.Fit(dense, targets, cancellationToken: Token);
        Assert.Equal(copy.Slopes, strided.Slopes);
        Assert.Equal(copy.Intercept, strided.Intercept);
        var output = new double[4];
        strided.PredictLogOddsInto(view, output);
        Assert.Equal(copy.PredictLogOdds(dense), output);
    }

    [Fact]
    public void AFitThatMissesItsToleranceFails()
    {
        double[] x = [1, 2, 3, 4, 5, 6], y = [0, 1, 0, 1, 0, 1];
        var limited = Assert.Throws<InvalidOperationException>(
            () => Classifiers.Logistic(1, maxIterations: 1).Fit(Column(x), y, cancellationToken: Token));
        Assert.StartsWith("The logistic fit did not reach its tolerance of 1E-08. The error bound was 0.", limited.Message,
            StringComparison.Ordinal);
        Assert.Contains(" at iteration 1.", limited.Message, StringComparison.Ordinal);

        // Rounding hides a bound this small.
        Assert.Throws<InvalidOperationException>(() => Classifiers.Logistic(1, tolerance: double.Epsilon)
            .Fit(Column([1, 2, 3, 4, 5, 7]), y, cancellationToken: Token));

        // The bound comes from the penalty alone, and a penalty of 1 is nothing beside features of this size.
        var random = new Pcg64Dxsm(27);
        double[] large = [.. Enumerable.Range(0, 60 * 8).Select(_ => 1e14 * random.NextDouble())];
        double[] labels = [.. Enumerable.Range(0, 60).Select(row => row % 2)];
        var unscaled = Tensor.Create(large, [60, 8]);
        var error = Assert.Throws<InvalidOperationException>(
            () => Classifiers.Logistic(1).Fit(unscaled, labels, cancellationToken: Token));
        Assert.Contains("Put the features on one scale", error.Message, StringComparison.Ordinal);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(1));
        Assert.InRange(plan.Fit(unscaled, labels, cancellationToken: Token).Model.ErrorBound, 0, 1e-8);

        var iterations = Classifiers.Logistic(1).Fit(Column(x), y, cancellationToken: Token).Iterations;
        var enough = Classifiers.Logistic(1, maxIterations: iterations).Fit(Column(x), y, cancellationToken: Token);
        Assert.Equal(iterations, enough.Iterations);
        Assert.Throws<InvalidOperationException>(
            () => Classifiers.Logistic(1, maxIterations: iterations - 1).Fit(Column(x), y, cancellationToken: Token));
    }

    [Fact]
    public void AFitGoesOnIfTheInterceptMovesTheBoundAboveTheTolerance()
    {
        // After one iteration, the gradient is small enough for a bound of 0.3. Moving the intercept to its best value then
        // raises the bound to 0.37.
        double[] x = [-1.15, 4.83, 1.64, -1.55, -0.77, -2.57, -2.64, -0.22, 0.91, -2.22, -4.03, -1.93, -3.52, 0.25];
        double[] y = [0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        var model = Classifiers.Logistic(0.286, tolerance: 0.3).Fit(Column(x), y, cancellationToken: Token);
        Assert.InRange(model.ErrorBound, 0, 0.3);
        Assert.InRange(model.Iterations, 2, 100);
    }

    [Fact]
    public void InvalidSettingsAreRefused()
    {
        foreach (var value in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("penalty", () => Classifiers.Logistic(value));
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Classifiers.Logistic(1, tolerance: value));
        }

        Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Classifiers.Logistic(1, tolerance: 1));
        Assert.Throws<ArgumentOutOfRangeException>("maxIterations", () => Classifiers.Logistic(1, maxIterations: 0));
        var plan = Classifiers.Logistic(2, new(3, 4), 0.5, 6);
        Assert.Equal((2, new LabelRule(3, 4), 0.5, 6), (plan.Penalty, plan.LabelRule, plan.Tolerance, plan.MaxIterations));
        Assert.Equal((1e-8, 10_000), (Classifiers.Logistic(1).Tolerance, Classifiers.Logistic(1).MaxIterations));
    }

    [Fact]
    public async Task CancellationStopsAFitThatHasStarted()
    {
        const int Rows = 50_000, Columns = 40;
        var random = new Pcg64Dxsm(444);
        double[] data = [.. Enumerable.Range(0, Rows * Columns).Select(_ => random.NextDouble())];
        double[] targets = [.. Enumerable.Range(0, Rows).Select(row => data[row * Columns] > 0.5 ? 1.0 : 0)];
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(100), token =>
            Assert.Throws<OperationCanceledException>(() => Classifiers.Logistic(1e-9, tolerance: 1e-15)
                .Fit(Tensor.Create(data, [Rows, Columns]), targets, cancellationToken: token)));
    }

    [Fact]
    public void ALargeMoveRetainsTheChangeInASmallLoss()
    {
        // At −40, log(1 + exp(x)) rounds to exp(x). At −160 it is negligible by comparison.
        var loss = Math.Exp(-40);
        Assert.Equal(-loss, LogisticLoss.Change([-40], [-120]), loss * 1e-14);
        Assert.Equal(loss, LogisticLoss.Change([-160], [120]), loss * 1e-14);
    }

    [Fact]
    public void ALargeMoveSurvivesRoundingOfALargeStartingLoss()
    {
        // The loss has slope 1 to double precision here, but adding 120 does not change the stored score.
        Assert.Equal(120, LogisticLoss.Change([Math.ScaleB(1, 60)], [120]));
    }

    [Fact]
    public void AChangeInTheLossKeepsItsDigits()
    {
        foreach (var entry in s_reference.GetProperty("loss_changes").EnumerateArray())
        {
            var (start, move, expected) = (entry[0].GetDouble(), entry[1].GetDouble(), entry[2].GetDouble());

            // From a start above zero, the calculation adds the move back at the end, which rounds to its size.
            // A change below about 1e-300 can become zero when the starting probability rounds to zero.
            var rounding = start > 0 && Math.Abs(move) <= LogisticLoss.LargeMove ? 5e-16 * Math.Abs(move) : 0;
            var limit = 4e-15 * Math.Abs(expected) + rounding + 1e-300;
            Assert.Equal(expected, LogisticLoss.Change([start], [move]), limit);
        }

        // Every element counts, on both sides of the end of a block.
        double[] starts = [.. Enumerable.Range(0, 600).Select(i => (i - 300) / 50.0)];
        double[] moves = [.. Enumerable.Range(0, 600).Select(i => (i % 7 - 3) / 2.0)];
        var sum = 0.0;
        for (var i = 0; i < starts.Length; i++)
        {
            sum += Math.Log(1 + Math.Exp(starts[i] + moves[i])) - Math.Log(1 + Math.Exp(starts[i]));
        }

        Assert.Equal(sum, LogisticLoss.Change(starts, moves), 1e-11);
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static (Tensor<double> Features, double[] Targets, double Penalty) Read(JsonElement problem)
    {
        var targets = ReferenceFile.Doubles(problem.GetProperty("targets"));
        var features = ReferenceFile.Doubles(problem.GetProperty("features"));
        return (Tensor.Create(features, [targets.Length, features.Length / targets.Length]), targets,
            problem.GetProperty("penalty").GetDouble());
    }

    private static double RootMeanSquare(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        TensorPrimitives.Distance(x, y) / Math.Sqrt(x.Length);
}
