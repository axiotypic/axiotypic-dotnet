// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class KMeansTests
{
    private static readonly JsonElement s_problems = ReferenceFile.Load("kmeans.json").GetProperty("problems");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SuppliedCentersMoveToTheMeansOfTheirRows()
    {
        // The first two rows are closer to 0 and the last two to 10. Every row is then 1 away from its mean, 1 or 9.
        var model = Clusterers.KMeansFrom(Rows([0, 10], 1)).Fit(Rows([0, 2, 8, 10], 1), cancellationToken: Token);
        Assert.Equal([1, 9], Centers(model));
        Assert.Equal(4, model.SumOfSquaredDistances);
        Assert.Equal((2, 1, 2), (model.ClusterCount, model.FeatureCount, model.Iterations));

        // The midpoint 5 is 4 away from both centers. The first center wins.
        Assert.Equal([0, 0, 1], model.Assign(Rows([4.75, 5, 5.25], 1), Token));
        Assert.Equal([1, 9], Centers(model));
        Assert.Empty(model.Assign(Rows([], 1), Token));
    }

    [Fact]
    public void TheFirstOfTwoEquallyCloseCentersWinsWhateverTheirOrder()
    {
        var model = Clusterers.KMeansFrom(Rows([10, 0], 1)).Fit(Rows([0, 2, 8, 10], 1), cancellationToken: Token);
        Assert.Equal([9, 1], Centers(model));
        Assert.Equal([1, 0, 0], model.Assign(Rows([4.75, 5, 5.25], 1), Token));
    }

    [Fact]
    public void ATieDuringTheFitGoesToTheFirstCenter()
    {
        // The row 5 is equally far from 0 and 10. With the first center its cluster has the mean 2.5, so it stays there.
        var model = Clusterers.KMeansFrom(Rows([0, 10], 1)).Fit(Rows([0, 5, 10], 1), cancellationToken: Token);
        Assert.Equal([2.5, 10], Centers(model));
        Assert.Equal(12.5, model.SumOfSquaredDistances);
    }

    // The reference uses fractions, and scikit-learn finds the same clusters. A double holds the mean of a cluster to about
    // one part in 10¹⁶, so allow ten times that for the largest value.
    [Theory]
    [MemberData(nameof(Problems))]
    public void AFitMatchesTheExactAlgorithm(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var columns = problem.GetProperty("columns").GetInt32();
        var values = ReferenceFile.Doubles(problem.GetProperty("values"));
        var rows = Rows(values, columns);
        int[] labels = [.. problem.GetProperty("labels").EnumerateArray().Select(label => label.GetInt32())];
        var first = Rows(ReferenceFile.Doubles(problem.GetProperty("first_centers")), columns);

        var model = Clusterers.KMeansFrom(first, tolerance: 0).Fit(rows, cancellationToken: Token);
        Assert.Equal(labels, model.Assign(rows, Token));
        Assert.Equal(problem.GetProperty("iterations").GetInt32(), model.Iterations);
        var sum = problem.GetProperty("sum").GetDouble();
        Assert.Equal(sum, model.SumOfSquaredDistances, 1e-9 * sum);
        var error = 1e-15 * values.Max(Math.Abs);
        Assert.All(ReferenceFile.Doubles(problem.GetProperty("centers")).Zip(Centers(model)),
            pair => Assert.Equal(pair.First, pair.Second, error));
    }

    // One start often ends with a partition that is not the best. For some of these rows, about one choice of first centers
    // in twenty reaches the best one, so this many starts would miss it about once in 10¹¹ fits.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ManyStartsFindTheBestOfAllPartitions(int clusters)
    {
        const int Count = 9;
        for (ulong seed = 0; seed < 20; seed++)
        {
            var values = Uniform(seed, Count * 2);
            var rows = Rows(values, 2);
            var (best, labels) = BestPartition(values, clusters);

            // Every choice of rows as first centers, without any random numbers.
            var smallest = double.PositiveInfinity;
            for (var choice = 0; choice < 1 << Count; choice++)
            {
                if (BitOperations.PopCount((uint)choice) == clusters)
                {
                    double[] first = [.. Enumerable.Range(0, Count).Where(row => (choice >> row & 1) != 0)
                        .SelectMany(row => new[] { values[row * 2], values[(row * 2) + 1] })];
                    var sum = Clusterers.KMeansFrom(Rows(first, 2), tolerance: 0).Fit(rows, cancellationToken: Token)
                        .SumOfSquaredDistances;
                    Assert.True(sum > best - 1e-13);
                    smallest = Math.Min(smallest, sum);
                }
            }

            Assert.Equal(best, smallest, 1e-13);

            var model = Clusterers.KMeans(clusters, starts: 500).Fit(rows, new FitOptions { Seed = seed }, Token);
            Assert.Equal(best, model.SumOfSquaredDistances, 1e-13);
            Assert.Equal(labels, Renumber(model.Assign(rows, Token)));
        }
    }

    [Fact]
    public void MoreStartsWithTheSameSeedNeverGiveALargerSum()
    {
        var rows = Rows(Uniform(5, 600), 2);
        var improved = 0;
        for (ulong seed = 0; seed < 10; seed++)
        {
            var options = new FitOptions { Seed = seed };
            var previous = double.PositiveInfinity;
            foreach (var starts in (int[])[1, 2, 4, 16])
            {
                var sum = Clusterers.KMeans(12, starts).Fit(rows, options, Token).SumOfSquaredDistances;
                Assert.InRange(sum, 0, previous);
                improved += sum < previous && starts > 1 ? 1 : 0;
                previous = sum;
            }
        }

        Assert.True(improved > 0);
    }

    [Fact]
    public void TheEarliestOfSeveralEqualStartsWins()
    {
        // Every start ends with the means 1 and 9 and the sum 4. Only their order depends on the start.
        var rows = Rows([0, 2, 8, 10], 1);
        var orders = new HashSet<double>();
        for (ulong seed = 0; seed < 20; seed++)
        {
            var options = new FitOptions { Seed = seed };
            var first = Clusterers.KMeans(2, starts: 1).Fit(rows, options, Token);
            Assert.Equal(4, first.SumOfSquaredDistances);
            Assert.Equal(Centers(first), Centers(Clusterers.KMeans(2, starts: 10).Fit(rows, options, Token)));
            _ = orders.Add(first.Centers[0, 0]);
        }

        Assert.Equal(2, orders.Count);
    }

    [Fact]
    public void AStartTakesDistantRowsAsCentersMoreOften()
    {
        // The rows 0 and 2 as first centers end with the clusters {0} and {2, 5}, and a sum of 4.5. Any other pair ends with
        // {0, 2} and {5}, and a sum of 2. k-means++ takes the first row uniformly and weights the second by the squared
        // distance, so the first pair has the probability (4 / (4 + 25) + 4 / (4 + 9)) / 3 = 0.149. Choosing both uniformly
        // would give 1/3. The standard error of the share is 0.0056, and the test allows five of them.
        const int Fits = 4000;
        var rows = Rows([0, 2, 5], 1);
        var plan = Clusterers.KMeans(2, starts: 1);
        var worse = 0;
        for (ulong seed = 0; seed < Fits; seed++)
        {
            var sum = plan.Fit(rows, new FitOptions { Seed = seed }, Token).SumOfSquaredDistances;
            Assert.True(sum is 2 or 4.5);
            worse += sum == 4.5 ? 1 : 0;
        }

        Assert.Equal((4.0 / 29 + 4.0 / 13) / 3, (double)worse / Fits, 0.028);
    }

    [Fact]
    public void EveryDifferentRowCanHaveItsOwnCluster()
    {
        double[] values = [3, 1, 3, 3, 2, 1, 3];
        var rows = Rows(values, 1);
        for (ulong seed = 0; seed < 20; seed++)
        {
            var model = Clusterers.KMeans(3, starts: 1).Fit(rows, new FitOptions { Seed = seed }, Token);
            Assert.Equal([1, 2, 3], Centers(model).Order());
            Assert.Equal(0, model.SumOfSquaredDistances);
            Assert.Equal(values, model.Assign(rows, Token).Select(cluster => Centers(model)[cluster]));
        }
    }

    [Fact]
    public void FewerDifferentRowsThanClustersAreRejected()
    {
        // 0 and −0 are equal, so they count as one row.
        var rows = Rows([3, 0, 3, -0.0, 3], 1);
        var error = Assert.Throws<ArgumentException>("features", () => Clusterers.KMeans(3).Fit(rows, cancellationToken: Token));
        Assert.Contains("at least 3 different rows", error.Message, StringComparison.Ordinal);
        _ = Assert.Throws<ArgumentException>("features",
            () => Clusterers.KMeansFrom(Rows([0, 1, 2], 1)).Fit(rows, cancellationToken: Token));
    }

    // No row is closest to the center 100. It moves to the row 2, which is 2 away from its center and comes before the
    // row 8, which is as far. Then no row moves again: 0 and 2 have a cluster each, and 8 and 10 share the mean 9.
    [Fact]
    public void AnEmptyClusterTakesTheFirstOfTheFarthestRows()
    {
        var model = Clusterers.KMeansFrom(Rows([0, 10, 100], 1)).Fit(Rows([0, 2, 8, 10], 1), cancellationToken: Token);
        Assert.Equal([0, 9, 2], Centers(model));
        Assert.Equal(2, model.SumOfSquaredDistances);
    }

    // No row is closest to the first center. It moves to the row 2, and the row 1 is then equally far from both centers. The
    // lowest number wins, as it does when a fit starts from those centers.
    [Fact]
    public void ARowEquallyCloseToAFilledClusterGoesToTheLowestNumber()
    {
        var rows = Rows([0, 0, 1, 2], 1);
        foreach (var first in (double[])[100, 2])
        {
            var model = Clusterers.KMeansFrom(Rows([first, 0], 1)).Fit(rows, cancellationToken: Token);
            Assert.Equal([1.5, 0], Centers(model));
            Assert.Equal(0.5, model.SumOfSquaredDistances);
        }

        // With the numbers exchanged, the row 1 stays with the center 0.
        var exchanged = Clusterers.KMeansFrom(Rows([0, 100], 1)).Fit(rows, cancellationToken: Token);
        Assert.Equal([1.0 / 3, 2], Centers(exchanged));
    }

    // The center 60 has only the row 50, the farthest one. The empty cluster takes it, so 60 loses its last row and moves to
    // the row 1.
    [Fact]
    public void AClusterThatLosesItsOnlyRowToAnEmptyOneMovesToo()
    {
        var model = Clusterers.KMeansFrom(Rows([0, 60, -1000], 1)).Fit(Rows([0, 1, 50], 1), cancellationToken: Token);
        Assert.Equal([0, 1, 50], Centers(model));
        Assert.Equal(0, model.SumOfSquaredDistances);
    }

    // The first iteration gives (0, 4) to the first center, (6, 3) to the third, and (0, 2) and (6, 0) to the second, whose
    // mean is (3, 1). Both of its rows are then closer to another center. The second center moves to (6, 0), which is 9 from
    // its own center, and the sum falls from 60 to 4. The tolerance would allow the fit to stop there, but the first center
    // is not yet the mean of its two rows. The next iteration moves it to (0, 3).
    [Fact]
    public void AFitGoesOnAfterItFillsAClusterThatLostItsRows()
    {
        var rows = Rows([0, 4, 6, 3, 0, 2, 6, 0], 2);
        foreach (var tolerance in (double[])[0, 0.95])
        {
            var model = Clusterers.KMeansFrom(Rows([5, 6, 5, 2, 6, 4], 2), tolerance).Fit(rows, cancellationToken: Token);
            Assert.Equal([0, 3, 6, 0, 6, 3], Centers(model));
            Assert.Equal((2, 3), (model.SumOfSquaredDistances, model.Iterations));
            Assert.Equal([0, 2, 0, 1], model.Assign(rows, Token));
        }
    }

    [Fact]
    public void EqualFirstCentersSpreadOverTheRows()
    {
        // Every center but the first starts without a row. Repeated rows must not take two of them.
        double[] values = [10, 0, 10, 2, 10, 8, 10];
        var model = Clusterers.KMeansFrom(Rows([0, 0, 0, 0], 1)).Fit(Rows(values, 1), cancellationToken: Token);
        Assert.Equal([0, 2, 8, 10], Centers(model).Order());
        Assert.Equal(0, model.SumOfSquaredDistances);
    }

    [Fact]
    public void AFitHasTheSameBitsWithAnyNumberOfWorkers()
    {
        // Several pieces of work for the distances, and several for the means. The tolerance keeps the fits short.
        const int Columns = 7;
        const int Clusters = 20;
        var values = Uniform(3, 20_000 * Columns);
        var rows = Rows(values, Columns);
        var plan = Clusterers.KMeans(Clusters, starts: 2, tolerance: 0.003);
        var serial = plan.Fit(rows, new FitOptions { Seed = 8 }, Token);
        var (expected, sum) = AllPairs(values, Centers(serial), Columns);
        Assert.Equal(expected, serial.Assign(rows, Token));
        Assert.Equal(sum, serial.SumOfSquaredDistances, 1e-12 * sum);
        foreach (var workers in (int[])[2, 8, int.MaxValue])
        {
            var model = plan.Fit(rows, new FitOptions { Seed = 8, MaxDegreeOfParallelism = workers }, Token);
            Assert.Equal(Centers(serial), Centers(model));
            Assert.Equal(serial.SumOfSquaredDistances, model.SumOfSquaredDistances);
            Assert.Equal(serial.Iterations, model.Iterations);
            Assert.Equal(expected, model.Assign(rows, Token));
        }

        var other = plan.Fit(rows, new FitOptions { Seed = 9 }, Token);
        Assert.NotEqual(Centers(serial), Centers(other));
    }

    [Fact]
    public void TheSumBelongsToTheClustersOfTheTrainingRows()
    {
        // The tolerance ends this fit while rows still change their clusters. There are enough rows for the fit to add the
        // means in two parts.
        const int Columns = 3;
        var values = Uniform(12, 10_000 * Columns);
        var rows = Rows(values, Columns);
        var loose = Clusterers.KMeans(10, starts: 1, tolerance: 0.01).Fit(rows, new FitOptions { Seed = 1 }, Token);
        var strict = Clusterers.KMeans(10, starts: 1, tolerance: 0).Fit(rows, new FitOptions { Seed = 1 }, Token);
        Assert.True(loose.Iterations < strict.Iterations);
        Assert.True(loose.SumOfSquaredDistances > strict.SumOfSquaredDistances);
        foreach (var model in (KMeansModel[])[loose, strict])
        {
            var (labels, sum) = AllPairs(values, Centers(model), Columns);
            Assert.Equal(labels, model.Assign(rows, Token));
            Assert.Equal(sum, model.SumOfSquaredDistances, 1e-12 * sum);
        }

        // Without a tolerance, every center is the mean of the rows that it has at the end.
        var final = strict.Assign(rows, Token);
        for (var cluster = 0; cluster < 10; cluster++)
        {
            for (var column = 0; column < Columns; column++)
            {
                var mean = Enumerable.Range(0, final.Length).Where(row => final[row] == cluster)
                    .Average(row => values[(row * Columns) + column]);
                Assert.Equal(mean, strict.Centers[cluster, column], 1e-14);
            }
        }
    }

    [Fact]
    public void OnlyStartsThatEndWithinTheLimitCount()
    {
        // Find a seed whose first start needs more iterations than some later one.
        var rows = Rows(Uniform(21, 400), 2);
        var limited = 0;
        for (ulong seed = 0; seed < 20; seed++)
        {
            var options = new FitOptions { Seed = seed };
            var needed = Clusterers.KMeans(6, starts: 1, tolerance: 0).Fit(rows, options, Token).Iterations;
            var limit = needed - 1;
            var error = Assert.Throws<InvalidOperationException>(
                () => Clusterers.KMeans(6, starts: 1, tolerance: 0, maxIterations: limit).Fit(rows, options, Token));
            Assert.Contains($"{limit} iterations", error.Message, StringComparison.Ordinal);
            try
            {
                var model = Clusterers.KMeans(6, starts: 10, tolerance: 0, maxIterations: limit).Fit(rows, options, Token);
                Assert.InRange(model.Iterations, 2, limit);
                limited++;
            }
            catch (InvalidOperationException)
            {
                // Every start needs more.
            }
        }

        Assert.True(limited > 0);
    }

    [Fact]
    public void StridedBorrowedAndConvertedRowsGiveTheSameModel()
    {
        // The matrix has a column of padding, which holds a value that a fit would reject.
        double[] padded = [0, 1, double.NaN, 2, 3, double.NaN, 8, 1, double.NaN, 10, 4, double.NaN];
        var strided = new ReadOnlyTensorSpan<double>(padded, [4, 2], [3, 1]);
        var rows = Rows([0, 1, 2, 3, 8, 1, 10, 4], 2);
        var plan = Clusterers.KMeansFrom(Rows([0, 0, 9, 9], 2));
        var expected = plan.Fit(rows, cancellationToken: Token);
        Assert.Equal([1, 2, 9, 2.5], Centers(expected));

        var whole = Tensor.Create(padded, [4, 3]);
        foreach (var model in (KMeansModel[])
            [
                plan.FitSpan(strided, cancellationToken: Token),
                plan.Fit(whole.Slice([0.., 0..2]), cancellationToken: Token),
                plan.FitNumeric(Matrix<int>([0, 1, 2, 3, 8, 1, 10, 4], 2), cancellationToken: Token),
            ])
        {
            Assert.Equal(Centers(expected), Centers(model));
            Assert.Equal(expected.SumOfSquaredDistances, model.SumOfSquaredDistances);
        }

        int[] labels = [-1, -1, -1, -1];
        expected.AssignInto(strided, labels, Token);
        Assert.Equal([0, 0, 1, 1], labels);
        Assert.Equal([0, 1], expected.AssignNumeric(Matrix<float>([1, 2, 9, 2], 2), Token));
    }

    [Fact]
    public void TheModelAndThePlanKeepTheirOwnCenters()
    {
        double[] first = [0, 10];
        double[] values = [0, 2, 8, 10];
        var plan = Clusterers.KMeansFrom(Rows(first, 1));
        Array.Fill(first, 1000);
        var model = plan.Fit(Rows(values, 1), cancellationToken: Token);
        Array.Fill(values, 1000);
        Assert.Equal([1, 9], Centers(model));

        // A second fit starts from the same first centers again.
        Assert.Equal([2, 7], Centers(plan.Fit(Rows([1, 3, 7], 1), cancellationToken: Token)));
        Assert.Equal([1, 9], Centers(model));
    }

    [Fact]
    public void SmallDifferencesBetweenLargeValuesSurvive()
    {
        // Doubles near this value are 0.5 apart, so the means L + 1/3 and L + 100 + 2/3 round to L + 0.5 and L + 100.5. A sum
        // of three such values is a multiple of 2, so a mean of the values themselves would be wrong.
        const double Large = 4e15;
        double[] values = [Large, Large + 100, Large, Large + 101, Large + 1, Large + 101];
        var model = Clusterers.KMeans(2).Fit(Rows(values, 1), new FitOptions { Seed = 1 }, Token);
        Assert.Equal([Large + 0.5, Large + 100.5], Centers(model).Order());
        Assert.Equal(1.5, model.SumOfSquaredDistances);
    }

    // The three rows of the first cluster have the mean (1/3, 0). A difference between 1 and a large value rounds the 1 away.
    // The first row of the cluster can cancel the average difference from it, or the differences can cancel each other.
    [Theory]
    [InlineData(1, 0, 2)]
    [InlineData(1, 2, 0)]
    [InlineData(0, 1, 2)]
    [InlineData(2, 0, 1)]
    public void ASmallMeanOfLargeValuesSurvives(int first, int second, int third)
    {
        double[] members = [1, Math.ScaleB(1, 54), -Math.ScaleB(1, 54)];
        var rows = Rows([members[first], 0, members[second], 0, members[third], 0, 0, 1], 2);
        var model = Clusterers.KMeansFrom(Rows([0, 0, 0, 1], 2)).Fit(rows, cancellationToken: Token);
        Assert.Equal([1.0 / 3, 0, 0, 1], Centers(model));

        // The squared distances are about 0.34 and 0.27. From (0, 0) the first would be 0.23.
        Assert.Equal([1], model.Assign(Rows([0, 0.48], 2), Token));
    }

    [Theory]
    [InlineData(1e200)]
    [InlineData(1e-200)]
    public void SquaresOutsideTheRangeOfADoubleAreReported(double scale)
    {
        var rows = Rows([-scale, 0, scale], 1);
        _ = Assert.Throws<OverflowException>(() => Clusterers.KMeans(2).Fit(rows, cancellationToken: Token));
        _ = Assert.Throws<OverflowException>(
            () => Clusterers.KMeansFrom(Rows([0, 0], 1)).Fit(rows, cancellationToken: Token));
    }

    // The squared difference is zero as a double. One cluster never needs it, but two clusters need a second row that is
    // farther from the first center than zero.
    [Fact]
    public void SquaresThatVanishAreReportedOnlyIfTheyPreventAChoice()
    {
        var rows = Rows([0, 1e-200], 1);
        foreach (var plan in (KMeansClusterer[])[Clusterers.KMeans(1), Clusterers.KMeansFrom(Rows([0], 1))])
        {
            var model = plan.Fit(rows, cancellationToken: Token);
            Assert.Equal([5e-201], Centers(model));
            Assert.Equal(0, model.SumOfSquaredDistances);
        }

        foreach (var plan in (KMeansClusterer[])[Clusterers.KMeans(2), Clusterers.KMeansFrom(Rows([0, 1], 1))])
        {
            _ = Assert.Throws<OverflowException>(() => plan.Fit(rows, cancellationToken: Token));
        }
    }

    [Fact]
    public void ARowTooFarFromEveryCenterIsReported()
    {
        var model = Clusterers.KMeansFrom(Rows([0, 10], 1)).Fit(Rows([0, 2, 8, 10], 1), cancellationToken: Token);
        var error = Assert.Throws<OverflowException>(() => model.Assign(Rows([1, 1e200], 1), Token));
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidSettingsAreRejected()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("clusters", () => Clusterers.KMeans(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>("starts", () => Clusterers.KMeans(2, starts: 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>("maxIterations", () => Clusterers.KMeans(2, maxIterations: 0));
        foreach (var tolerance in (double[])[-1e-9, 1, double.NaN])
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => Clusterers.KMeans(2, tolerance: tolerance));
            _ = Assert.Throws<ArgumentOutOfRangeException>("tolerance",
                () => Clusterers.KMeansFrom(Rows([1], 1), tolerance));
        }

        _ = Assert.Throws<ArgumentNullException>("initialCenters", () => Clusterers.KMeansFrom(null!));
        _ = Assert.Throws<ArgumentException>("initialCenters", () => Clusterers.KMeansFrom(Rows([], 1)));
        _ = Assert.Throws<ArgumentException>("initialCenters", () => Clusterers.KMeansFrom(Tensor.Create([1.0, 2.0])));
        var error = Assert.Throws<ArgumentException>("initialCenters",
            () => Clusterers.KMeansFrom(Rows([1, 2, 3, double.NaN], 2)));
        Assert.Contains("Center 1, column 1", error.Message, StringComparison.Ordinal);

        var plan = Clusterers.KMeans(4, starts: 3, tolerance: 0.5, maxIterations: 7);
        Assert.Equal((4, 3, 0.5, 7), (plan.ClusterCount, plan.Starts, plan.Tolerance, plan.MaxIterations));
        Assert.Equal((2, 1), (Clusterers.KMeansFrom(Rows([1, 2], 1)).ClusterCount, Clusterers.KMeansFrom(Rows([1, 2], 1)).Starts));
    }

    [Fact]
    public void InvalidRowsAreRejected()
    {
        var plan = Clusterers.KMeans(2);
        _ = Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!, cancellationToken: Token));
        _ = Assert.Throws<ArgumentException>("features", () => plan.Fit(Rows([], 1), cancellationToken: Token));
        _ = Assert.Throws<ArgumentException>("features", () => plan.Fit(Rows([1], 1), cancellationToken: Token));
        _ = Assert.Throws<ArgumentException>("features", () => plan.Fit(Tensor.Create([1.0, 2.0]), cancellationToken: Token));
        _ = Assert.Throws<ArgumentException>("features",
            () => Clusterers.KMeansFrom(Rows([1, 2], 1)).Fit(Rows([1, 2, 3, 4], 2), cancellationToken: Token));
        foreach (var value in (double[])[double.NaN, double.PositiveInfinity])
        {
            var error = Assert.Throws<ArgumentException>("features",
                () => plan.Fit(Rows([1, 2, 3, value], 2), cancellationToken: Token));
            Assert.Contains("row 1, column 1", error.Message, StringComparison.Ordinal);
            _ = Assert.Throws<ArgumentException>("features",
                () => plan.FitNumeric(Matrix<float>([1, (float)value], 1), cancellationToken: Token));
        }

        var model = plan.Fit(Rows([0, 2, 8, 10], 1), cancellationToken: Token);
        _ = Assert.Throws<ArgumentNullException>("features", () => model.Assign(null!, Token));
        _ = Assert.Throws<ArgumentException>("features", () => model.Assign(Rows([1, 2], 2), Token));
        _ = Assert.Throws<ArgumentException>("features", () => model.Assign(Rows([double.NaN], 1), Token));
        _ = Assert.Throws<ArgumentException>("features",
            () => model.AssignNumeric(Matrix<int>([1, 2], 2), Token));
        _ = Assert.Throws<ArgumentException>("destination",
            () => model.AssignInto(Rows([1, 2], 1).AsReadOnlyTensorSpan(), new int[1], Token));
    }

    // The labels are half as wide as the features, so they can also share half of a value.
    [Fact]
    public void LabelsCannotReplaceTheFeaturesThatTheyComeFrom()
    {
        var model = Clusterers.KMeansFrom(Rows([1, 9], 1)).Fit(Rows([1, 9], 1), cancellationToken: Token);
        double[] values = [9, 9, 9, 9, 0, 0];
        foreach (var start in (int[])[0, 3, 7])
        {
            _ = Assert.Throws<ArgumentException>("destination", () => model.AssignInto(
                new ReadOnlyTensorSpan<double>(values.AsSpan(0, 4), [4, 1]), Labels(values, start, 4), Token));
            Assert.Equal([9, 9, 9, 9, 0, 0], values);
        }

        model.AssignInto(new ReadOnlyTensorSpan<double>(values.AsSpan(0, 4), [4, 1]), Labels(values, 8, 4), Token);
        Assert.Equal([1, 1, 1, 1], Labels(values, 8, 4));
    }

    [Fact]
    public void LabelsCanFillThePaddingBetweenFeatures()
    {
        var model = Clusterers.KMeansFrom(Rows([1, 1, 9, 9], 2)).Fit(Rows([1, 1, 9, 9], 2), cancellationToken: Token);

        // The values of a row are adjacent, with two of padding after them.
        double[] rows = [9, 9, 0, 0, 1, 1, 0, 0, 9, 9, 0, 0];
        foreach (var start in (int[])[2, 3, 6])
        {
            _ = Assert.Throws<ArgumentException>("destination", () => model.AssignInto(
                new ReadOnlyTensorSpan<double>(rows, [3, 2], [4, 1]), Labels(rows, start, 3), Token));
            Assert.Equal([9, 9, 0, 0, 1, 1, 0, 0, 9, 9, 0, 0], rows);
        }

        model.AssignInto(new ReadOnlyTensorSpan<double>(rows, [3, 2], [4, 1]), Labels(rows, 4, 3), Token);
        Assert.Equal([1, 0, 1], Labels(rows, 4, 3));

        // One value of padding follows each value of a row.
        double[] columns = [9, 0, 9, 0, 1, 0, 1, 0];
        foreach (var start in (int[])[1, 3])
        {
            _ = Assert.Throws<ArgumentException>("destination", () => model.AssignInto(
                new ReadOnlyTensorSpan<double>(columns, [2, 2], [4, 2]), Labels(columns, start, 2), Token));
            Assert.Equal([9, 0, 9, 0, 1, 0, 1, 0], columns);
        }

        model.AssignInto(new ReadOnlyTensorSpan<double>(columns, [2, 2], [4, 2]), Labels(columns, 2, 2), Token);
        Assert.Equal([1, 0], Labels(columns, 2, 2));
    }

    [Fact]
    public void ACanceledCallDoesNoWork()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var rows = Rows([0, 2, 8, 10], 1);
        var plan = Clusterers.KMeans(2);
        var model = plan.Fit(rows, cancellationToken: Token);
        foreach (var call in (Action[])
            [
                () => plan.Fit(rows, cancellationToken: source.Token),
                () => plan.FitSpan(rows.AsReadOnlyTensorSpan(), cancellationToken: source.Token),
                () => plan.FitNumeric(rows, cancellationToken: source.Token),
                () => model.Assign(rows, source.Token),
                () => model.Assign(Rows([], 1), source.Token),
                () => model.AssignInto(Rows([], 1).AsReadOnlyTensorSpan(), [], source.Token),
                () => model.AssignNumeric(Matrix<int>([], 1), source.Token),

                // The call stops before it finds that these values are not finite.
                () => model.Assign(Rows([double.NaN], 1), source.Token),
                () => model.AssignInto(Rows([double.NaN], 1).AsReadOnlyTensorSpan(), new int[1], source.Token),
                () => model.AssignNumeric(Matrix<float>([float.NaN], 1), source.Token),
            ])
        {
            var error = Assert.ThrowsAny<OperationCanceledException>(call);
            Assert.Equal(source.Token, error.CancellationToken);
        }

        int[] labels = [-1, -1, -1, -1];
        _ = Assert.ThrowsAny<OperationCanceledException>(
            () => model.AssignInto(rows.AsReadOnlyTensorSpan(), labels, source.Token));
        Assert.Equal([-1, -1, -1, -1], labels);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task CancelingAFitGivesTheCallersToken(int workers)
    {
        // The fit repeats until the request arrives, so it cannot end first.
        var rows = Rows(Uniform(2, 100_000), 5);
        var plan = Clusterers.KMeans(50, starts: int.MaxValue, tolerance: 0);
        await DelayedCancellation.RunAsync(TimeSpan.FromMilliseconds(50), token =>
        {
            var error = Assert.ThrowsAny<OperationCanceledException>(
                () => plan.Fit(rows, new FitOptions { Seed = 4, MaxDegreeOfParallelism = workers }, token));
            Assert.Equal(token, error.CancellationToken);
        });
    }

    // Uses the memory of the values for labels, and counts the start in labels.
    private static Span<int> Labels(double[] values, int start, int count)
    {
        // SAFETY: Both types can hold any bits, a double is aligned for two integers, and the view keeps the bounds.
        unsafe
        {
            return MemoryMarshal.Cast<double, int>(values.AsSpan()).Slice(start, count);
        }
    }

    private static Tensor<double> Rows(double[] values, int columns) => Matrix(values, columns);

    private static Tensor<T> Matrix<T>(T[] values, int columns) => Tensor.Create(values, [values.Length / columns, columns]);

    private static double[] Centers(KMeansModel model)
    {
        var values = new double[model.ClusterCount * model.FeatureCount];
        model.Centers.FlattenTo(values);
        return values;
    }

    private static double[] Uniform(ulong seed, int count)
    {
        var random = new Philox(seed);
        return [.. Enumerable.Range(0, count).Select(_ => random.NextDouble())];
    }

    // Compares every row with every center, one at a time.
    private static (int[] Labels, double Sum) AllPairs(double[] values, double[] centers, int columns)
    {
        var labels = new int[values.Length / columns];
        double sum = 0;
        for (var row = 0; row < labels.Length; row++)
        {
            var squares = Enumerable.Range(0, centers.Length / columns).Select(center => Enumerable.Range(0, columns)
                .Sum(column => Math.Pow(values[(row * columns) + column] - centers[(center * columns) + column], 2))).ToArray();
            labels[row] = Array.IndexOf(squares, squares.Min());
            sum += squares.Min();
        }

        return (labels, sum);
    }

    // Tries every way to divide a few rows of two columns. The clusters have numbers in order of their first rows.
    private static (double Sum, int[] Labels) BestPartition(double[] values, int clusters)
    {
        var labels = new int[values.Length / 2];
        var best = (Sum: double.PositiveInfinity, Labels: labels);
        Visit(0, 0);
        return best;

        void Visit(int row, int used)
        {
            if (row < labels.Length)
            {
                for (labels[row] = 0; labels[row] < Math.Min(clusters, used + 1); labels[row]++)
                {
                    Visit(row + 1, Math.Max(used, labels[row] + 1));
                }

                return;
            }

            if (used < clusters)
            {
                return;
            }

            var sum = Enumerable.Range(0, labels.Length).GroupBy(i => labels[i]).Sum(rows =>
                Enumerable.Range(0, 2).Sum(column =>
                {
                    var mean = rows.Average(i => values[(i * 2) + column]);
                    return rows.Sum(i => Math.Pow(values[(i * 2) + column] - mean, 2));
                }));
            if (sum < best.Sum)
            {
                best = (sum, [.. labels]);
            }
        }
    }

    // Numbers the clusters in order of their first rows, because a fit can give them any order.
    private static int[] Renumber(int[] labels)
    {
        var order = labels.Distinct().ToArray();
        return [.. labels.Select(label => Array.IndexOf(order, label))];
    }
}
