// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Checks which contrasts are estimable where the answer follows from how the design is made.</summary>
public sealed partial class DesignRankTests
{
    // Each design has contrasts that the data can estimate and contrasts that they cannot. A contrast has one entry for
    // each column.
    private static readonly Dictionary<string, Func<int, (DesignMatrix Design, double[][] Estimable, double[][] Refused)>> s_contrasts = new()
    {
        ["an intercept and every group"] = rows => (
            WithIntercept(("a", Level(rows, 1, 4, 0)), ("b", Level(rows, 1, 4, 1)), ("c", Level(rows, 1, 4, 2)), ("d", Level(rows, 1, 4, 3))),
            // Differences between groups, one against the mean of the rest, group means and the mean of all groups.
            [[0, 1, -1, 0, 0], [0, 1, 0, 0, -1], [0, 1, -1.0 / 3, -1.0 / 3, -1.0 / 3], [1, 1, 0, 0, 0], [1, 0, 0, 0, 1], [1, 0.25, 0.25, 0.25, 0.25]],
            [.. Singles(5), [0, 1, 1, 0, 0], [0, 1, -1.01, 0, 0], [1, 1.01, 0, 0, 0], [0, 1, 1, 1, 1]]),
        ["two factors"] = rows => (
            WithIntercept(("a", Level(rows, 1, 3, 0)), ("b", Level(rows, 1, 3, 1)), ("c", Level(rows, 1, 3, 2)),
                ("x", Level(rows, 3, 2, 0)), ("y", Level(rows, 3, 2, 1))),
            [[0, 1, -1, 0, 0, 0], [0, 1, 0, -1, 0, 0], [0, 0, 0, 0, 1, -1], [1, 0, 0, 1, 0, 1], [0, 1, -1, 0, 1, -1]],
            [.. Singles(6), [0, 1, 0, 0, -1, 0], [1, 1, 0, 0, 0, 0], [1, 0, 0, 0, 0, 1]]),
        ["two factors and every cell"] = rows => (
            WithIntercept(("a", Level(rows, 1, 2, 0)), ("b", Level(rows, 1, 2, 1)), ("x", Level(rows, 2, 2, 0)), ("y", Level(rows, 2, 2, 1)),
                ("a:x", Map(Level(rows, 1, 2, 0), Level(rows, 2, 2, 0), (p, q) => p * q)), ("a:y", Map(Level(rows, 1, 2, 0), Level(rows, 2, 2, 1), (p, q) => p * q)),
                ("b:x", Map(Level(rows, 1, 2, 1), Level(rows, 2, 2, 0), (p, q) => p * q)), ("b:y", Map(Level(rows, 1, 2, 1), Level(rows, 2, 2, 1), (p, q) => p * q))),
            // The mean of a cell, a against b within x, and the interaction.
            [[1, 1, 0, 1, 0, 1, 0, 0, 0], [0, 1, -1, 0, 0, 1, 0, -1, 0], [0, 0, 0, 0, 0, 1, -1, -1, 1]],
            [.. Singles(9), [0, 1, -1, 0, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 1, -1, 0, 0]]),
        ["people within groups"] = rows => (
            WithIntercept([("odd", Level(rows, 1, 2, 1)), ("even", Level(rows, 1, 2, 0)), .. Enumerable.Range(0, 6).Select(k => ($"person {k}", Level(rows, 1, 6, k)))]),
            // People can be compared within a group. The groups cannot be told apart from the people in them.
            [[0, 0, 0, 1, 0, -1, 0, 0, 0], [0, 0, 0, 0, 1, 0, 0, 0, -1], [1, 0, 1, 1, 0, 0, 0, 0, 0], [0, 1, -1, -1, 1, 0, 0, 0, 0]],
            [.. Singles(9), [0, 1, -1, 0, 0, 0, 0, 0, 0], [0, 0, 0, 1, -1, 0, 0, 0, 0]]),
        ["a time stamp within one minute, and every group"] = rows => (
            WithIntercept(("ms", Milliseconds(rows, 60)), ("a", Level(rows, 1, 3, 0)), ("b", Level(rows, 1, 3, 1)), ("c", Level(rows, 1, 3, 2))),
            [[0, 1, 0, 0, 0], [0, 60_000, 0, 0, 0], [0, 0, 1, 0, -1], [0, 1000, 1, -1, 0], [1, UnixSeconds * 1e3, 1, 0, 0]],
            [[1, 0, 0, 0, 0], [0, 0, 1, 0, 0], [0, 0, 0, 0, 1], [1, UnixSeconds * 1e3, 0, 0, 0], [0, 60_000, 1, 0, 0], [0, 60_000, 1, -1.01, 0]]),
        ["a time stamp within one minute, in two units"] = rows => (
            WithIntercept(("ms", Milliseconds(rows, 60)), ("s", Map(Milliseconds(rows, 60), x => x / 1000))),
            // The slope of the two together, and the means at a time and at time zero.
            [[0, 1, 0.001], [0, 60_000, 60], [1, UnixSeconds * 1e3, UnixSeconds], [1, 0, 0]],
            [[0, 1, 0], [0, 0, 1], [0, 60_000, 60.6], [0, 60_000, -60]]),
        ["age, period and cohort"] = rows =>
        {
            double[] period = Uniform(1, rows, x => 2000 + Math.Floor(26 * x)), born = Uniform(2, rows, x => 1940 + Math.Floor(60 * x));
            return (WithIntercept(("age", Map(period, born, (x, y) => x - y)), ("period", period), ("born", born)),
                // Growing a year older, a year later at the same age, and one person in one year.
                [[0, 1, 1, 0], [0, 0, 1, 1], [0, 1, 0, -1], [1, 40, 2020, 1980]],
                [[0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1], [0, 1, 1, 1], [0, 1, 1.01, 0], [1, 40, 2020, 1981]]);
        },
        ["shares of a whole"] = rows =>
        {
            double[] x = Uniform(1, rows, v => v + 0.1), y = Uniform(2, rows, v => v + 0.1), z = Uniform(3, rows, v => v + 0.1);
            var whole = Map(Map(x, y, (a, b) => a + b), z, (a, b) => a + b);
            return (WithIntercept(("x", Map(x, whole, (a, b) => a / b)), ("y", Map(y, whole, (a, b) => a / b)), ("z", Map(z, whole, (a, b) => a / b))),
                [[0, 1, -1, 0], [0, 1, 0, -1], [1, 0.2, 0.3, 0.5], [0, 0.5, 0.5, -1]],
                [.. Singles(4), [0, 1, -1.01, 0], [1, 0.2, 0.3, 0.505]]);
        },
        ["a start, an end and a duration"] = rows =>
        {
            double[] start = Milliseconds(rows, 86_400), duration = Uniform(2, rows, x => Math.Round(28_800_000 * x));
            return (WithIntercept(("start", start), ("end", Map(start, duration, (x, y) => x + y)), ("duration", duration)),
                [[0, 1, 1, 0], [0, 0, 1, 1], [0, 1, 0, -1], [0, 3_600_000, 3_600_000, 0]],
                [[0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1], [0, 1, 1, 0.01]]);
        },
    };

