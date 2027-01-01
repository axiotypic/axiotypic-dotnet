// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.MultinomialProblem;

namespace Axiotypic.MachineLearning;

// MultinomialLogisticClassifierTests covers what does not depend on the kind of features, such as the settings.
public sealed class SparseMultinomialLogisticTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");

    public static TheoryData<string> Problems => Names;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void FitsAndPredictsAnExampleSolvedByHand()
    {
        // MultinomialLogisticClassifierTests explains the numbers. Most entries of this matrix are zero.
        var a = 2 * Math.Log(2) / 3;
        var x = SparseMatrix.FromCoordinates<double>(3, 3, [0, 1, 2], [0, 1, 2], [1, 1, 1]);
        var model = Classifiers.MultinomialLogistic(s_classes, 0.5 / a).Fit(x, ["A", "B", "C"], cancellationToken: Token);
        AssertClose([a, -a / 2, -a / 2, -a / 2, a, -a / 2, -a / 2, -a / 2, a], Values(model.Slopes), 1e-7);
        AssertClose([0, 0, 0], model.Intercepts, 1e-7);
        Assert.Equal((3, 0.5 / a, s_classes), (model.FeatureCount, model.Penalty, model.Classes));
        AssertClose([0.5, 0.25, 0.25, 0.25, 0.5, 0.25, 0.25, 0.25, 0.5], Values(model.PredictProbabilities(x)), 3e-8);
        Assert.Equal(["A", "B", "C"], model.PredictLabels(x));

        // A two in column B doubles the differences, so the odds are 4 to 1 to 1. A row with no entries has equal odds.
        var next = SparseMatrix.FromCoordinates<double>(2, 3, [0], [1], [2]);
        AssertClose([1.0 / 6, 4.0 / 6, 1.0 / 6, 1.0 / 3, 1.0 / 3, 1.0 / 3], Values(model.PredictProbabilities(next)), 6e-8);
        var none = SparseMatrix.FromCoordinates<double>(0, 3, [], [], []);
        Assert.Equal([0, 3], model.PredictProbabilities(none).Lengths);
        Assert.Empty(model.PredictLabels(none));
    }

    // The bound must hold for a loose tolerance, where the error is far larger than rounding, and for a strict one.
    [Theory]
    [MemberData(nameof(Problems))]
    public void TheErrorIsWithinTheReportedBound(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = Read(name);
        var features = SparseMatrix.FromDense(problem.Features.AsReadOnlyTensorSpan());
        var rows = problem.Targets.Length;
        var iterations = 0;
        foreach (var tolerance in (double[])[1e-1, 1e-4, 1e-8, 1e-12])
        {
            var model = Classifiers.MultinomialLogistic(problem.Classes, problem.Penalty, tolerance)
                .Fit(features, problem.Targets, cancellationToken: Token);
            Assert.InRange(model.ErrorBound, 0, tolerance);
            Assert.InRange(model.Iterations, iterations, 200);
            iterations = model.Iterations;

            // Allow for rounding. The dense test explains these limits.
            var bound = model.ErrorBound + 1e-14;
            var probabilities = model.PredictProbabilities(features);
            var slopes = Values(model.Slopes);
            Assert.InRange(RootMeanSquare(problem.Probabilities, probabilities), 0, bound);
            Assert.InRange(TensorPrimitives.Distance<double>(problem.Slopes, slopes), 0,
                4 * Math.Sqrt(rows / problem.Penalty) * bound);
            var objective = rows * Metrics.MulticlassLogLoss(problem.Targets, probabilities, problem.Classes)
                + problem.Penalty / 2 * TensorPrimitives.SumOfSquares<double>(slopes);
            Assert.InRange(objective - problem.Objective, -1e-12 * problem.Objective,
                8 * rows * bound * bound + 1e-12 * problem.Objective);
        }

        Assert.True(iterations > 1);
    }

    [Fact]
    public void DenseAndSparseFeaturesGiveTheSamePredictions()
    {
        var random = new Pcg64Dxsm(1489);
        var labelsCompared = 0;
        foreach (var (rows, columns) in ((int, int)[])[(3, 3), (9, 4), (4, 9), (40, 12), (12, 40), (50, 200)])
        {
            var data = MixedColumns(random, rows, columns);
            string[] targets = [.. Enumerable.Range(0, rows).Select(row => s_classes.Labels[row < 3 ? row : (int)(3 * random.NextDouble())])];
            var (dense, sparse) = (Tensor.Create(data, [rows, columns]), Sparse(data, columns));
            foreach (var penalty in (double[])[0.01, 1, 100])
            {
                var plan = Classifiers.MultinomialLogistic(s_classes, penalty);
                var fromDense = plan.Fit(dense, targets, cancellationToken: Token);
                var fromSparse = plan.Fit(sparse, targets, cancellationToken: Token);

                // Each fit is within its bound of the exact one.
                var expected = Values(fromDense.PredictProbabilities(dense));
                var actual = fromSparse.PredictProbabilities(sparse);
                var bound = fromDense.ErrorBound + fromSparse.ErrorBound + 1e-13;
                Assert.InRange(RootMeanSquare(expected, actual), 0, bound);
                var loss = Metrics.MulticlassLogLoss(targets, fromDense.PredictProbabilities(dense), s_classes);
                Assert.Equal(loss, Metrics.MulticlassLogLoss(targets, actual, s_classes), 1e-6);

                // The labels agree wherever the two largest probabilities differ by more than the fits can.
                var (labels, others) = (fromDense.PredictLabels(dense), fromSparse.PredictLabels(sparse));
                foreach (var (row, probabilities) in expected.Chunk(3).Index())
                {
                    double[] sorted = [.. probabilities.OrderDescending()];
                    if (sorted[0] - sorted[1] > 2 * Math.Sqrt(rows) * bound)
                    {
                        Assert.Equal(labels[row], others[row]);
                        labelsCompared++;
                    }
                }

                // A model accepts either kind of features, and only rounding can differ.
                AssertClose(expected, Values(fromDense.PredictProbabilities(sparse)), 1e-13);
                AssertClose(Values(fromSparse.PredictProbabilities(dense)), Values(actual), 1e-13);
                Assert.Equal(labels, fromDense.PredictLabels(sparse));
                Assert.Equal(others, fromSparse.PredictLabels(dense));
            }
        }

        Assert.InRange(labelsCompared, 300, 354);
    }

    // The scaled slopes have second derivatives of about 1. With steps of 1e-5, a central difference is off by about 1e-10
    // from the third derivative, and by 1e-15 / 1e-5 = 1e-10 from rounding.
    [Fact]
    public void DerivativesMatchCentralDifferences()
    {
        const double Step = 1e-5, Tolerance = 2e-9;
        const int Rows = 24, Columns = 5;
        var random = new Pcg64Dxsm(7);
        double[] values = [.. Enumerable.Range(0, Rows * Columns).Select(i => (i / Columns, i % Columns) switch
        {
            // The first row and the third column are empty. The last column is far from zero, so the solver subtracts its mean
            // and fills in its one zero.
            (0 or 1, not 4) or (_, 2) or (0, 4) => 0,
            (_, 4) => 50 + random.NextDouble(),
            _ => random.NextDouble() < 0.6 ? 0 : 3 * random.NextDouble(),
        })];

        // One row is in the last class.
        int[] labels = [.. Enumerable.Range(0, Rows).Select(row => row == 9 ? 2 : row * row % 3)];
        Assert.Equal([0, 1, 2], labels.Distinct().Order());
        Assert.Equal(9, Array.IndexOf(labels, 2));
        var solver = new MultinomialLogisticSolver(Sparse(values, Columns), labels, 3, 0.7, Token);
        var dense = new MultinomialLogisticSolver(new ReadOnlyTensorSpan<double>(values, [Rows, Columns]), labels, 3, 0.7, Token);
        double[] start = [.. Enumerable.Range(0, 3 * Columns).Select(_ => random.NextDouble() - 0.5)];
        var bound = solver.MoveBase(start);
        Assert.InRange(bound, 0.01, 100);
        Assert.Equal(bound, dense.MoveBase(start), 1e-12);
        double[] point = [.. start.Select(value => value + random.NextDouble() - 0.5)];
        double[] gradient = new double[point.Length], other = new double[point.Length], scratch = new double[point.Length];
        Assert.Equal(solver.Evaluate(point, gradient), dense.Evaluate(point, other), 1e-12);
        AssertClose(other, gradient, 1e-12);
        for (var i = 0; i < point.Length; i++)
        {
            double[] above = [.. point], below = [.. point];
            above[i] += Step;
            below[i] -= Step;
            var difference = (solver.Evaluate(above, scratch) - solver.Evaluate(below, scratch)) / (above[i] - below[i]);
            Assert.Equal(difference, gradient[i], Tolerance);

            // Only the penalty acts on a column with no entries.
            Assert.True(Math.Abs(gradient[i]) > 1e-4);
        }
    }

    [Fact]
    public void AnEmptyRowAnUnusedColumnAndARareClassGiveTheDenseFit()
    {
        const int Rows = 200, Columns = 6;
        var random = new Pcg64Dxsm(11);
        var data = new double[Rows * Columns];
        var targets = new string[Rows];
        for (var row = 0; row < Rows; row++)
        {
            // Row 0 and column 5 have no entries. Only row 17 is in class C.
            for (var j = 0; j < Columns - 1 && row > 0; j++)
            {
                data[row * Columns + j] = random.NextDouble() < 0.25 ? 1 + random.NextDouble() : 0;
            }

            targets[row] = row == 17 ? "C" : data[row * Columns] + random.NextDouble() > 0.9 ? "A" : "B";
        }

        var plan = Classifiers.MultinomialLogistic(s_classes, 0.1, 1e-10);
        var features = Sparse(data, Columns);
        var model = plan.Fit(features, targets, cancellationToken: Token);
        var probabilities = model.PredictProbabilities(features);
        var dense = Tensor.Create(data, [Rows, Columns]);
        AssertClose(Values(plan.Fit(dense, targets, cancellationToken: Token).PredictProbabilities(dense)),
            Values(probabilities), 1e-7);
        for (var k = 0; k < 3; k++)
        {
            Assert.Equal(0, model.Slopes[k, Columns - 1]);
            Assert.NotEqual(0, model.Slopes[k, 0]);

            // At the best intercepts, the probabilities of each class add up to its number of rows.
            var label = s_classes.Labels[k];
            Assert.Equal(targets.Count(target => target == label),
                Enumerable.Range(0, Rows).Sum(row => probabilities[row, k]), 1e-9);
        }

        // The scores of an empty row are the intercepts.
        double[] scores = [.. model.Intercepts];
        Softmax.ToProbabilities(scores);
        AssertClose(scores, Values(probabilities).AsSpan(0, 3), 1e-15);

        // A value in the unused column changes nothing.
        var used = SparseMatrix.FromCoordinates<double>(1, Columns, [0], [Columns - 1], [1e300]);
        Assert.Equal(Values(probabilities)[..3], Values(model.PredictProbabilities(used)));
    }

    [Fact]
    public void AStoredZeroMeansTheSameAsNoEntry()
    {
        var features = SparseMatrix.FromCoordinates<double>(6, 2, [0, 1, 2, 3, 5], [0, 1, 0, 1, 0], [1, 2, 3, 1, 2]);
        var padded = SparseMatrix.FromCoordinates<double>(6, 2, [0, 0, 1, 2, 3, 4, 4, 5], [0, 1, 1, 0, 1, 0, 1, 0],
            [1, 0, 2, 3, 1, 0, 0, 2]);
        string[] targets = ["A", "B", "C", "A", "B", "C"];
        var plan = Classifiers.MultinomialLogistic(s_classes, 0.3);
        var (model, other) = (plan.Fit(features, targets, cancellationToken: Token), plan.Fit(padded, targets, cancellationToken: Token));
        AssertClose(Values(model.PredictProbabilities(features)), Values(other.PredictProbabilities(padded)), 1e-7);
        Assert.Equal(Values(model.PredictProbabilities(features)), Values(model.PredictProbabilities(padded)));
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void TheOrderOfTheClassesMovesOnlyTheColumns(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = Read(name);
        var features = SparseMatrix.FromDense(problem.Features.AsReadOnlyTensorSpan());
        var reversed = new ClassLabels([.. problem.Classes.Labels.Reverse()]);
        var expected = Values(Classifiers.MultinomialLogistic(problem.Classes, problem.Penalty, 1e-10)
            .Fit(features, problem.Targets, cancellationToken: Token).PredictProbabilities(features));
        var actual = Values(Classifiers.MultinomialLogistic(reversed, problem.Penalty, 1e-10)
            .Fit(features, problem.Targets, cancellationToken: Token).PredictProbabilities(features));
        AssertClose(expected, [.. actual.Chunk(problem.Classes.Count).SelectMany(row => row.Reverse())], 1e-8);
    }

    [Fact]
    public void ALargeOffsetInAColumnKeepsTheProbabilities()
    {
        // The features and their sums with the offset are exact. The products of the slopes and the offset nearly cancel
        // the intercepts, so an ordinary sum would lose about 12 digits of the scores.
        const double Offset = 1L << 40;
        double[] x = [0.125, 0.5, 0.75, 0.25, 1, 0.375, 0.625];
        string[] y = ["A", "B", "C", "A", "B", "C", "C"];
        double[] shifted = [.. x.Select(value => value + Offset)];
        var model = Classifiers.MultinomialLogistic(s_classes, 1e-2).Fit(Sparse(shifted, 1), y, cancellationToken: Token);
        var probabilities = Values(model.PredictProbabilities(Sparse(shifted, 1)));
        AssertClose(Values(model.PredictProbabilities(Tensor.Create(shifted, [7, 1]))), probabilities, 1e-15);
        Assert.Equal(7, probabilities.Chunk(3).Select(row => row[0]).Distinct().Count());
    }

    [Fact]
    public void ATieGoesToTheClassDeclaredFirst()
    {
        // A column with no entries decides nothing, so only the numbers of rows count, and B and C have two each.
        string[] y = ["C", "A", "B", "B", "C"];
        var nothing = SparseMatrix.FromCoordinates<double>(5, 1, [], [], []);
        var query = SparseMatrix.FromCoordinates<double>(3, 1, [0, 1], [0, 0], [-1e300, 3]);
        foreach (var (classes, first) in new[] { (s_classes, "B"), (new ClassLabels("C", "A", "B"), "C") })
        {
            var model = Classifiers.MultinomialLogistic(classes, 0.1).Fit(nothing, y, cancellationToken: Token);
            var probabilities = model.PredictProbabilities(query);
            Assert.Equal(probabilities[1, classes.IndexOf("B")], probabilities[1, classes.IndexOf("C")]);
            Assert.Equal([first, first, first], model.PredictLabels(query));
        }
    }

    [Fact]
    public void AScoreThatOverflowsOnTheWayIsExact()
    {
        // The two columns are equal, so their slopes are too, and opposite values cancel.
        var model = Classifiers.MultinomialLogistic(s_classes, 1e-9).Fit(Sparse([-1, -1, 0, 0, 1, 1], 2), ["A", "B", "C"],
            cancellationToken: Token);
        Assert.True(model.Slopes[2, 0] > 5);
        Assert.Equal(model.Slopes[2, 0], model.Slopes[2, 1]);
        double[] query = [1e308, -1e308, 0, 0, 1e308, 1e308, -1e308, -1e308];
        var probabilities = Values(model.PredictProbabilities(Sparse(query, 2)));
        Assert.Equal(probabilities[3..6], probabilities[..3]);
        Assert.Equal([0, 0, 1, 1, 0, 0], probabilities[6..]);
        Assert.InRange(probabilities[1], 0.99, 1);
    }

    [Fact]
    public void AnInterceptThatTwoDoublesCannotHoldIsExact()
    {
        // The features equal the centers, so the scores are −1 and 1. Two doubles hold the terms 2¹²⁰ and 2⁶⁰ of the
        // intercepts, but not the 1, which decides the label.
        double[] centers = [Math.ScaleB(1, 120), Math.ScaleB(1, 60)];
        var original = new MultinomialLogisticClassificationModel(new("A", "B"), [-1, 1], centers, [1, 1, -1, -1], 1, 0, 0);
        using var file = new MemoryStream();
        original.Save(file);
        file.Position = 0;
        var loaded = MultinomialLogisticClassificationModel.Load(file);
        var likely = 1 / (1 + Math.Exp(-2));
        foreach (var model in new[] { original, loaded })
        {
            AssertClose([1 - likely, likely], Values(model.PredictProbabilities(Tensor.Create(centers, [1, 2]))), 1e-15);
            AssertClose([1 - likely, likely], Values(model.PredictProbabilities(Sparse(centers, 2))), 1e-15);
            Assert.Equal(["B"], model.PredictLabels(Sparse(centers, 2)));
        }
    }

    [Fact]
    public void ExactScoresDoNotAllocateForEachProduct()
    {
        // Two blocks of 256 stored values cancel. Only the last entry decides the label.
        const int Columns = 1025;
        var row = new double[Columns];
        for (var i = 0; i < Columns - 1; i += 2)
        {
            row[i] = Math.ScaleB(i < 512 ? 1 : -1, 120);
        }

        row[^1] = 1;
        var slopes = new double[2 * Columns];
        Array.Fill(slopes, -1, 0, Columns);
        Array.Fill(slopes, 1, Columns, Columns);
        var model = new MultinomialLogisticClassificationModel(new("A", "B"), [0, 0], new double[Columns], slopes,
            1, 0, 0);
        var dense = Tensor.Create(row, [1, Columns]);
        var sparse = Sparse(row, Columns);
        var likely = 1 / (1 + Math.Exp(-2));
        AssertClose([1 - likely, likely], Values(model.PredictProbabilities(dense)), 1e-15);
        AssertClose([1 - likely, likely], Values(model.PredictProbabilities(sparse)), 1e-15);

        // Even one 32-byte allocation per stored value and class would exceed this.
        Assert.InRange(AllocationCounter.Allocated(() => model.PredictProbabilities(dense)), 0, 32 * 1024);
        Assert.InRange(AllocationCounter.Allocated(() => model.PredictProbabilities(sparse)), 0, 32 * 1024);
    }

    // The fit uses one thread whatever the limit is, so the counter of this thread sees every allocation.
    [Fact]
    [Trait("Tier", "Slow")]
    public void AHundredThousandColumnsNeedNoDenseMatrix()
    {
        // A dense matrix would need 4 GB.
        const int Rows = 5_000, Columns = 100_000, Words = 75;
        var (features, targets) = Documents(Rows, Columns, Words);
        var plan = Classifiers.MultinomialLogistic(s_classes, 100);
        MultinomialLogisticClassificationModel? first = null;
        foreach (var workers in (int[])[1, 4])
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var model = plan.Fit(features, targets, new() { MaxDegreeOfParallelism = workers }, Token);
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 300_000_000);
            Assert.InRange(model.ErrorBound, 0, 1e-8);
            first ??= model;
            Assert.Equal(first.Intercepts, model.Intercepts);
            Assert.True(Values(first.Slopes).AsSpan().SequenceEqual(Values(model.Slopes)));
        }

        // A column gets slopes exactly if a document has the word.
        var used = new bool[Columns];
        foreach (var column in features.ColumnIndices)
        {
            used[column] = true;
        }

        Assert.Contains(false, used);
        Assert.Equal(used, Values(first!.Slopes)[..Columns].Select(slope => slope != 0));

        // The labels need the probabilities of only one row at a time.
        var start = GC.GetAllocatedBytesForCurrentThread();
        var labels = first.PredictLabels(features);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, 8 * Rows + 10_000);
        Assert.InRange(labels.Zip(targets).Count(pair => pair.First == pair.Second), 0.8 * Rows, Rows);
        var output = new double[3 * Rows];
        first.PredictProbabilitiesInto(features, output);
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            first.PredictProbabilitiesInto(features, output);
            return output;
        }));
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void HeldOutProbabilitiesMatchExactFits(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = Read(name);
        var report = Validation.CrossValidate(new(ValidationScore.LogLoss),
            Classifiers.MultinomialLogistic(problem.Classes, problem.Penalty, 1e-11),
            SparseMatrix.FromDense(problem.Features.AsReadOnlyTensorSpan()), problem.Targets,
            Splits.KFold(problem.Json.GetProperty("folds").GetInt32(), shuffle: false), cancellationToken: Token);
        AssertClose(problem.Doubles("held_out"), Values(report.Probabilities), 1e-8);
        Assert.Equal(problem.Json.GetProperty("held_out_log_loss").GetDouble(), report.PooledScore, 1e-7);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ValidationNeedsNoDenseMatrixAndDoesNotDependOnTheWorkers()
    {
        // A dense matrix would need 1.6 GB.
        const int Rows = 2_000, Columns = 100_000, Folds = 4;
        var (features, targets) = Documents(Rows, Columns, 50);
        var plan = Classifiers.MultinomialLogistic(s_classes, 100);
        double[]? expected = null;
        foreach (var workers in (int[])[1, 2, 4])
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var report = Validation.CrossValidate(new(ValidationScore.LogLoss), plan, features, targets,
                Splits.StratifiedKFold(Folds, targets), new() { Seed = 1, MaxDegreeOfParallelism = workers }, Token);
            if (workers == 1)
            {
                // Only then does this thread make every allocation. The other runs check the results.
                Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, Folds * 200_000_000L);
            }

            Assert.InRange(report.PooledScore, 0.1, Math.Log(3));
            expected ??= Values(report.Probabilities);
            Assert.True(expected.AsSpan().SequenceEqual(Values(report.Probabilities)));
        }
    }

    [Fact]
    public void ASavedModelPredictsTheSameBits()
    {
        var problem = Read("more columns than rows");
        var features = SparseMatrix.FromDense(problem.Features.AsReadOnlyTensorSpan());
        var model = Classifiers.MultinomialLogistic(problem.Classes, problem.Penalty)
            .Fit(features, problem.Targets, cancellationToken: Token);
        using var file = new MemoryStream();
        model.Save(file);
        file.Position = 0;
        var loaded = MultinomialLogisticClassificationModel.Load(file);
        Assert.Equal(Values(model.PredictProbabilities(features)), Values(loaded.PredictProbabilities(features)));
    }

    [Fact]
    public void AFitThatMissesItsToleranceFails()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Classifiers.MultinomialLogistic(s_classes, 1, maxIterations: 1)
            .Fit(Sparse([1, 2, 3, 4, 5, 6], 1), ["A", "C", "B", "A", "B", "C"], cancellationToken: Token));
        Assert.StartsWith("The multinomial logistic fit did not reach its tolerance of 1E-08.", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidInputsAreRefused()
    {
        var plan = Classifiers.MultinomialLogistic(s_classes, 1);
        var x = Sparse([1, 2, 0], 1);
        string[] y = ["A", "B", "C"];
        Assert.Throws<ArgumentNullException>("features",
            () => plan.Fit((SparseMatrix<double>)null!, y, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets", () => plan.Fit(x, null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, ["A", "B"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, ["A", "B", "D"], cancellationToken: Token));
        var missing = Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, ["A", "B", "B"], cancellationToken: Token));
        Assert.Contains("'C'", missing.Message, StringComparison.Ordinal);
        foreach (var value in (double[])[double.NaN, double.PositiveInfinity])
        {
            var error = Assert.Throws<ArgumentException>("features",
                () => plan.Fit(Sparse([1, value, 0], 1), y, cancellationToken: Token));
            Assert.Contains("row 1, column 0", error.Message, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentException>("features",
            () => plan.Fit(SparseMatrix.FromCoordinates<double>(0, 1, [], [], []), [], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features",
            () => plan.Fit(SparseMatrix.FromCoordinates<double>(3, 0, [], [], []), y, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.Fit(x, y, new() { MaxDegreeOfParallelism = 0 }, Token));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(x, y, cancellationToken: new(true)));

        // The matrix itself refuses a column that it does not have.
        foreach (var column in (int[])[-1, 1])
        {
            Assert.Throws<NumericsArgumentException>("columns",
                () => SparseMatrix.FromCoordinates<double>(3, 1, [0], [column], [1]));
        }

        var model = plan.Fit(x, y, cancellationToken: Token);
        Action<SparseMatrix<double>>[] calls =
        [
            features => model.PredictProbabilities(features),
            features => model.PredictLabels(features),
            features => model.PredictProbabilitiesInto(features, new double[3 * features.RowCount]),
        ];
        foreach (var call in calls)
        {
            Assert.Throws<ArgumentException>("features", () => call(Sparse([1, 2], 2)));
            Assert.Throws<ArgumentException>("features", () => call(Sparse([double.PositiveInfinity], 1)));
        }

        Assert.Throws<ArgumentNullException>("features", () => model.PredictProbabilities((SparseMatrix<double>)null!));
        Assert.Throws<ArgumentNullException>("features", () => model.PredictLabels((SparseMatrix<double>)null!));
        Assert.Throws<ArgumentNullException>("features", () => model.PredictProbabilitiesInto(null!, []));
        Assert.Throws<ArgumentException>("destination", () => model.PredictProbabilitiesInto(x, new double[8]));
        var output = new double[9];
        model.PredictProbabilitiesInto(x, output);
        Assert.Equal(Values(model.PredictProbabilities(x)), output);
    }

    [Fact]
    public async Task CancellationStopsAFitThatHasStarted()
    {
        const int Rows = 30_000, Columns = 30;
        var random = new Pcg64Dxsm(444);
        double[] data = [.. Enumerable.Range(0, Rows * Columns).Select(_ => random.NextDouble())];
        string[] targets = [.. Enumerable.Range(0, Rows).Select(row => s_classes.Labels[(int)(3 * data[row * Columns])])];
        var features = Sparse(data, Columns);
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(100), token =>
            Assert.Throws<OperationCanceledException>(() => Classifiers.MultinomialLogistic(s_classes, 1e-9, 1e-15)
                .Fit(features, targets, cancellationToken: token)));
    }

    // The first point already meets the tolerance, so this fit never starts a search that would notice the request. It must
    // take much longer than the delay.
    [Fact]
    [Trait("Tier", "Slow")]
    public async Task CancellationStopsAFitWithoutIterations()
    {
        const int Rows = 1024;
        string[] targets = [.. Enumerable.Range(0, Rows).Select(row => $"{row}")];
        var plan = Classifiers.MultinomialLogistic(new ClassLabels(targets), 1);
        var features = SparseMatrix.FromCoordinates<double>(Rows, 1, [], [], []);
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(100), token =>
            Assert.Throws<OperationCanceledException>(() => plan.Fit(features, targets, cancellationToken: token)));
    }

    // The words of a document follow a typical pattern: a few are common and most are rare. A word whose number leaves a
    // remainder of 1 or 2 after division by 3 makes class B or C more likely.
    private static (SparseMatrix<double> Features, string[] Targets) Documents(int rows, int columns, int words)
    {
        var random = new Pcg64Dxsm(444);
        var (offsets, indices, targets) = (new int[rows + 1], new int[rows * words], new string[rows]);
        var chosen = new HashSet<int>();
        for (var row = 0; row < rows; row++)
        {
            chosen.Clear();
            while (chosen.Count < words)
            {
                chosen.Add((int)Math.Pow(columns, random.NextDouble()) - 1);
            }

            chosen.Order().ToArray().CopyTo(indices, row * words);
            offsets[row + 1] = (row + 1) * words;
            targets[row] = s_classes.Labels[Enumerable.Range(0, 3)
                .MaxBy(k => chosen.Count(word => word % 3 == k) + 4 * random.NextDouble())];
        }

        double[] ones = [.. Enumerable.Repeat(1.0, indices.Length)];
        return (SparseMatrix.FromCompressedRows<double>(rows, columns, offsets, indices, ones), targets);
    }

    // Every fifth column has a value in every row, and those values are far from zero.
    private static double[] MixedColumns(Pcg64Dxsm random, int rows, int columns) =>
    [
        .. Enumerable.Range(0, rows * columns).Select(i => i % columns % 5 == 1 ? 1000 + random.NextDouble()
            : random.NextDouble() < 0.3 ? 4 * random.NextDouble() - 1 : 0),
    ];

    private static SparseMatrix<double> Sparse(double[] data, int columns) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(data, [data.Length / columns, columns]));
}
