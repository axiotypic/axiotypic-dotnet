// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Checks the rank rule on designs whose rank follows from how they are made, with the default tolerance.</summary>
public sealed partial class DesignRankTests
{
    // 24 December 2025 in seconds since 1970, and in ticks of 100 ns since year 1.
    private const double UnixSeconds = 1_766_534_400;
    private const double Ticks = 639_021_312_000_000_000;

    private const int MillionRows = 1_000_000;

    // Each design names the columns that are combinations of earlier ones. Those with a known limit have their own tests.
    private static readonly Dictionary<string, Func<(DesignMatrix Design, string[] Aliased)>> s_designs = new()
    {
        ["intercept and every group"] = () => (WithIntercept(("a", [1, 1, 0, 0, 0, 0]), ("b", [0, 0, 1, 1, 0, 0]),
            ("c", [0, 0, 0, 0, 1, 1])), ["c"]),
        ["columns that differ by 1e-6"] = () => (NearlyAliased(200, 1e-6), []),
        ["columns that differ by 1e-10"] = () => (NearlyAliased(200, 1e-10), []),
        ["badly scaled"] = () => (WithIntercept(("large", Uniform(1, 100, x => x * 1e12)), ("small", Uniform(2, 100, x => x / 1e12))), []),
        ["well conditioned"] = () => (WithIntercept(("x", Uniform(1, 100)), ("z", Uniform(2, 100))), []),
        ["powers of a year over ten years"] = () => (WithIntercept(("year", Years(1)), ("square", Years(2)), ("cube", Years(3))), []),
        ["milliseconds within one minute"] = () => (WithIntercept(("time", Uniform(1, 100, x => Math.Round((UnixSeconds + 60 * x) * 1e3))),
            ("z", Uniform(2, 100))), []),
        ["two factors with an empty cell"] = () => (WithIntercept(("b", [0, 0, 1, 1, 0, 0, 1, 1, 0, 0]), ("y", [0, 0, 0, 0, 1, 1, 1, 1, 0, 0]),
            ("z", [0, 0, 0, 0, 0, 0, 0, 0, 1, 1]), ("b:y", [0, 0, 0, 0, 0, 0, 1, 1, 0, 0]), ("b:z", new double[10])), ["b:z"]),
        ["five rows and eight columns"] = () => (WithIntercept([.. Enumerable.Range(1, 7).Select(j => ($"x{j}", Uniform((ulong)j, 5)))]),
            ["x5", "x6", "x7"]),
        ["a column of zeros"] = () => (WithIntercept(("x", Uniform(1, 20)), ("zero", new double[20]), ("z", Uniform(2, 20))), ["zero"]),
        ["total of three shares"] = () => (WithIntercept(("x", Uniform(1, 100)), ("total", Totals(3, 100))), ["total"]),
        ["total of a thousand shares"] = () => (WithIntercept(("x", Uniform(1, 100)), ("total", Totals(1000, 100))), ["total"]),
        ["Celsius and Kelvin"] = () => (WithIntercept(("c", Uniform(1, 50, x => 15 + 10 * x)), ("k", Uniform(1, 50, x => 15 + 10 * x + 273.15))), ["k"]),
        ["two independent combinations"] = () =>
        {
            double[] a = Uniform(1, 50), b = Uniform(2, 50), c = Uniform(3, 50);
            return (WithIntercept(("a", a), ("a again", Map(a, x => x / 3)), ("b", b), ("sum", Map(a, b, (x, y) => x + 2 * y)), ("c", c)),
                ["a again", "sum"]);
        },
        ["a total of shares without an intercept"] = () => (Without(("total", Totals(3, 100)), ("x", Uniform(1, 100))), []),
        ["what is left of a total"] = () => (Without(("total", Totals(3, 100)), ("x", Uniform(1, 100)), ("rest", Uniform(1, 100, x => 1 - x))), ["rest"]),
        ["no intercept, and every group"] = () => (Without(("a", [1, 1, 0, 0]), ("b", [0, 0, 1, 1]), ("one", [1, 1, 1, 1])), ["one"]),
        ["one row"] = () => (WithIntercept(("x", [3])), ["x"]),
    };

    private static readonly JsonElement s_nist = ReferenceFile.Load("nist_least_squares.json").GetProperty("cases");

    public static TheoryData<string> Designs => [.. s_designs.Keys];

    public static TheoryData<string> NistDatasets => ReferenceFile.Names(s_nist);

    [Theory]
    [MemberData(nameof(Designs))]
    public void EveryCombinationIsFoundAndNothingElse(string name)
    {
        var (design, aliased) = s_designs[name]();
        Check(design, aliased);
    }

