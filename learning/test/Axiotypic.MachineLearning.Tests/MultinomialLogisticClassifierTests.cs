// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class MultinomialLogisticClassifierTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("multinomial.json");
    private static readonly JsonElement s_problems = s_reference.GetProperty("problems");
    private static readonly ClassLabels s_classes = new("A", "B", "C");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void FitsAndPredictsAnExampleSolvedByHand()
    {
        // Row k has a 1 in column k and belongs to class k, so the classes play the same part. The intercepts are zero, and
        // the slope is a for the class of a column and -a/2 for the other two. With a = (2/3) ln 2, the scores of a row
        // differ by ln 2. The probabilities are then 1/2, 1/4 and 1/4. The gradient for a slope of a is -(1 - 1/2), and the
        // penalty times a must balance it.
        var a = 2 * Math.Log(2) / 3;
        var plan = Classifiers.MultinomialLogistic(s_classes, 0.5 / a);
        var x = Tensor.Create(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, [3, 3]);
        var model = plan.Fit(x, ["A", "B", "C"], cancellationToken: Token);
        AssertClose([a, -a / 2, -a / 2, -a / 2, a, -a / 2, -a / 2, -a / 2, a], Values(model.Slopes), 1e-7);
        AssertClose([0, 0, 0], model.Intercepts, 1e-7);
        Assert.Equal((3, 0.5 / a, s_classes), (model.FeatureCount, model.Penalty, model.Classes));
        Assert.InRange(model.ErrorBound, 0, 1e-8);
        Assert.InRange(model.Iterations, 1, 10);
        AssertClose([0.5, 0.25, 0.25, 0.25, 0.5, 0.25, 0.25, 0.25, 0.5], Values(model.PredictProbabilities(x)), 3e-8);
        Assert.Equal(["A", "B", "C"], model.PredictLabels(x));

        // A row of twos in column B doubles the differences, so the odds are 4 to 1 to 1.
        var next = Tensor.Create(new double[] { 0, 2, 0 }, [1, 3]);
        AssertClose([1.0 / 6, 4.0 / 6, 1.0 / 6], Values(model.PredictProbabilities(next)), 6e-8);
        Assert.Equal([0, 3], model.PredictProbabilities(Tensor.Create(Array.Empty<double>(), [0, 3])).Lengths);
    }

    // The bound must hold for a loose tolerance, where the error is far larger than rounding, and for a strict one.
    [Theory]
    [MemberData(nameof(Problems))]
    public void TheErrorIsWithinTheReportedBound(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = Problem.Read(name);
        var rows = problem.Targets.Length;

        // A fit with no slopes would give every row the shares of the classes. That must be far outside the bounds.
        var baseline = Classifiers.ClassShares(problem.Classes).Fit(problem.Features, problem.Targets, cancellationToken: Token);
        Assert.True(RootMeanSquare(problem.Probabilities, baseline.PredictProbabilities(problem.Features)) > 0.05);

        var iterations = 0;
        var errors = new List<double>();
        foreach (var tolerance in (double[])[1e-1, 1e-4, 1e-8, 1e-12])
        {
            var model = Classifiers.MultinomialLogistic(problem.Classes, problem.Penalty, tolerance)
                .Fit(problem.Features, problem.Targets, cancellationToken: Token);
            Assert.InRange(model.ErrorBound, 0, tolerance);
            Assert.InRange(model.Iterations, iterations, 200);
            iterations = model.Iterations;

            // Allow for rounding in the probabilities.
            var probabilities = model.PredictProbabilities(problem.Features);
            errors.Add(RootMeanSquare(problem.Probabilities, probabilities));
            Assert.InRange(errors[^1], 0, model.ErrorBound + 1e-14);

            // The same argument bounds the slopes and the objective: ‖W − W*‖ ≤ 4 √(n / λ) × bound, and the objective is
            // at most ‖g‖² / (2λ) = 8 n × bound² above its lowest value.
            var bound = model.ErrorBound + 1e-14;
            var slopes = Values(model.Slopes);
            Assert.InRange(TensorPrimitives.Distance<double>(problem.Slopes, slopes), 0, 4 * Math.Sqrt(rows / problem.Penalty) * bound);
            var objective = rows * Metrics.MulticlassLogLoss(problem.Targets, probabilities, problem.Classes)
                + problem.Penalty / 2 * TensorPrimitives.SumOfSquares<double>(slopes);
            Assert.InRange(objective - problem.Objective, -1e-12 * problem.Objective, 8 * rows * bound * bound + 1e-12 * problem.Objective);

            // Nothing but this rule fixes the intercepts and the mean slope of each feature.
            AssertAddsUpToZero(model);
        }

        Assert.True(iterations > 1);
        Assert.True(errors[0] > 1e-6);
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void InterceptsMatchTheExactFit(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = Problem.Read(name);
        var model = Classifiers.MultinomialLogistic(problem.Classes, problem.Penalty, 1e-12)
            .Fit(problem.Features, problem.Targets, cancellationToken: Token);
        for (var k = 0; k < problem.Intercepts.Length; k++)
        {
            Assert.Equal(problem.Intercepts[k], model.Intercepts[k], 1e-6 * Math.Max(1, Math.Abs(problem.Intercepts[k])));
        }
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void HeldOutProbabilitiesMatchExactFits(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = Problem.Read(name);
        var plan = Classifiers.MultinomialLogistic(problem.Classes, problem.Penalty, 1e-11);
        var split = Splits.KFold(problem.Json.GetProperty("folds").GetInt32(), shuffle: false);
        var report = Validation.CrossValidate(new(ValidationScore.LogLoss), plan, problem.Features, problem.Targets, split,
            cancellationToken: Token);
        AssertClose(problem.Doubles("held_out"), Values(report.Probabilities), 1e-8);
        Assert.Equal(problem.Json.GetProperty("held_out_log_loss").GetDouble(),
            report.PooledScore, 1e-7);

        // Give each fold the scales of its own training rows.
        var expected = problem.Doubles("standardized_held_out");
        var (rows, columns, classes) = (problem.Targets.Length, (int)problem.Features.Lengths[1], plan.Classes.Count);
        var folds = problem.Json.GetProperty("folds").GetInt32();
        for (var fold = 0; fold < folds; fold++)
        {
            // The first folds get one row more if the rows do not divide evenly.
            var first = fold * (rows / folds) + Math.Min(fold, rows % folds);
            var end = first + rows / folds + (fold < rows % folds ? 1 : 0);
            var values = Values(problem.Features.AsReadOnlyTensorSpan());
            double[] held = values[(first * columns)..(end * columns)];
            double[] training = [.. values[..(first * columns)], .. values[(end * columns)..]];
            string[] labels = [.. problem.Targets[..first], .. problem.Targets[end..]];
            var x = Tensor.Create(training, [labels.Length, columns]);
            var scaler = Transforms.Standardize().Fit(x);
            var model = plan.Fit(scaler.Transform(x), labels, cancellationToken: Token);
            var probabilities = model.PredictProbabilities(scaler.Transform(Tensor.Create(held, [end - first, columns])));
            AssertClose(expected.AsSpan((first * classes)..(end * classes)), Values(probabilities), 1e-8);
        }
    }

    [Fact]
    public void DerivativesMatchCentralDifferences()
    {
        // The scaled slopes and the intercepts divided by √n have second derivatives of about 1. With steps of 1e-5, a
        // central difference is off by about 1e-10 from the third derivative, and by 1e-15 / 1e-5 = 1e-10 from rounding.
        const double Step = 1e-5, Tolerance = 2e-9;
        const int Rows = 20, Columns = 2;
        var random = new Pcg64Dxsm(7);
        double[] values = [.. Enumerable.Range(0, Rows * Columns).Select(_ => 3 * random.NextDouble())];
        int[] labels = [.. Enumerable.Range(0, Rows).Select(row => row * row % 3 == 0 ? row % 2 : 2)];
        Assert.Equal([0, 1, 2], labels.Distinct().Order());

        // The slopes. Each evaluation finds the best intercepts, and measures the loss from the first point.
        var solver = new MultinomialLogisticSolver(Tensor.Create(values, [Rows, Columns]).AsReadOnlyTensorSpan(), labels, 3,
            0.7, Token);
        double[] start = [.. Enumerable.Range(0, 3 * Columns).Select(_ => random.NextDouble() - 0.5)];
        Assert.InRange(solver.MoveBase(start), 1e-3, 1);
        double[] point = [.. start.Select(value => value + random.NextDouble() - 0.5)];
        double[] gradient = new double[point.Length], scratch = new double[point.Length];
        solver.Evaluate(point, gradient);
        for (var i = 0; i < point.Length; i++)
        {
            double[] above = [.. point], below = [.. point];
            above[i] += Step;
            below[i] -= Step;
            var difference = (solver.Evaluate(above, scratch) - solver.Evaluate(below, scratch)) / (above[i] - below[i]);
            Assert.True(Math.Abs(gradient[i]) > 1e-3);
            Assert.Equal(difference, gradient[i], Tolerance);
        }

        // The intercepts, away from their best values. Their derivatives are sums of residuals.
        double[] scores = [.. Enumerable.Range(0, 3 * Rows).Select(_ => 4 * random.NextDouble())];
        double[] probabilities = new double[scores.Length], residuals = new double[scores.Length];
        Softmax.ToProbabilities(scores, labels, probabilities, residuals);
        var total = 0.0;
        for (var k = 0; k < 3; k++)
        {
            double Loss(double step) => LossChange(scores, [.. scores.Select((_, i) => i / Rows == k ? step : 0)], labels);
            var derivative = residuals.AsSpan(k * Rows, Rows).ToArray().Sum();
            Assert.True(Math.Abs(derivative) > 1e-3);
            Assert.Equal((Loss(Step) - Loss(-Step)) / (2 * Step), derivative, Tolerance);
            total += derivative;
        }

        // Adding the same constant to every score of a row changes nothing.
        Assert.Equal(0, total, 1e-14);
    }

    [Fact]
    public void ProbabilitiesAndResidualsMatchTheLossInNumerics()
    {
        // More rows than one block, and scores that differ by up to 2,000.
        const int Rows = 600, Classes = 4;
        var random = new Pcg64Dxsm(9);
        double[] scores = [.. Enumerable.Range(0, Rows * Classes).Select(i => Math.Pow(10, i % 4) * (2 * random.NextDouble() - 1))];
        int[] labels = [.. Enumerable.Range(0, Rows).Select(row => row * 7 % 11 % Classes)];
        double[] probabilities = new double[scores.Length], residuals = new double[scores.Length];
        Softmax.ToProbabilities(scores, labels, probabilities, residuals);

        double[] byRow = [.. Enumerable.Range(0, scores.Length).Select(i => scores[i % Classes * Rows + i / Classes])];
        var expected = new double[scores.Length];
        Losses.CrossEntropyFromLogits(new ReadOnlyTensorSpan<double>(byRow, [Rows, Classes]), labels,
            new TensorSpan<double>(expected, [Rows, Classes]), LossReduction.Sum);
        for (var i = 0; i < expected.Length; i++)
        {
            var (row, k) = (i / Classes, i % Classes);
            Assert.Equal(expected[i], residuals[k * Rows + row], 1e-13 * Math.Abs(expected[i]) + 1e-300);
            Assert.Equal(expected[i] + (labels[row] == k ? 1 : 0), probabilities[k * Rows + row], 1e-15);
        }

        // A single row gives the same probabilities.
        for (var row = 0; row < Rows; row++)
        {
            var one = byRow.AsSpan(row * Classes, Classes);
            Softmax.ToProbabilities(one);
            for (var k = 0; k < Classes; k++)
            {
                Assert.Equal(probabilities[k * Rows + row], one[k], 1e-15);
            }
        }
    }

    // This needs about 140 iterations. With one scale for the slopes of every class, it needs about 600.
    [Fact]
    public void RareClassesNeedFewIterations()
    {
        const int Rows = 200, Columns = 20, Classes = 10;
        var random = new Pcg64Dxsm(12);
        double[] x = [.. Enumerable.Range(0, Rows * Columns).Select(i => (random.NextDouble() - 0.5) * (1 + i % Columns % 3))];
        string[] names = [.. Enumerable.Range(0, Classes).Select(k => $"class {k}")];

        // Three quarters of the rows are in the first two classes. The rarest has two.
        string[] y = [.. Enumerable.Range(0, Rows).Select(row => names[row < 9 ? Math.Min(9, 2 + row) : row % 4 != 0 ? row % 2 : 2 + row % 7])];
        var model = Classifiers.MultinomialLogistic(new(names), 0.01, maxIterations: 300)
            .Fit(Tensor.Create(x, [Rows, Columns]), y, cancellationToken: Token);
        Assert.InRange(model.ErrorBound, 0, 1e-8);
    }

    // As in SparseLogisticTests, the columns need factors that suit their scales. Some columns share one in the second case.
    [Theory]
    [InlineData(300, 30, 100)]
    [InlineData(60, 300, 400)]
    public void ColumnsOnDifferentScalesNeedFewIterations(int rows, int columns, int iterations)
    {
        var random = new Pcg64Dxsm(1225);
        double[] scales = [.. Enumerable.Range(0, columns).Select(_ => Math.Pow(10, 4 * random.NextDouble() - 2))];
        double[] data = [.. Enumerable.Range(0, rows * columns).Select(
            i => random.NextDouble() < 0.1 ? scales[i % columns] * (1 + random.NextDouble()) : 0)];
        string[] targets = [.. Enumerable.Range(0, rows).Select(row => s_classes.Labels[row % 3])];

        // A fit that needs more iterations throws.
        var model = Classifiers.MultinomialLogistic(s_classes, 0.1, maxIterations: iterations)
            .Fit(Tensor.Create(data, [rows, columns]), targets, cancellationToken: Token);
        Assert.InRange(model.ErrorBound, 0, 1e-8);
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void TheOrderOfTheClassesMovesOnlyTheColumns(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = Problem.Read(name);
        var reversed = new ClassLabels([.. problem.Classes.Labels.Reverse()]);
        var model = Classifiers.MultinomialLogistic(problem.Classes, problem.Penalty, 1e-11)
            .Fit(problem.Features, problem.Targets, cancellationToken: Token);
        var other = Classifiers.MultinomialLogistic(reversed, problem.Penalty, 1e-11)
            .Fit(problem.Features, problem.Targets, cancellationToken: Token);
        var probabilities = Values(model.PredictProbabilities(problem.Features));
        double[] moved = [.. probabilities.Chunk(problem.Classes.Count).SelectMany(row => row.Reverse())];
        AssertClose(moved, Values(other.PredictProbabilities(problem.Features)), 1e-9);
        Assert.Equal(model.PredictLabels(problem.Features), other.PredictLabels(problem.Features));
    }

    [Theory]
    [InlineData(1e-3)]
    [InlineData(1)]
    [InlineData(50)]
    public void TwoClassesGiveTheLogisticFitWithHalfThePenalty(double penalty)
    {
        var problem = Problem.Read("two classes");
        double[] numbers = [.. problem.Targets.Select(label => label == "class 1" ? 1.0 : 0)];
        var binary = Classifiers.Logistic(penalty / 2, tolerance: 1e-11).Fit(problem.Features, numbers, cancellationToken: Token);
        var model = Classifiers.MultinomialLogistic(problem.Classes, penalty, 1e-11)
            .Fit(problem.Features, problem.Targets, cancellationToken: Token);
        Assert.Equal(binary.Intercept, model.Intercepts[1] - model.Intercepts[0], 1e-6);
        for (var j = 0; j < model.FeatureCount; j++)
        {
            Assert.Equal(binary.Slopes[j], model.Slopes[1, j] - model.Slopes[0, j], 1e-6);
        }

        var probabilities = model.PredictProbabilities(problem.Features);
        AssertClose(binary.PredictProbabilities(problem.Features),
            [.. Enumerable.Range(0, numbers.Length).Select(row => probabilities[row, 1])], 1e-9);
    }

    // The smaller the penalty, the steeper the slopes. Without one they would be infinite.
    [Theory]
    [InlineData(100)]
    [InlineData(1)]
    [InlineData(1e-3)]
    [InlineData(1e-9)]
    [InlineData(1e-100)]
    public void ClassesThatPointsSeparateGiveFiniteSlopes(double penalty)
    {
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8, 9];
        string[] y = ["A", "A", "A", "B", "B", "B", "C", "C", "C"];
        var model = Classifiers.MultinomialLogistic(s_classes, penalty).Fit(Column(x), y, cancellationToken: Token);
        var steeper = Classifiers.MultinomialLogistic(s_classes, penalty / 10).Fit(Column(x), y, cancellationToken: Token);
        Assert.InRange(model.Slopes[2, 0], 1e-3, 1000);
        Assert.InRange(steeper.Slopes[2, 0], model.Slopes[2, 0] * 1.001, 1000);

        // The rows mirror each other around 5, which exchanges the first and the last class. A tiny penalty hardly
        // decides between slopes that are all steep.
        var tolerance = (penalty < 1e-6 ? 0.01 : 1e-6) * model.Slopes[2, 0];
        Assert.Equal(-model.Slopes[0, 0], model.Slopes[2, 0], tolerance);
        Assert.Equal(0, model.Slopes[1, 0], tolerance);
        if (penalty <= 1)
        {
            Assert.Equal(y, model.PredictLabels(Column(x)));
        }
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(0.1, 1)]
    [InlineData(double.MaxValue, 1e-40)] // The penalty is zero on the scale of the feature.
    public void OnlyConstantColumnsGiveTheSharesOfTheClasses(double constant, double penalty)
    {
        double[] x = [.. Enumerable.Repeat(constant, 8)];
        string[] y = ["C", "A", "C", "B", "C", "C", "B", "C"];
        var model = Classifiers.MultinomialLogistic(s_classes, penalty).Fit(Column(x), y, cancellationToken: Token);
        Assert.Equal((0, 0.0), (model.Iterations, model.ErrorBound));
        Assert.Equal([0, 0, 0], Values(model.Slopes));
        AssertClose([0.125, 0.25, 0.625], Values(model.PredictProbabilities(Column([9]))), 1e-15);
    }

    [Fact]
    public void ATieGoesToTheClassDeclaredFirst()
    {
        // A constant column decides nothing, so only the numbers of rows count, and B and C have two each.
        string[] y = ["C", "A", "B", "B", "C"];
        foreach (var (classes, first) in new[] { (s_classes, "B"), (new ClassLabels("C", "A", "B"), "C") })
        {
            var model = Classifiers.MultinomialLogistic(classes, 0.1).Fit(Column([3, 3, 3, 3, 3]), y, cancellationToken: Token);
            var query = Column([-1e300, 3, 4]);
            var probabilities = model.PredictProbabilities(query);
            Assert.Equal(probabilities[1, classes.IndexOf("B")], probabilities[1, classes.IndexOf("C")]);
            Assert.Equal([first, first, first], model.PredictLabels(query));
        }
    }

    [Fact]
    public void AClassWithOneRowAmongManyGetsASmallProbability()
    {
        var random = new Pcg64Dxsm(3);
        const int Rows = 3000;
        double[] x = [.. Enumerable.Range(0, Rows).Select(_ => random.NextDouble())];
        string[] y = [.. x.Select(value => value + random.NextDouble() > 1 ? "A" : "B")];
        y[17] = "C";
        var model = Classifiers.MultinomialLogistic(s_classes, 1).Fit(Column(x), y, cancellationToken: Token);
        var probabilities = model.PredictProbabilities(Column(x));

        // At the best intercepts, the probabilities of each class add up to its number of rows.
        var totals = new double[3];
        for (var row = 0; row < Rows; row++)
        {
            for (var k = 0; k < 3; k++)
            {
                Assert.InRange(probabilities[row, k], double.Epsilon, 1);
                totals[k] += probabilities[row, k];
            }
        }

        AssertClose([y.Count(label => label == "A"), y.Count(label => label == "B"), 1], totals, 1e-9);
        Assert.InRange(model.Iterations, 1, 50);
    }

    [Fact]
    public void ExtremeFeaturesGiveFiniteProbabilitiesThatAddUpToOne()
    {
        var problem = Problem.Read("classes that lines separate");
        var model = Classifiers.MultinomialLogistic(problem.Classes, 1e-9).Fit(problem.Features, problem.Targets,
            cancellationToken: Token);
        var random = new Pcg64Dxsm(5);
        double[] sizes = [0, 1, 1e3, 1e9, 1e16, 1e150, 1e300, double.MaxValue];
        double[] query = [.. sizes.SelectMany(size => Enumerable.Range(0, 40).Select(_ => size * (2 * random.NextDouble() - 1)))];
        var probabilities = Values(model.PredictProbabilities(Tensor.Create(query, [query.Length / 2, 2])));
        foreach (var row in probabilities.Chunk(3))
        {
            Assert.All(row, value => Assert.InRange(value, 0, 1));
            Assert.Equal(1, row.Sum(), 1e-15);
        }

        Assert.Contains(1, probabilities);
        Assert.Contains(0, probabilities);
    }

    [Fact]
    public void AScoreThatOverflowsOnTheWayIsExact()
    {
        // The two columns are equal, so their slopes are too, and opposite values cancel.
        double[] x = [-1, -1, 0, 0, 1, 1];
        var model = Classifiers.MultinomialLogistic(s_classes, 1e-9).Fit(Tensor.Create(x, [3, 2]), ["A", "B", "C"],
            cancellationToken: Token);
        Assert.True(model.Slopes[2, 0] > 5);
        Assert.Equal(model.Slopes[2, 0], model.Slopes[2, 1]);
        double[] query = [1e308, -1e308, 0, 0, 1e308, 1e308, -1e308, -1e308];
        var probabilities = Values(model.PredictProbabilities(Tensor.Create(query, [4, 2])));
        Assert.Equal(probabilities[3..6], probabilities[..3]);
        Assert.Equal([0, 0, 1, 1, 0, 0], probabilities[6..]);
        Assert.InRange(probabilities[1], 0.99, 1);
    }

    [Fact]
    public void ALargeOffsetInAColumnKeepsTheProbabilities()
    {
        // The features and their sums with the offset are exact.
        const double Offset = 1L << 40;
        double[] x = [0.125, 0.5, 0.75, 0.25, 1, 0.375, 0.625];
        string[] y = ["A", "B", "C", "A", "B", "C", "C"];
        var plan = Classifiers.MultinomialLogistic(s_classes, 1e-2);
        var model = plan.Fit(Column(x), y, cancellationToken: Token);
        double[] shifted = [.. x.Select(value => value + Offset)];
        var moved = plan.Fit(Column(shifted), y, cancellationToken: Token);
        AssertClose(Values(model.PredictProbabilities(Column(x))), Values(moved.PredictProbabilities(Column(shifted))), 1e-4);
    }

    [Theory]
    [InlineData(1e-150)]
    [InlineData(1e-5)]
    [InlineData(1e150)]
    public void MultiplyingAFeatureAndItsPenaltyToMatchKeepsTheProbabilities(double scale)
    {
        double[] x = [-1.7, 0.4, -0.3, 1.1, 0.8, -0.9];
        string[] y = ["A", "B", "C", "B", "C", "A"];
        var scaled = Column([.. x.Select(value => value * scale)]);
        var expected = Classifiers.MultinomialLogistic(s_classes, 0.5).Fit(Column(x), y, cancellationToken: Token);
        var model = Classifiers.MultinomialLogistic(s_classes, 0.5 * scale * scale).Fit(scaled, y, cancellationToken: Token);
        AssertClose(Values(expected.PredictProbabilities(Column(x))), Values(model.PredictProbabilities(scaled)), 1e-8);
    }

    [Fact]
    public void ARowFarFromTheOthersDoesNotStopTheFit()
    {
        double[] x = [1, 2, 3, 4, 5, 6, 1e5];
        string[] y = ["A", "A", "B", "B", "C", "C", "C"];
        var model = Classifiers.MultinomialLogistic(s_classes, 1e-6).Fit(Column(x), y, cancellationToken: Token);
        var without = Classifiers.MultinomialLogistic(s_classes, 1e-6).Fit(Column(x[..6]), y[..6], cancellationToken: Token);

        // A row that is certain to be in class C has no say in where the others are divided.
        AssertClose(Values(without.PredictProbabilities(Column(x[..6]))), Values(model.PredictProbabilities(Column(x[..6]))), 1e-6);
        Assert.Equal([0, 0, 1], Values(model.PredictProbabilities(Column([1e5]))));
    }

    // If rounding stops a fit with more columns than half the rows, the solver gives every column a factor of its own and goes
    // on from the same slopes. The error bound does not depend on the factors, so it must stay the same.
    [Theory]
    [InlineData(12, 30, true)]
    [InlineData(30, 12, false)] // Here every column has its own factor from the start.
    public void GivingEachColumnItsOwnFactorKeepsTheSlopes(int rows, int columns, bool shared)
    {
        var random = new Pcg64Dxsm(21);
        double[] x = [.. Enumerable.Range(0, rows * columns).Select(
            i => Math.Pow(10, i % columns % 5 - 2) * (random.NextDouble() - 0.5))];

        // Seven tenths of the rows are in the first class, so the classes have different factors too.
        int[] labels = [.. Enumerable.Range(0, rows).Select(row => row % 10 < 7 ? 0 : row % 10 == 9 ? 2 : 1)];
        var solver = new MultinomialLogisticSolver(Tensor.Create(x, [rows, columns]).AsReadOnlyTensorSpan(), labels, 3, 0.3, Token);
        double[] point = [.. Enumerable.Range(0, 3 * columns).Select(_ => random.NextDouble() - 0.5)];
        double[] start = [.. point];
        var bound = solver.MoveBase(point);
        Assert.InRange(bound, 0.01, 100);
        Assert.Equal(shared, solver.SeparateFactors(point));
        Assert.Equal(shared, !start.SequenceEqual(point));
        Assert.Equal(bound, solver.MoveBase(point), 1e-11 * bound);

        // There is nothing left to separate.
        Assert.False(solver.SeparateFactors(point));
    }

    // Steep slopes can make the far row certain of the wrong class. If the search for the intercepts starts there, every
    // second derivative is exactly zero. Newton's method then has no step, although the best intercepts are far away.
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TheBestInterceptsDoNotDependOnWhereTheSearchStarts(int sign)
    {
        const int Points = 100;
        double[] x = [1, 2, 3, 4, 5, 6, 1e5];
        int[] labels = [0, 0, 1, 1, 2, 2, 2];
        MultinomialLogisticSolver Create()
        {
            var solver = new MultinomialLogisticSolver(Tensor.Create(x, [7, 1]).AsReadOnlyTensorSpan(), labels, 3, 1e-6, Token);
            Assert.InRange(solver.MoveBase(new double[3]), 0, double.MaxValue);
            return solver;
        }

        // Each evaluation starts from the intercepts of the one before, so the first solver never has far to go.
        var (steady, scratch) = (Create(), new double[3]);
        for (var i = 1; i <= Points; i++)
        {
            double[] point = [-50.0 * sign * i, 20.0 * sign * i, 30.0 * sign * i];
            var expected = steady.Evaluate(point, scratch);
            Assert.Equal(expected, Create().Evaluate(point, scratch), 1e-9 * Math.Max(1, Math.Abs(expected)));
        }
    }

    [Fact]
    public void AStridedViewGivesTheSameModelAsItsCopy()
    {
        double[] padded = [1, 9, 2, 9, double.NaN, 0, 9, 1, 9, double.NaN, 3, 9, 1, 9, double.NaN, 2, 9, 5, 9, double.NaN];
        string[] y = ["A", "B", "C", "A"];
        var view = new ReadOnlyTensorSpan<double>(padded, 0, [4, 2], [5, 2]);
        var plan = Classifiers.MultinomialLogistic(s_classes, 0.1);
        var strided = plan.FitSpan(view, y, cancellationToken: Token);
        var dense = Tensor.Create(new double[] { 1, 2, 0, 1, 3, 1, 2, 5 }, [4, 2]);
        var copy = plan.Fit(dense, y, cancellationToken: Token);
        Assert.Equal(Values(copy.Slopes), Values(strided.Slopes));
        Assert.Equal(copy.Intercepts, strided.Intercepts);
        var output = new double[12];
        strided.PredictProbabilitiesInto(view, output);
        Assert.Equal(Values(copy.PredictProbabilities(dense)), output);
    }

    [Fact]
    public void AFitThatMissesItsToleranceFails()
    {
        double[] x = [1, 2, 3, 4, 5, 6];
        string[] y = ["A", "C", "B", "A", "B", "C"];
        var limited = Assert.Throws<InvalidOperationException>(
            () => Classifiers.MultinomialLogistic(s_classes, 1, maxIterations: 1).Fit(Column(x), y, cancellationToken: Token));
        Assert.StartsWith("The multinomial logistic fit did not reach its tolerance of 1E-08. The error bound was 0.", limited.Message,
            StringComparison.Ordinal);
        Assert.Contains(" at iteration 1.", limited.Message, StringComparison.Ordinal);

        // Rounding hides a bound this small.
        Assert.Throws<InvalidOperationException>(() => Classifiers.MultinomialLogistic(s_classes, 1, double.Epsilon)
            .Fit(Column([1, 2, 3, 4, 5, 7]), y, cancellationToken: Token));

        var iterations = Classifiers.MultinomialLogistic(s_classes, 1).Fit(Column(x), y, cancellationToken: Token).Iterations;
        var enough = Classifiers.MultinomialLogistic(s_classes, 1, maxIterations: iterations).Fit(Column(x), y, cancellationToken: Token);
        Assert.Equal(iterations, enough.Iterations);
        Assert.Throws<InvalidOperationException>(() => Classifiers.MultinomialLogistic(s_classes, 1, maxIterations: iterations - 1)
            .Fit(Column(x), y, cancellationToken: Token));
    }

    [Fact]
    public void InvalidSettingsAndInputsAreRefused()
    {
        foreach (var value in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("penalty", () => Classifiers.MultinomialLogistic(s_classes, value));
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Classifiers.MultinomialLogistic(s_classes, 1, value));
        }

        Assert.Throws<ArgumentNullException>("classes", () => Classifiers.MultinomialLogistic(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Classifiers.MultinomialLogistic(s_classes, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("maxIterations", () => Classifiers.MultinomialLogistic(s_classes, 1, 0.1, 0));
        var plan = Classifiers.MultinomialLogistic(s_classes, 2, 0.5, 6);
        Assert.Equal((s_classes, 2, 0.5, 6), (plan.Classes, plan.Penalty, plan.Tolerance, plan.MaxIterations));
        var usual = Classifiers.MultinomialLogistic(s_classes, 1);
        Assert.Equal((1e-8, 10_000), (usual.Tolerance, usual.MaxIterations));

        string[] y = ["A", "B", "C"];
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2, 3]), ["A", "B", "B"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2, 3]), ["A", "B", "D"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Column([1, 2]), y, cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Column([1, double.NaN, 3]), y, cancellationToken: Token));
        Assert.False(plan.AcceptsWeights);
        Assert.Throws<NotSupportedException>(() => plan.FitWeighted(Column([1, 2, 3]), y, [1, 2, 1], cancellationToken: Token));
        var model = plan.Fit(Column([1, 2, 3]), y, cancellationToken: Token);
        Assert.Throws<ArgumentException>("features", () => model.PredictProbabilities(Tensor.Create([1.0, 2], [1, 2])));
        Assert.Throws<ArgumentException>("features", () => model.PredictProbabilities(Column([double.PositiveInfinity])));
    }

    [Fact]
    public async Task CancellationStopsAFitThatHasStarted()
    {
        const int Rows = 30_000, Columns = 30;
        var random = new Pcg64Dxsm(444);
        double[] data = [.. Enumerable.Range(0, Rows * Columns).Select(_ => random.NextDouble())];
        string[] targets = [.. Enumerable.Range(0, Rows).Select(row => s_classes.Labels[(int)(3 * data[row * Columns])])];
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(100), token =>
            Assert.Throws<OperationCanceledException>(() => Classifiers.MultinomialLogistic(s_classes, 1e-9, 1e-15)
                .Fit(Tensor.Create(data, [Rows, Columns]), targets, cancellationToken: token)));
    }

    [Fact]
    public void AChangeInTheLossKeepsItsDigits()
    {
        foreach (var entry in s_reference.GetProperty("loss_changes").EnumerateArray())
        {
            double[] start = ReferenceFile.Doubles(entry[0]), move = ReferenceFile.Doubles(entry[1]);
            var (label, expected) = (entry[2].GetInt32(), entry[3].GetDouble());

            // The calculation adds and subtracts the moves, which rounds to their size.
            var limit = 1e-15 * (Math.Abs(expected) + move.Max(Math.Abs)) + 1e-300;
            Assert.Equal(expected, LossChange(start, move, [label]), limit);
        }

        // Every row counts, on both sides of the end of a block.
        const int Rows = 600;
        double[] starts = [.. Enumerable.Range(0, 3 * Rows).Select(i => i * 7919 % 101 / 20.0)];
        double[] moves = [.. Enumerable.Range(0, 3 * Rows).Select(i => (i % 7 - 3) / 2.0)];
        int[] labels = [.. Enumerable.Range(0, Rows).Select(row => row * 5 % 3)];
        var sum = 0.0;
        for (var row = 0; row < Rows; row++)
        {
            double[] before = [starts[row], starts[Rows + row], starts[2 * Rows + row]];
            double[] after = [.. before.Select((score, k) => score + moves[k * Rows + row])];
            sum += Math.Log(after.Sum(Math.Exp)) - after[labels[row]] - Math.Log(before.Sum(Math.Exp)) + before[labels[row]];
        }

        Assert.Equal(sum, LossChange(starts, moves, labels), 1e-11);
    }

    private static double LossChange(double[] starts, double[] moves, int[] labels)
    {
        var rows = labels.Length;
        var probabilities = new double[starts.Length];
        var likeliest = new int[rows];
        for (var row = 0; row < rows; row++)
        {
            double[] scores = [.. Enumerable.Range(0, starts.Length / rows).Select(k => starts[k * rows + row])];
            likeliest[row] = TensorPrimitives.IndexOfMax<double>(scores);
            Softmax.ToProbabilities(scores);
            for (var k = 0; k < scores.Length; k++)
            {
                probabilities[k * rows + row] = scores[k];
            }
        }

        return Softmax.LossChange(starts, probabilities, moves, labels, likeliest);
    }

    private static void AssertAddsUpToZero(MultinomialLogisticClassificationModel model)
    {
        var slopes = Values(model.Slopes);
        for (var j = 0; j < model.FeatureCount; j++)
        {
            double[] column = [.. Enumerable.Range(0, model.Classes.Count).Select(k => slopes[k * model.FeatureCount + j])];
            Assert.Equal(0, column.Sum(), 1e-15 * column.Sum(Math.Abs));
        }

        var size = model.Intercepts.ToArray().Sum(Math.Abs);
        Assert.Equal(0, model.Intercepts.ToArray().Sum(), 1e-13 * Math.Max(1, size));
    }

    private static void AssertClose(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance);
        }
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    // The root mean square over the rows of half the sum of the absolute differences.
    private static double RootMeanSquare(double[] exact, Tensor<double> probabilities)
    {
        var values = Values(probabilities.AsReadOnlyTensorSpan());
        var classes = (int)probabilities.Lengths[1];
        Assert.Equal(exact.Length, values.Length);
        var distances = exact.Zip(values, (a, b) => Math.Abs(a - b)).Chunk(classes).Select(row => row.Sum() / 2);
        return Math.Sqrt(distances.Average(distance => distance * distance));
    }

    private static double[] Values(ReadOnlyTensorSpan<double> matrix)
    {
        var values = new double[matrix.FlattenedLength];
        matrix.FlattenTo(values);
        return values;
    }

    private sealed record Problem(Tensor<double> Features, string[] Targets, ClassLabels Classes, double Penalty,
        double[] Intercepts, double[] Slopes, double[] Probabilities, double Objective, JsonElement Json)
    {
        internal double[] Doubles(string property) => ReferenceFile.Doubles(Json.GetProperty(property));

        internal static Problem Read(string name)
        {
            var json = ReferenceFile.Find(s_problems, name);
            double[] Doubles(string property) => ReferenceFile.Doubles(json.GetProperty(property));
            var classes = new ClassLabels([.. Enumerable.Range(0, json.GetProperty("classes").GetInt32()).Select(k => $"class {k}")]);
            string[] targets = [.. json.GetProperty("targets").EnumerateArray().Select(target => classes.Labels[target.GetInt32()])];
            var features = Tensor.Create(Doubles("features"), [targets.Length, json.GetProperty("columns").GetInt32()]);
            return new(features, targets, classes, json.GetProperty("penalty").GetDouble(), Doubles("intercepts"),
                Doubles("slopes"), Doubles("probabilities"), json.GetProperty("objective").GetDouble(), json);
        }
    }
}
