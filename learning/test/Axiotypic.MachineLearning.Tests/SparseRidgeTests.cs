// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class SparseRidgeTests
{
    private static readonly JsonElement s_problems = ReferenceFile.Load("sparse_ridge.json").GetProperty("problems");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void FitsAndPredictsAnExampleSolvedByHand()
    {
        // The mean of the targets is 3, Σx² = 2 and Σxy = 3, so the slope is 3 / (2 + 1).
        var model = Regressors.SparseRidge(penalty: 1).Fit(Sparse([-1, 0, 1], 1), [1, 4, 4], cancellationToken: Token);
        Assert.Equal(3, model.Intercept, 1e-14);
        Assert.Equal(1, model.Slopes[0], 1e-14);
        Assert.Equal((1, 1.0, 1), (model.FeatureCount, model.Penalty, model.Iterations));
        Assert.InRange(model.ErrorBound, 0, 1e-15);
        Assert.Equal(5, Assert.Single(model.Predict(Sparse([2], 1))), 1e-14);

        double[] output = [-1, -1];
        model.PredictInto(Sparse([0, -3], 1), output);
        Assert.Equal(3, output[0], 1e-14);
        Assert.Equal(0, output[1], 1e-14);
        Assert.Empty(model.Predict(SparseMatrix.FromCoordinates<double>(0, 1, [], [], [])));
    }

    // The bound must hold for a loose tolerance, where the error is far larger than rounding, and for a strict one.
    [Theory]
    [MemberData(nameof(Problems))]
    public void TheErrorIsWithinTheReportedBound(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var penalty = problem.GetProperty("penalty").GetDouble();
        var targets = ReferenceFile.Doubles(problem.GetProperty("targets"));
        var slopes = ReferenceFile.Doubles(problem.GetProperty("slopes"));
        var intercept = problem.GetProperty("intercept").GetDouble();
        var features = SparseMatrix.FromCompressedRows<double>(targets.Length, slopes.Length,
            Integers(problem, "offsets"), Integers(problem, "indices"), ReferenceFile.Doubles(problem.GetProperty("values")));
        var exact = new double[targets.Length];
        Matrix.MultiplyVector(features, slopes, exact);
        TensorPrimitives.Add(exact, intercept, exact);
        var spread = TensorPrimitives.StdDev<double>(targets);

        // A fit with no slopes would predict the mean everywhere. It must be far outside the bounds below.
        var mean = targets.Average();
        Assert.True(RootMeanSquare(exact, [.. targets.Select(_ => mean)]) > 0.1 * spread);

        var iterations = 0;
        foreach (var tolerance in (double[])[1e-1, 1e-4, 1e-8, 1e-12])
        {
            var model = Regressors.SparseRidge(penalty, tolerance).Fit(features, targets, cancellationToken: Token);
            Assert.InRange(model.ErrorBound, 0, tolerance);
            Assert.InRange(model.Iterations, iterations, 100);
            iterations = model.Iterations;

            // Allow for rounding in the predictions, which are about 40.
            var limit = model.ErrorBound * spread + 1e-13;
            Assert.InRange(RootMeanSquare(exact, model.Predict(features)), 0, limit);

            // The same argument bounds the slopes: ‖w − w*‖ ≤ ‖t‖ × bound / √λ.
            var slopeLimit = limit * Math.Sqrt(targets.Length / penalty);
            Assert.InRange(TensorPrimitives.Distance(slopes, model.Slopes), 0, slopeLimit);
        }

        Assert.True(iterations > 1);
    }

    [Fact]
    public void AgreesWithTheDenseFit()
    {
        var random = new Pcg64Dxsm(2612);
        foreach (var (rows, columns) in ((int, int)[])[(1, 3), (2, 1), (5, 5), (9, 4), (4, 9), (40, 12), (12, 40)])
        {
            var dense = new double[rows * columns];
            for (var i = 0; i < dense.Length; i++)
            {
                dense[i] = random.NextDouble() < 0.3 ? 4 * random.NextDouble() - 1 : 0;
            }

            double[] targets = [.. Enumerable.Range(0, rows).Select(_ => 10 + random.NextDouble())];
            foreach (var penalty in (double[])[0.01, 1, 100])
            {
                var expected = Regressors.Ridge(penalty).Fit(Tensor.Create(dense, [rows, columns]), targets,
                    cancellationToken: Token);
                var actual = Regressors.SparseRidge(penalty, 1e-12).Fit(Sparse(dense, columns), targets,
                    cancellationToken: Token);
                Assert.Equal(expected.Intercept, actual.Intercept, 1e-10);
                for (var j = 0; j < columns; j++)
                {
                    Assert.Equal(expected.Slopes[j], actual.Slopes[j], 1e-10);
                }
            }
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e9, 1)] // Without a separate rule, rounding would give this column a slope.
    [InlineData(0.1, 1e-6)]
    public void AConstantColumnAndAnUnusedOneGetNoSlope(double constant, double penalty)
    {
        double[] data = [constant, 1, 0, constant, 0, 0, constant, 3, 0, constant, 0, 0, constant, 2, 0];
        double[] targets = [0.3, 0.1, 0.7, 0.2, 0.4];
        var model = Regressors.SparseRidge(penalty).Fit(Sparse(data, 3), targets, cancellationToken: Token);
        var alone = Regressors.SparseRidge(penalty).Fit(Sparse([1, 0, 3, 0, 2], 1), targets, cancellationToken: Token);
        Assert.Equal((0, 0), (model.Slopes[0], model.Slopes[2]));
        Assert.NotEqual(0, model.Slopes[1]);
        Assert.Equal(alone.Slopes[0], model.Slopes[1], 1e-15);
        Assert.Equal(alone.Intercept, model.Intercept, 1e-15);
    }

    [Fact]
    public void ALargeOffsetInAColumnChangesOnlyTheIntercept()
    {
        // Seven rows, so that the means need rounding. The features and their sums with the offset do not.
        const double Offset = 1e6;
        double[] data = [0.125, 1, 0.5, 0, 0.75, 0, 0.25, 3, 1, 0, 0.375, 2, 0.625, 1];
        double[] targets = [0.3, 0.1, 0.7, 0.2, 0.4, 0.9, 0.5];
        var model = Regressors.SparseRidge(1e-2).Fit(Sparse(data, 2), targets, cancellationToken: Token);
        double[] shifted = [.. data.Select((x, i) => i % 2 == 0 ? x + Offset : x)];
        var moved = Regressors.SparseRidge(1e-2).Fit(Sparse(shifted, 2), targets, cancellationToken: Token);
        Assert.Equal(model.Slopes[0], moved.Slopes[0], 1e-7);
        Assert.Equal(model.Slopes[1], moved.Slopes[1], 1e-7);
        Assert.Equal(model.Intercept, moved.Predict(Sparse([Offset, 0], 2))[0], 1e-7);
    }

    [Fact]
    public void ConstantColumnsCannotOverflowTheirMeans()
    {
        double[] largest = [double.MaxValue, double.MaxValue, double.MaxValue];
        var alone = Regressors.SparseRidge(1).Fit(Sparse(largest, 1), [1, 2, 6], cancellationToken: Token);
        Assert.Equal((3, 0), (alone.Intercept, alone.Slopes[0]));

        // The other column gives the slope 3 / (2 + 1), as in the example solved by hand.
        double[] data = [double.MaxValue, -1, double.MaxValue, 0, double.MaxValue, 1];
        var model = Regressors.SparseRidge(1).Fit(Sparse(data, 2), [1, 4, 4], cancellationToken: Token);
        Assert.Equal(3, model.Intercept, 1e-14);
        Assert.Equal(0, model.Slopes[0]);
        Assert.Equal(1, model.Slopes[1], 1e-14);
        Assert.Equal(2, model.Predict(Sparse(data, 2))[0], 1e-14);

        // Equal targets need no slope, so the mean of a column that varies does not matter either.
        data = [double.MaxValue, 0, double.MaxValue, 0, 1, 0];
        var equal = Regressors.SparseRidge(1).Fit(Sparse(data, 2), [7, 7, 7], cancellationToken: Token);
        Assert.Equal<double[]>([7, 7, 7], equal.Predict(Sparse(data, 2)));
    }

    [Fact]
    public void PredictionsKeepASlopeThatIsTooSmallForADouble()
    {
        // The slope is t / (1.5a), below the smallest double. The predictions ±2t/3 are ordinary numbers.
        var a = Math.ScaleB(1, 200);
        var t = Math.ScaleB(3, -900);
        var features = Sparse([-a, a, 0], 1);
        var model = Regressors.SparseRidge(a * a).Fit(features, [-t, t, 0], cancellationToken: Token);
        Assert.Equal(0, model.Slopes[0]);
        var expected = Math.ScaleB(1, -899);
        double[] output = [1, 1, 1];
        model.PredictInto(features, output);
        Assert.Equal(-expected, output[0], expected * 1e-15);
        Assert.Equal(expected, output[1], expected * 1e-15);
        Assert.Equal(0, output[2]);
        Assert.Equal(output, model.Predict(features));
        Assert.Throws<OverflowException>(() => Regressors.SparseRidge(Math.ScaleB(1, -200)).Fit(
            Sparse([-1, 1], 1), [-double.MaxValue, double.MaxValue], cancellationToken: Token)
            .Predict(Sparse([4], 1)));
    }

    [Fact]
    public void AProductCanOverflowInAFinitePrediction()
    {
        // The slope is 0.8h and the intercept −0.8h, so twice the slope is above the largest double.
        var h = Math.ScaleB(15, 1020);
        var model = Regressors.SparseRidge(0.5).Fit(Sparse([0, 2], 1), [-h, h], cancellationToken: Token);
        double[] output = [0, 0, 0];
        model.PredictInto(Sparse([0, 2, 1], 1), output);
        Assert.Equal(-0.8 * h, output[0], h * 1e-15);
        Assert.Equal(0.8 * h, output[1], h * 1e-15);
        Assert.Equal(0, output[2], h * 1e-15);
        Assert.Equal(output, model.Predict(Sparse([0, 2, 1], 1)));
        Assert.Throws<OverflowException>(() => model.Predict(Sparse([0, 4], 1)));
    }

    [Fact]
    public void AgreesWithTheDenseFitAcrossTheRangeOfDoubles()
    {
        var random = new Pcg64Dxsm(2612);
        for (var trial = 0; trial < 1000; trial++)
        {
            var (rows, columns) = (2 + trial % 4, 1 + trial % 3);
            var featureExponent = (int)(960 * random.NextDouble()) - 480;
            var targetExponent = (int)(2000 * random.NextDouble()) - 980;
            double[] data = [.. Enumerable.Range(0, rows * columns).Select(
                _ => Math.ScaleB(Math.Round(4 * random.NextDouble() - 2), featureExponent))];
            double[] targets = [.. Enumerable.Range(0, rows).Select(
                _ => Math.ScaleB(2 * random.NextDouble() - 1, targetExponent))];
            var penalty = Math.ScaleB(1 + random.NextDouble(), 2 * featureExponent + trial % 7 - 5);
            double[] expected;
            try
            {
                expected = Regressors.Ridge(penalty).Fit(Tensor.Create(data, [rows, columns]), targets,
                    cancellationToken: Token).Predict(Tensor.Create(data, [rows, columns]));
            }
            catch (OverflowException)
            {
                // A slope is outside the range of doubles.
                Assert.Throws<OverflowException>(
                    () => Regressors.SparseRidge(penalty).Fit(Sparse(data, columns), targets, cancellationToken: Token));
                continue;
            }

            var actual = Regressors.SparseRidge(penalty, 1e-10).Fit(Sparse(data, columns), targets,
                cancellationToken: Token).Predict(Sparse(data, columns));
            for (var i = 0; i < rows; i++)
            {
                Assert.Equal(expected[i], actual[i], Math.ScaleB(1e-9, targetExponent));
            }
        }
    }

    [Fact]
    public void EqualTargetsOrEmptyFeaturesNeedNoIterations()
    {
        var model = Regressors.SparseRidge(1e-3).Fit(Sparse([1, 0, 2, 5], 2), [0.1, 0.1], cancellationToken: Token);
        Assert.Equal((0.1, 0, 0.0), (model.Intercept, model.Iterations, model.ErrorBound));
        Assert.Equal<double[]>([0, 0], model.Slopes.ToArray());

        // Features with no entries cannot explain any difference between the targets.
        var empty = Regressors.SparseRidge(1).Fit(Sparse([0, 0, 0, 0], 2), [1, 4], cancellationToken: Token);
        Assert.Equal((2.5, 0, 0.0), (empty.Intercept, empty.Iterations, empty.ErrorBound));
        Assert.Equal<double[]>([0, 0], empty.Slopes.ToArray());
    }

    // Multiplying the features by c and the penalty by c² divides the slopes by c. Multiplying the targets multiplies
    // every coefficient. With powers of two, no step rounds differently.
    [Theory]
    [InlineData(510, 0)] // The squares of these features overflow.
    [InlineData(-530, 0)] // The squares of these are subnormal.
    [InlineData(0, 900)]
    [InlineData(0, -900)]
    [InlineData(510, 600)]
    public void PowersOfTwoScaleTheFitExactly(int featureExponent, int targetExponent)
    {
        double[] data = [1, 0, 3, 0, 2, 0, 0, 1, 4, 5, 0, 1];
        double[] targets = [1.5, -2, 0.25, 7];
        var model = Regressors.SparseRidge(0.75).Fit(Sparse(data, 3), targets, cancellationToken: Token);
        var scaled = Regressors.SparseRidge(Math.ScaleB(0.75, 2 * featureExponent)).Fit(
            Sparse([.. data.Select(x => Math.ScaleB(x, featureExponent))], 3),
            [.. targets.Select(y => Math.ScaleB(y, targetExponent))], cancellationToken: Token);
        Assert.Equal(Math.ScaleB(model.Intercept, targetExponent), scaled.Intercept);
        Assert.Equal<double[]>([.. model.Slopes.ToArray().Select(w => Math.ScaleB(w, targetExponent - featureExponent))],
            scaled.Slopes.ToArray());
        Assert.Equal((model.Iterations, model.ErrorBound), (scaled.Iterations, scaled.ErrorBound));
    }

    [Theory]
    [InlineData(400, 60, 60)] // Without a divisor for each column, this takes more than 1,000 iterations.
    [InlineData(60, 1500, 150)] // With a divisor for each of the 1,500 columns, it takes more than 300.
    public void ColumnsOnDifferentScalesNeedFewIterations(int rows, int columns, int iterations)
    {
        var (dense, targets) = Random(rows, columns, columns > rows ? 0 : 4);
        var model = Regressors.SparseRidge(1e-3, 1e-8, iterations).Fit(Sparse(dense, columns), targets,
            cancellationToken: Token);
        Assert.InRange(model.Iterations, 2, iterations);
    }

    [Fact]
    public void RoundingErrorDoesNotHideInTheReportedBound()
    {
        // This fit is sensitive to rounding: the features differ in size by up to 10⁶, and the penalty is small. The
        // residual that the iterations update gives a bound of 5e-9 when the slopes are 6e-8 away.
        const int Size = 80;
        const double Penalty = 1e-3;
        const double Tolerance = 1e-8;
        var (dense, targets) = Random(Size, Size, 6);
        var model = Regressors.SparseRidge(Penalty, Tolerance).Fit(Sparse(dense, Size), targets, cancellationToken: Token);

        var centered = new double[Size * Size];
        for (var j = 0; j < Size; j++)
        {
            var mean = Enumerable.Range(0, Size).Average(i => dense[i * Size + j]);
            for (var i = 0; i < Size; i++)
            {
                centered[i * Size + j] = dense[i * Size + j] - mean;
            }
        }

        var average = targets.Average();
        double[] spread = [.. targets.Select(y => y - average)];
        double[] residual = [.. spread.Select((t, i) => t - TensorPrimitives.Dot(centered.AsSpan(i * Size, Size), model.Slopes))];
        var gradient = new double[Size];
        for (var j = 0; j < Size; j++)
        {
            gradient[j] = Enumerable.Range(0, Size).Sum(i => centered[i * Size + j] * residual[i]) - Penalty * model.Slopes[j];
        }

        var bound = TensorPrimitives.Norm<double>(gradient) / (Math.Sqrt(Penalty) * TensorPrimitives.Norm<double>(spread));

        // This calculation rounds too, so allow more than the tolerance.
        Assert.InRange(bound, 0, 3 * Tolerance);
    }

    // Rounding leaves the running bound of the first fit just above the tolerance, although the slope is good enough.
    [Theory]
    [InlineData(1e-8, 10_000)]
    [InlineData(1e-8, 1)]
    [InlineData(1e-7, 10_000)]
    public void AFitThatIsGoodEnoughIsNotRejected(double tolerance, int maxIterations)
    {
        var model = Regressors.SparseRidge(1e-8, tolerance, maxIterations).Fit(Sparse([0, 20400], 1), [0, 14],
            cancellationToken: Token);
        Assert.Equal(1, model.Iterations);
        Assert.InRange(model.ErrorBound, 0, 1e-8);
        Assert.Equal(14 / 20400.0, model.Slopes[0], 1e-15);
    }

    [Fact]
    public void AMillionColumnsNeedNoDenseMatrix()
    {
        // Row i holds a one in column 2i, so each column stands alone. A dense matrix would need 400 GB.
        const int Rows = 50_000;
        const int Columns = 1_000_000;
        int[] all = [.. Enumerable.Range(0, Rows)];
        var features = SparseMatrix.FromCoordinates<double>(Rows, Columns, all, [.. all.Select(i => 2 * i)],
            [.. all.Select(_ => 1.0)]);
        double[] targets = [.. all.Select(i => i % 2 == 0 ? 1.0 : -1.0)];
        var model = Regressors.SparseRidge(1, maxIterations: 20).Fit(features, targets, cancellationToken: Token);

        // The targets have mean zero. By symmetry the solution is ±1 / (1 + 1).
        Assert.Equal(0, model.Intercept, 1e-12);
        Assert.Equal(0.5, model.Slopes[0], 1e-8);
        Assert.Equal(-0.5, model.Slopes[2], 1e-8);
        Assert.Equal(0, model.Slopes[1]);
        Assert.Equal(0, model.Slopes[^1]);
    }

    [Fact]
    public void AFitThatDoesNotConvergeThrows()
    {
        double[] data = [1, 0, 3, 0, 2, 0, 0, 1, 4, 5, 0, 1];
        double[] targets = [1.5, -2, 0.25, 7];
        var limited = Assert.Throws<InvalidOperationException>(
            () => Regressors.SparseRidge(1, maxIterations: 1).Fit(Sparse(data, 3), targets, cancellationToken: Token));
        Assert.Contains(" at iteration 1.", limited.Message, StringComparison.Ordinal);

        // The penalty is so small next to these features that the calculation overflows. The fit must stop at once.
        var overflow = Assert.Throws<InvalidOperationException>(
            () => Regressors.SparseRidge(double.Epsilon).Fit(Sparse(data, 3), targets, cancellationToken: Token));
        Assert.Contains("was Infinity at iteration 0.", overflow.Message, StringComparison.Ordinal);

        // Rounding error stays above this tolerance. The fit must stop at the limit, and must not move away from the
        // solution before then.
        var (dense, response) = Random(400, 60, 0);
        for (var i = 0; i < dense.Length; i += 60)
        {
            dense[i] += 1e6;
        }

        var unreachable = Assert.Throws<InvalidOperationException>(
            () => Regressors.SparseRidge(1, 1e-19, 2000).Fit(Sparse(dense, 60), response, cancellationToken: Token));
        Assert.Matches("The error bound was [0-9.]+E-(09|1[0-9]) at iteration 2000[.]", unreachable.Message);
    }

    [Fact]
    public void AStalledBoundDoesNotHideAFitThatIsGoodEnough()
    {
        // The squared features are near 1e20 times the penalty, so rounding decides whether the running bound falls.
        // Which fits stall depends on the processor, but some of these always do.
        var random = new Pcg64Dxsm(5);
        var found = 0;
        for (var trial = 0; trial < 3000; trial++)
        {
            double[] data = [.. Enumerable.Range(0, 5).Select(_ => 1e10 * random.NextDouble())];
            double[] targets = [.. Enumerable.Range(0, 5).Select(_ => random.NextDouble())];
            try
            {
                var model = Regressors.SparseRidge(1, 1e-8, 101).Fit(Sparse(data, 1), targets,
                    cancellationToken: Token);
                Assert.InRange(model.ErrorBound, 0, 1e-8);
                found += model.Iterations == 100 ? 1 : 0;
            }
            catch (InvalidOperationException)
            {
                // Rounding keeps the bound above the tolerance.
            }
        }

        Assert.NotEqual(0, found);
    }

    [Fact]
    public void AFailedFitReportsTheBoundOfItsSlopes()
    {
        // In this fit the residual that the iterations update gives a bound near 1e-10 when the slopes give 1e-8.
        var (dense, targets) = Random(80, 80, 6);
        var error = Assert.Throws<InvalidOperationException>(
            () => Regressors.SparseRidge(1e-3, 1e-14, 290).Fit(Sparse(dense, 80), targets, cancellationToken: Token));
        Assert.Matches("The error bound was [0-9.]+E-0[78] at iteration 290[.]", error.Message);
    }

    [Fact]
    public async Task CancellationStopsAFitThatHasStarted()
    {
        // Rounding error stays above this tolerance, so without the token the fit would not end.
        var (dense, targets) = Random(300, 300, 0);
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(100), token =>
            Assert.Throws<OperationCanceledException>(() => Regressors.SparseRidge(1e-3, 1e-19, int.MaxValue).Fit(
                Sparse(dense, 300), targets, cancellationToken: token)));
    }

    // The slopes start at the solution, so this fit never starts an iteration that would notice the request. It must take
    // much longer than the delay.
    [Fact]
    [Trait("Tier", "Slow")]
    public async Task CancellationStopsAFitWithoutIterations()
    {
        const int Rows = 3_000_000;
        double[] targets = [.. Enumerable.Range(0, Rows).Select(row => row % 2)];
        var features = SparseMatrix.FromCoordinates<double>(Rows, 1, [], [], []);
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(20), token =>
            Assert.Throws<OperationCanceledException>(() => Regressors.SparseRidge(1)
                .Fit(features, targets, cancellationToken: token)));
    }

    [Fact]
    public void CoefficientsAndPredictionsOutsideTheRangeThrow()
    {
        var small = Math.ScaleB(1, -300);
        Assert.Throws<OverflowException>(() => Regressors.SparseRidge(Math.ScaleB(1, -600)).Fit(
            Sparse([-small, small], 1), [-double.MaxValue, double.MaxValue], cancellationToken: Token));

        var model = Regressors.SparseRidge(1).Fit(Sparse([-1, 0, 1], 1), [1, 4, 4], cancellationToken: Token);
        Assert.Equal(double.MaxValue, model.Predict(Sparse([double.MaxValue], 1))[0], double.MaxValue * 1e-14);
        var steep = Regressors.SparseRidge(1).Fit(Sparse([-1, 0, 1], 1), [1, 40, 40], cancellationToken: Token);
        Assert.Throws<OverflowException>(() => steep.Predict(Sparse([double.MaxValue], 1)));
    }

    [Fact]
    public void RefusesInvalidSettingsAndInputs()
    {
        foreach (var value in (double[])[0, -1, double.NaN, double.PositiveInfinity])
        {
            Assert.Throws<ArgumentOutOfRangeException>("penalty", () => Regressors.SparseRidge(value));
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Regressors.SparseRidge(1, value));
        }

        Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Regressors.SparseRidge(1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("maxIterations", () => Regressors.SparseRidge(1, maxIterations: 0));

        var ridge = Regressors.SparseRidge(1);
        var x = Sparse([1, 0, 2, 3], 2);
        Assert.Throws<ArgumentNullException>("features", () => ridge.Fit(null!, [1, 2], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => ridge.Fit(x, [1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => ridge.Fit(Sparse([], 2), [], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => ridge.Fit(
            SparseMatrix.FromCoordinates<double>(2, 0, [], [], []), [1, 2], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => ridge.Fit(x, [1, double.NaN], cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => ridge.Fit(x, [1, 2], new() { MaxDegreeOfParallelism = 0 }, Token));
        var bad = Sparse([1, 0, 2, double.NegativeInfinity], 2);
        var fault = Assert.Throws<ArgumentException>("features", () => ridge.Fit(bad, [1, 2], cancellationToken: Token));
        Assert.StartsWith("Feature at row 1, column 1 must be finite.", fault.Message, StringComparison.Ordinal);
        Assert.Throws<OperationCanceledException>(() => ridge.Fit(x, [1, 2], cancellationToken: new(canceled: true)));

        var model = ridge.Fit(x, [1, 2], cancellationToken: Token);
        double[] output = [-1, -1];
        Assert.Throws<ArgumentNullException>("features", () => model.Predict(null!));
        Assert.Throws<ArgumentException>("features", () => model.Predict(Sparse([1, 2, 3], 3)));
        Assert.Throws<ArgumentException>("features", () => model.Predict(bad));
        Assert.Throws<ArgumentNullException>("features", () => model.PredictInto(null!, output));
        Assert.Throws<ArgumentException>("features", () => model.PredictInto(bad, output));
        Assert.Throws<ArgumentException>("destination", () => model.PredictInto(x, output.AsSpan(1)));
        Assert.Equal<double[]>([-1, -1], output);
    }

    // One feature in ten is not zero. Their sizes grow from the first column to the last by this power of ten.
    private static (double[] Features, double[] Targets) Random(int rows, int columns, double power)
    {
        var random = new Pcg64Dxsm(2612);
        var features = new double[rows * columns];
        for (var i = 0; i < features.Length; i++)
        {
            var size = Math.Pow(10, power * (i % columns) / columns);
            features[i] = random.NextDouble() < 0.1 ? size * (2 * random.NextDouble() - 1) : 0;
        }

        return (features, [.. Enumerable.Range(0, rows).Select(_ => random.NextDouble())]);
    }

    private static double RootMeanSquare(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual) =>
        TensorPrimitives.Distance(expected, actual) / Math.Sqrt(expected.Length);

    private static SparseMatrix<double> Sparse(double[] dense, int columns) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(dense, [dense.Length / columns, columns]));

    private static int[] Integers(JsonElement problem, string name) =>
        [.. problem.GetProperty(name).EnumerateArray().Select(value => value.GetInt32())];
}