    [Theory]
    [MemberData(nameof(NistDatasets))]
    public void TheCertifiedNistRegressionsHaveIndependentColumns(string name)
    {
        // NIST certifies an estimate for every coefficient. Filip has the powers of a predictor from 1 to 10.
        var test = ReferenceFile.Find(s_nist, name);
        var x = ReferenceFile.Doubles(test.GetProperty("x"));
        var rows = test.GetProperty("y").GetArrayLength();
        var columns = x.Length / rows;
        (string, double[])[] predictors = [.. Enumerable.Range(0, columns).Select(j =>
            ($"x{j}", Enumerable.Range(0, rows).Select(i => x[i * columns + j]).ToArray()))];
        Check(test.GetProperty("intercept").GetBoolean() ? WithIntercept(predictors) : Without(predictors), []);
    }

    [Theory]
    [MemberData(nameof(Designs))]
    public void UnitsDoNotChangeTheAnswer(string name)
    {
        var (design, aliased) = s_designs[name]();
        foreach (var scale in new[] { 1000, 1e-9, -1, Math.ScaleB(1, 300), Math.ScaleB(1, -300) })
        {
            for (var j = 0; j < design.ColumnCount; j++)
            {
                Check(Without([.. design.Schema.Columns.Select((column, k) =>
                    (column.DisplayName, Map(Column(design, k), x => k == j ? x * scale : x)))]), aliased);
            }

            Check(Without([.. design.Schema.Columns.Select((column, k) =>
                (column.DisplayName, Map(Column(design, k), x => x * scale)))]), aliased);
        }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    [InlineData(MillionRows)]
    public void ATimeInOtherUnitsIsACombination(int rows)
    {
        // One day, in milliseconds and in seconds.
        var time = Uniform(1, rows, x => Math.Round((UnixSeconds + 86_400 * x) * 1e3));
        Check(WithIntercept(("ms", time), ("s", Map(time, x => x / 1000))), ["s"]);
        Check(WithIntercept(("s", Map(time, x => x / 1000)), ("ms", time)), ["ms"]);
        Check(WithIntercept(("ms", time), ("elapsed", Map(time, x => x - time[0]))), ["elapsed"]);
    }

    [Theory]
    [InlineData(1e-10, true)]
    [InlineData(1e-13, false)]
    public void NearlyEqualColumnsAreToldApartDownToTheTolerance(double gap, bool independent)
    {
        // The number of rows does not change the answer. The share that is left is about a quarter of the gap.
        foreach (var rows in new[] { 200, MillionRows })
        {
            Check(NearlyAliased(rows, gap), independent ? [] : ["near"]);
        }
    }

    [Fact]
    public void TheCalculationAddsAlmostNoRoundingOfItsOwn()
    {
        // Of the steps that make the sum, only 3 * a rounds. So a tolerance far below the default finds the combination.
        // One pass of the calculation would leave more than 1e-15. How much more depends on the processor.
        double[] x = Uniform(1, MillionRows), near = Map(x, Uniform(2, MillionRows), (a, b) => a + 1e-3 * b);
        var design = WithIntercept(("x", x), ("near", near), ("z", Uniform(3, MillionRows)), ("sum", Map(x, near, (a, b) => 3 * a - 2 * b)));

        Assert.Equal(["sum"], DesignRank.Create(design, 5e-16).AliasedColumns.Select(column => column.DisplayName));
    }

    [Fact]
    public void TheLimitCountsTheColumnAndItsPieces()
    {
        // The third column is (b - a) / 2^-10 plus 2^-20 in a direction of its own. What is left is 2^-20. The column
        // has size √(1 + 2^-40), and the pieces have sizes 2^10 and 2^10 √(1 + 2^-20).
        double gap = Math.ScaleB(1, -10), rest = Math.ScaleB(1, -20);
        var design = Without(("a", [1, 0, 0]), ("b", [1, gap, 0]), ("c", [0, 1, rest]));
        var share = rest / (Math.Sqrt(1 + rest * rest) + (1 + Math.Sqrt(1 + gap * gap)) / gap);

        Assert.Equal(3, DesignRank.Create(design, share * (1 - 1e-9)).Rank);
        Assert.Equal(2, DesignRank.Create(design, share * (1 + 1e-9)).Rank);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1e12)]
    public void TheInterceptIsAPieceToo(double origin)
    {
        // What is left of the predictor is (-1, 0, 1).
        var design = WithIntercept(("x", [origin - 1, origin, origin + 1]));
        var share = Math.Sqrt(2) / (Math.Sqrt(3 * origin * origin + 2) + origin * Math.Sqrt(3));

        Assert.Equal(2, DesignRank.Create(design, share * (1 - 1e-3)).Rank);
        Assert.Equal(1, DesignRank.Create(design, share * (1 + 1e-3)).Rank);
    }

