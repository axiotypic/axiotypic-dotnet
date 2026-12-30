// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class MultivariateKernelDensityTests
{
    // About 4,500 roundings of a double, for the relative error of a density or the absolute one of its logarithm.
    private const double Tolerance = 1e-12;

    private static readonly double[] s_cross = [1, 0, -1, 0, 0, 1, 0, -1];

    [Fact]
    public void FourPointsAroundTheOriginGiveTheExactDensityThere()
    {
        var table = AsTable(s_cross, 2);
        var covariance = ColumnStatistics.CovarianceMatrix(table);
        var density = MultivariateKernelDensity.Fit(table, 1);

        // Every kernel has covariance 2/3 I and is one unit from the origin.
        Assert.Equal(2.0 / 3.0, covariance[0, 0], 1e-15);
        Assert.Equal(2.0 / 3.0, covariance[1, 1], 1e-15);
        Assert.Equal(0, covariance[0, 1]);
        Assert.Equal(3 * Math.Exp(-0.75) / (4 * Math.PI), density.Density([0, 0]), 1e-15);
        Assert.Equal(Math.Log(3 / (4 * Math.PI)) - 0.75, density.LogDensity([0, 0]), 1e-15);
    }

    [Theory]
    [InlineData(4, 2, 0.7937005259840998)] // 4^(-1/6)
    [InlineData(32, 1, 0.5)] // 32^(-1/5)
    [InlineData(128, 3, 0.5)] // 128^(-1/7)
    public void ScottsRuleDependsOnTheNumbersOfRowsAndColumns(int rows, int columns, double expected)
    {
        var density = MultivariateKernelDensity.Fit(AsTable(Normal(rows * columns, 1), columns));

        Assert.Equal(expected, density.BandwidthFactor, 1e-15);
        Assert.Equal(columns, density.Dimension);
        Assert.Equal(rows, density.ObservationCount);
    }

    [Theory]
    [InlineData(25, 0.4)]
    [InlineData(1_300, 0.4)] // More rows than one pass adds up.
    [InlineData(1_300, 0.05)]
    [InlineData(25, 3)]
    public void DensitiesMatchADirectSumOfTwoDimensionalNormals(int rows, double factor)
    {
        var sample = Correlated(rows, 2);
        var density = MultivariateKernelDensity.Fit(AsTable(sample, 2), factor);

        for (var i = 0; i < 20; i++)
        {
            // Close enough to an observation that the direct sum cannot be zero.
            double[] point = [sample[2 * i] + (0.6 * factor), sample[(2 * i) + 1] - (0.3 * factor)];
            var expected = DirectDensity(sample, factor, point[0], point[1]);
            Assert.Equal(expected, density.Density(point), Tolerance * expected);

            var logarithm = Math.Log(expected);
            Assert.Equal(logarithm, density.LogDensity(point), Tolerance * Math.Max(1, Math.Abs(logarithm)));
        }
    }

    [Fact]
    public void OneVariableGivesTheCurveOfTheOneDimensionalEstimate()
    {
        var sample = Normal(80, 3);
        var density = MultivariateKernelDensity.Fit(AsTable(sample, 1));
        var bandwidth = density.BandwidthFactor * Stats.StandardDeviation<double, double>(sample);
        var curve = KernelDensity.Estimate(sample, new KernelDensityOptions { Bandwidth = bandwidth });
        var points = curve.Points.ToArray();
        var actual = new double[points.Length];
        density.Density(AsTable(points, 1), actual);

        // The curve leaves out kernels more than nine bandwidths away, which are below 1.1e-18 of their height.
        var tolerance = Tolerance * curve.Heights.ToArray().Max();
        Assert.Equal(curve.Heights.ToArray(), actual, (x, y) => Math.Abs(x - y) <= tolerance);
    }

    [Fact]
    public void TheVolumeIsOneAndTheVarianceIsWhatTheDocumentationSays()
    {
        const double Factor = 0.5;
        var sample = Correlated(40, 4);
        var density = MultivariateKernelDensity.Fit(AsTable(sample, 2), Factor);
        var covariance = ColumnStatistics.CovarianceMatrix(AsTable(sample, 2));
        var means = new double[2];
        TensorStatistics.Mean(AsTable(sample, 2), 0, means);

        // The sum over a grid with steps below half the narrowest kernel is almost exact for normal curves.
        const double Step = 0.1;
        var (volume, first, second, both) = (0.0, 0.0, 0.0, 0.0);
        for (var i = -80; i <= 80; i++)
        {
            for (var j = -80; j <= 80; j++)
            {
                var (x, y) = (i * Step, j * Step);
                var mass = density.Density([means[0] + x, means[1] + y]) * Step * Step;
                volume += mass;
                first += mass * x * x;
                second += mass * y * y;
                both += mass * x * y;
            }
        }

        var share = (39.0 / 40.0) + (Factor * Factor);
        Assert.Equal(1, volume, 1e-9);
        Assert.Equal(share * covariance[0, 0], first, 1e-9);
        Assert.Equal(share * covariance[1, 1], second, 1e-9);
        Assert.Equal(share * covariance[0, 1], both, 1e-9);
    }

    [Fact]
    public void TheOrderOfTheRowsAndOfTheVariablesDoesNotMatter()
    {
        const int Rows = 60;
        const int Columns = 4;
        var sample = Mixed(Rows, Columns, 5);
        double[] point = [0.3, -0.8, 1.1, 0.2];
        var expected = MultivariateKernelDensity.Fit(AsTable(sample, Columns)).LogDensity(point);
        var rng = new Pcg64Dxsm(6);

        for (var trial = 0; trial < 20; trial++)
        {
            int[] rowOrder = [.. Enumerable.Range(0, Rows)];
            int[] columnOrder = [.. Enumerable.Range(0, Columns)];
            rng.Shuffle(rowOrder.AsSpan());
            rng.Shuffle(columnOrder.AsSpan());
            double[] shuffled =
                [.. rowOrder.SelectMany(i => columnOrder.Select(j => sample[(i * Columns) + j]))];
            double[] moved = [.. columnOrder.Select(j => point[j])];

            Assert.Equal(
                expected, MultivariateKernelDensity.Fit(AsTable(shuffled, Columns)).LogDensity(moved), Tolerance);
        }
    }

    [Fact]
    public void ALinearChangeOfVariablesDividesTheDensityByItsDeterminant()
    {
        // y = A x + b with det A = 2 * 3 - 1 * (-1) = 7.
        var sample = Correlated(50, 7);
        double[] changed = [.. sample.Chunk(2).SelectMany(row => Change(row[0], row[1]))];
        var density = MultivariateKernelDensity.Fit(AsTable(sample, 2));
        var after = MultivariateKernelDensity.Fit(AsTable(changed, 2));

        Assert.Equal(
            density.LogDensity([0.4, -0.3]) - Math.Log(7), after.LogDensity(Change(0.4, -0.3)), Tolerance);

        static double[] Change(double x, double y) => [(2 * x) - y + 10, x + (3 * y) - 20];
    }

    [Theory]
    [InlineData(1e300, 1e300)]
    [InlineData(1e-300, 1e-300)]
    [InlineData(1e300, 1e-300)]
    public void UnitsThatOverflowTheDensityLeaveItsLogarithmFinite(double first, double second)
    {
        var sample = Correlated(50, 8);
        double[] scaled = [.. sample.Select((x, i) => x * (i % 2 == 0 ? first : second))];
        var expected = MultivariateKernelDensity.Fit(AsTable(sample, 2)).LogDensity([0.4, -0.3])
            - Math.Log(first) - Math.Log(second);
        var density = MultivariateKernelDensity.Fit(AsTable(scaled, 2));
        double[] point = [0.4 * first, -0.3 * second];

        Assert.Equal(expected, density.LogDensity(point), Tolerance * Math.Max(1, Math.Abs(expected)));
        Assert.Equal(Math.Exp(density.LogDensity(point)), density.Density(point));
    }

    [Fact]
    public void ValuesAcrossTheWholeRangeOfADoubleHaveAFiniteLogarithm()
    {
        // The distance between the ends is too large for a double. In units of 1e308, the variance is 1.7.
        const double Unit = 1e308;
        double[] sample = [-1.7 * Unit, -0.5 * Unit, 0.5 * Unit, 1.7 * Unit];
        double[] scaled = [-1.7, -0.5, 0.5, 1.7];
        var expected = MultivariateKernelDensity.Fit(AsTable(scaled, 1), 0.5).LogDensity([0.2]) - Math.Log(Unit);

        Assert.Equal(
            expected, MultivariateKernelDensity.Fit(AsTable(sample, 1), 0.5).LogDensity([0.2 * Unit]),
            Tolerance * Math.Abs(expected));
    }

    [Fact]
    public void FarFromTheDataOnlyTheLogarithmIsLeft()
    {
        // The nearest observation is (1, 0), so the squared distance is 3/2 (x - 1)². The next one is so much further
        // away that its share is zero.
        var density = MultivariateKernelDensity.Fit(AsTable(s_cross, 2), 1);
        var expected = Math.Log(3 / (4 * Math.PI)) - Math.Log(4) - (0.75 * 999 * 999);

        Assert.Equal(expected, density.LogDensity([1_000, 0]), Tolerance * -expected);
        Assert.Equal(0, density.Density([1_000, 0]));

        // The logarithm is about -7.5e299, and then below the range of a double.
        Assert.Equal(-7.5e299, density.LogDensity([1e150, 0]), 1e-12 * 7.5e299);
        Assert.Equal(double.NegativeInfinity, density.LogDensity([1e200, 0]));
        Assert.Equal(0, density.Density([1e200, 0]));

        // The variables increase together, so the calculation subtracts one infinite value from another.
        var narrow = MultivariateKernelDensity.Fit(AsTable(Correlated(30, 18), 2), 0.01);
        Assert.Equal(double.NegativeInfinity, narrow.LogDensity([double.MaxValue, double.MaxValue]));
    }

    [Fact]
    public void ANaNCoordinateGivesNaNAndAnInfiniteOneGivesZero()
    {
        var density = MultivariateKernelDensity.Fit(AsTable(Correlated(30, 9), 2));

        foreach (var infinity in (double[])[double.PositiveInfinity, double.NegativeInfinity])
        {
            Assert.Equal(double.NegativeInfinity, density.LogDensity([infinity, 0]));
            Assert.Equal(double.NegativeInfinity, density.LogDensity([infinity, infinity]));
            Assert.Equal(double.NegativeInfinity, density.LogDensity([infinity, -infinity]));
            Assert.Equal(0, density.Density([0, infinity]));
            Assert.Equal(double.NaN, density.LogDensity([infinity, double.NaN]));
        }

        // One such point does not affect the others.
        var results = new double[3];
        density.LogDensity(AsTable([0, 0, double.NaN, 0, 0, 0], 2), results);
        Assert.Equal(double.NaN, results[1]);
        Assert.Equal(density.LogDensity([0, 0]), results[0]);
        Assert.Equal(results[0], results[2]);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AnObservationThatIsNotFiniteThrows(double value)
    {
        double[] sample = [.. s_cross];
        sample[5] = value;

        var error = Assert.Throws<NumericsArgumentException>(() => MultivariateKernelDensity.Fit(AsTable(sample, 2)));
        Assert.Equal("observations", error.ParamName);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(4, 5)] // As many values as a table with more rows than columns, but transposed.
    [InlineData(0, 3)]
    [InlineData(3, 0)]
    public void ThereMustBeMoreRowsThanColumns(int rows, int columns)
    {
        var sample = Normal(rows * columns, 10);

        var error = Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<double>(sample, [rows, columns])));
        Assert.Equal("observations", error.ParamName);
        Assert.Contains("more rows than columns", error.Message, StringComparison.Ordinal);
        Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<double>(sample, [rows, columns]), 0.5));
    }

    [Fact]
    public void TheObservationsMustHaveRankTwo()
    {
        var sample = Normal(24, 11);

        Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<double>(sample)));
        Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<double>(sample, [6, 2, 2])));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void TheFactorMustBePositiveAndFinite(double factor)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => MultivariateKernelDensity.Fit(AsTable(s_cross, 2), factor));
        Assert.Equal("bandwidthFactor", error.ParamName);
    }

    [Fact]
    public void AnExtremeFactorGivesTheRightLogarithm()
    {
        var table = AsTable(s_cross, 2);

        // At an observation, only its own kernel counts. The density is 3 / (4π factor²) times 1/4.
        var expected = Math.Log(3 / (16 * Math.PI)) - (2 * Math.Log(1e-200));
        Assert.Equal(
            expected, MultivariateKernelDensity.Fit(table, 1e-200).LogDensity([1, 0]), Tolerance * expected);

        // Every kernel is flat over the data.
        expected = Math.Log(3 / (4 * Math.PI)) - (2 * Math.Log(1e200));
        Assert.Equal(
            expected, MultivariateKernelDensity.Fit(table, 1e200).LogDensity([1, 0]), Tolerance * -expected);

        // The reciprocal of this factor is too large for a double. Between the observations, so is the logarithm.
        expected = Math.Log(3 / (16 * Math.PI)) - (2 * Math.Log(double.Epsilon));
        var narrowest = MultivariateKernelDensity.Fit(table, double.Epsilon);
        Assert.Equal(expected, narrowest.LogDensity([1, 0]), Tolerance * expected);
        Assert.Equal(double.NegativeInfinity, narrowest.LogDensity([0.5, 0]));
    }

    [Fact]
    public void AKernelNarrowerThanTheRoundingOfTheOtherValuesKeepsItsShape()
    {
        // The standard deviation of the sample is 1, so the second point is four standard deviations of a kernel from
        // the observation at zero. Next to the mean of 1, a double cannot tell the two points apart.
        var density = MultivariateKernelDensity.Fit(AsTable([0, 1, 2], 1), 1e-17);
        var peak = -Math.Log(3) - Math.Log(1e-17) - (0.5 * Math.Log(2 * Math.PI));
        var results = new double[2];
        density.LogDensity(AsTable([0, 4e-17], 1), results);

        Assert.Equal(peak, results[0], Tolerance * peak);
        Assert.Equal(peak - 8, results[1], Tolerance * peak);
        Assert.Equal(results[1], density.LogDensity([4e-17]));
    }

    [Fact]
    public void NarrowKernelsKeepTheirShapeInTwoDimensions()
    {
        // The variances are 5/3 and the covariance is 4/3. The determinant is 1, so the inverse has 5/3 and -4/3.
        const double Factor = 1e-20;
        double[] sample = [0, 0, 1, 2, 2, 1, 3, 3];
        var density = MultivariateKernelDensity.Fit(AsTable(sample, 2), Factor);
        var peak = -Math.Log(4) - Math.Log(2 * Math.PI) - (2 * Math.Log(Factor));

        foreach (var (x, y) in (ReadOnlySpan<(double, double)>)[(0, 0), (1, 0), (0, -2), (3, 3), (-1, 2)])
        {
            var squares = ((5 * ((x * x) + (y * y))) - (8 * x * y)) / 3;
            Assert.Equal(
                peak - (squares / 2), density.LogDensity([x * Factor, y * Factor]), Tolerance * peak);
        }
    }

    [Theory]
    [InlineData(1e-308)]
    [InlineData(double.Epsilon)]
    [InlineData(1.7e308)]
    public void TheSmallestAndLargestUnitsWorkWithScottsRule(double unit)
    {
        var expected = MultivariateKernelDensity.Fit(AsTable([-1, 0, 1], 1)).LogDensity([1]) - Math.Log(unit);
        var density = MultivariateKernelDensity.Fit(AsTable([-unit, 0, unit], 1));

        Assert.Equal(expected, density.LogDensity([unit]), Tolerance * Math.Abs(expected));
        Assert.Equal(expected, density.LogDensity([-unit]), Tolerance * Math.Abs(expected));
    }

    [Theory]
    [InlineData(1e-308, double.Epsilon)]
    [InlineData(1.7e308, 1e308)]
    public void AnExtremeUnitAndFactorTogetherGiveAFiniteLogarithm(double unit, double factor)
    {
        // At an observation, a narrow kernel leaves only its own peak. Wide ones all add their peaks.
        var density = MultivariateKernelDensity.Fit(AsTable([-unit, 0, unit], 1), factor);
        var kernels = factor < 1 ? 1 : 3;
        var expected = Math.Log(kernels / 3.0) - Math.Log(unit) - Math.Log(factor) - (0.5 * Math.Log(2 * Math.PI));

        Assert.Equal(expected, density.LogDensity([0]), Tolerance * Math.Abs(expected));
        Assert.Equal(expected, density.LogDensity([unit]), Tolerance * Math.Abs(expected));
    }

    [Fact]
    public void AWideKernelOnSmallValuesReachesOrdinaryPoints()
    {
        // The standard deviation of a kernel is 1e-300 times 1e308, so the point is two of them away.
        var density = MultivariateKernelDensity.Fit(AsTable([-1e-300, 0, 1e-300], 1), 1e308);
        var expected = -Math.Log(1e8) - (0.5 * Math.Log(2 * Math.PI)) - 2;

        Assert.Equal(expected, density.LogDensity([2e8]), Tolerance * -expected);
        Assert.Equal(Math.Exp(expected), density.Density([2e8]), 1e-11 * Math.Exp(expected));
    }

    [Fact]
    public void TheDistanceBetweenAPointAndAnObservationCanBeTooLargeForADouble()
    {
        const double Largest = double.MaxValue;
        double[] sample = [-1, -0.5, 0.25];
        double[] scaled = [.. sample.Select(value => value * Largest)];

        foreach (var factor in (double[])[0.5, 1e300])
        {
            var expected =
                MultivariateKernelDensity.Fit(AsTable(sample, 1), factor).LogDensity([1]) - Math.Log(Largest);
            var density = MultivariateKernelDensity.Fit(AsTable(scaled, 1), factor);
            Assert.Equal(expected, density.LogDensity([Largest]), Tolerance * Math.Abs(expected));
        }
    }

    public static TheoryData<string> DependentTables =>
    [
        "constant", "constant far from zero", "constant apart from rounding", "equal rows", "sum",
        "same length in two units",
        "same length in two units, far from zero", "same length in two units, single precision",
        "shares that add up to one", "too few distinct rows",
    ];

    [Theory]
    [MemberData(nameof(DependentTables))]
    public void ColumnsThatOthersDetermineThrow(string name)
    {
        var x = Normal(30, 12);
        var y = Normal(30, 13);
        double[][] columns = name switch
        {
            "constant" => [x, [.. x.Select(_ => 3.0)]],
            "constant far from zero" => [x, [.. x.Select(_ => 1e15 / 3)]],
            // Ten tenths add up to a little less than one.
            "constant apart from rounding" =>
                [x, [.. x.Select((_, i) => i % 2 == 0 ? 1.0 : Enumerable.Repeat(0.1, 10).Sum())]],
            "equal rows" => [[.. x.Select(_ => 1.5)], [.. x.Select(_ => -2.5)]],
            "sum" => [x, y, [.. x.Zip(y, (a, b) => a + b)]],
            "same length in two units" => [[.. x.Select(Height)], [.. x.Select(a => Height(a) / 2.54)]],
            "same length in two units, far from zero" =>
                [[.. x.Select(a => 1e8 + a)], [.. x.Select(a => (1e8 + a) / 2.54)]],
            "same length in two units, single precision" =>
                [[.. x.Select(a => (double)(float)Height(a))], [.. x.Select(a => (double)((float)Height(a) / 2.54f))]],
            "shares that add up to one" => [[.. x.Select(Share)], [.. x.Select(a => 1 - Share(a))]],
            _ => [[.. x.Select((_, i) => (double)(i % 2))], [.. x.Select((_, i) => i % 2 == 0 ? 7.1 : -3.3)]],
        };
        double[] sample = [.. Enumerable.Range(0, 30).SelectMany(i => columns.Select(column => column[i]))];

        var error = Assert.Throws<NumericsArgumentException>(() =>
        {
            if (name.EndsWith("single precision", StringComparison.Ordinal))
            {
                float[] single = [.. sample.Select(value => (float)value)];
                MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<float>(single, [30, columns.Length]));
            }
            else
            {
                MultivariateKernelDensity.Fit(AsTable(sample, columns.Length));
            }
        });
        var isConstant = name.StartsWith("constant", StringComparison.Ordinal) || name == "equal rows";
        Assert.Equal("observations", error.ParamName);
        Assert.Contains(
            isConstant ? "the same value in every row" : "a weighted sum of other columns", error.Message,
            StringComparison.Ordinal);

        static double Height(double value) => 170 + (9 * value);

        static double Share(double value) => 1 / (1 + Math.Exp(value));
    }

    [Fact]
    public void TheMessageNamesTheColumnToLeaveOut()
    {
        double[] constant = [1, 5, 2, 5, 4, 5, 3, 5];

        var error = Assert.Throws<NumericsArgumentException>(() => MultivariateKernelDensity.Fit(AsTable(constant, 2)));
        Assert.StartsWith("Column 1, counting from zero,", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RepeatedRowsCountEachTime()
    {
        // Three copies of every row divide the same sum of squares, times three, by 3n - 1 in place of n - 1.
        const int Rows = 20;
        var sample = Correlated(Rows, 14);
        double[] repeated = [.. sample.Chunk(2).SelectMany(row => Enumerable.Repeat(row, 3)).SelectMany(row => row)];
        var density = MultivariateKernelDensity.Fit(AsTable(sample, 2), 0.4);
        var factor = 0.4 * Math.Sqrt(((3.0 * Rows) - 1) / (3 * (Rows - 1)));
        var same = MultivariateKernelDensity.Fit(AsTable(repeated, 2), factor);

        Assert.Equal(3 * Rows, same.ObservationCount);
        Assert.Equal(density.LogDensity([0.5, 0.2]), same.LogDensity([0.5, 0.2]), Tolerance);

        // One more copy of a row adds to the density there.
        var heavier = MultivariateKernelDensity.Fit(AsTable([.. sample, sample[0], sample[1]], 2), 0.4);
        Assert.True(heavier.Density(sample.AsSpan(0, 2)) > density.Density(sample.AsSpan(0, 2)));
    }

    [Fact]
    public void ManyPointsGiveTheResultsOfEachAlone()
    {
        const int Count = 9;
        var density = MultivariateKernelDensity.Fit(AsTable(Mixed(40, 3, 15), 3));
        var points = Normal(Count * 3, 16);
        var transposed = new double[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            transposed[(i % 3 * Count) + (i / 3)] = points[i];
        }

        double[] single = [.. points.Chunk(3).Select(point => density.LogDensity(point))];
        var logs = new double[Count + 1];
        var heights = new double[Count + 1];
        var strided = new double[Count];
        logs[Count] = heights[Count] = 42;
        density.LogDensity(AsTable(points, 3), logs);
        density.Density(AsTable(points, 3), heights);
        density.LogDensity(new ReadOnlyTensorSpan<double>(transposed, [Count, 3], [1, Count]), strided);

        Assert.Equal([.. single, 42], logs);
        Assert.Equal([.. single.Select(Math.Exp), 42], heights);
        Assert.Equal(single, strided);
        density.Density(new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [0, 3]), []);
    }

    [Fact]
    public void PointsOfTheWrongSizeThrowBeforeAnythingIsWritten()
    {
        var density = MultivariateKernelDensity.Fit(AsTable(s_cross, 2));
        double[] destination = [7, 7];
        double[] shared = [0, 1, 2, 3];

        Assert.Equal("point", Assert.Throws<NumericsArgumentException>(() => density.Density([0])).ParamName);
        Assert.Equal("point", Assert.Throws<NumericsArgumentException>(() => density.LogDensity([0, 0, 0])).ParamName);
        Assert.Equal("points", Assert.Throws<NumericsArgumentException>(
            () => density.Density(AsTable([0, 0, 0, 0, 0, 0], 3), destination)).ParamName);
        Assert.Throws<NumericsArgumentException>(
            () => density.LogDensity(new ReadOnlyTensorSpan<double>([0, 0]), destination));
        Assert.Equal("destination", Assert.Throws<NumericsArgumentException>(
            () => density.LogDensity(AsTable([0, 0, 0, 0, 0, 0], 2), destination)).ParamName);
        Assert.Throws<NumericsArgumentException>(() => density.LogDensity(AsTable(shared, 2), shared.AsSpan(1, 2)));
        Assert.Equal([7, 7], destination);
        Assert.Equal([0, 1, 2, 3], shared);
    }

    [Fact]
    public void TheEstimateKeepsItsOwnCopyOfTheObservations()
    {
        var sample = Correlated(20, 17);
        var density = MultivariateKernelDensity.Fit(AsTable(sample, 2));
        var expected = density.LogDensity([0, 0]);
        Array.Clear(sample);

        Assert.Equal(expected, density.LogDensity([0, 0]));
    }

    [Fact]
    public void OtherNumberTypesGiveTheSameDensity()
    {
        // Whole numbers this large are exact in a double, but the next one would not be.
        const long Large = (1L << 53) - 8;
        long[] whole = [Large, 1, Large + 2, 5, Large + 4, 2, Large + 7, 3];
        double[] converted = [.. whole.Select(value => (double)value)];
        double[] near = [.. whole.Select((value, i) => i % 2 == 0 ? (double)(value - Large) : value)];
        var expected = MultivariateKernelDensity.Fit(AsTable(near, 2)).LogDensity([3, 2]);

        AssertClose(MultivariateKernelDensity.Fit(AsTable(converted, 2)));
        AssertClose(MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<long>(whole, [4, 2])));
        AssertClose(MultivariateKernelDensity.Fit(
            new ReadOnlyTensorSpan<decimal>([.. whole.Select(value => (decimal)value)], [4, 2])));
        AssertClose(MultivariateKernelDensity.Fit(
            new ReadOnlyTensorSpan<BigInteger>([.. whole.Select(value => (BigInteger)value)], [4, 2])));

        void AssertClose(MultivariateKernelDensity density) =>
            Assert.Equal(expected, density.LogDensity([Large + 3, 2]), Tolerance);
    }

    [Fact]
    public void WholeNumbersThatDependOnEachOtherThrowEvenIfADoubleRoundsThem()
    {
        // Near 2^60, the doubles are 128 or 256 apart. Rounding is then all that separates the second column from a
        // multiple of the first.
        var rng = new Pcg64Dxsm(19);
        long[] values = [.. Enumerable.Range(0, 30).SelectMany(_ =>
        {
            var offset = (long)(20_000 * rng.NextDouble());
            return (long[])[(1L << 60) + offset, (1L << 60) - (3 * offset)];
        })];

        var error = Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<long>(values, [30, 2])));
        Assert.Contains("a weighted sum of other columns", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AWholeNumberThatRoundsToTheLastExactOneIsNotTreatedAsExact()
    {
        // In both tables, the first column is a constant plus a multiple of the second. A double rounds 2^53 + 1 to
        // 2^53, and then the rows no longer lie on a line.
        const long Limit = 1L << 53;
        long[] close = [Limit - 3, 0, Limit - 1, 1, Limit + 1, 2];
        long[] apart = [Limit - 39, 0, Limit - 19, 1, Limit + 1, 2];

        Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<long>(close, [3, 2])));
        var error = Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<long>(apart, [3, 2])));
        Assert.Contains("a weighted sum of other columns", error.Message, StringComparison.Ordinal);

        // One less and every value is exact, so rows that are not on a line give a density.
        long[] exact = [Limit - 4, 0, Limit - 2, 1, Limit - 1, 2];
        Assert.Equal(2, MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<long>(exact, [3, 2])).Dimension);
    }

    [Fact]
    public void AFractionThatRoundsToAWholeNumberIsNotTreatedAsExact()
    {
        // From 2^52 on, a double holds only whole numbers, so it rounds the second value.
        const decimal Start = 1L << 52;
        decimal[] values = [Start + 10, 0, Start + 20.5m, 1, Start + 31, 2];

        var error = Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<decimal>(values, [3, 2])));
        Assert.Contains("a weighted sum of other columns", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValuesThatADoubleCannotTellApartThrow()
    {
        // The decimals differ, but every one of them is 1 as a double. A density could not place a point between them.
        decimal[] close = [1.0000000000000000000001m, 1.0000000000000000000002m, 1.0000000000000000000004m];
        BigInteger[] large = [BigInteger.Pow(10, 400), 1, 2];

        Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<decimal>(close, [3, 1])));
        Assert.Throws<NumericsArgumentException>(
            () => MultivariateKernelDensity.Fit(new ReadOnlyTensorSpan<BigInteger>(large, [3, 1])));
    }

    private static ReadOnlyTensorSpan<double> AsTable(double[] values, int columns) =>
        new(values, [values.Length / columns, columns]);

    private static double[] Normal(int count, int seed) =>
        NormalDistribution.Standard.Sample(count, new Pcg64Dxsm((ulong)seed));

    // Pairs from a population with standard deviations of 1 and a correlation of 0.8.
    private static double[] Correlated(int rows, int seed)
    {
        var values = Normal(2 * rows, seed);
        for (var i = 0; i < values.Length; i += 2)
        {
            values[i + 1] = (0.8 * values[i]) + (0.6 * values[i + 1]);
        }

        return values;
    }

    // Each column adds half of the one before it.
    private static double[] Mixed(int rows, int columns, int seed)
    {
        var values = Normal(rows * columns, seed);
        for (var i = 0; i < values.Length; i++)
        {
            values[i] += i % columns == 0 ? 0 : 0.5 * values[i - 1];
        }

        return values;
    }

    // Writes out the sum of bivariate normal densities, with the inverse of a 2 by 2 matrix in place of a
    // factorization.
    private static double DirectDensity(double[] sample, double factor, double x, double y)
    {
        var rows = sample.Length / 2;
        double[] first = [.. sample.Where((_, i) => i % 2 == 0)];
        double[] second = [.. sample.Where((_, i) => i % 2 == 1)];
        var (meanX, meanY) = (first.Average(), second.Average());
        var a = factor * factor * first.Sum(value => (value - meanX) * (value - meanX)) / (rows - 1);
        var c = factor * factor * second.Sum(value => (value - meanY) * (value - meanY)) / (rows - 1);
        var b = factor * factor * first.Zip(second, (u, v) => (u - meanX) * (v - meanY)).Sum() / (rows - 1);
        var determinant = (a * c) - (b * b);
        return first.Zip(second, (u, v) =>
        {
            var (dx, dy) = (x - u, y - v);
            var squares = ((c * dx * dx) - (2 * b * dx * dy) + (a * dy * dy)) / determinant;
            return Math.Exp(-0.5 * squares) / (2 * Math.PI * Math.Sqrt(determinant));
        }).Sum() / rows;
    }
}
