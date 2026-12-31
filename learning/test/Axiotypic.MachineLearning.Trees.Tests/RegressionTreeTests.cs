// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning.Trees;

public sealed class RegressionTreeTests
{
    [Fact]
    public void TwoLeavesSeparateTheTwoLevelsAndKeepNoInputReferences()
    {
        double[] x = [1, 2, 3, 4];
        double[] y = [0, 0, 10, 10];
        var model = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(Column(x), y,
            cancellationToken: TestContext.Current.CancellationToken);
        Array.Clear(x);
        Array.Clear(y);
        Assert.Equal(2, model.LeafCount);
        Assert.Equal(2.5, model.Nodes[0].Threshold);
        Assert.Equal([0.0, 0, 10, 10], model.Predict(Column(1, 2, 3, 4)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void MissingValuesFollowTheBetterSide(double value)
    {
        var x = Column(1, 2, 3, 4, double.NaN, double.NaN);
        var plan = TreeRegressors.RegressionTree(maxLeaves: 2);
        var model = plan.Fit(x, [0, 0, 10, 10, value, value], cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(plan.AcceptsMissingFeatures);
        Assert.True(model.AcceptsMissingFeatures);
        Assert.Equal(value, model.Predict(Column(double.NaN))[0]);
        Assert.Equal(2.5, model.Nodes[0].Threshold);
    }

    [Fact]
    public void ANewMissingValueFollowsTheLargerChildAndTiesGoLeft()
    {
        var plan = TreeRegressors.RegressionTree(maxLeaves: 2);
        var x = Column(1, 2, 3, 4);
        var missing = Column(double.NaN);
        Assert.Equal(1, plan.Fit(x, [0, 1, 1, 1],
            cancellationToken: TestContext.Current.CancellationToken).Predict(missing)[0]);
        Assert.Equal(0, plan.Fit(x, [0, 0, 0, 1],
            cancellationToken: TestContext.Current.CancellationToken).Predict(missing)[0]);
        Assert.Equal(0, plan.Fit(x, [0, 0, 1, 1],
            cancellationToken: TestContext.Current.CancellationToken).Predict(missing)[0]);
    }

    [Fact]
    public void MissingnessAloneCanSeparateTwoGroups()
    {
        var model = TreeRegressors.RegressionTree().Fit(Column(1, 1, double.NaN, double.NaN), [1, 1, 3, 3],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([1.0, 3], model.Predict(Column(1, double.NaN)));
    }

    [Fact]
    public void ConstantAndMissingColumnsLeaveOnlyTheMean()
    {
        var x = Tensor.Create<double>([1, double.NaN, 1, double.NaN, 1, double.NaN], [3, 2]);
        var model = TreeRegressors.RegressionTree().Fit(x, [-2, 3, 5],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, model.LeafCount);
        Assert.Equal([2.0, 2, 2], model.Predict(x));
    }

    [Fact]
    public void TiedGainsChooseTheFirstUsefulColumnAndThenTheLowestCut()
    {
        var x = Tensor.Create<double>([7, 1, 1, 7, 2, 2, 7, 3, 3, 7, 4, 4], [4, 3]);
        var model = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(x, [1, 0, 0, 1],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, model.Nodes[0].Column);
        Assert.Equal(1.5, model.Nodes[0].Threshold);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    public void RoundingDoesNotChooseBetweenEqualGains(double l2Penalty)
    {
        // The second column mirrors the first, so each of its cuts makes the same two groups from the other side.
        var tied = Tensor.Create<double>([0, 2, 1, 1, 2, 0], [3, 2]);
        var plan = TreeRegressors.RegressionTree(maxLeaves: 2, l2Penalty: l2Penalty);
        foreach (var y in new double[][] { [0, 0, 1], [1, 0, 0] })
        {
            Assert.Equal(0, plan.Fit(tied, y, cancellationToken: TestContext.Current.CancellationToken).Nodes[0].Column);
        }

        for (var seed = 0UL; seed < 300; seed++)
        {
            var random = new Philox(seed);
            var rows = 3 + (int)(random.NextDouble() * 20);
            var data = new double[rows * 2];
            var y = new double[rows];
            for (var row = 0; row < rows; row++)
            {
                data[row * 2] = Math.Floor(random.NextDouble() * 4);
                data[(row * 2) + 1] = 3 - data[row * 2];
                y[row] = 0.1 * Math.Floor(random.NextDouble() * 4);
            }

            var model = plan.Fit(Tensor.Create(data, [rows, 2]), y, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(0, model.Nodes[0].Column);
        }
    }

    [Fact]
    public void ASlightlyLargerGainBeatsAnEarlierColumn()
    {
        // Each column separates one of the first two rows. The target of the first row is larger by more than rounding.
        var x = Tensor.Create<double>([0, 1, 1, 0, 0, 0, 0, 0], [4, 2]);
        var plan = TreeRegressors.RegressionTree(maxLeaves: 2);
        Assert.Equal(1, plan.Fit(x, [1 + 1e-12, 1, 0, 0], cancellationToken: TestContext.Current.CancellationToken).Nodes[0].Column);
        Assert.Equal(0, plan.Fit(x, [1, 1, 0, 0], cancellationToken: TestContext.Current.CancellationToken).Nodes[0].Column);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1e-20)]
    [InlineData(1e9, 0)]
    [InlineData(1e9, 1e-20)]
    public void ASplitThatOnlyRoundingFavorsIsNotMade(double offset, double l2Penalty)
    {
        // Every value of the column, or its absence, holds the same targets in another order. No split can lower the error.
        var numbers = TreeRegressors.RegressionTree(l2Penalty: l2Penalty);
        var categories = TreeRegressors.RegressionTree(l2Penalty: l2Penalty,
            categories: new CategoryColumns([0], minRows: 1, shrinkage: 0));
        for (var seed = 0UL; seed < 300; seed++)
        {
            var random = new Philox(seed);
            var size = 2 + (int)(random.NextDouble() * 9);
            double[] level = [.. Enumerable.Range(0, size).Select(_ => offset + random.NextDouble())];
            double[] x = [.. Enumerable.Range(0, size * 3).Select(row => (row % 3) switch { 0 => 0.0, 1 => 1, _ => double.NaN })];
            double[] y = [.. Enumerable.Range(0, size * 3).Select(row => level[((row / 3) + (row % 3)) % size])];
            Assert.Equal(1, numbers.Fit(Column(x), y, cancellationToken: TestContext.Current.CancellationToken).LeafCount);
            Assert.Equal(1, categories.Fit(Column(x), y, cancellationToken: TestContext.Current.CancellationToken).LeafCount);
        }
    }

    [Theory]
    [InlineData(1e140)]
    [InlineData(1)]
    [InlineData(1e-140)]
    public void ASmallRealGainCountsAtEveryScale(double magnitude)
    {
        // The means differ by a millionth of the spread, so the gain is the square of that.
        var x = Column(0, 0, 1, 1);
        double[] y = [0, magnitude, 1e-6 * magnitude, (1 + 1e-6) * magnitude];
        var gain = 1e-6 * magnitude * (1e-6 * magnitude);
        foreach (var (minGain, leaves) in new[] { (0, 2), (0.99 * gain, 2), (1.01 * gain, 1) })
        {
            var model = TreeRegressors.RegressionTree(maxLeaves: 2, minGain: minGain).Fit(x, y,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(leaves, model.LeafCount);
        }
    }

    [Fact]
    public void ALeafBudgetGoesToTheGreaterGainAndDepthBoundsEachPath()
    {
        var x = Column(1, 2, 3, 4);
        double[] y = [0, 2, 10, 14];
        Assert.Equal([1.0, 1, 10, 14], TreeRegressors.RegressionTree(maxLeaves: 3).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).Predict(x));
        Assert.Equal([1.0, 1, 12, 12], TreeRegressors.RegressionTree(maxDepth: 1).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).Predict(x));
        Assert.Equal(1, TreeRegressors.RegressionTree(maxDepth: 0).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).LeafCount);
        Assert.Equal(1, TreeRegressors.RegressionTree(maxLeaves: 1).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).LeafCount);
        Assert.Equal(1, TreeRegressors.RegressionTree(minRowsPerLeaf: int.MaxValue).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).LeafCount);
    }

    [Fact]
    public void GainAndPenaltiesUseTheTotalSquaredErrorScale()
    {
        var x = Column(1, 2, 3, 4);
        double[] y = [-5, -5, 5, 5];
        Assert.Equal(1, TreeRegressors.RegressionTree(minGain: 100).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).LeafCount);
        Assert.Equal(2, TreeRegressors.RegressionTree(minGain: 99).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).LeafCount);
        // Each side has |sum| = 10, count = 2. (10 - 2) / (2 + 2) = 2.
        var plan = TreeRegressors.RegressionTree(l1Penalty: 2, l2Penalty: 2);
        Assert.Equal([-2.0, -2, 2, 2], plan.Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).Predict(x));
        Assert.Equal(1, TreeRegressors.RegressionTree(l1Penalty: 10).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).LeafCount);
        Assert.Equal(1, TreeRegressors.RegressionTree(l2Penalty: 2, minGain: 50).Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).LeafCount);
    }

    [Fact]
    public void WorkersProduceTheSameNodesAndRespectTheRowLimit()
    {
        const int Rows = 8192;
        const int Width = 9;
        var random = new Philox(42);
        var data = new double[Rows * Width];
        var y = new double[Rows];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = random.NextDouble() < 0.1 ? double.NaN : random.NextDouble();
        }

        for (var row = 0; row < Rows; row++)
        {
            y[row] = random.NextDouble();
        }

        var x = Tensor.Create(data, [Rows, Width]);
        var plan = TreeRegressors.RegressionTree(maxLeaves: 50, minRowsPerLeaf: 64);
        var serial = plan.Fit(x, y, new FitOptions { MaxDegreeOfParallelism = 1 },
            cancellationToken: TestContext.Current.CancellationToken);
        var parallel = plan.Fit(x, y, new FitOptions { MaxDegreeOfParallelism = 8 },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(50, serial.LeafCount);
        Assert.Equal(serial.Nodes.Length, parallel.Nodes.Length);
        var counts = new int[serial.Nodes.Length];
        for (var row = 0; row < Rows; row++)
        {
            var index = 0;
            while (serial.Nodes[index].Left != 0)
            {
                var node = serial.Nodes[index];
                var value = data[(row * Width) + node.Column];
                var left = double.IsNaN(value) ? node.MissingLeft : value <= node.Threshold;
                index = node.Left + (left ? 0 : 1);
            }

            counts[index]++;
        }

        for (var i = 0; i < serial.Nodes.Length; i++)
        {
            var a = serial.Nodes[i];
            var b = parallel.Nodes[i];
            Assert.Equal(a, b);
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Value), BitConverter.DoubleToInt64Bits(b.Value));
            Assert.Equal(BitConverter.DoubleToInt64Bits(a.Threshold), BitConverter.DoubleToInt64Bits(b.Threshold));
            if (a.Left == 0)
            {
                Assert.Equal(a.Rows, counts[i]);
                Assert.True(counts[i] >= 64);
            }
        }
    }

    [Fact]
    public void WorkersAgreeWhenEveryColumnTies()
    {
        // Each column holds the first one or its mirror image. Few targets make many ties below the root as well.
        const int Rows = 8192;
        const int Width = 8;
        var random = new Philox(3);
        var data = new double[Rows * Width];
        var y = new double[Rows];
        for (var row = 0; row < Rows; row++)
        {
            var value = Math.Floor(random.NextDouble() * 12);
            for (var column = 0; column < Width; column++)
            {
                data[(row * Width) + column] = column % 2 == 0 ? value : 11 - value;
            }

            y[row] = 0.1 * Math.Floor(random.NextDouble() * 3);
        }

        var x = Tensor.Create(data, [Rows, Width]);
        var plan = TreeRegressors.RegressionTree(maxLeaves: 8);
        var serial = plan.Fit(x, y, new FitOptions { MaxDegreeOfParallelism = 1 }, TestContext.Current.CancellationToken);
        var parallel = plan.Fit(x, y, new FitOptions { MaxDegreeOfParallelism = 8 }, TestContext.Current.CancellationToken);
        Assert.Equal(8, serial.LeafCount);
        Assert.Equal(serial.Nodes.ToArray(), parallel.Nodes.ToArray());
        Assert.All(serial.Nodes.ToArray(), node => Assert.Equal(0, node.Column));
    }

    [Fact]
    public void ValidationLearnsTheCutOnlyFromTrainingRows()
    {
        var x = Column(1, 2, 3, 4, 2.1, double.NaN);
        var result = Validation.CrossValidateWithModels(TreeRegressors.RegressionTree(), x,
            [0, 0, 10, 10, 5, 10], Splits.FromAssignments([-1, -1, -1, -1, 0, 0]),
            Metrics.RootMeanSquaredError, null, TestContext.Current.CancellationToken);
        var model = Assert.Single(result.FoldModels);
        Assert.Equal(2.5, model.Nodes[0].Threshold);
        Assert.Equal([0.0, 0], model.Predict(Column(2.1, double.NaN)));
    }

    [Fact]
    public void StridedInputsSkipPaddingAndPredictionDoesNotAllocate()
    {
        double[] data = [7, 1, double.PositiveInfinity, 7, 2, 0, 7, 3, 0, 7, 4, 0];
        var x = new ReadOnlyTensorSpan<double>(data, [4, 2], [3, 1]);
        var model = TreeRegressors.RegressionTree().FitSpan(x, [0, 0, 10, 10],
            cancellationToken: TestContext.Current.CancellationToken);
        var output = new double[4];
        model.PredictInto(x, output);
        Assert.Equal([0.0, 0, 10, 10], output);
        var before = AllocationCounter.Start();
        model.PredictInto(x, output);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }

    [Theory]
    [InlineData(double.MaxValue)]
    [InlineData(double.Epsilon)]
    [InlineData(1e200)]
    [InlineData(1e-200)]
    public void ExtremeScalesPreserveTheSplit(double magnitude)
    {
        var x = Column(-magnitude, -magnitude, magnitude, magnitude);
        double[] y = [-magnitude, -magnitude, magnitude, magnitude];
        Assert.Equal(y, TreeRegressors.RegressionTree().Fit(x, y,
            cancellationToken: TestContext.Current.CancellationToken).Predict(x));
    }

    [Fact]
    public void InfinityIsRejectedEvenInAnUnusedColumn()
    {
        var plan = TreeRegressors.RegressionTree();
        var x = Column(1, 2);
        var bad = Column(1, double.NegativeInfinity);
        Assert.Throws<ArgumentException>(() => plan.Fit(bad, [1, 2],
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => plan.Fit(x, [1, double.PositiveInfinity],
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => plan.Fit(x, [1, double.NaN],
            cancellationToken: TestContext.Current.CancellationToken));
        var constant = plan.Fit(x, [1, 1], cancellationToken: TestContext.Current.CancellationToken);
        Assert.Throws<ArgumentException>(() => constant.Predict(bad));
        var canceled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => plan.Fit(x, [1, 2], cancellationToken: canceled));
    }

    [Fact]
    public void InvalidLimitsAreRejectedBeforeFitting()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.RegressionTree(maxLeaves: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.RegressionTree(maxDepth: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.RegressionTree(minRowsPerLeaf: 0));
        foreach (var invalid in new[] { -1, double.PositiveInfinity, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.RegressionTree(minGain: invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.RegressionTree(l1Penalty: invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => TreeRegressors.RegressionTree(l2Penalty: invalid));
        }
    }

    [Fact]
    public void ASmallDifferenceAtALargeOffsetStillMakesASplit()
    {
        const double Low = 1e16;
        var high = Math.BitIncrement(Low);
        var x = Column(1, 2, 3, 4);
        double[] y = [Low, Low, high, high];
        var model = TreeRegressors.RegressionTree().Fit(x, y, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(y, model.Predict(x));
    }

    [Fact]
    public void SampledBinsMatchDirectSearchEvenWhenSeveralCutsShareABucket()
    {
        const int Rows = 131_072;
        var data = new double[Rows];
        for (var i = 0; i < Rows; i++)
        {
            data[i] = i % 521;
        }

        // The even rows supply the cuts. Exercise both ends of the sampled range and the exact cuts.
        data[0] = 1e12;
        data[1] = double.MaxValue;
        data[3] = double.MinValue;
        data[5] = double.NaN;
        var workers = new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken };
        var features = Column(data).AsReadOnlyTensorSpan();
        var cuts = BinnedColumn.Create(features, workers)[0].Cuts;
        Assert.Equal(253, cuts.Length);
        for (var i = 0; i < cuts.Length; i++)
        {
            data[7 + (2 * i)] = cuts[i];
        }

        var bins = BinnedColumn.Create(features, workers)[0];
        Assert.Equal(cuts, bins.Cuts);
        for (var i = 0; i < data.Length; i++)
        {
            var index = Array.BinarySearch(cuts, data[i]);
            var expected = double.IsNaN(data[i]) ? BinnedColumn.Missing : index < 0 ? ~index : index;
            if (expected != bins.Codes[i])
            {
                Assert.Fail($"Expected bin {expected} at row {i}, got {bins.Codes[i]}.");
            }
        }
    }

    [Fact]
    public void APatternOfMissingValuesCannotHideEveryObservedTrainingValue()
    {
        var data = new double[131_072];
        for (var i = 0; i < data.Length; i += 2)
        {
            data[i] = double.NaN;
            data[i + 1] = i % 4;
        }

        var workers = new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken };
        var bins = BinnedColumn.Create(Column(data).AsReadOnlyTensorSpan(), workers)[0];
        Assert.Equal(BinnedColumn.Missing, bins.Codes[0]);
        Assert.NotEqual(bins.Codes[1], bins.Codes[3]);
    }

    [Fact]
    public void ADiscreteFeatureKeepsItsRareLevelAndAContinuousOneFitsInAByte()
    {
        var data = new double[2048];
        var targets = new double[2048];
        data[0] = targets[0] = -1;
        var x = Column(data);
        var model = TreeRegressors.RegressionTree().Fit(x, targets,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(targets, model.Predict(x));

        for (var i = 0; i < data.Length; i++)
        {
            data[i] = i;
        }

        data[0] = double.NaN;
        var bins = BinnedColumn.Create(x.AsReadOnlyTensorSpan(), new ParallelOptions())[0];
        Assert.Equal(253, bins.Cuts.Length);
        Assert.Equal(BinnedColumn.Missing, bins.Codes[0]);
        for (var i = 1; i < data.Length; i++)
        {
            var index = Array.FindIndex(bins.Cuts, cut => data[i] <= cut);
            Assert.Equal(index < 0 ? bins.Cuts.Length : index, (int)bins.Codes[i]);
        }
    }

    private static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);
}
