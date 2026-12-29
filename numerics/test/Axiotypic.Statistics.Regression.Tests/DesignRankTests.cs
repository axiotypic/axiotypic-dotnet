// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// The expected answers follow from how each design is built. Every test uses the default tolerance of 1e-13 unless it
// says otherwise. https://github.com/axiotypic/axiotypic-dotnet/issues/50 records the rule and the examples.
public sealed class DesignRankTests
{
    private const double UnixMilliseconds = 1_766_000_000_000;

    public static TheoryData<string, int, int> Examples => new()
    {
        { "every group", 3, 4 },
        { "differ by 1e-6", 4, 4 },
        { "differ by 1e-10", 4, 4 },
        { "differ by less than the tolerance", 3, 4 },
        { "badly scaled", 3, 3 },
        { "well conditioned", 3, 3 },
        { "year, square and cube", 4, 4 },
        { "time stamp within a minute", 3, 3 },
        { "empty cell", 5, 6 },
        { "more columns than rows", 5, 8 },
        { "column of zeros", 3, 4 },
        { "total of shares", 2, 3 },
        { "total of a thousand shares", 2, 3 },
        { "single precision", 4, 4 },
    };

    // The decision records the kinds of design but not their data, so these are new data of the same kinds.
    [Theory]
    [MemberData(nameof(Examples))]
    public void TheExamplesOfTheDecisionHaveTheRecordedRank(string name, int rank, int columns)
    {
        var design = Example(name);
        var result = DesignRank.Find(design);
        Assert.Equal(columns, design.ColumnCount);
        Assert.Equal(rank, result.Rank);
        Assert.Equal(1e-13, result.Tolerance);
        Assert.Same(design.Schema, result.Schema);
        Assert.Equal(rank, result.IndependentColumns.Count);
        Assert.Equal(design.Schema.Columns,
            result.IndependentColumns.Concat(result.AliasedColumns).OrderBy(column => column.Index));
    }

    [Fact]
    public void TheLaterColumnIsNamed()
    {
        Assert.Equal(["C"], Names(DesignRank.Find(Example("every group"))));
        Assert.Equal(["zero"], Names(DesignRank.Find(Example("column of zeros"))));
        Assert.Equal(["total"], Names(DesignRank.Find(Example("total of shares"))));
    }

    [Fact]
    public void ALargerToleranceFindsACombinationInSinglePrecision()
    {
        var result = DesignRank.Find(Example("single precision"), 1e-6);
        Assert.Equal(1e-6, result.Tolerance);
        Assert.Equal(["sum"], Names(result));
    }

    [Fact]
    public void ASmallerToleranceSeparatesTimeStampsThatAreVeryClose()
    {
        // The documented limit: a start and an end about 100 microseconds apart.
        var random = new Philox(4);
        var start = Fill(200, _ => 1.766e15 + random.NextInt32(0, 60_000_000));
        var end = Fill(200, i => start[i] + random.NextInt32(50, 150));
        var duration = Fill(200, i => end[i] - start[i]);
        Assert.Equal(["end"], Names(DesignRank.Find(Build(("start", start), ("end", end)))));
        Assert.Equal(3, DesignRank.Find(Build(("start", start), ("end", end)), 1e-15).Rank);
        Assert.Equal(3, DesignRank.Find(Build(("start", start), ("duration", duration))).Rank);
    }

    // The documented guide for many times that are spread evenly is 1.2 ms for Unix time and 44 ms for .NET ticks. These
    // spans are half and twice as long.
    [Theory]
    [InlineData(1.766e18, 1e9, 0.6e-3, false)]
    [InlineData(1.766e18, 1e9, 2.4e-3, true)]
    [InlineData(6.39e17, 1e7, 22e-3, false)]
    [InlineData(6.39e17, 1e7, 88e-3, true)]
    public void TimesThatHardlyVaryFollowTheDocumentedGuide(double origin, double unitsPerSecond, double seconds, bool independent)
    {
        var random = new Philox(11);
        var time = Fill(1000, _ => origin + Math.Round(random.NextDouble() * seconds * unitsPerSecond));
        Assert.Equal(independent ? [] : ["time"], Names(DesignRank.Find(Build(("time", time)))));
        Assert.Empty(DesignRank.Find(Build(("elapsed", Fill(1000, i => time[i] - time[0])))).AliasedColumns);
    }

    [Theory]
    [InlineData(3, 1e-3, true)]
    [InlineData(1001, 1.2e-3, false)]
    public void AFewTimesNeedLessThanTheDocumentedSpan(int times, double seconds, bool independent)
    {
        // Unix microseconds with equal steps. Over the same span, three times lie further from their mean than many do.
        var time = Fill(times, i => 1.766e15 + Math.Round(i * seconds * 1e6 / (times - 1)));
        Assert.Equal(independent ? [] : ["time"], Names(DesignRank.Find(Build(("time", time)))));
    }

