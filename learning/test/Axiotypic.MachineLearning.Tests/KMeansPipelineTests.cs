// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

public sealed class KMeansPipelineTests
{
    // The rows lie on the line through (0, 0) and (10, 10). Their mean is (5, 5).
    private static readonly double[] s_line = [0, 0, 2, 2, 8, 8, 10, 10];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void RowsOnALineGetTheClustersOfTheirOnlyComponent()
    {
        // The axis is (√½, √½), so the components are −5√2, −3√2, 3√2 and 5√2. The centers move to ∓4√2.
        var fitted = OnTheLine(-6, 6);
        Assert.Equal((2, 1, 1, 2), (fitted.FeatureCount, fitted.Components.ComponentCount, fitted.Model.FeatureCount,
            fitted.Model.ClusterCount));
        Assert.Equal(-Math.Sqrt(32), fitted.Model.Centers[0, 0], 1e-14);
        Assert.Equal(Math.Sqrt(32), fitted.Model.Centers[1, 0], 1e-14);

        // Each row is √2 away from its center.
        Assert.Equal(8, fitted.Model.SumOfSquaredDistances, 1e-13);
        Assert.Equal([0, 0, 1, 1], fitted.Assign(Rows(s_line), Token));

        // The mean has the component 0, which is equally far from both centers.
        Assert.Equal([0, 0, 1], fitted.Assign(Rows([4.75, 4.75, 5, 5, 5.25, 5.25]), Token));

        // With the centers in the other order the numbers change, but the tie still goes to the first one.
        var reversed = OnTheLine(6, -6);
        Assert.Equal([1, 1, 0, 0], reversed.Assign(Rows(s_line), Token));
        Assert.Equal([1, 0, 0], reversed.Assign(Rows([4.75, 4.75, 5, 5, 5.25, 5.25]), Token));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void AFitIsBothPlansInTurn(int workers)
    {
        var rows = Rows(Random(1, 1200), 6);
        var options = new FitOptions { Seed = 7, MaxDegreeOfParallelism = workers };
        var (transform, clusterer) = (Transforms.PrincipalComponents(3), Clusterers.KMeans(4));
        var components = transform.Fit(rows, Token);
        var model = clusterer.Fit(components.Transform(rows), new FitOptions { Seed = 7 }, Token);

        var fitted = ProjectionPipeline.Start(transform).Then(clusterer).Fit(rows, options, Token);
        AssertSame(components, model, fitted);
        var queries = Rows(Random(2, 600), 6);
        Assert.Equal(model.Assign(components.Transform(queries), Token), fitted.Assign(queries, Token));
        Assert.Equal(4, fitted.Assign(rows, Token).Distinct().Count());
    }

    [Fact]
    public void ABorrowedFitReadsOnlyItsRowsAndColumns()
    {
        // Rows 30 to 39 and column 3 stand for held-out values. A fit that read one would fail.
        var values = Random(3, 160);
        var padded = Tensor.CreateFromShape<double>([40, 4]);
        padded.Fill(double.NaN);
        var training = Tensor.CreateFromShape<double>([30, 3]);
        for (var row = 0; row < 30; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                padded[row, column] = training[row, column] = values[(row * 4) + column];
            }
        }

        var plan = ProjectionPipeline.Start(Transforms.PrincipalComponents(2)).Then(Clusterers.KMeans(3));
        var options = new FitOptions { Seed = 5 };
        var expected = plan.Fit(training, options, Token);
        var borrowed = padded.AsReadOnlyTensorSpan().Slice([0..30, 0..3]);
        AssertSame(expected.Components, expected.Model, plan.FitSpan(borrowed, options, Token));

        var assigned = new int[30];
        expected.AssignInto(borrowed, assigned, Token);
        Assert.Equal(expected.Assign(training, Token), assigned);
    }