    public static TheoryData<string, int> Contrasts
    {
        get
        {
            var data = new TheoryData<string, int>();
            foreach (var name in s_contrasts.Keys)
            {
                foreach (var rows in new[] { 12, 60, 1000, 100_000 })
                {
                    data.Add(name, rows);
                }
            }

            return data;
        }
    }

    public static TheoryData<string> ContrastDesigns => [.. s_contrasts.Keys];

    [Theory]
    [MemberData(nameof(Contrasts))]
    public void ExactlyTheEstimableContrastsAreAccepted(string name, int rows)
    {
        var (design, estimable, refused) = s_contrasts[name](rows);
        var rank = DesignRank.Create(design);
        Assert.All(estimable, weights => Assert.True(IsEstimable(rank, weights), Show(weights)));
        Assert.All(refused, weights => Assert.False(IsEstimable(rank, weights), Show(weights)));
    }

    [Theory]
    [MemberData(nameof(ContrastDesigns))]
    public void UnitsDoNotChangeWhichContrastsAreEstimable(string name)
    {
        var (design, estimable, refused) = s_contrasts[name](60);
        foreach (var scale in new[] { 1000, 1e-9, -1, Math.ScaleB(1, 300), Math.ScaleB(1, -300) })
        {
            for (var changed = 0; changed < design.ColumnCount; changed++)
            {
                // A coefficient per second is 1,000 times one per millisecond, so its entry in the contrast changes as
                // the column does.
                var rank = DesignRank.Create(Without([.. design.Schema.Columns.Select((column, k) =>
                    (column.DisplayName, Map(Column(design, k), x => k == changed ? x * scale : x)))]));
                double[] Convert(double[] weights) => [.. weights.Select((x, k) => k == changed ? x * scale : x)];
                Assert.All(estimable, weights => Assert.True(IsEstimable(rank, Convert(weights)), Show(weights)));
                Assert.All(refused, weights => Assert.False(IsEstimable(rank, Convert(weights)), Show(weights)));
            }

            // The scale of the whole contrast does not matter either.
            var same = DesignRank.Create(design);
            Assert.All(estimable, weights => Assert.True(IsEstimable(same, Map(weights, x => x * scale)), Show(weights)));
            Assert.All(refused, weights => Assert.False(IsEstimable(same, Map(weights, x => x * scale)), Show(weights)));
        }
    }

