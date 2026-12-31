// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

// LogisticClassifierTests covers what does not depend on the kind of features, such as the settings.
public sealed class SparseLogisticTests
{
    private static readonly JsonElement s_problems = ReferenceFile.Load("logistic.json").GetProperty("problems");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void FitsAndPredictsAnExampleSolvedByHand()
    {
        // The mean is 1, so the features are one below and one above it. That gives the slope ln 3, as for dense features.
        var model = Classifiers.Logistic(0.5 / Math.Log(3)).Fit(Sparse([0, 2], 1), [0, 1], cancellationToken: Token);
        Assert.Equal(1.0986122886681098, model.Slopes[0], 1e-7);
        Assert.Equal(-1.0986122886681098, model.Intercept, 1e-7);
        Assert.InRange(model.ErrorBound, 0, 1e-8);
        Assert.InRange(model.Iterations, 1, 10);

        var x = Sparse([0, 2, 1, 3], 1);
        double[] logOdds = model.PredictLogOdds(x), probabilities = model.PredictProbabilities(x);
        double[] expected = [0.25, 0.75, 0.5, 0.9];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(Math.Log(expected[i] / (1 - expected[i])), logOdds[i], 3e-7);
            Assert.Equal(expected[i], probabilities[i], 3e-8);
        }

        Assert.Equal([0, 1, 1, 1], model.PredictLabels(Sparse([0, 2, 1.1, 3], 1)));
        Assert.Empty(model.PredictLabels(SparseMatrix.FromCoordinates<double>(0, 1, [], [], [])));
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
        var iterations = 0;
        foreach (var tolerance in (double[])[1e-1, 1e-4, 1e-8, 1e-12])
        {
            var model = Classifiers.Logistic(penalty, tolerance: tolerance).Fit(features, targets, cancellationToken: Token);
            Assert.InRange(model.ErrorBound, 0, tolerance);
            Assert.InRange(model.Iterations, iterations, 200);
            iterations = model.Iterations;

            // Allow for rounding in the probabilities.
            Assert.InRange(RootMeanSquare(exact, model.PredictProbabilities(features)), 0, model.ErrorBound + 1e-14);
            var limit = 4 * Math.Sqrt(targets.Length / penalty) * (model.ErrorBound + 1e-14);
            Assert.InRange(TensorPrimitives.Distance(slopes, model.Slopes), 0, limit);
        }