    [Fact]
    public void NewRowsMatchAnExplicitCalculation()
    {
        const int columns = 5, count = 2, clusters = 3;
        var training = Rows(Random(4, 300), columns);
        var fitted = ProjectionPipeline.Start(Transforms.PrincipalComponents(count))
            .Then(Clusterers.KMeans(clusters, tolerance: 0)).Fit(training, new FitOptions { Seed = 3 }, Token);
        var (sums, sizes) = (new double[clusters * count], new int[clusters]);
        foreach (var (projected, cluster) in Calculate(training))
        {
            sizes[cluster]++;
            for (var k = 0; k < count; k++)
            {
                sums[(cluster * count) + k] += projected[k];
            }
        }

        // The last iteration moved no row, so each center is the mean of the rows that it still has.
        for (var cluster = 0; cluster < clusters; cluster++)
        {
            for (var k = 0; k < count; k++)
            {
                Assert.Equal(sums[(cluster * count) + k] / sizes[cluster], fitted.Model.Centers[cluster, k], 1e-14);
            }
        }

        var queries = Rows(Random(5, 1000), columns);
        var expected = Calculate(queries);
        Assert.Equal(expected.Select(row => row.Cluster), fitted.Assign(queries, Token));
        var transformed = fitted.Components.Transform(queries);
        for (var row = 0; row < expected.Length; row++)
        {
            for (var k = 0; k < count; k++)
            {
                Assert.Equal(expected[row].Projected[k], transformed[row, k], 1e-14);
            }
        }

        (double[] Projected, int Cluster)[] Calculate(Tensor<double> rows)
        {
            var results = new (double[], int)[(int)rows.Lengths[0]];
            for (var row = 0; row < results.Length; row++)
            {
                var projected = new double[count];
                for (var k = 0; k < count; k++)
                {
                    for (var column = 0; column < columns; column++)
                    {
                        projected[k] += (rows[row, column] - fitted.Components.Means[column]) * fitted.Components.GetAxis(k)[column];
                    }
                }

                var (closest, smallest) = (-1, double.PositiveInfinity);
                for (var cluster = 0; cluster < clusters; cluster++)
                {
                    var square = 0.0;
                    for (var k = 0; k < count; k++)
                    {
                        square += Math.Pow(projected[k] - fitted.Model.Centers[cluster, k], 2);
                    }

                    if (square < smallest)
                    {
                        (closest, smallest) = (cluster, square);
                    }
                }

                results[row] = (projected, closest);
            }

            return results;
        }
    }

    [Fact]
    public void InitialCentersNeedOneColumnPerComponent()
    {
        var start = ProjectionPipeline.Start(Transforms.PrincipalComponents(1));
        var error = Assert.Throws<ArgumentException>("clusterer", () => start.Then(Clusterers.KMeansFrom(Rows([0, 0, 10, 10]))));
        Assert.StartsWith("The initial centers have 2 columns. Supply 1, one per component.", error.Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("clusterer", () => start.Then(null!));
        Assert.Throws<ArgumentNullException>("transform", () => ProjectionPipeline.Start(null!));
    }

    [Fact]
    public void InvalidTrainingRowsAreRejected()
    {
        var plan = ProjectionPipeline.Start(Transforms.PrincipalComponents(1)).Then(Clusterers.KMeans(3));
        Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Rows([]), cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Rows([0, 0, 1, double.NaN]), cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Tensor.Create<double>([1, 2, 3]), cancellationToken: Token));

        // Two of the three rows have the same component, although all the rows differ.
        Assert.Throws<ArgumentException>("features", () => plan.Fit(Rows([-3, 1, -3, -1, 6, 0]), cancellationToken: Token));