    [Theory]
    [InlineData(10_000, true)]
    [InlineData(100_000, false)]
    public void RoundingThatBuildsUpOverManyRowsHidesACombination(int rows, bool found)
    {
        // The documented limit: apart from the rounding of each addition, the clock is a tenth of the row number.
        var clock = new double[rows];
        for (var i = 1; i < rows; i++)
        {
            clock[i] = clock[i - 1] + 0.1;
        }

        Assert.Equal(found ? ["clock"] : [], Names(DesignRank.Find(Build(("row", Fill(rows, i => i)), ("clock", clock)))));
    }

    [Fact]
    public void AnswersMatchExactArithmeticOnWholeNumbers()
    {
        // The data can estimate a contrast if it is a combination of the rows of the design. Then it does not raise their
        // rank, which whole numbers give without rounding.
        const int Seed = 12;
        var random = new Philox(Seed);
        int accepted = 0, refused = 0;
        for (var trial = 0; trial < 500; trial++)
        {
            int n = random.NextInt32(2, 13), p = random.NextInt32(3, 9);
            int[][] rows = [.. Enumerable.Range(0, n).Select(_ => new int[p])];
            for (var j = 0; j < p; j++)
            {
                int[]? combination = j > 0 && random.NextDouble() < 0.4 ? [.. Enumerable.Range(0, j).Select(_ => random.NextInt32(-2, 3))] : null;
                foreach (var row in rows)
                {
                    row[j] = combination?.Select((weight, k) => weight * row[k]).Sum() ?? random.NextInt32(-3, 4);
                }
            }

            var builder = new DesignMatrixBuilder();
            for (var j = 0; j < p; j++)
            {
                builder.Continuous($"x{j}", Fill(n, i => rows[i][j]));
            }

            var design = builder.Build();
            var result = DesignRank.Find(design);
            var rank = ExactRank(rows);
            var name = $"Seed {Seed}, trial {trial}, rows {string.Join("; ", rows.Select(row => string.Join(" ", row)))}";
            Assert.True(rank == result.Rank, $"{name}. Expected rank {rank}, got {result.Rank}.");
            for (var k = 0; k < 12; k++)
            {
                // A combination of the rows, one with a single entry changed by 1, or a contrast at random.
                int[] weights = [.. Enumerable.Range(0, n).Select(_ => random.NextInt32(-2, 3))];
                int[] contrast = [.. Enumerable.Range(0, p).Select(j =>
                    k % 3 == 2 ? random.NextInt32(-3, 4) : weights.Select((weight, i) => weight * rows[i][j]).Sum())];
                contrast[random.NextInt32(0, p)] += k % 3 == 1 ? 1 : 0;
                var expected = ExactRank([.. rows, contrast]) == rank;
                var actual = result.IsEstimable(Contrast.Linear(design.Schema, Array.ConvertAll(contrast, value => (double)value)));
                Assert.True(expected == actual, $"{name}, contrast {string.Join(" ", contrast)}. Expected {expected}, got {actual}.");
                _ = expected ? accepted++ : refused++;
            }
        }

        Assert.True(Math.Min(accepted, refused) > 1000, $"{accepted} estimable and {refused} not");
    }

    [Fact]
    public void AThreeFactorDesignMatchesThePublishedForm()
    {
        // Tables 15.1 and 15.2 of SAS Institute (2015), The Four Types of Estimable Functions,
        // https://support.sas.com/documentation/onlinedoc/stat/141/introglmest.pdf. Table 15.2 gives the entry of each
        // aliased column from those of the intercept, A1, B1 and C1.
        int[] a = [1, 1, 2, 2, 2], b = [2, 1, 1, 2, 2], c = [1, 2, 3, 2, 2];
        var design = Build(("A1", Level(a, 1)), ("A2", Level(a, 2)), ("B1", Level(b, 1)), ("B2", Level(b, 2)),
            ("C1", Level(c, 1)), ("C2", Level(c, 2)), ("C3", Level(c, 3)));
        var result = DesignRank.Find(design);
        Assert.Equal(["A2", "B2", "C2", "C3"], Names(result));
        for (var i = 0; i < 16; i++)
        {
            double l1 = i & 1, l2 = i >> 1 & 1, l4 = i >> 2 & 1, l6 = i >> 3;
            double[] row = [l1, l2, l1 - l2, l4, l1 - l4, l6, l1 + l2 - l4 - 2 * l6, -l2 + l4 + l6];
            Assert.True(IsEstimable(row));
            foreach (var aliased in result.AliasedColumns)
            {
                var changed = row.ToArray();
                changed[aliased.Index]++;
                Assert.False(IsEstimable(changed));
            }
        }

        // The text says that A1 - A2 and B1 - B2 are not estimable, and that C1 - 2 C2 + C3 is.
        Assert.False(IsEstimable([0, 1, -1, 0, 0, 0, 0, 0]));
        Assert.False(IsEstimable([0, 0, 0, 1, -1, 0, 0, 0]));
        Assert.True(IsEstimable([0, 0, 0, 0, 0, 1, -2, 1]));

        static double[] Level(int[] factor, int level) => Array.ConvertAll(factor, value => value == level ? 1d : 0);
        bool IsEstimable(double[] row) => result.IsEstimable(Contrast.Linear(design.Schema, row));
    }