        Assert.True(iterations > 1);
    }

    // The scaled columns keep their means, but only the intercept can tell. The values for standardized columns apply.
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
        var scaled = Validation.CrossValidate(SparsePipeline.Start(Transforms.ScaleSparse()).Then(plan), features, targets,
            split, cancellationToken: Token);
        var expected = ReferenceFile.Doubles(problem.GetProperty("held_out"));
        var expectedScaled = ReferenceFile.Doubles(problem.GetProperty("standardized_held_out"));
        for (var row = 0; row < targets.Length; row++)
        {
            Assert.Equal(expected[row], report.Predictions[row], 1e-8);
            Assert.Equal(expectedScaled[row], scaled.Predictions[row], 1e-8);
        }

        Assert.Equal(Metrics.RootMeanSquaredError(targets, expected), report.PooledScore, 1e-8);
    }

    [Fact]
    public void DenseAndSparseFeaturesGiveTheSameProbabilities()
    {
        var random = new Pcg64Dxsm(2712);
        foreach (var (rows, columns) in ((int, int)[])[(2, 3), (9, 4), (4, 9), (40, 12), (12, 40), (50, 200)])
        {
            var data = new double[rows * columns];
            for (var i = 0; i < data.Length; i++)
            {
                // Every fifth column has a value in every row, and those values are far from zero.
                var full = i % columns % 5 == 1;
                data[i] = full ? 1000 + random.NextDouble() : random.NextDouble() < 0.3 ? 4 * random.NextDouble() - 1 : 0;
            }

            double[] targets = [.. Enumerable.Range(0, rows).Select(row => row < 2 ? row : Math.Round(random.NextDouble()))];
            var (dense, sparse) = (Tensor.Create(data, [rows, columns]), Sparse(data, columns));
            foreach (var penalty in (double[])[0.01, 1, 100])
            {
                var plan = Classifiers.Logistic(penalty);
                var fromDense = plan.Fit(dense, targets, cancellationToken: Token);
                var fromSparse = plan.Fit(sparse, targets, cancellationToken: Token);

                // Each fit is within its bound of the exact one.
                var expected = fromDense.PredictProbabilities(dense);
                Assert.InRange(RootMeanSquare(expected, fromSparse.PredictProbabilities(sparse)), 0,
                    fromDense.ErrorBound + fromSparse.ErrorBound + 1e-13);

                // A model accepts either kind of features, and only rounding can differ.
                Assert.All(expected.Zip(fromDense.PredictProbabilities(sparse)),
                    pair => Assert.Equal(pair.First, pair.Second, 1e-14));
                Assert.All(fromSparse.PredictLogOdds(dense).Zip(fromSparse.PredictLogOdds(sparse)),
                    pair => Assert.Equal(pair.First, pair.Second, 1e-14 * (1 + Math.Abs(pair.First))));
            }
        }
    }

    // A wrong factor or gradient could cost a fit iterations and still lead to the right model, so this compares the scaled
    // columns and the products themselves.
    [Theory]
    [InlineData(40, 6)]
    [InlineData(40, 9)]
    [InlineData(12, 45)]
    public void ScaledSparseColumnsEqualTheDenseOnes(int rows, int columns)
    {
        // Column 0 is empty, column 1 is constant and column 2 is far from zero. Each of the others has a zero in at least
        // one row, and some have one in most rows. The solver fills in the one zero of column 5.
        var random = new Pcg64Dxsm(1927);
        double[] data = [.. Enumerable.Range(0, rows * columns).Select(i => (i % columns) switch
        {
            0 => 0,
            1 => 3,
            2 => 1e6 + random.NextDouble(),
            var j => i / columns == j % rows || random.NextDouble() < 0.2 * (j % 5) ? 0 : 5 + j * random.NextDouble(),
        })];
        var dense = new DenseLogisticDesign(new ReadOnlyTensorSpan<double>(data, [rows, columns]), 0.7, 2.5, Token);
        var sparse = new SparseLogisticDesign(Sparse(data, columns), 0.7, 2.5, Token);
        double[] slopes = [.. Enumerable.Range(0, columns).Select(_ => random.NextDouble() - 0.3)];

        // The residuals do not add up to zero.
        double[] residuals = [.. Enumerable.Range(0, rows).Select(_ => random.NextDouble() - 0.3)];
        var product = AssertEqualDesigns();

        // Some columns share a factor if there are more than n / 2. Giving each its own changes the scaled slopes and
        // columns, but not their product.
        double[] factors = [.. dense.Factors], original = [.. slopes.Zip(factors, (slope, factor) => slope * factor)];
        double[] other = [.. slopes];
        Assert.Equal(columns > rows / 2, dense.SeparateFactors(slopes));
        Assert.Equal(columns > rows / 2, sparse.SeparateFactors(other));
        AssertClose(slopes, other);
        AssertClose(original, [.. slopes.Zip(dense.Factors, (slope, factor) => slope * factor)]);
        AssertClose(product, AssertEqualDesigns());
        Assert.Equal(columns > rows / 2, factors.Zip(dense.Factors).Any(pair => pair.Second > 1.01 * pair.First));

        // The factor is 1 / √(κ² s² + λ), for the standard deviation s, and the penalty on the scaled slope is λ times its
        // square. A constant column has a factor of zero.
        for (var j = 0; j < columns; j++)
        {
            double[] column = [.. Enumerable.Range(0, rows).Select(row => data[row * columns + j])];
            if (column.Min() == column.Max())
            {
                Assert.Equal(0, dense.Factors[j]);
                continue;
            }

            var mean = column.Average();
            var factor = 1 / Math.Sqrt(2.5 * 2.5 * column.Average(x => (x - mean) * (x - mean)) + 0.7 * 0.7);
            Assert.Equal(factor, dense.Factors[j], 1e-9 * factor);
            Assert.Equal(0.7 * factor * (0.7 * factor), dense.Penalties[j], 1e-9);
            Assert.Equal(1 / (0.7 * factor), dense.BoundFactors[j], 1e-9 / (0.7 * factor));
        }

        Assert.False(dense.SeparateFactors(slopes));
        Assert.False(sparse.SeparateFactors(slopes));

        double[] AssertEqualDesigns()
        {
            AssertClose(dense.Centers, sparse.Centers);
            AssertClose(dense.Factors, sparse.Factors);
            AssertClose(dense.Penalties, sparse.Penalties);
            AssertClose(dense.BoundFactors, sparse.BoundFactors);
            double[] expected = new double[rows], actual = new double[rows];
            dense.Multiply(slopes, expected);
            sparse.Multiply(slopes, actual);
            AssertClose(expected, actual);
            double[] gradient = new double[columns], other = new double[columns];
            dense.MultiplyTransposed(residuals, gradient);
            sparse.MultiplyTransposed(residuals, other);
            AssertClose(gradient, other);
            return expected;
        }

        static void AssertClose(double[] expected, double[] actual)
        {
            var size = expected.Max(Math.Abs);
            Assert.True(size > 0);
            Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-9 * size));
        }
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
        Assert.Equal([.. model.PredictLogOdds(features).Select(x => -x)], exchanged.PredictLogOdds(features));
        Assert.All(model.PredictProbabilities(features).Zip(exchanged.PredictProbabilities(features)),
            pair => Assert.Equal(1 - pair.First, pair.Second, 4e-16)); // Each of the two probabilities rounds.
        Assert.Equal(model.PredictLabels(features), exchanged.PredictLabels(features));
        Assert.Contains(7, model.PredictLabels(features));
        Assert.Contains(2, model.PredictLabels(features));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e9, 1)] // Without a separate rule, rounding would give this column a slope.
    [InlineData(0.1, 1e-6)]
    [InlineData(double.MaxValue, 1)]
    public void AConstantColumnAndOneWithNoValuesGetNoSlope(double constant, double penalty)
    {
        double[] data = [constant, 1, 0, constant, 0, 0, constant, 3, 0, constant, 0, 0, constant, 2, 0];
        double[] targets = [0, 1, 1, 0, 0];
        var model = Classifiers.Logistic(penalty).Fit(Sparse(data, 3), targets, cancellationToken: Token);
        var alone = Classifiers.Logistic(penalty).Fit(Sparse([1, 0, 3, 0, 2], 1), targets, cancellationToken: Token);
        Assert.Equal((0, 0), (model.Slopes[0], model.Slopes[2]));
        Assert.NotEqual(0, model.Slopes[1]);
        Assert.Equal(alone.Slopes[0], model.Slopes[1], 1e-14 * Math.Abs(alone.Slopes[0]));
        Assert.Equal(alone.Intercept, model.Intercept, 1e-14 * Math.Abs(alone.Intercept));

        // Storing the zeros makes no difference.
        var stored = SparseMatrix.FromCompressedRows<double>(5, 3, [0, 3, 6, 9, 12, 15],
            [0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2], data);
        Assert.Equal(15, stored.StoredCount);
        var filled = Classifiers.Logistic(penalty).Fit(stored, targets, cancellationToken: Token);
        Assert.Equal((0, 0), (filled.Slopes[0], filled.Slopes[2]));
        Assert.Equal(model.Slopes[1], filled.Slopes[1], 1e-7);
        Assert.Equal(model.Intercept, filled.Intercept, 1e-7);
    }

    [Fact]
    public void ALargeOffsetInAColumnChangesOnlyTheIntercept()
    {
        // The features and their sums with the offset are exact. Column 0 has a value in every row, so its values can lose
        // their mean without filling in a zero.
        const double Offset = 1L << 40;
        double[] data = [0.125, 1, 0.5, 0, 0.75, 0, 0.25, 3, 1, 0, 0.375, 2, 0.625, 1];
        double[] targets = [0, 1, 0, 0, 1, 0, 1];
        double[] shifted = [.. data.Select((x, i) => i % 2 == 0 ? x + Offset : x)];
        var model = Classifiers.Logistic(1e-2).Fit(Sparse(data, 2), targets, cancellationToken: Token);
        var moved = Classifiers.Logistic(1e-2).Fit(Sparse(shifted, 2), targets, cancellationToken: Token);
        Assert.Equal(model.Slopes[0], moved.Slopes[0], 1e-3 * Math.Abs(model.Slopes[0]));
        Assert.Equal(model.Slopes[1], moved.Slopes[1], 1e-3 * Math.Abs(model.Slopes[1]));

        // The intercept and the product with the offset are both about 10¹³ and nearly cancel. An ordinary sum would leave
        // about three digits.
        var expected = moved.PredictLogOdds(Tensor.Create(shifted, [7, 2]));
        Assert.All(expected.Zip(moved.PredictLogOdds(Sparse(shifted, 2))),
            pair => Assert.Equal(pair.First, pair.Second, 1e-12 * Math.Abs(pair.First)));
    }

    // Each column needs a factor to suit its scale. But n rows determine n slopes at most, and the penalty determines the
    // rest. The first fit takes 17 iterations, and about 7,500 if every column has the same factor. The second takes about
    // 130, and 2,800 if every column has a factor of its own.
    [Theory]
    [InlineData(300, 30, 25)]
    [InlineData(60, 300, 200)]
    public void ColumnsOnDifferentScalesNeedFewIterations(int rows, int columns, int iterations)
    {
        var random = new Pcg64Dxsm(1225);
        double[] scales = [.. Enumerable.Range(0, columns).Select(_ => Math.Pow(10, 4 * random.NextDouble() - 2))];
        double[] data = [.. Enumerable.Range(0, rows * columns).Select(
            i => random.NextDouble() < 0.1 ? scales[i % columns] * (1 + random.NextDouble()) : 0)];
        double[] targets = [.. Enumerable.Range(0, rows).Select(row => row % 2)];
        var plan = Classifiers.Logistic(0.1, maxIterations: iterations);

        // A fit that needs more iterations throws.
        var sparse = plan.Fit(Sparse(data, columns), targets, cancellationToken: Token);
        var dense = plan.Fit(Tensor.Create(data, [rows, columns]), targets, cancellationToken: Token);
        Assert.True(sparse.ErrorBound <= 1e-8 && dense.ErrorBound <= 1e-8);
    }

    [Theory]
    [InlineData(1e20)]
    [InlineData(1e30)]
    public void ManyLargeConstantColumnsChangeNothing(double size)
    {
        // The mean of a constant column rounds, so its deviations are not quite zero. They must not decide the factor that
        // the other columns share.
        const int Rows = 20, Constants = 40;
        var random = new Pcg64Dxsm(63);
        double[] constants = [.. Enumerable.Range(0, Constants).Select(_ => size * (1 + random.NextDouble()))];
        double[] others = [.. Enumerable.Range(0, 2 * Rows).Select(_ => 4 * random.NextDouble() - 1)];
        double[] data = [.. Enumerable.Range(0, Rows).SelectMany(
            row => constants.Append(others[2 * row]).Append(others[2 * row + 1]))];
        double[] targets = [.. Enumerable.Range(0, Rows).Select(row => row % 2)];
        var plan = Classifiers.Logistic(0.01);
        var alone = plan.Fit(Sparse(others, 2), targets, cancellationToken: Token);
        var sparse = plan.Fit(Sparse(data, Constants + 2), targets, cancellationToken: Token);
        var dense = plan.Fit(Tensor.Create(data, [Rows, Constants + 2]), targets, cancellationToken: Token);
        foreach (var model in new[] { sparse, dense })
        {
            Assert.InRange(model.Iterations, 1, alone.Iterations + 2);
            Assert.All(model.Slopes[..Constants].ToArray(), slope => Assert.Equal(0, slope));
            Assert.Equal(alone.Slopes[0], model.Slopes[^2], 1e-6);
            Assert.Equal(alone.Slopes[1], model.Slopes[^1], 1e-6);
        }
    }

    [Fact]
    public void AColumnFarFromZeroWithOneZeroKeepsItsDigits()
    {
        // Three columns are about 10⁵ except in one row, where they are zero. Without a mean of zero, rounding would hide
        // how the other rows differ, and some of these fits would stop early.
        const int Rows = 300, Columns = 6;
        for (ulong seed = 0; seed < 20; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            double[] data = [.. Enumerable.Range(0, Rows * Columns).Select(i => (i / Columns, i % Columns) switch
            {
                (_, >= 3) => 4 * random.NextDouble() - 1,
                var (row, column) => row == column + 2 ? 0 : 1e5 + random.NextDouble(),
            })];
            double[] targets = [.. Enumerable.Range(0, Rows).Select(row => row < 2 ? row : Math.Round(random.NextDouble()))];
            var features = Sparse(data, Columns);
            var model = Classifiers.Logistic(1).Fit(features, targets, cancellationToken: Token);
            Assert.InRange(model.ErrorBound, 0, 1e-8);
            var dense = Tensor.Create(data, [Rows, Columns]);
            var expected = Classifiers.Logistic(1).Fit(dense, targets, cancellationToken: Token);
            Assert.InRange(RootMeanSquare(expected.PredictProbabilities(dense), model.PredictProbabilities(features)), 0,
                model.ErrorBound + expected.ErrorBound + 1e-9);
        }
    }

    [Fact]
    public void AFitThatASharedFactorStopsGoesOnWithoutIt()
    {
        // The first 12 columns are zero in one row and about 10⁵ in the others, so they are nearly the same. They take the
        // place of the n / 2 columns that get their own factor. The one that is left is far too small for the last three.
        const int Rows = 20, Columns = 15;
        for (ulong seed = 0; seed < 20; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            double[] data = [.. Enumerable.Range(0, Rows * Columns).Select(
                i => i % Columns >= 12 ? 4 * random.NextDouble() - 1 : i < Columns ? 0 : 1e5 + random.NextDouble())];
            double[] targets = [.. Enumerable.Range(0, Rows).Select(row => row < 2 ? row : Math.Round(random.NextDouble()))];
            var (sparse, dense) = (Sparse(data, Columns), Tensor.Create(data, [Rows, Columns]));
            var plan = Classifiers.Logistic(10);
            var fromSparse = plan.Fit(sparse, targets, cancellationToken: Token);
            var fromDense = plan.Fit(dense, targets, cancellationToken: Token);
            Assert.True(fromSparse.ErrorBound <= 1e-8 && fromDense.ErrorBound <= 1e-8);
            Assert.InRange(RootMeanSquare(fromDense.PredictProbabilities(dense), fromSparse.PredictProbabilities(sparse)),
                0, 3e-8);
        }
    }

    [Fact]
    public void TheErrorBoundLeavesOutNoColumn()
    {
        // Three columns near the largest double share a factor with a column of small values, and it is about 1e308 too
        // small for that column. The small one decides the labels, so a fit that ignored it would be wrong.
        const double Largest = double.MaxValue;
        double[] data =
        [
            Largest, Largest, -Largest, -1e-10, Largest, Largest, -Largest, 1e-10,
            -Largest, -Largest, Largest, -1e-10, -Largest, -Largest, Largest, 1e-10,
        ];
        var plan = Classifiers.Logistic(1e-30);
        var sparse = plan.Fit(Sparse(data, 4), [0, 1, 0, 1], cancellationToken: Token);
        var dense = plan.Fit(Tensor.Create(data, [4, 4]), [0, 1, 0, 1], cancellationToken: Token);
        foreach (var probabilities in new[] { sparse.PredictProbabilities(Sparse(data, 4)),
            dense.PredictProbabilities(Tensor.Create(data, [4, 4])) })
        {
            Assert.All(probabilities.Zip([0.0, 1, 0, 1]), pair => Assert.Equal(pair.Second, pair.First, 1e-6));
        }

        // Here the small column differs only in its last bit. Its scaled values and its penalty must not round to zero.
        for (var row = 0; row < 4; row++)
        {
            data[4 * row + 3] = row % 2 == 0 ? 1 : Math.BitIncrement(1);
        }

        LogisticDesign[] designs =
        [
            new DenseLogisticDesign(new ReadOnlyTensorSpan<double>(data, [4, 4]), 1e-20, 1, Token),
            new SparseLogisticDesign(Sparse(data, 4), 1e-20, 1, Token),
        ];
        foreach (var design in designs)
        {
            var gradient = new double[4];
            design.MultiplyTransposed([-0.5, 0.5, -0.5, 0.5], gradient);
            Assert.InRange(gradient[3], 1e-300, 1);
            Assert.InRange(design.Penalties[3], 1e-300, 1);
            Assert.InRange(design.BoundFactors[3], 1, double.MaxValue);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AHundredThousandColumnsNeedNoDenseMatrix()
    {
        // The words of a document follow a typical pattern: a few are common and most are rare. A dense matrix would need
        // 8 GB.
        const int Rows = 10_000, Columns = 100_000, Words = 75;
        var random = new Pcg64Dxsm(444);
        var (offsets, columns) = (new int[Rows + 1], new int[Rows * Words]);
        var targets = new double[Rows];
        var words = new HashSet<int>();
        for (var row = 0; row < Rows; row++)
        {
            words.Clear();
            while (words.Count < Words)
            {
                words.Add((int)Math.Pow(Columns, random.NextDouble()) - 1);
            }

            words.Order().ToArray().CopyTo(columns, row * Words);
            offsets[row + 1] = (row + 1) * Words;

            // Words with an odd number make a positive label more likely.
            targets[row] = words.Count(word => word % 2 == 1) + 8 * random.NextDouble() > Words / 2 + 4 ? 1 : 0;
        }

        double[] ones = [.. Enumerable.Repeat(1.0, columns.Length)];
        var features = SparseMatrix.FromCompressedRows<double>(Rows, Columns, offsets, columns, ones);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var model = Classifiers.Logistic(100).Fit(features, targets, cancellationToken: Token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(allocated, 0, 200_000_000);
        Assert.InRange(model.ErrorBound, 0, 1e-8);

        // A column gets a slope exactly if a document has the word.
        var used = new bool[Columns];
        foreach (var column in columns)
        {
            used[column] = true;
        }

        Assert.Equal(used, model.Slopes.ToArray().Select(slope => slope != 0));
        Assert.Contains(false, used);
        var correct = model.PredictLabels(features).Zip(targets).Count(pair => pair.First == pair.Second);
        Assert.InRange(correct, 0.8 * Rows, Rows);

        // No row loses half its digits, so none needs an exact sum.
        var output = new double[Rows];
        model.PredictLogOddsInto(features, output);
        var start = AllocationCounter.Start();
        model.PredictLogOddsInto(features, output);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
    }

    [Fact]
    public void APredictionThatOverflowsOnTheWayIsExact()
    {
        // Slopes of about 7 make each product overflow. The two in the first row cancel, because the slopes are equal.
        var steep = Classifiers.Logistic(1e-9).Fit(Sparse([0, 0, 2, 2], 2), [0, 1], cancellationToken: Token);
        Assert.Equal(steep.Slopes[0], steep.Slopes[1]);
        Assert.True(steep.Slopes[0] > 5 && steep.Intercept < -5);
        var logOdds = steep.PredictLogOdds(Sparse([1e308, -1e308, 1e308, 1e308, -1e308, -1e308, 0, 0], 2));
        Assert.Equal(steep.Intercept, logOdds[0]);
        Assert.Equal([double.PositiveInfinity, double.NegativeInfinity], logOdds[1..3]);
        Assert.Equal(steep.Intercept, logOdds[3]);
        Assert.Equal([1, 0], steep.PredictProbabilities(Sparse([1e308, 1e308, -1e308, -1e308], 2)));
    }

    [Fact]
    public void AnInterceptThatTwoDoublesCannotHoldIsExact()
    {
        // The first two features equal their centers, so the log odds are 1. Two doubles hold the terms 2¹²⁰ and 2⁶⁰ of the
        // intercept, but not the 1. The other two products are zero in the first row. In the second they overflow and cancel.
        double[] centers = [Math.ScaleB(1, 120), Math.ScaleB(1, 60), 0, 0];
        double[] rows = [.. centers, centers[0], centers[1], 1e308, -1e308];
        var original = new LogisticClassificationModel(1, centers, [1, 1, 4, 4], new LabelRule(), 1, 0, 0);
        using var file = new MemoryStream();
        original.Save(file);
        file.Position = 0;
        foreach (var model in new[] { original, LogisticClassificationModel.Load(file) })
        {
            Assert.Equal([1, 1], model.PredictLogOdds(Tensor.Create(rows, [2, 4])));
            Assert.Equal([1, 1], model.PredictLogOdds(Sparse(rows, 4)));
            Assert.All(model.PredictProbabilities(Sparse(rows, 4)), p => Assert.Equal(1 / (1 + Math.Exp(-1)), p, 1e-15));
        }
    }

    [Fact]
    public void AnExactPredictionAddsUpEveryEntryOfALongRow()
    {
        // As above, the first two products cancel all of the intercept but 1. The others add 1 + 2 + … + 598 = 179,101.
        const int Columns = 600;
        double[] row = [.. Enumerable.Range(-1, Columns).Select(k => (double)k)], centers = new double[Columns];
        (row[0], row[1]) = (centers[0], centers[1]) = (Math.ScaleB(1, 120), Math.ScaleB(1, 60));
        var model = new LogisticClassificationModel(1, centers, [.. Enumerable.Repeat(1.0, Columns)], new LabelRule(), 1, 0, 0);
        Assert.Equal([179_102], model.PredictLogOdds(Sparse(row, Columns)));
    }

    [Fact]
    public void RowsThatTieAllocateNothing()
    {
        // The words of the first document count against the positive label, and those of the second as much for it. A document
        // with all of them has log odds of zero, which needs an exact sum.
        const int Rows = 10, Words = 100;
        var training = SparseMatrix.FromCompressedRows<double>(2, Words, [0, Words / 2, Words],
            [.. Enumerable.Range(0, Words)], [.. Enumerable.Repeat(1.0, Words)]);
        var model = Classifiers.Logistic(1).Fit(training, [0, 1], cancellationToken: Token);
        Assert.True(model.Slopes[0] < 0 && model.Slopes[^1] > 0);
        var features = Sparse([.. Enumerable.Repeat(1.0, Rows * Words)], Words);
        var output = new double[Rows];
        Array.Fill(output, double.NaN);
        model.PredictLogOddsInto(features, output);
        Assert.All(output, value => Assert.Equal(0, value));
        var start = AllocationCounter.Start();
        model.PredictLogOddsInto(features, output);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
    }

    [Fact]
    public void AFitThatMissesItsToleranceFails()
    {
        double[] y = [0, 1, 0, 1, 0, 1];
        var x = Sparse([1, 2, 3, 4, 5, 6], 1);
        var error = Assert.Throws<InvalidOperationException>(
            () => Classifiers.Logistic(1, maxIterations: 1).Fit(x, y, cancellationToken: Token));
        Assert.StartsWith("The logistic fit did not reach its tolerance of 1E-08.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidInputsAreRefused()
    {
        var plan = Classifiers.Logistic(1);
        var x = Sparse([1, 2], 1);
        Assert.Throws<ArgumentNullException>("features",
            () => plan.Fit((SparseMatrix<double>)null!, [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, [0, 1, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, [0, 2], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(x, [1, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features",
            () => plan.Fit(Sparse([1, double.NaN], 1), [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => plan.Fit(x, [0, 1], new() { MaxDegreeOfParallelism = 0 }, Token));
        Assert.Throws<OperationCanceledException>(() => plan.Fit(x, [0, 1], cancellationToken: new(true)));

        var model = plan.Fit(x, [0, 1], cancellationToken: Token);
        Func<SparseMatrix<double>, double[]>[] calls =
            [model.PredictLogOdds, model.PredictProbabilities, model.PredictLabels];
        Action<SparseMatrix<double>, double[]>[] writes =
        [
            (features, output) => model.PredictLogOddsInto(features, output),
            (features, output) => model.PredictProbabilitiesInto(features, output),
            (features, output) => model.PredictLabelsInto(features, output),
        ];
        for (var i = 0; i < calls.Length; i++)
        {
            var (call, write) = (calls[i], writes[i]);
            Assert.Throws<ArgumentNullException>("features", () => call(null!));
            Assert.Throws<ArgumentNullException>("features", () => write(null!, []));
            Assert.Throws<ArgumentException>("features", () => call(Sparse([1, 2], 2)));
            Assert.Throws<ArgumentException>("features", () => write(Sparse([1, 2], 2), [0]));
            Assert.Throws<ArgumentException>("features", () => call(Sparse([double.PositiveInfinity], 1)));
            Assert.Throws<ArgumentException>("destination", () => write(x, [0]));
            var output = new double[2];
            write(x, output);
            Assert.Equal(call(x), output);
        }
    }

    [Fact]
    public async Task CancellationStopsAFitThatHasStarted()
    {
        const int Rows = 50_000, Columns = 40;
        var random = new Pcg64Dxsm(444);
        double[] data = [.. Enumerable.Range(0, Rows * Columns).Select(_ => random.NextDouble())];
        double[] targets = [.. Enumerable.Range(0, Rows).Select(row => data[row * Columns] > 0.5 ? 1.0 : 0)];
        var features = Sparse(data, Columns);
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(100), token =>
            Assert.Throws<OperationCanceledException>(() => Classifiers.Logistic(1e-9, tolerance: 1e-15)
                .Fit(features, targets, cancellationToken: token)));
    }

    // The first point already meets the tolerance, so this fit never starts a search that would notice the request. The
    // solver last looks at the token when it has scaled the columns, after about a quarter of the time.
    [Fact]
    [Trait("Tier", "Slow")]
    public async Task CancellationStopsAFitWithoutIterations()
    {
        const int Rows = 3_000_000;
        double[] targets = [.. Enumerable.Range(0, Rows).Select(row => row % 2)];
        var features = SparseMatrix.FromCoordinates<double>(Rows, 1, [], [], []);
        var plan = Classifiers.Logistic(1);
        await DelayedCancellation.AssertStopsAsync(token =>
            Assert.Equal(0, plan.Fit(features, targets, cancellationToken: token).Iterations));
    }

    private static SparseMatrix<double> Sparse(double[] data, int columns) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(data, [data.Length / columns, columns]));

    private static (SparseMatrix<double> Features, double[] Targets, double Penalty) Read(JsonElement problem) => (
        Sparse(ReferenceFile.Doubles(problem.GetProperty("features")), problem.GetProperty("columns").GetInt32()),
        ReferenceFile.Doubles(problem.GetProperty("targets")), problem.GetProperty("penalty").GetDouble());

    private static double RootMeanSquare(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        TensorPrimitives.Distance(x, y) / Math.Sqrt(x.Length);
}