    [Fact]
    public void AnswersMatchExactArithmeticOnWholeNumbers()
    {
        // The data can estimate a contrast if it is a combination of the rows of the design. Then it does not raise their
        // rank, which whole numbers give without rounding.
        var random = new Pcg64Dxsm(63);
        int Draw(int low, int high) => low + (int)((high - low + 1) * random.NextDouble());
        int accepted = 0, refused = 0;
        for (var trial = 0; trial < 500; trial++)
        {
            int n = Draw(2, 12), p = Draw(3, 8);
            int[][] rows = [.. Enumerable.Range(0, n).Select(_ => new int[p])];
            for (var j = 0; j < p; j++)
            {
                var combination = j > 0 && random.NextDouble() < 0.4 ? Enumerable.Range(0, j).Select(_ => Draw(-2, 2)).ToArray() : null;
                foreach (var row in rows)
                {
                    row[j] = combination is null ? Draw(-3, 3) : combination.Select((weight, k) => weight * row[k]).Sum();
                }
            }

            var expectedRank = ExactRank(rows);
            var result = DesignRank.Create(Without([.. Enumerable.Range(0, p).Select(j => ($"x{j}", rows.Select(row => (double)row[j]).ToArray()))]));
            var name = $"Seed 63, trial {trial}, rows {string.Join("; ", rows.Select(row => string.Join(" ", row)))}";
            Assert.True(expectedRank == result.Rank, $"{name}. Expected rank {expectedRank}, got {result.Rank}.");
            for (var k = 0; k < 12; k++)
            {
                // A combination of the rows, one with a single entry changed by 1, or a contrast at random.
                int[] weights = [.. Enumerable.Range(0, n).Select(_ => Draw(-2, 2))];
                int[] contrast = [.. Enumerable.Range(0, p).Select(j => k % 3 == 2 ? Draw(-3, 3) : weights.Select((weight, i) => weight * rows[i][j]).Sum())];
                contrast[Draw(0, p - 1)] += k % 3 == 1 ? 1 : 0;
                var expected = ExactRank([.. rows, contrast]) == expectedRank;
                var actual = IsEstimable(result, Array.ConvertAll(contrast, value => (double)value));
                Assert.True(expected == actual, $"{name}, contrast {string.Join(" ", contrast)}. Expected {expected}, got {actual}.");
                _ = expected ? accepted++ : refused++;
            }
        }

        Assert.True(Math.Min(accepted, refused) > 1000, $"{accepted} estimable and {refused} not");
    }

    [Fact]
    public void TheLimitCountsTheTermsOfTheContrastAndItsStandardError()
    {
        // The last column is twice the first. Its size and that of its one piece are both 10. The contrast (0, 1, d) has
        // standard error 1 on the kept columns, so d can be up to t(d + 20). The contrast (1, 0, 2 + d) has standard
        // error 1/5 and terms 2 and 2 + d, so d can be up to t(4 + d + 4).
        const double Tolerance = 1e-3;
        var rank = DesignRank.Create(Without(("a", [3, 4, 0]), ("b", [0, 0, 1]), ("twice a", [6, 8, 0])), Tolerance);
        Assert.Equal(["twice a"], rank.AliasedColumns.Select(column => column.DisplayName));

        double first = 20 * Tolerance / (1 - Tolerance), second = 8 * Tolerance / (1 - Tolerance);
        Assert.True(IsEstimable(rank, [0, 1, first * (1 - 1e-9)]));
        Assert.False(IsEstimable(rank, [0, 1, first * (1 + 1e-9)]));
        Assert.True(IsEstimable(rank, [1, 0, 2 + second * (1 - 1e-9)]));
        Assert.False(IsEstimable(rank, [1, 0, 2 + second * (1 + 1e-9)]));
    }