    [Fact]
    public void OrderDecidesWhichColumnIsNamedButNotHowMany()
    {
        (string, double[])[] columns = [("a", Uniform(1, 30)), ("b", Uniform(2, 30)), ("sum", Map(Uniform(1, 30), Uniform(2, 30), (x, y) => x + y))];
        foreach (var order in new int[][] { [0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0] })
        {
            Check(WithIntercept([.. order.Select(k => columns[k])]), [columns[order[2]].Item1]);
        }
    }

    [Fact]
    public void TheRankIsNeverMoreThanTheNumberOfRows()
    {
        // The two passes leave about 1e-32 of a sixth column, which is far more than this tolerance allows.
        var design = WithIntercept([.. Enumerable.Range(1, 7).Select(j => ($"x{j}", Uniform((ulong)j, 5)))]);
        Assert.Equal(5, DesignRank.Create(design, 1e-100).Rank);
    }

    [Fact]
    public void ValuesNearTheEndsOfTheRangeOfADoubleKeepTheirRank()
    {
        double[] x = [1, 0, 1, 0], z = [0, 1, 1, 0];
        Check(Without(("large", Map(x, v => v * double.MaxValue)), ("small", Map(z, v => v * double.Epsilon))), []);
        Check(Without(("large", Map(x, v => v * double.MaxValue)), ("small", Map(x, v => v * double.Epsilon))), ["small"]);
    }

    [Fact]
    public void LargePiecesDoNotOverflowTheLimit()
    {
        // The pieces that rebuild the last column have sizes of 2^1023. Their sum is out of range, but 2^-1030 of it is
        // 1/64. In the first design a column of size 1 is left, and in the second nothing is.
        double gap = Math.ScaleB(1, -1023), tolerance = Math.ScaleB(1, -1030);
        Assert.Equal(3, DesignRank.Create(Without(("a", [1, 0, 0]), ("b", [1, gap, 0]), ("c", [0, 1, 1])), tolerance).Rank);

        var rank = DesignRank.Create(Without(("a", [1, 0, 0]), ("b", [1, gap, 0]), ("c", [0, 1, 0])), tolerance);
        Assert.Equal(["c"], rank.AliasedColumns.Select(column => column.DisplayName));
        Assert.All<double[]>([[1, 1, 0], [0, gap, 1]], weights => Assert.True(IsEstimable(rank, weights), Show(weights)));
        Assert.All([.. Singles(3), [1, 1, 0.5]], weights => Assert.False(IsEstimable(rank, weights), Show(weights)));

        // Here the coefficient of b is 1.5 × 2^1023, and that times an entry of 1.5 is itself out of range.
        var infinite = DesignRank.Create(Without(("a", [1, 0, 0]), ("b", [1, gap, 0]), ("c", [0, 1.5, 0])), tolerance);
        Assert.False(IsEstimable(infinite, [0, 1.5, 0]));
    }

    [Theory]
    [InlineData(1, 0.6e-3, 0)]
    [InlineData(1, 2.4e-3, 1)]
    [InlineData(1e7, 22e-3, 0)]
    [InlineData(1e7, 88e-3, 1)]
    public void ShortTimeSpansHaveTheDocumentedLimit(double unitsPerSecond, double seconds, int independent)
    {
        // The documented limits for evenly spread times are 1.2 ms for Unix time and 44 ms for .NET ticks. These are half
        // and twice as long.
        var ticks = unitsPerSecond == 1e7;
        var time = Uniform(1, 1000, x => ticks ? Ticks + Math.Round(x * seconds * 1e7) : UnixSeconds * 1e9 + Math.Round(x * seconds * 1e9));
        Assert.Equal(1 + independent, DesignRank.Create(WithIntercept(("time", time))).Rank);

        // Subtracting the first value makes the span clear.
        Check(WithIntercept(("time", Map(time, x => x - time[0]))), []);
    }

    [Fact]
    public void OneLateTimeAmongManyEqualOnesIsNotEnough()
    {
        // All the times of the first design are within 1 ms, and those of the second within 10 ms.
        Check(WithIntercept(("time", [UnixSeconds, UnixSeconds + 0.001])), []);
        Check(WithIntercept(("time", [.. Enumerable.Repeat(UnixSeconds, 9999), UnixSeconds + 0.01])), ["time"]);
    }

