// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Regression;

namespace Axiotypic.Modeling;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.
// DesignRank removes one column at a time. Estimability uses singular values. They share no code.
public sealed class EstimabilityTests
{
    [Fact]
    public void TheRankAndTheEstimableDifferencesMatchTheCheckInRegression()
    {
        var random = new Random(495);
        var results = new int[2];
        for (var trial = 0; trial < 300; trial++)
        {
            // Small whole numbers and few rows often leave a group without rows, or with one age.
            var rows = random.Next(1, 12);
            var ages = Values(rows, () => (double)random.Next(3));
            var groups = Values(rows, () => "ABC"[random.Next(3)].ToString());
            var design = new DesignMatrixBuilder(rows).Intercept().Continuous<double>("age", ages, Center.At(random.Next(3)))
                .Continuous<double>("twice", Array.ConvertAll(ages, age => (2 * age) + 1))
                .Categorical<string>("group", groups, ["A", "B", "C"]).Interaction("age", "group").Build();
            var expected = DesignRank.Find(design);
            var actual = Estimability.Find(design);
            Assert.True(expected.Rank == actual.Rank, $"Trial {trial}: expected rank {expected.Rank} and not {actual.Rank}.");

            for (var i = 0; i < 20; i++)
            {
                var weights = Values(design.ColumnCount, () => (double)random.Next(-2, 3));
                if (i % 2 == 0)
                {
                    // A sum of rows is always estimable.
                    Array.Clear(weights);
                    for (var row = 0; row < rows; row++)
                    {
                        var scale = random.Next(-2, 3);
                        for (var j = 0; j < weights.Length; j++)
                        {
                            weights[j] += scale * design[row, j];
                        }
                    }
                }

                var estimable = expected.IsEstimable(Contrast.Linear(design.Schema, weights));
                Assert.True(estimable == actual.Contains(weights), $"Trial {trial}, weights {i}: expected {estimable}.");
                results[estimable ? 1 : 0]++;
            }
        }

        Assert.All(results, count => Assert.True(count > 1000));

        static T[] Values<T>(int count, Func<T> next) => [.. Enumerable.Range(0, count).Select(_ => next())];
    }

    // The sum of the two predictors is one everywhere, so only the sum of their weights and the intercept matters.
    [Theory]
    [InlineData(1)]
    [InlineData(1e-300)]
    [InlineData(1e300)]
    [InlineData(1.5e308)]
    public void TheUnitOfAPredictorDoesNotChangeTheAnswer(double unit)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, unit, 0, unit])
            .Continuous<double>("z", [1, 0, 1, 0]).Build();
        var result = Estimability.Find(design);
        Assert.Equal(2, result.Rank);
        Assert.True(result.Contains([0, 1, -1 / unit]));
        Assert.False(result.Contains([0, 1, 0]));
        Assert.False(result.Contains([0, 0, 1]));
        Assert.True(result.Contains([1, 0, 1]));
        Assert.Equal(result.Contains([0, 1, 0]), DesignRank.Find(design).IsEstimable(Contrast.Linear(design.Schema, [0, 1, 0])));
    }

    // Calendar years are almost a multiple of the intercept, and they still carry their own information. The column "third"
    // is a combination of the others except for rounding, because 0.1 and 0.3 are not exact.
    [Fact]
    public void AlmostEqualColumnsAreIndependentAndRoundingIsNot()
    {
        var years = new DesignMatrixBuilder().Intercept().Continuous<double>("year", [2024, 2025, 2026]).Build();
        Assert.Equal(2, Estimability.Find(years).Rank);
        Assert.True(Estimability.Find(years).Contains([0, 1]));
        Assert.Equal(2, DesignRank.Find(years).Rank);

        double[] first = [.. Enumerable.Range(1, 9).Select(i => i * 0.1)];
        double[] third = [.. Enumerable.Range(1, 9).Select(i => i * 0.3)];
        Assert.Contains(Enumerable.Range(0, 9), i => third[i] != 3 * first[i]);
        var rounded = new DesignMatrixBuilder().Intercept().Continuous<double>("first", first).Continuous<double>("third", third).Build();
        Assert.Equal(2, Estimability.Find(rounded).Rank);
        Assert.True(Estimability.Find(rounded).Contains([0, 1, 3]));
        Assert.False(Estimability.Find(rounded).Contains([0, 1, 0]));
        Assert.Equal(2, DesignRank.Find(rounded).Rank);
    }

    [Fact]
    public void AColumnOfZerosHasNoInformation()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [1e-12, 2e-12, 3e-12])
            .Continuous<double>("zero", [0, 0, 0]).Build();
        var result = Estimability.Find(design);
        Assert.Equal(2, result.Rank);
        Assert.True(result.Contains([0, 1, 0]));

        // The weight of the zero column is tiny next to that of x in scaled units, and it still matters.
        Assert.False(result.Contains([0, 1, 1]));
        var empty = Estimability.Find(new DesignMatrixBuilder().Continuous<double>("zero", [0, 0]).Build());
        Assert.Equal(0, empty.Rank);
        Assert.False(empty.Contains([1]));
        Assert.True(empty.Contains([0]));
    }
}