    [Fact]
    public void EveryRowOfADesignWithMoreColumnsThanRowsIsEstimable()
    {
        var design = WithIntercept([.. Enumerable.Range(1, 9).Select(j => ($"x{j}", Uniform((ulong)j, 5)))]);
        var rank = DesignRank.Create(design);
        Assert.Equal(5, rank.Rank);
        for (var i = 0; i < design.RowCount; i++)
        {
            Assert.True(IsEstimable(rank, design.RowSpan(i).ToArray()));
            Assert.Equal([true], rank.AreEstimable(Contrast.Difference(design, i, (i + 1) % design.RowCount)));
        }

        Assert.All(Singles(10), weights => Assert.False(IsEstimable(rank, weights)));
    }

    [Fact]
    public void IndependentColumnsMakeEveryContrastEstimable()
    {
        var rank = DesignRank.Create(NearlyAliased(200, 1e-10));
        Assert.All(Singles(4), weights => Assert.True(IsEstimable(rank, weights)));
    }

    [Fact]
    public void AColumnOfZerosHasNoEstimableCoefficient()
    {
        var rank = DesignRank.Create(Without(("x", [1e-300, 0, 2e-300]), ("zero", [0, 0, 0])));
        Assert.True(IsEstimable(rank, [1, 0]));
        Assert.False(IsEstimable(rank, [0, 1]));

        // The second entry is 10^600 times smaller than the first. On one scale for both, it rounds to zero.
        Assert.False(IsEstimable(rank, [1e300, 1e-300]));

        var empty = DesignRank.Create(Without(("zero", [0, 0, 0])));
        Assert.Equal(0, empty.Rank);
        Assert.True(IsEstimable(empty, [0]));
        Assert.False(IsEstimable(empty, [1]));
    }

    [Fact]
    public void EachCombinationHasItsOwnAllowance()
    {
        // The column of zeros comes first and allows for no rounding. Seconds since 1970 need the allowance of their own.
        var time = Milliseconds(200, 60);
        var rank = DesignRank.Create(WithIntercept(("zero", new double[200]), ("ms", time), ("s", Map(time, x => x / 1000))));
        Assert.Equal(["zero", "s"], rank.AliasedColumns.Select(column => column.DisplayName));

        // The change over 1 ms and over a minute, and the value at the start of 1970.
        Assert.True(IsEstimable(rank, [0, 0, 1, 0.001]));
        Assert.True(IsEstimable(rank, [0, 0, 60_000, 60]));
        Assert.True(IsEstimable(rank, [1, 0, 0, 0]));
        Assert.False(IsEstimable(rank, [0, 0, 1, 0]));
        Assert.False(IsEstimable(rank, [0, 1, 1, 0.001]));
    }

    [Fact]
    public void LargeWeightsOfSmallColumnsStayInRange()
    {
        // On the scale of the columns the weights are near 1e410. The scale of a column alone is out of range too.
        double[] small = [Math.ScaleB(1, -1040), Math.ScaleB(1, -1039), Math.ScaleB(1, -1038)];
        var rank = DesignRank.Create(Without(("a", small), ("twice a", Map(small, x => 2 * x))));
        Assert.True(IsEstimable(rank, [1e100, 2e100]));
        Assert.False(IsEstimable(rank, [1e100, 1e100]));
        Assert.False(IsEstimable(rank, [1e100, 0]));
    }

    [Fact]
    public void AStandardErrorOutOfRangeRefusesTheContrast()
    {
        // The third column repeats the first, so the data cannot estimate its coefficient. The second differs from the
        // first by so little that the standard error of its coefficient is out of range.
        var rank = DesignRank.Create(Without(("a", [1, 0, 0]), ("b", [1, Math.ScaleB(1, -1028), 0]), ("c", [1, 0, 0])), Math.ScaleB(1, -1030));
        Assert.Equal(["c"], rank.AliasedColumns.Select(column => column.DisplayName));
        Assert.False(IsEstimable(rank, [0, 1, 5]));
    }

