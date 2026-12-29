// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>The design, the splits and the simulator that the Emulator sample shares with these tests.</summary>
public sealed class GrowthStudyTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(100)]
    public void EachStratumHoldsOnePointAndASeedRepeatsTheDesign(int rows)
    {
        for (var seed = 0; seed < 100; seed++)
        {
            var design = GrowthStudy.LatinHypercube(rows, settings: 6, seed);
            GrowthStudy.CheckStrata(design);
            for (var setting = 0; setting < 6; setting++)
            {
                // Count the points in each stratum without the rounding of a product.
                for (var stratum = 0; stratum < rows; stratum++)
                {
                    Assert.Single(design, row => row[setting] >= (double)stratum / rows
                        && row[setting] < (stratum + 1.0) / rows);
                }
            }

            Assert.Equal(design, GrowthStudy.LatinHypercube(rows, settings: 6, seed));
            Assert.NotEqual(design, GrowthStudy.LatinHypercube(rows, settings: 6, seed + 1));
        }
    }

    [Fact]
    public void ADesignWithTwoPointsInOneStratumIsRejected()
    {
        var design = GrowthStudy.LatinHypercube(9, 6, seed: 821);
        design[3][4] = design[5][4];
        var problem = Assert.Throws<InvalidOperationException>(() => GrowthStudy.CheckStrata(design));
        Assert.Contains("temperature", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyWholeGroupsWithTheirOwnScalesPass()
    {
        var inputs = GrowthStudy.Cross(GrowthStudy.LatinHypercube(9, 6, seed: 821));
        double[] settings = [.. Enumerable.Range(0, 45).Select(row => (double)(row / 5))];
        double[] days = [.. inputs.Select(row => row[6])];
        var all = Transforms.Standardize().Fit(GrowthStudy.Matrix(inputs));
        foreach (var (groups, folds, size) in new[] { (settings, 9, 5), (days, 5, 9) })
        {
            var tested = new List<int>();
            foreach (var split in Draw(Splits.GroupKFold(folds, groups, shuffle: false)))
            {
                Assert.Equal(size, split.TestRows.Count);
                Assert.Single(split.TestRows.Select(row => groups[row]).Distinct());
                GrowthStudy.CheckHoldout(inputs, split, groups, Scales(split.TrainingRows));
                tested.AddRange(split.TestRows);

                // The scales of the training rows and one held-out row.
                Rejects("scales", split, groups, Scales([.. split.TrainingRows, split.TestRows[0]]));
                Rejects("scales", split, groups, all);
            }

            Assert.Equal(Enumerable.Range(0, 45), tested.Order());
        }

        foreach (var split in Draw(Splits.KFold(9)))
        {
            Rejects("both sides", split, settings, Scales(split.TrainingRows));
        }

        Assert.Throws<ArgumentException>(() => new RowSplit(45, [0, 1, 2], [2, 3]));

        FittedStandardizer Scales(IReadOnlyList<int> rows) =>
            Transforms.Standardize().Fit(GrowthStudy.Matrix([.. rows.Select(row => inputs[row])]));

        void Rejects(string reason, RowSplit split, double[] groups, FittedStandardizer scales) =>
            Assert.Contains(reason, Assert.Throws<InvalidOperationException>(
                () => GrowthStudy.CheckHoldout(inputs, split, groups, scales)).Message, StringComparison.Ordinal);

        static IReadOnlyList<RowSplit> Draw(ValidationSplit split) => Splits.Repeat(split, 1).Draw(45, seed: 1);
    }

    // The formula solves size' = rate · warmth · size · (1 - size / capacity) from the end of the lag. The loss then takes
    // a fixed share each day. Runge-Kutta steps check it for every run of the design.
    [Fact]
    public void TheSimulatorSolvesTheGrowthEquation()
    {
        foreach (var row in GrowthStudy.Cross(GrowthStudy.LatinHypercube(9, 6, seed: 821)))
        {
            const int Steps = 1000;
            var (size, step) = (row[0], (row[6] - row[3]) / Steps);
            var rate = row[1] * (1 - Math.Pow((row[4] - 20) / 12, 2));
            for (var i = 0; i < Steps; i++)
            {
                var a = Slope(size);
                var b = Slope(size + step / 2 * a);
                var c = Slope(size + step / 2 * b);
                size += step / 6 * (a + 2 * b + 2 * c + Slope(size + step * c));
            }

            Assert.Equal(Math.Log(size) - row[5] * row[6], GrowthStudy.Simulate(row), 1e-10);

            double Slope(double value) => rate * value * (1 - value / row[2]);
        }
    }
}