    [Fact]
    public void AStartAndAnEndVeryCloseTogetherNeedADurationOrALowerTolerance()
    {
        // Unix microseconds over one day. The end is up to 200 µs after the start.
        var start = Uniform(1, 200, x => Math.Round((UnixSeconds + 86_400 * x) * 1e6));
        var duration = Uniform(2, 200, x => Math.Round(200 * x));
        var both = WithIntercept(("start", start), ("end", Map(start, duration, (x, y) => x + y)));

        Check(both, ["end"]);
        Check(WithIntercept(("start", start), ("duration", duration)), []);
        Assert.Equal(3, DesignRank.Create(both, 1e-15).Rank);
    }

    [Fact]
    public void ACombinationInSinglePrecisionNeedsAHigherTolerance()
    {
        double[] x = Uniform(1, 100), z = Uniform(2, 100);
        var design = WithIntercept(("x", x), ("z", z), ("sum", Map(x, z, (a, b) => (float)(a + b))));

        Check(design, []);
        Assert.Equal(["sum"], DesignRank.Create(design, 1e-6).AliasedColumns.Select(column => column.DisplayName));
    }

    [Theory]
    [InlineData(10_000, true)]
    [InlineData(100_000, false)]
    public void RoundingThatBuildsUpOverManyRowsHidesACombination(int rows, bool found)
    {
        // The clock is a tenth of the row number, apart from the rounding of each addition.
        double[] row = new double[rows], clock = new double[rows];
        for (var i = 1; i < rows; i++)
        {
            row[i] = i;
            clock[i] = clock[i - 1] + 0.1;
        }

        Check(WithIntercept(("row", row), ("clock", clock)), found ? ["clock"] : []);
    }

    [Fact]
    public void TheResultReportsTheToleranceAndTheSchema()
    {
        var design = WithIntercept(("x", Uniform(1, 10)));
        Assert.Equal(1e-13, DesignRank.Create(design).Tolerance);
        Assert.Equal(1e-7, DesignRank.Create(design, 1e-7).Tolerance);
        Assert.Same(design.Schema, DesignRank.Create(design).Schema);
    }

    [Fact]
    public void InvalidArgumentsAreNamed()
    {
        var design = WithIntercept(("x", [1, 2, 3]));
        Assert.Throws<ArgumentNullException>("design", () => DesignRank.Create(null!));
        foreach (var tolerance in new[] { 0, 1, -1e-13, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => DesignRank.Create(design, tolerance));
        }

        Assert.Throws<ArgumentException>("design", () => DesignRank.Create(WithIntercept(("x", [1, double.NaN, 3]))));
    }

    private static void Check(DesignMatrix design, string[] aliased)
    {
        var result = DesignRank.Create(design);
        Assert.Equal(aliased, result.AliasedColumns.Select(column => column.DisplayName));
        Assert.Equal(design.ColumnCount - aliased.Length, result.Rank);
    }

    private static DesignMatrix NearlyAliased(int rows, double gap)
    {
        var x = Uniform(1, rows);
        return WithIntercept(("x", x), ("near", Map(x, Uniform(2, rows), (a, b) => a + gap * b)), ("z", Uniform(3, rows)));
    }

    private static DesignMatrix WithIntercept(params (string Name, double[] Values)[] columns) =>
        Build(new DesignMatrixBuilder().Intercept(), columns);

    private static DesignMatrix Without(params (string Name, double[] Values)[] columns) =>
        Build(new DesignMatrixBuilder(), columns);

    private static DesignMatrix Build(DesignMatrixBuilder builder, (string Name, double[] Values)[] columns)
    {
        foreach (var (name, values) in columns)
        {
            builder.Continuous(name, values);
        }

        return builder.Build();
    }

    private static double[] Column(DesignMatrix design, int column) =>
        [.. Enumerable.Range(0, design.RowCount).Select(i => design[i, column])];

    private static double[] Uniform(ulong seed, int count, Func<double, double>? map = null)
    {
        var random = new Pcg64Dxsm(seed);
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = random.NextDouble();
        }

        return map is null ? values : Map(values, map);
    }

    private static double[] Years(int power) => [.. Enumerable.Range(2015, 10).Select(year => Math.Pow(year, power))];

    // Shares of a whole, added up one at a time. Each total is 1 apart from rounding.
    private static double[] Totals(int shares, int rows)
    {
        var totals = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            var parts = Uniform((ulong)i + 1, shares);
            var whole = parts.Sum();
            foreach (var part in parts)
            {
                totals[i] += part / whole;
            }
        }

        Assert.Contains(totals, total => total != 1);
        return totals;
    }

    private static double[] Map(double[] values, Func<double, double> map) => Array.ConvertAll(values, x => map(x));

    private static double[] Map(double[] first, double[] second, Func<double, double, double> map) =>
        [.. first.Zip(second, map)];
}