    [Fact]
    public void TheDifferenceOfTwoAlmostEqualRowsCanBeRefused()
    {
        // Seconds since 1970 are rounded to about 0.2 µs. That hides in a difference of a minute, but not in one of 1 ms.
        var time = Milliseconds(200, 60);
        (time[0], time[1], time[2]) = (UnixSeconds * 1e3 + 301, UnixSeconds * 1e3 + 302, UnixSeconds * 1e3 + 59_301);
        var design = WithIntercept(("ms", time), ("s", Map(time, x => x / 1000)));
        var rank = DesignRank.Create(design);

        Assert.Equal([false], rank.AreEstimable(Contrast.Difference(design, 1, 0)));
        Assert.True(IsEstimable(rank, [0, 1, 0.001]));
        Assert.Equal([true], rank.AreEstimable(Contrast.Difference(design, 2, 0)));
    }

    [Fact]
    public void AnEstimableContrastNeedsOnlyTheKeptColumns()
    {
        // The means of the groups are 2, 5 and 9.
        double[] a = [1, 1, 0, 0, 0, 0], b = [0, 0, 1, 1, 0, 0], c = [0, 0, 0, 0, 1, 1];
        var rank = DesignRank.Create(WithIntercept(("a", a), ("b", b), ("c", c)));
        Assert.Equal(["c"], rank.AliasedColumns.Select(column => column.DisplayName));
        Assert.True(IsEstimable(rank, [0, 1, 0, -1]));

        var reduced = WithIntercept(("a", a), ("b", b));
        var result = GeneralizedLinearModel.FitGaussian(new RegressionSpec(reduced, Response.Gaussian([1, 3, 4, 6, 8, 10]), Link.Identity));
        var fit = Assert.IsType<GaussianFit>(result.Value);
        Assert.Equal(2 - 9, fit.Estimate(Contrast.Linear(reduced.Schema, [0, 1, 0]))[0].Estimate, 1e-12);
    }

    [Fact]
    public void EachRowOfAContrastHasItsOwnAnswer()
    {
        var design = WithIntercept(("a", [1, 1, 0, 0]), ("b", [0, 0, 1, 1]));
        var schema = design.Schema;
        var rank = DesignRank.Create(design);

        Assert.Equal([false, true, false], rank.AreEstimable(Contrast.Stack(Contrast.ForColumn(schema.Columns[1]),
            Contrast.Difference(design, 0, 2), Contrast.ForColumn(schema.Columns[2]))));
        Assert.Throws<ArgumentNullException>("contrast", () => rank.AreEstimable(null!));
        var other = WithIntercept(("a", [1, 1, 0, 0]), ("b", [0, 0, 1, 1]));
        Assert.Throws<ArgumentException>("contrast", () => rank.AreEstimable(Contrast.Difference(other, 0, 2)));
    }

    private static bool IsEstimable(DesignRank rank, double[] weights) =>
        Assert.Single(rank.AreEstimable(Contrast.Linear(rank.Schema, weights)));

    private static string Show(double[] weights) => string.Join(", ", weights);

    // Each coefficient on its own.
    private static double[][] Singles(int count) =>
        [.. Enumerable.Range(0, count).Select(j => Enumerable.Range(0, count).Select(k => k == j ? 1.0 : 0).ToArray())];

    // An indicator of one level of a factor. The factor moves to its next level after each run of rows.
    private static double[] Level(int rows, int run, int levels, int level) =>
        [.. Enumerable.Range(0, rows).Select(i => i / run % levels == level ? 1.0 : 0)];

    private static double[] Milliseconds(int rows, double seconds) =>
        Uniform(1, rows, x => Math.Round((UnixSeconds + seconds * x) * 1e3));

    // Elimination without division, so nothing is rounded.
    private static int ExactRank(int[][] rows)
    {
        BigInteger[][] m = [.. rows.Select(row => row.Select(value => (BigInteger)value).ToArray())];
        var rank = 0;
        for (var j = 0; j < m[0].Length && rank < m.Length; j++)
        {
            var pivot = Array.FindIndex(m, rank, row => !row[j].IsZero);
            if (pivot < 0)
            {
                continue;
            }

            (m[rank], m[pivot]) = (m[pivot], m[rank]);
            for (var i = rank + 1; i < m.Length; i++)
            {
                for (var k = m[0].Length - 1; k >= j; k--)
                {
                    m[i][k] = m[rank][j] * m[i][k] - m[i][j] * m[rank][k];
                }
            }

            rank++;
        }

        return rank;
    }
}