    [Fact]
    public void TheFirstLimitCountsTheTermsAndTheStandardError()
    {
        // The last column is twice the first. Its size and that of its one piece are both 10. The contrast (1, 0, 2 + d) has
        // terms 2 and 2 + d and standard error 1/5, so d can be up to t(4 + d + 20/5). The contrast (1, 1, 2 + d) has
        // the same terms and standard error √(1/25 + 1). The limit of 1% would allow a d of about 0.04.
        const double Tolerance = 1e-3;
        var design = new DesignMatrixBuilder().Continuous<double>("a", [3, 4, 0]).Continuous<double>("b", [0, 0, 1])
            .Continuous<double>("twice a", [6, 8, 0]).Build();
        var result = DesignRank.Find(design, Tolerance);
        Assert.Equal(["twice a"], Names(result));
        foreach (var (b, error) in new[] { (0.0, 0.2), (1, Math.Sqrt(1.04)) })
        {
            var limit = Tolerance * (4 + 20 * error) / (1 - Tolerance);
            Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, [1, b, 2 + limit * (1 - 1e-9)])));
            Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, [1, b, 2 + limit * (1 + 1e-9)])));
        }
    }

    [Fact]
    public void EachCombinationHasItsOwnAllowance()
    {
        // The column of zeros comes first and allows for no rounding. The seconds need an allowance of their own.
        var random = new Philox(13);
        var time = Fill(200, _ => UnixMilliseconds + random.NextInt32(0, 60_000));
        var design = Build(("zero", new double[200]), ("ms", time), ("s", Fill(200, i => time[i] / 1000)));
        var result = DesignRank.Find(design);
        Assert.Equal(["zero", "s"], Names(result));

        // The change over 1 ms, and the value at the start of 1970.
        Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, [0, 0, 1, 0.001])));
        Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, [1, 0, 0, 0])));
        Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, [0, 1, 1, 0.001])));
    }

    public static TheoryData<string, int> ContrastDesigns
    {
        get
        {
            var data = new TheoryData<string, int>();
            foreach (var name in new[] { "time stamps", "elapsed time", "cohort", "shares", "empty cell", "durations" })
            {
                foreach (var rows in new[] { 12, 60, 199, 1000, 5000 })
                {
                    data.Add(name, rows);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ContrastDesigns))]
    public void TheRuleForContrastsIsRightOnNewDesigns(string name, int rows)
    {
        var (design, estimable, others) = ContrastDesign(name, rows);
        var result = DesignRank.Find(design);
        Assert.Equal(design.ColumnCount - 1, result.Rank);
        foreach (var weights in estimable)
        {
            Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, weights)), string.Join(", ", weights));
        }

        foreach (var weights in others)
        {
            Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, weights)), string.Join(", ", weights));
        }

        // The mean of any row can be estimated, and so can the difference between two rows. After an error of 1% in the
        // entry of the aliased column, neither can.
        var aliased = result.AliasedColumns[0].Index;
        for (var i = 1; i < 10; i++)
        {
            foreach (var contrast in new[]
            {
                Contrast.Linear(design.Schema, design.RowSpan(i)), Contrast.Difference(design, i, 0),
            })
            {
                Assert.True(result.IsEstimable(contrast), contrast.Labels[0]);
                var weights = contrast.RowSpan(0).ToArray();
                if (weights[aliased] != 0)
                {
                    weights[aliased] *= 1.01;
                    Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, weights)), contrast.Labels[0]);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(ContrastDesigns))]
    public void UnitsDoNotChangeWhichContrastsAreEstimable(string name, int rows)
    {
        var (design, estimable, others) = ContrastDesign(name, rows);
        var names = Names(DesignRank.Find(design));
        for (var j = 1; j < design.ColumnCount; j++)
        {
            foreach (var factor in new[] { 1000, 1e-3, 1.0 / 3, -60, 1e200, 1e-200 })
            {
                var scaled = Build([.. Enumerable.Range(1, design.ColumnCount - 1).Select(k =>
                    (design.Schema.Columns[k].DisplayName, Fill(rows, i => design[i, k] * (k == j ? factor : 1))))]);
                var result = DesignRank.Find(scaled);
                Assert.Equal(names, Names(result));
                Assert.All(estimable, weights => Assert.True(IsEstimable(weights)));
                Assert.All(others, weights => Assert.False(IsEstimable(weights)));
                Assert.All(Enumerable.Range(1, 9), i => Assert.True(result.IsEstimable(Contrast.Difference(scaled, i, i - 1))));

                bool IsEstimable(double[] weights) => result.IsEstimable(Contrast.Linear(scaled.Schema,
                    Fill(weights.Length, k => weights[k] * (k == j ? factor : 1))));
            }
        }
    }

    [Theory]
    [InlineData(1e300)]
    [InlineData(1e-300)]
    public void TheLengthOfAContrastDoesNotChangeTheAnswer(double factor)
    {
        foreach (var name in new[] { "time stamps", "elapsed time", "cohort" })
        {
            var (design, estimable, others) = ContrastDesign(name, 60);
            var result = DesignRank.Find(design);
            Assert.All(estimable, weights => Assert.True(IsEstimable(weights)));
            Assert.All(others, weights => Assert.False(IsEstimable(weights)));

            bool IsEstimable(double[] weights) =>
                result.IsEstimable(Contrast.Linear(design.Schema, Array.ConvertAll(weights, value => value * factor)));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e150)]
    [InlineData(1e300)]
    public void ALargeEntryDoesNotHideAColumnOfZeros(double weight)
    {
        var design = new DesignMatrixBuilder().Continuous("x", [1e-200, 2e-200, 4e-200]).Continuous<double>("zero", [0, 0, 0]).Build();
        var result = DesignRank.Find(design);
        Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, [weight, 0])));
        Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, [weight, 1])));
    }

    public static TheoryData<string, double> CloseColumns
    {
        get
        {
            var data = new TheoryData<string, double>();
            foreach (var name in new[] { "midpoint", "sum", "units", "elapsed" })
            {
                foreach (var spread in new[] { 5e-13, 1e-12, 3e-12, 1e-11, 1e-9 })
                {
                    data.Add(name, spread);
                }
            }

            return data;
        }
    }

    // Two kept columns differ by the spread, relative to their size. The standard errors are then so large that a limit
    // that grows with them does not refuse these coefficients on its own.
    [Theory]
    [MemberData(nameof(CloseColumns))]
    public void ACoefficientBesideColumnsThatAreVeryCloseIsRefused(string name, double spread)
    {
        const int Rows = 200;
        var random = new Philox(6);
        var time = Fill(Rows, _ => 1.766e15 * (1 + 3e-8 * random.NextDouble()));
        var end = Fill(Rows, i => time[i] + 1.766e15 * 2 * spread * (0.5 + random.NextDouble()));
        var x = Fill(Rows, _ => random.NextDouble());
        var near = Fill(Rows, i => x[i] + 2 * spread * random.NextDouble());
        var brief = Fill(Rows, _ => 1.766e15 * (1 + 2 * spread * random.NextDouble()));

        // Zero is the direction in the coefficients that changes no mean.
        var (design, zero) = name switch
        {
            "midpoint" => (Build(("start", time), ("end", end), ("mid", Fill(Rows, i => time[i] / 2 + end[i] / 2))), new[] { 0, 0.5, 0.5, -1 }),
            "sum" => (Build(("x", x), ("near", near), ("sum", Fill(Rows, i => x[i] + near[i]))), [0, 1, 1, -1]),
            "units" => (Build(("us", brief), ("x", x), ("ms", Fill(Rows, i => brief[i] / 1000))), [0, 1, 0, -1000]),
            _ => (Build(("us", brief), ("x", x), ("elapsed", Fill(Rows, i => brief[i] - 1.766e15))), [-1.766e15, 1, 0, -1]),
        };
        var result = DesignRank.Find(design);
        Assert.Equal([design.Schema.Columns[3].DisplayName], Names(result));
        for (var j = 0; j < zero.Length; j++)
        {
            Assert.Equal(zero[j] == 0, result.IsEstimable(Contrast.ForColumn(design.Schema.Columns[j])));
            if (j < 3 && zero[j] != 0)
            {
                // The entry of the last column makes up for 90% of what the data cannot estimate, and then for all of it.
                var weights = new double[4];
                weights[j] = 1;
                weights[3] = -0.9 * zero[j] / zero[3];
                Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, weights)));
                weights[3] = -zero[j] / zero[3];
                Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, weights)));
            }
        }

        for (var i = 1; i < 20; i++)
        {
            Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, design.RowSpan(i))));
            Assert.True(result.IsEstimable(Contrast.Difference(design, i, 0)));
        }
    }

    [Fact]
    public void ALargeEntryCanHideASmallOneBesideColumnsThatAreVeryClose()
    {
        // The documented limit: the coefficient of the start counts for less than 1% beside 100 times the mean of a row.
        var random = new Philox(7);
        var start = Fill(200, _ => 1.766e15 + 2 * random.NextInt32(0, 30_000_000));
        var end = Fill(200, i => start[i] + 2 * random.NextInt32(500, 1500));
        var design = Build(("start", start), ("end", end), ("mid", Fill(200, i => (start[i] + end[i]) / 2)));
        Assert.True(Hidden(DesignRank.Find(design), 100));
        Assert.False(Hidden(DesignRank.Find(design), 10));
        Assert.False(Hidden(DesignRank.Find(design, 1e-14), 100));

        // The duration in place of the end needs no other tolerance.
        var separate = Build(("start", start), ("duration", Fill(200, i => end[i] - start[i])),
            ("mid", Fill(200, i => (start[i] + end[i]) / 2)));
        Assert.False(Hidden(DesignRank.Find(separate), 100, separate));

        bool Hidden(DesignRank rank, double factor, DesignMatrix? rows = null)
        {
            var weights = Array.ConvertAll((rows ?? design).RowSpan(0).ToArray(), value => factor * value);
            weights[1] += start[0];
            return rank.IsEstimable(Contrast.Linear(rank.Schema, weights));
        }
    }

    [Theory]
    [InlineData(1e-13)]
    [InlineData(1e-14)]
    public void ALargeStandardErrorDoesNotHideASingleCoefficient(double tolerance)
    {
        // w = x + 200 z, so x, z and w have no single coefficient. The column u nearly repeats x, which makes the standard
        // error of x very large, and x is small next to w.
        var design = new DesignMatrixBuilder().Continuous<double>("x", [1, 0, 0, 0]).Continuous<double>("z", [0, 0, 1, 1])
            .Continuous<double>("w", [1, 0, 200, 200]).Continuous<double>("u", [1e12, 1, 0, 0]).Build();
        var result = DesignRank.Find(design, tolerance);
        Assert.Equal(["w"], Names(result));
        Assert.Equal([false, false, false, true], design.Schema.Columns.Select(column => result.IsEstimable(Contrast.ForColumn(column))));
        Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, [1, 0, 1, 0])));
        Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, [1, 0, 0.9, 0])));
    }

    [Theory]
    [InlineData(1e-12, 30)]
    [InlineData(1e-12, 200)]
    [InlineData(1e-10, 30)]
    [InlineData(1e-10, 200)]
    [InlineData(1e-8, 10_000)]
    public void ACombinationWithOneOfTwoCloseColumnsLeavesTheOtherEstimable(double spread, double factor)
    {
        // The columns x and near differ by the spread. Each combination uses x and z, and near takes no part in it.
        const int Rows = 200;
        var random = new Philox(9);
        var x = Fill(Rows, _ => random.NextDouble());
        var near = Fill(Rows, i => x[i] + 4 * spread * random.NextDouble());
        var z = Fill(Rows, _ => random.NextDouble());
        var w = Fill(Rows, i => x[i] + factor * z[i]);
        var twice = Fill(Rows, i => 2 * w[i] - 1);
        foreach (var design in new[]
        {
            Build(("x", x), ("near", near), ("z", z), ("w", w), ("twice", twice)),
            Build(("near", near), ("x", x), ("z", z), ("w", w), ("twice", twice)),
            Build(("z", z), ("x", x), ("w", w), ("twice", twice), ("near", near)),
        })
        {
            var result = DesignRank.Find(design);
            Assert.Equal(["w", "twice"], Names(result));
            foreach (var column in design.Schema.Columns)
            {
                // The intercept takes part in the last column.
                Assert.Equal(column.DisplayName == "near", result.IsEstimable(Contrast.ForColumn(column)));
            }

            Assert.All(Enumerable.Range(1, 9), i => Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, design.RowSpan(i)))));
        }
    }

    [Fact]
    public void ADifferenceBetweenRowsThatAreAlmostEqualIsEstimable()
    {
        // Two rows about 10 minutes apart in a year. The seconds are stored to about 2.4e-7, and the extra millisecond makes
        // them round differently.
        var random = new Philox(8);
        var time = Fill(200, _ => UnixMilliseconds + Math.Floor(3.15e10 * random.NextDouble()));
        time[0] = UnixMilliseconds + 1;
        time[1] = time[0] + 600_001;
        var design = Build(("ms", time), ("s", Fill(200, i => time[i] / 1000)));
        var result = DesignRank.Find(design);
        Assert.Equal(["s"], Names(result));
        var difference = Contrast.Difference(design, 1, 0);
        Assert.True(result.IsEstimable(difference));
        Assert.True(result.IsEstimable(Contrast.Stack(Contrast.Difference(design, 2, 0), difference), 1));

        // The documented limit: weights alone do not say how large the rounding is. Exact weights do not need it.
        Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, difference.RowSpan(0))));
        Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, [0, 600_001, 600.001])));

        // The seconds of a new row are 1% of the difference too large.
        var row = design.Schema.Transform(new DataFrame([Series.Create([time[0], time[1]], name: "ms"),
            Series.Create([time[0] / 1000, (time[1] + 6_000) / 1000], name: "s")]));
        Assert.False(result.IsEstimable(Contrast.Difference(row, 1, 0)));
    }

    [Theory]
    [InlineData(5_000, 100)]
    [InlineData(5_000, 1_000_000)]
    [InlineData(20_000, 1_000)]
    [InlineData(1_000_000, 1_000)]
    public void NewRowsCannotHideACoefficientBehindLargeEntries(int spread, double later)
    {
        // Unix microseconds. The rows differ by less than the limit for each row, but they are whole numbers. A later end
        // needs a later midpoint too, and without one the difference is a multiple of a single coefficient.
        var random = new Philox(11);
        var half = Fill(200, _ => random.NextInt32(0, spread / 2));
        var start = Fill(200, _ => 1.766e15 + Math.Floor(3.15e13 * random.NextDouble()));
        var end = Fill(200, i => start[i] + 2 * half[i]);
        var middle = Fill(200, i => start[i] + half[i]);
        foreach (var design in new[]
        {
            Build(("start", start), ("end", end), ("middle", middle)),
            Build(("start", start), ("middle", middle), ("end", end)),
            Build(("end", end), ("middle", middle), ("start", start)),
        })
        {
            var result = DesignRank.Find(design);
            Assert.False(result.IsEstimable(Later(0)));
            Assert.True(result.IsEstimable(Later(later / 2)));

            Contrast Later(double shift) => Contrast.Difference(design.Schema.Transform(new DataFrame([
                Series.Create([start[0], start[0]], name: "start"), Series.Create([start[0], start[0] + later], name: "end"),
                Series.Create([start[0], start[0] + shift], name: "middle")])), 1, 0);
        }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(40)]
    [InlineData(1000)]
    public void RoundingInAveragesDoesNotHideADifferenceBetweenGroups(int size)
    {
        // Both groups have the same heights in another order, so only rounding is left of their mean difference in height.
        var random = new Philox(12);
        var left = 0;
        for (var repeat = 0; repeat < 20; repeat++)
        {
            var heights = Fill(size, _ => Math.Round(150 + 40 * random.NextDouble(), 1));
            var order = Enumerable.Range(0, size).OrderBy(_ => random.NextDouble()).ToArray();
            var cm = Fill(2 * size, i => i < size ? heights[i] : heights[order[i - size]]);
            var design = Build(("group", Fill(2 * size, i => i < size ? 0 : 1)), ("cm", cm),
                ("inches", Fill(2 * size, i => cm[i] / 2.54)));
            var result = DesignRank.Find(design);
            var weights = Fill(4, j => Fill(size, i => design[size + i, j]).Sum() / size - Fill(size, i => design[i, j]).Sum() / size);
            left += weights[2] != 0 || weights[3] != 0 ? 1 : 0;
            Assert.True(result.IsEstimable(Contrast.Linear(design.Schema, weights)), string.Join(", ", weights));
            Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, [0, 1, 1, 0])));
        }

        Assert.NotEqual(0, left);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(20)]
    public void RoundedDataLeaveOtherCoefficientsEstimableWithFewSpareRows(int spare)
    {
        // With few spare rows, the weights of the combination take up almost all of the rounding in the sum.
        const int Columns = 8;
        var random = new Philox(13);
        for (var repeat = 0; repeat < 50; repeat++)
        {
            var values = Enumerable.Range(0, Columns).Select(_ => Fill(Columns + 1 + spare, _ => random.NextDouble())).ToArray();
            var sum = Fill(Columns + 1 + spare, i => Math.Round(values[0][i] + values[1][i], 13));
            var design = Build([.. values.Select((column, j) => ($"x{j}", column)), ("sum", sum)]);
            var result = DesignRank.Find(design, 1e-12);
            Assert.Equal(["sum"], Names(result));
            Assert.Equal(["Intercept", "x2", "x3", "x4", "x5", "x6", "x7"], design.Schema.Columns
                .Where(column => result.IsEstimable(Contrast.ForColumn(column))).Select(column => column.DisplayName));
        }
    }

    [Fact]
    public void ManyCloseColumnsLeaveTheOthersEstimable()
    {
        // Each of the first 20 columns has another that differs from it by about 1e-11 and takes no part in the total.
        const int Rows = 200;
        var random = new Philox(14);
        var values = Enumerable.Range(0, 60).Select(_ => Fill(Rows, _ => random.NextDouble())).ToArray();
        var near = values.Take(20).Select(column => Fill(Rows, i => column[i] + 4e-11 * random.NextDouble())).ToArray();
        var design = Build([.. values.Select((column, j) => ($"x{j}", column)), .. near.Select((column, j) => ($"near{j}", column)),
            ("total", Fill(Rows, i => values.Take(30).Sum(column => column[i])))]);
        var result = DesignRank.Find(design);
        Assert.Equal(["total"], Names(result));
        Assert.Equal(["Intercept", .. Enumerable.Range(30, 30).Select(j => $"x{j}"), .. Enumerable.Range(0, 20).Select(j => $"near{j}")],
            design.Schema.Columns.Where(column => result.IsEstimable(Contrast.ForColumn(column))).Select(column => column.DisplayName));
    }

    [Fact]
    public void ADifferenceCanBeEstimableWhenItsRowsAreNot()
    {
        // No row is high in C, so the data cannot estimate the mean of that cell. Two new rows in it differ only in x.
        var cells = EmptyCell(60);
        var random = new Philox(10);
        var design = Build([.. Enumerable.Range(1, 5).Select(k => (cells.Schema.Columns[k].DisplayName, Fill(60, i => cells[i, k]))),
            ("x", Fill(60, _ => random.NextDouble()))]);
        var result = DesignRank.Find(design);
        var rows = design.Schema.Transform(new DataFrame([.. design.Schema.Inputs.Select(input => Series.Create(
            input.Name switch { "x" => [0.25, 0.75], "high" or "C" or "high in C" => new[] { 1d, 1 }, _ => [0, 0] }, name: input.Name))]));
        Assert.False(result.IsEstimable(Contrast.Linear(design.Schema, rows.RowSpan(0))));
        Assert.True(result.IsEstimable(Contrast.Difference(rows, 1, 0)));
    }

    [Fact]
    public void EachRowOfAContrastHasItsOwnAnswer()
    {
        var design = Example("every group");
        var result = DesignRank.Find(design);
        var difference = Contrast.Linear(design.Schema, [0, 1, -1, 0]);
        var both = Contrast.Stack(difference, Contrast.ForColumn(design.Schema.Columns[1]));
        Assert.True(result.IsEstimable(difference));
        Assert.False(result.IsEstimable(both));
        Assert.True(result.IsEstimable(both, 0));
        Assert.False(result.IsEstimable(both, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.IsEstimable(both, 2));
    }

    [Fact]
    public void ADesignOfZerosEstimatesNothing()
    {
        var design = new DesignMatrixBuilder().Continuous<double>("x", [0, 0]).Continuous<double>("z", [0, 0]).Build();
        var result = DesignRank.Find(design);
        Assert.Equal(0, result.Rank);
        Assert.Equal(["x", "z"], Names(result));
        Assert.False(result.IsEstimable(Contrast.ForColumn(design.Schema.Columns[0])));
    }

    [Fact]
    public void InvalidArgumentsAreRefused()
    {
        var design = Example("every group");
        foreach (var tolerance in new[] { 0, -1, 1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("tolerance", () => DesignRank.Find(design, tolerance));
        }

        var missing = new DesignMatrixBuilder().Intercept().Continuous("x", [1, double.NaN]).Build();
        Assert.Throws<ArgumentException>("design", () => DesignRank.Find(missing));
        var other = Contrast.ForColumn(Example("every group").Schema.Columns[0]);
        Assert.Throws<ArgumentException>("contrast", () => DesignRank.Find(design).IsEstimable(other));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AMillionRowsDoNotChangeTheAnswer()
    {
        const int Rows = 1_000_000;
        var random = new Philox(5);
        var milliseconds = Fill(Rows, _ => UnixMilliseconds + random.NextInt32(0, 60_000));
        var x = Fill(Rows, _ => random.NextDouble());
        var repeated = Build(("ms", milliseconds), ("x", x), ("s", Fill(Rows, i => milliseconds[i] / 1000)));
        var result = DesignRank.Find(repeated);
        Assert.Equal(["s"], Names(result));
        // Only the second pass of the projection leaves as little as this.
        Assert.Equal(["s"], Names(DesignRank.Find(repeated, 1e-15)));
        Assert.True(result.IsEstimable(Contrast.Difference(repeated, 1, 0)));
        Assert.True(result.IsEstimable(Contrast.ForColumn(repeated.Schema.Columns[2])));
        Assert.False(result.IsEstimable(Contrast.ForColumn(repeated.Schema.Columns[1])));
        Assert.False(result.IsEstimable(Contrast.ForColumn(repeated.Schema.Columns[3])));

        var near = Build(("ms", milliseconds), ("x", x), ("near", Fill(Rows, i => x[i] + 1e-10 * random.NextDouble())));
        Assert.Equal(4, DesignRank.Find(near).Rank);
    }

    private static DesignMatrix Example(string name)
    {
        var random = new Philox(1);
        const int Rows = 60;
        var x = Fill(Rows, _ => random.NextDouble());
        var z = Fill(Rows, _ => random.NextDouble());
        switch (name)
        {
            case "every group":
                return Build(("A", Indicator(Rows, 3, 0)), ("B", Indicator(Rows, 3, 1)), ("C", Indicator(Rows, 3, 2)));
            case "differ by 1e-6":
                return Near(1e-6);
            case "differ by 1e-10":
                return Near(1e-10);
            case "differ by less than the tolerance":
                return Near(1e-13);
            case "badly scaled":
                return Build(("x", Fill(Rows, i => x[i] * 1e12)), ("z", Fill(Rows, i => z[i] / 1e12)));
            case "well conditioned":
                return Build(("x", x), ("z", z));
            case "year, square and cube":
                return Build(("year", Fill(Rows, i => 2015 + i % 10)), ("square", Fill(Rows, i => Math.Pow(2015 + i % 10, 2))),
                    ("cube", Fill(Rows, i => Math.Pow(2015 + i % 10, 3))));
            case "time stamp within a minute":
                return Build(("ms", Fill(Rows, i => UnixMilliseconds + 1000 * i)), ("x", x));
            case "empty cell":
                return EmptyCell(Rows);
            case "more columns than rows":
                return Build([.. Enumerable.Range(0, 7).Select(j => ($"x{j}", Fill(5, _ => random.NextDouble())))]);
            case "column of zeros":
                return Build(("x", x), ("zero", new double[Rows]), ("z", z));
            case "total of shares":
                var shares = Fill(Rows, i => x[i] / (x[i] + z[i] + 1));
                return Build(("share", shares),
                    ("total", Fill(Rows, i => shares[i] + z[i] / (x[i] + z[i] + 1) + 1 / (x[i] + z[i] + 1))));
            case "total of a thousand shares":
                // Each total is 1 apart from the rounding of its sum, which is more than in a total of a few shares.
                return Build(("x", x), ("total", Fill(Rows, _ =>
                {
                    var parts = Fill(1000, _ => random.NextDouble());
                    var whole = parts.Sum();
                    return parts.Aggregate(0.0, (sum, part) => sum + part / whole);
                })));
            case "single precision":
                return Build(("x", x), ("z", z), ("sum", Fill(Rows, i => (float)(x[i] + z[i]))));
            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }

        DesignMatrix Near(double difference) =>
            Build(("x", x), ("z", z), ("near", Fill(Rows, i => x[i] + difference * random.NextDouble())));
    }

    // Each design has an intercept and one combination. The lists hold weights in column order.
    private static (DesignMatrix Design, double[][] Estimable, double[][] Others) ContrastDesign(string name, int rows)
    {
        var random = new Philox(2);
        var x = Fill(rows, _ => random.NextDouble());
        switch (name)
        {
            case "time stamps":
                var time = Fill(rows, _ => UnixMilliseconds + random.NextInt32(0, 60_000));
                return (Build(("ms", time), ("x", x), ("s", Fill(rows, i => time[i] / 1000))),
                    [[0, 0, 1, 0], [0, 1000, 0, 1], [0, 1, 5, 0.001]],
                    [[0, 1, 0, 0], [0, 0, 0, 1], [0, 1, 0, 1], [0, 1, 0, -0.001]]);
            case "elapsed time":
                var stamp = Fill(rows, _ => 1.766e9 + random.NextInt32(0, 60_000) / 1000.0);
                return (Build(("s", stamp), ("x", x), ("elapsed", Fill(rows, i => stamp[i] - 1.766e9))),
                    [[0, 0, 1, 0], [0, 1, 0, 1], [0, -2, 1, -2]],
                    [[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 0, 1], [0, 1, 0, -1]]);
            case "cohort":
                // An age is the year of the measurement less the year of birth.
                var birth = Fill(rows, _ => 1940 + random.NextInt32(0, 60));
                var year = Fill(rows, _ => 2005 + random.NextInt32(0, 20));
                return (Build(("birth", birth), ("year", year), ("age", Fill(rows, i => year[i] - birth[i]))),
                    [[1, 0, 0, 0], [0, 1, 1, 0], [0, 0, 1, 1], [0, -1, 0, 1]],
                    [[0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1], [0, 1, 0, 1]]);
            case "shares":
                var first = Fill(rows, _ => random.NextDouble() / 2);
                var second = Fill(rows, _ => random.NextDouble() / 2);
                return (Build(("first", first), ("second", second), ("third", Fill(rows, i => 1 - first[i] - second[i]))),
                    [[0, 1, -1, 0], [0, 0, 1, -1], [0, 1, 0, -1], [1, 1, 0, 0], [3, 1, 1, 1]],
                    [[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1], [0, 1, 1, 1]]);
            case "empty cell":
                // Columns: intercept, high, B, C, high in B, high in C. No row is high in C.
                return (EmptyCell(rows),
                    [[0, 1, 0, 0, 0, 0], [0, 1, 0, 0, 1, 0], [0, 0, 1, -1, 0, 0], [0, 0, 0, 0, 1, 0]],
                    [[0, 0, 0, 0, 0, 1], [0, 1, 0, 0, 0, 1], [1, 1, 0, 1, 0, 1]]);
            case "durations":
                var start = Fill(rows, _ => UnixMilliseconds + random.NextInt32(0, 60_000));
                var duration = Fill(rows, _ => 100 + random.NextInt32(0, 5000));
                return (Build(("start", start), ("duration", duration), ("end", Fill(rows, i => start[i] + duration[i]))),
                    [[0, 1, 0, 1], [0, 0, 1, 1], [0, 1, -1, 0]],
                    [[0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1], [0, 1, 1, 1]]);
            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    private static DesignMatrix EmptyCell(int rows)
    {
        // The five cells that occur are high or low in A, high or low in B, and low in C.
        var high = Fill(rows, i => i % 5 is 1 or 3 ? 1 : 0);
        var b = Fill(rows, i => i % 5 is 2 or 3 ? 1 : 0);
        var c = Fill(rows, i => i % 5 == 4 ? 1 : 0);
        return Build(("high", high), ("B", b), ("C", c), ("high in B", Fill(rows, i => high[i] * b[i])),
            ("high in C", Fill(rows, i => high[i] * c[i])));
    }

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

    private static string[] Names(DesignRank rank) => [.. rank.AliasedColumns.Select(column => column.DisplayName)];

    private static double[] Indicator(int rows, int groups, int group) => Fill(rows, i => i % groups == group ? 1 : 0);

    private static double[] Fill(int count, Func<int, double> value) => [.. Enumerable.Range(0, count).Select(value)];

    private static DesignMatrix Build(params (string Name, double[] Values)[] columns)
    {
        var builder = new DesignMatrixBuilder().Intercept();
        foreach (var (name, values) in columns)
        {
            builder.Continuous(name, values);
        }

        return builder.Build();
    }
}