        // Equal rows do not determine an axis.
        Assert.Throws<InvalidOperationException>(() => plan.Fit(Rows([1, 2, 1, 2, 1, 2]), cancellationToken: Token));
    }

    [Fact]
    public void InvalidNewRowsLeaveTheDestinationUnchanged()
    {
        var fitted = OnTheLine(-6, 6);
        int[] assigned = [-1, -1];
        Assert.Throws<ArgumentNullException>("features", () => fitted.Assign(null!, Token));
        foreach (var rows in new[] { Rows([1, 2, 3, 4, 5, 6], 3), Rows([1, 2, double.PositiveInfinity, 4]) })
        {
            Assert.Throws<ArgumentException>("features", () => fitted.Assign(rows, Token));
            Assert.Throws<ArgumentException>("features", () => fitted.AssignInto(rows.AsReadOnlyTensorSpan(), assigned, Token));
        }

        foreach (var rows in new[] { Rows(s_line), Rows([1, 1]) })
        {
            Assert.Throws<ArgumentException>("destination",
                () => fitted.AssignInto(rows.AsReadOnlyTensorSpan(), assigned, Token));
        }

        Assert.Equal([-1, -1], assigned);
        Assert.Empty(fitted.Assign(Rows([]), Token));
        fitted.AssignInto(Rows([]).AsReadOnlyTensorSpan(), [], Token);
    }

    // The numbers are half as wide as the features, so four of them fit in two values.
    [Fact]
    public void NumbersCanFillThePaddingButNotReplaceTheFeatures()
    {
        var fitted = OnTheLine(-6, 6);
        double[] original = [10, 10, 0, 1, 1, 0], values = [.. original];
        foreach (var start in (int[])[0, 3, 5])
        {
            _ = Assert.Throws<ArgumentException>("destination",
                () => fitted.AssignInto(new ReadOnlyTensorSpan<double>(values, [2, 2], [3, 1]), Numbers(start), Token));
            Assert.Equal(original, values);
        }

        fitted.AssignInto(new ReadOnlyTensorSpan<double>(values, [2, 2], [3, 1]), Numbers(4), Token);
        Assert.Equal([1, 0], Numbers(4));
        Assert.Equal([10, 10, 1, 1], [values[0], values[1], values[3], values[4]]);

        Span<int> Numbers(int start)
        {
            // SAFETY: Both types can hold any bits, a double is aligned for two integers, and the view keeps the bounds.
            unsafe
            {
                return MemoryMarshal.Cast<double, int>(values.AsSpan()).Slice(start, 2);
            }
        }
    }

    [Theory]
    [InlineData(1.7e308, "The projection of row 1 ")]
    [InlineData(1e200, "The squared distance from row 1 ")]
    public void ARowOutsideTheRangeOfADoubleIsReported(double value, string start)
    {
        var fitted = OnTheLine(-6, 6);
        var error = Assert.Throws<OverflowException>(() => fitted.Assign(Rows([1, 1, value, value]), Token));
        Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
        Assert.Equal([0, 0, 1, 1], fitted.Assign(Rows(s_line), Token));
    }

    // One block holds the components of 256 rows, so these rows need two whole blocks and a part.
    [Fact]
    public void RowsInSeveralBlocksGetTheirOwnClustersAndNumbers()
    {
        const int Count = 600;
        var fitted = ProjectionPipeline.Start(Transforms.PrincipalComponents(2)).Then(Clusterers.KMeans(5))
            .Fit(Rows(Random(11, 300), 3), new FitOptions { Seed = 1 }, Token);
        var values = Random(12, 3 * Count);
        int[] expected = [.. Enumerable.Range(0, Count)
            .SelectMany(row => fitted.Assign(Rows(values[(3 * row)..(3 * (row + 1))], 3), Token))];
        Assert.Equal(5, expected.Distinct().Count());
        Assert.Equal(expected, fitted.Assign(Rows(values, 3), Token));

        foreach (var (value, start) in new[]
        {
            (1.7e308, "The projection of row 520 "),
            (1e200, "The squared distance from row 520 "),
        })
        {
            var far = values.ToArray();
            far.AsSpan(3 * 520, 3).Fill(value);
            var assigned = new int[Count];
            var error = Assert.Throws<OverflowException>(() =>
                fitted.AssignInto(Rows(far, 3).AsReadOnlyTensorSpan(), assigned, Token));
            Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
            Assert.Equal(expected[..512], assigned[..512]);
        }
    }

    [Fact]
    public void ACanceledCallDoesNoWork()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var plan = ProjectionPipeline.Start(Transforms.PrincipalComponents(1)).Then(Clusterers.KMeans(2));
        var fitted = plan.Fit(Rows(s_line), cancellationToken: Token);
        int[] assigned = [-1];
        foreach (var rows in new[] { Rows([]), Rows([1, 1]), Rows([double.NaN, 1]) })
        {
            foreach (var call in new Action[]
            {
                () => plan.Fit(rows, cancellationToken: source.Token),
                () => plan.FitSpan(rows.AsReadOnlyTensorSpan(), cancellationToken: source.Token),
                () => fitted.Assign(rows, source.Token),
                () => fitted.AssignInto(rows.AsReadOnlyTensorSpan(), assigned, source.Token),
            })
            {
                var error = Assert.ThrowsAny<OperationCanceledException>(call);
                Assert.Equal(source.Token, error.CancellationToken);
            }
        }

        Assert.Equal([-1], assigned);
    }

    [Fact]
    public async Task CancelingALongCallGivesTheCallersToken()
    {
        // The fit repeats until the request arrives, so it cannot end first.
        var rows = Rows(Random(6, 100_000), 5);
        var plan = ProjectionPipeline.Start(Transforms.PrincipalComponents(3))
            .Then(Clusterers.KMeans(50, starts: int.MaxValue, tolerance: 0));
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(50), token =>
        {
            var error = Assert.ThrowsAny<OperationCanceledException>(() => plan.Fit(rows, new FitOptions { Seed = 4 }, token));
            Assert.Equal(token, error.CancellationToken);
        });

        var fitted = OnTheLine(-6, 6);
        var line = Rows([.. Enumerable.Repeat(s_line, 1000).SelectMany(row => row)]);
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(50), token =>
        {
            var error = Assert.ThrowsAny<OperationCanceledException>(() => AssignForever(token));
            Assert.Equal(token, error.CancellationToken);
        });

        void AssignForever(CancellationToken token)
        {
            while (true)
            {
                fitted.Assign(line, token);
            }
        }
    }

    [Fact]
    public void AssigningIntoABufferAllocatesNothing()
    {
        var fitted = OnTheLine(-6, 6);
        var rows = Rows([.. Enumerable.Repeat(s_line, 25).SelectMany(row => row)]);
        var assigned = new int[100];
        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            fitted.AssignInto(rows.AsReadOnlyTensorSpan(), assigned, CancellationToken.None);
            return assigned;
        }));
        Assert.Equal(50, assigned.Sum());
    }

    [Fact]
    public void SeveralThreadsCanAssignRowsAtOnce()
    {
        var fitted = ProjectionPipeline.Start(Transforms.PrincipalComponents(2)).Then(Clusterers.KMeans(3))
            .Fit(Rows(Random(8, 300), 3), new FitOptions { Seed = 1 }, Token);
        var batches = Enumerable.Range(0, 40).Select(i => Rows(Random((ulong)(10 + i), 300), 3)).ToArray();
        var expected = batches.Select(rows => fitted.Assign(rows, Token)).ToArray();
        var actual = new int[batches.Length][];
        Parallel.For(0, batches.Length, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = Token },
            i => actual[i] = fitted.Assign(batches[i], Token));
        Assert.Equal(expected, actual);
    }

    private static FittedKMeansPipeline OnTheLine(params double[] centers) =>
        ProjectionPipeline.Start(Transforms.PrincipalComponents(1)).Then(Clusterers.KMeansFrom(Rows(centers, 1)))
            .Fit(Rows(s_line), cancellationToken: Token);

    private static void AssertSame(FittedPrincipalComponents components, KMeansModel model, FittedKMeansPipeline actual)
    {
        AssertSameBits([.. components.Means, .. components.GetAxis(0), .. components.ExplainedVariances, components.TotalVariance],
            [.. actual.Components.Means, .. actual.Components.GetAxis(0), .. actual.Components.ExplainedVariances,
                actual.Components.TotalVariance]);
        AssertSameBits([.. model.State, model.SumOfSquaredDistances], [.. actual.Model.State, actual.Model.SumOfSquaredDistances]);
        Assert.Equal(model.Iterations, actual.Model.Iterations);
    }

    private static Tensor<double> Rows(double[] values, int columns = 2) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    private static double[] Random(ulong seed, int count)
    {
        var random = new Pcg64Dxsm(seed);
        return [.. Enumerable.Range(0, count).Select(_ => random.NextDouble())];
    }
}
