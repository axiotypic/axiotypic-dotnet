// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class PrincipalComponentsTests
{
    private static readonly JsonElement s_problems =
        ReferenceFile.Load("principal_components.json").GetProperty("problems");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    public static TheoryData<string> FoldedProblems => [.. s_problems.EnumerateArray()
        .Where(p => p.GetProperty("folds").GetInt32() > 0).Select(p => p.GetProperty("name").GetString()!)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OneComponentReconstructsPointsOnALine()
    {
        // The means are 1 and 1. The centered points are -1, 0 and 1 times (1, 1), so their distances along the line are
        // -√2, 0 and √2. The mean square of those is 4/3. The values are near 1, so 1e-14 leaves room for a few roundings.
        const double Tolerance = 1e-14;
        double[] points = [0, 0, 1, 1, 2, 2];
        var fitted = Transforms.PrincipalComponents(1).Fit(Matrix(points, 2), Token);
        Assert.Equal((2, 1, 1), (fitted.FeatureCount, fitted.ComponentCount, fitted.Rank));
        Assert.Equal([1, 1], fitted.Means);
        AssertClose([4.0 / 3], fitted.ExplainedVariances, Tolerance);
        Assert.Equal(4.0 / 3, fitted.TotalVariance, Tolerance);
        AssertClose([Math.Sqrt(0.5), Math.Sqrt(0.5)], fitted.GetAxis(0), Tolerance);
        var components = fitted.Transform(Matrix(points, 2));
        AssertClose([-Math.Sqrt(2), 0, Math.Sqrt(2)], Values(components), Tolerance);
        AssertClose(points, Values(fitted.Reconstruct(components)), Tolerance);

        // These points are far away on the line through (0, 0) at right angles to the axis, so they project to the same
        // place. Subtracting a mean of 1 from 1e17 rounds back to 1e17.
        foreach (var distance in new[] { 1e17, 1e40, 1e300 })
        {
            var far = fitted.Transform(Matrix([distance, -distance], 2));
            AssertClose([-Math.Sqrt(2)], Values(far), Tolerance);
            AssertClose([0, 0], Values(fitted.Reconstruct(far)), Tolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void MatchesAnIndependentDecomposition(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var (features, columns, plan) = Load(problem);
        var fitted = plan.Fit(features, Token);
        AssertClose(ReferenceFile.Doubles(problem.GetProperty("means")), fitted.Means, 0, relative: 1e-15);
        AssertClose(ReferenceFile.Doubles(problem.GetProperty("variances")), fitted.ExplainedVariances, 0, relative: 1e-12);
        AssertClose([problem.GetProperty("total_variance").GetDouble()], [fitted.TotalVariance], 0, relative: 1e-12);
        AssertClose(ReferenceFile.Doubles(problem.GetProperty("projector")), Projector(fitted), 1e-11);
        var rows = Matrix(ReferenceFile.Doubles(problem.GetProperty("new_rows")), columns);
        AssertClose(ReferenceFile.Doubles(problem.GetProperty("reconstruction")),
            Values(fitted.Reconstruct(fitted.Transform(rows))), ReconstructionTolerance(features, fitted.Means), relative: 1e-15);
    }

    [Theory]
    [MemberData(nameof(FoldedProblems))]
    public void EachFoldLearnsItsMeansAndAxesFromItsTrainingRows(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var (features, columns, plan) = Load(problem);
        var expected = ReferenceFile.Doubles(problem.GetProperty("held_out"));
        var rows = (int)features.Lengths[0];
        var split = Splits.KFold(problem.GetProperty("folds").GetInt32(), shuffle: false);
        var report = Validation.CrossValidateWithModels(new ComponentRegressor(plan), features, new double[rows], split,
            cancellationToken: Token);
        for (var row = 0; row < rows; row++)
        {
            var fitted = report.FoldModels[report.FoldAssignments[row]].Components;
            var actual = fitted.Reconstruct(fitted.Transform(Rows(features, [row])));
            AssertClose(expected.AsSpan(row * columns, columns), Values(actual),
                ReconstructionTolerance(features, fitted.Means), relative: 1e-15);
        }
    }

    [Fact]
    public void AnExtremeHeldOutRowLeavesTheFoldUnchanged()
    {
        const int Rows = 24;
        const int Columns = 4;
        const int HeldOut = 7;
        var data = Random(Rows, Columns, seed: 5);
        var targets = Enumerable.Range(0, Rows).Select(row => data[row * Columns] - data[(row * Columns) + 1]).ToArray();
        var extreme = data.ToArray();
        double[] outlier = [1e6, -3e6, 2e6, 5e5];
        outlier.CopyTo(extreme.AsSpan(HeldOut * Columns));

        var plan = new ComponentRegressor(Transforms.PrincipalComponents(2));
        var split = Splits.KFold(4, shuffle: false);
        var before = Validation.CrossValidateWithModels(plan, Matrix(data, Columns), targets, split, cancellationToken: Token);
        var after = Validation.CrossValidateWithModels(plan, Matrix(extreme, Columns), targets, split, cancellationToken: Token);
        var fold = before.FoldAssignments[HeldOut];
        int[] trained = [.. Enumerable.Range(0, Rows).Where(row => before.FoldAssignments[row] != fold)];
        var training = PrincipalComponentsTests.Rows(Matrix(data, Columns), trained);
        var manual = plan.Fit(training, [.. trained.Select(row => targets[row])], cancellationToken: Token);
        foreach (var model in new[] { after.FoldModels[fold], manual })
        {
            AssertSameProjection(before.FoldModels[fold].Components, model.Components, training);
        }

        // The other rows of that fold keep their predictions, and the extreme row gets a new one.
        for (var row = 0; row < Rows; row++)
        {
            if (before.FoldAssignments[row] == fold && row != HeldOut)
            {
                Assert.Equal(before.Predictions[row], after.Predictions[row], 1e-12);
                Assert.Equal(manual.Predict(PrincipalComponentsTests.Rows(Matrix(data, Columns), [row]))[0],
                    after.Predictions[row], 1e-12);
            }
        }

        Assert.NotEqual(before.Predictions[HeldOut], after.Predictions[HeldOut], 1000.0);

        // A fold that trains on the extreme row does change, so the comparison above can fail.
        var other = (fold + 1) % 4;
        Assert.NotEqual(before.FoldModels[other].Components.Means[0], after.FoldModels[other].Components.Means[0], 1000.0);
        Assert.True(Difference(Projector(before.FoldModels[other].Components),
            Projector(after.FoldModels[other].Components)) > 0.1);
    }

    [Theory]
    [InlineData(500, 12, 5)]
    [InlineData(500, 12, 12)]
    [InlineData(12, 500, 5)]
    [InlineData(12, 500, 11)]
    [InlineData(40, 9, 1)]
    public void AgreesWithTheEigenvaluesOfTheCovariances(int rows, int columns, int count)
    {
        // The larger matrices take the faster path of the decomposition. An eigenvalue solver is another algorithm. For
        // wide data it uses the products of the rows, which have the same nonzero eigenvalues.
        var data = Random(rows, columns, seed: 11);
        var features = Matrix(data, columns);
        var fitted = Transforms.PrincipalComponents(count).Fit(features, Token);
        Assert.Equal(Math.Min(rows - 1, columns), fitted.Rank);

        var centered = data.Select((value, i) => value - fitted.Means[i % columns]).ToArray();
        var size = Math.Min(rows, columns);
        var products = new double[size * size];
        for (var i = 0; i < size; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = 0.0;
                for (var k = 0; k < Math.Max(rows, columns); k++)
                {
                    sum += rows < columns ? centered[(i * columns) + k] * centered[(j * columns) + k]
                        : centered[(k * columns) + i] * centered[(k * columns) + j];
                }

                products[(i * size) + j] = products[(j * size) + i] = sum / rows;
            }
        }

        var eigenvalues = SymmetricEigenDecomposition.ComputeEigenvalues(new ReadOnlyTensorSpan<double>(products, [size, size]));
        Array.Reverse(eigenvalues);
        AssertClose(eigenvalues.AsSpan(0, count), fitted.ExplainedVariances, 1e-12 * eigenvalues[0]);
        Assert.Equal(eigenvalues.Sum(), fitted.TotalVariance, 1e-12 * eigenvalues.Sum());

        for (var k = 0; k < count; k++)
        {
            for (var other = 0; other <= k; other++)
            {
                Assert.Equal(k == other ? 1 : 0, Dot(fitted.GetAxis(k), fitted.GetAxis(other)), 1e-12);
            }
        }

        // The projected training rows have mean 0 and the reported variances, and they are not correlated.
        var components = Values(fitted.Transform(features));
        for (var k = 0; k < count; k++)
        {
            for (var other = 0; other <= k; other++)
            {
                var sum = 0.0;
                for (var row = 0; row < rows; row++)
                {
                    sum += components[(row * count) + k] * components[(row * count) + other];
                }

                Assert.Equal(k == other ? fitted.ExplainedVariances[k] : 0, sum / rows, 1e-12 * eigenvalues[0]);
            }
        }

        var error = Difference(data, Values(fitted.Reconstruct(fitted.Transform(features))));
        Assert.True(count == fitted.Rank ? error < 1e-11 : error > 0.1, $"The largest error is {error}.");
    }

    [Fact]
    public void TheVarianceThatTheReconstructionLosesIsTheRestOfTheTotal()
    {
        var features = Matrix(Random(60, 6, seed: 3), 6);
        var fitted = Transforms.PrincipalComponents(2).Fit(features, Token);
        var lost = Values(features).Zip(Values(fitted.Reconstruct(fitted.Transform(features))), (a, b) => (a - b) * (a - b)).Sum();
        var kept = fitted.ExplainedVariances[0] + fitted.ExplainedVariances[1];
        Assert.Equal(fitted.TotalVariance - kept, lost / 60, 1e-12 * fitted.TotalVariance);
        Assert.True(lost / 60 > 0.01 * fitted.TotalVariance);
    }

    [Fact]
    public void AConstantColumnHasNoPartInTheComponents()
    {
        double[] data = [1, 0.1, 5, 2, 0.1, 3, 4, 0.1, 4, 3, 0.1, 9];
        var fitted = Transforms.PrincipalComponents(2).Fit(Matrix(data, 3), Token);
        Assert.Equal(2, fitted.Rank);
        Assert.Equal(0.1, fitted.Means[1]);
        Assert.Equal(0, fitted.GetAxis(0)[1]);
        Assert.Equal(0, fitted.GetAxis(1)[1]);

        // A new value in that column changes nothing, and the reconstruction has the training value.
        var usual = fitted.Transform(Matrix([2, 0.1, 6], 3));
        var changed = fitted.Transform(Matrix([2, 70, 6], 3));
        Assert.Equal(Values(usual), Values(changed));
        AssertClose([2, 0.1, 6], Values(fitted.Reconstruct(changed)), 1e-14);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, -1)]
    [InlineData(-1, 1)]
    [InlineData(-1, -1)]
    [InlineData(2, -3)]
    [InlineData(-2, 3)]
    public void TheLargestEntryOfAnAxisIsPositive(double x, double y)
    {
        var axis = Transforms.PrincipalComponents(1).Fit(Matrix([0, 0, x, y, 2 * x, 2 * y], 2), Token).GetAxis(0);
        var length = Math.Sqrt((x * x) + (y * y));
        var sign = Math.Abs(x) < Math.Abs(y) ? Math.Sign(y) : Math.Sign(x);
        AssertClose([sign * x / length, sign * y / length], axis, 1e-14);
    }

    [Fact]
    public void StandardizedColumnsHaveATotalVarianceOfOneEach()
    {
        var data = Random(30, 3, seed: 8);
        var wide = new double[30 * 4];
        for (var row = 0; row < 30; row++)
        {
            (wide[row * 4], wide[(row * 4) + 1]) = (data[row * 3], 1000 * data[(row * 3) + 1]);
            (wide[(row * 4) + 2], wide[(row * 4) + 3]) = (6, data[(row * 3) + 2] / 1000);
        }

        var standardized = Transforms.Standardize().Fit(Matrix(wide, 4)).Transform(Matrix(wide, 4));
        Assert.Equal(3, Transforms.PrincipalComponents(1).Fit(standardized, Token).TotalVariance, 1e-13);
    }

    [Fact]
    public void ASmallVarianceThatACovarianceMatrixWouldLoseIsKept()
    {
        // The rows are (a + b, a - b) for a = ±1 and b = ±2⁻³⁰, with no rounding. The variances are 2 along (1, 1) and
        // 2b² = 2⁻⁵⁹ along (1, -1). Each entry of the covariance matrix is 1 ± 2⁻⁶⁰, which rounds to 1, so its second
        // eigenvalue is 0. Rounding in the decomposition is about 2⁻⁵², or 2⁻²² of the smaller singular value.
        var b = Math.ScaleB(1, -30);
        double[] data = [1 + b, 1 - b, 1 - b, 1 + b, -1 + b, -1 - b, -1 - b, -1 + b];
        var fitted = Transforms.PrincipalComponents(2).Fit(Matrix(data, 2), Token);
        AssertClose([2, Math.ScaleB(1, -59)], fitted.ExplainedVariances, 0, relative: 1e-6);
    }

    [Fact]
    public void ValuesFarFromZeroKeepTheDigitsThatRoundingTheMeanDrops()
    {
        // Neighboring doubles are 2 apart here, so the mean 2^53 + 1 rounds. The distances from it are still exact, but the
        // variance is the square of a rounded √2.
        var large = Math.ScaleB(1, 53);
        var fitted = Transforms.PrincipalComponents(1).Fit(Matrix([large, large + 2], 1), Token);
        Assert.NotEqual(1, fitted.Means[0] - large);
        AssertClose([1], fitted.ExplainedVariances, 1e-14);
        Assert.Equal([-1, 1, 3], Values(fitted.Transform(Matrix([large, large + 2, large + 4], 1))));
        Assert.Equal([large, large + 2, large + 4], Values(fitted.Reconstruct(Matrix([-1, 1, 3], 1))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ANumberOfComponentsMustBePositive(int count)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => Transforms.PrincipalComponents(count));
        Assert.Equal("count", error.ParamName);
    }

    [Theory]
    [InlineData(3, 9, 2)]
    [InlineData(3, 3, 5)]
    [InlineData(1, 1, 4)]
    [InlineData(int.MaxValue, 4, 4)]
    public void TooFewRowsOrColumnsAreRefused(int count, int rows, int columns)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => Transforms.PrincipalComponents(count).Fit(Matrix(Random(rows, columns, seed: 1), columns), Token));
        Assert.Contains($"columns, {columns}, and less than the number of rows, {rows}.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DirectionsWithoutVarianceAreRefused()
    {
        // The last column is the sum of the others, and the third is constant.
        double[] data = [1, 0, 7, 1, 0.1, 0.2, 7, 0.1 + 0.2, 3, 2, 7, 5, -4, 0.3, 7, -4 + 0.3, 2, 9, 7, 11, 6, 6, 7, 12];
        Assert.Equal(2, Transforms.PrincipalComponents(2).Fit(Matrix(data, 4), Token).Rank);
        foreach (var count in new[] { 3, 4 })
        {
            var error = Assert.Throws<InvalidOperationException>(
                () => Transforms.PrincipalComponents(count).Fit(Matrix(data, 4), Token));
            Assert.Contains($"rank 2, so they do not determine component 3 of {count}.", error.Message, StringComparison.Ordinal);
        }

        // Repeated rows do not add a direction, and neither do rows that are all the same.
        Assert.Equal(1, Transforms.PrincipalComponents(1).Fit(Matrix([1, 5, 9, 1, 5, 9, 0.1, 7, 2], 3), Token).Rank);
        Assert.Throws<InvalidOperationException>(
            () => Transforms.PrincipalComponents(2).Fit(Matrix([1, 5, 9, 1, 5, 9, 0.1, 7, 2], 3), Token));
        Assert.Throws<InvalidOperationException>(
            () => Transforms.PrincipalComponents(1).Fit(Matrix([0.1, 5, 0.1, 5, 0.1, 5], 2), Token));
    }

    [Fact]
    public void AVarianceOutsideTheRangeOfADoubleIsRefused()
    {
        foreach (var size in new[] { double.MaxValue, 1e160, 1e-160, double.Epsilon })
        {
            Assert.Throws<OverflowException>(
                () => Transforms.PrincipalComponents(1).Fit(Matrix([-size, size, 0], 1), Token));
        }

        // Near those limits the result still has all its digits.
        foreach (var size in new[] { 1e150, 1e-150 })
        {
            var fitted = Transforms.PrincipalComponents(1).Fit(Matrix([-size, size, 0], 1), Token);
            AssertClose([size * (size * (2.0 / 3))], fitted.ExplainedVariances, 0, relative: 1e-14);
            AssertClose([-size, size, 0], Values(fitted.Transform(Matrix([-size, size, 0], 1))), 0, relative: 1e-14);
        }

        // The first component is in range, but the second is not.
        double[] data = [1e-150, 0, -1e-150, 0, 0, 1e-160, 0, -1e-160];
        Assert.Equal(2, Transforms.PrincipalComponents(1).Fit(Matrix(data, 2), Token).Rank);
        var error = Assert.Throws<OverflowException>(() => Transforms.PrincipalComponents(2).Fit(Matrix(data, 2), Token));
        Assert.Contains("component 1 ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AResultInRangeSurvivesAnOverflowOnTheWay()
    {
        // The second column was constant, so its new value has no effect. Its distance from the mean overflows.
        const double Large = 1.5e308;
        var fitted = Transforms.PrincipalComponents(1).Fit(Matrix([0, -Large, 2, -Large, 4, -Large], 2), Token);
        AssertClose([5], Values(fitted.Transform(Matrix([7, Large], 2))), 1e-14);

        // Every axis has 1/2 in the first column, up to the sign of the rest. The first three terms add up to more than the
        // largest double.
        double[] signs = [1, 1, 1, 1, 1, -1, 1, -1, 1, 1, -1, -1, 1, -1, -1, 1];
        double[] scales = [4, 3, 2, 1];
        double[] data = [.. Enumerable.Range(0, 2 * 16).Select(i => (i < 16 ? 1 : -1) * scales[i % 16 / 4] * signs[i % 16])];
        var square = Transforms.PrincipalComponents(4).Fit(Matrix(data, 4), Token);
        for (var k = 0; k < 4; k++)
        {
            AssertClose([.. signs.AsSpan(4 * k, 4).ToArray().Select(sign => sign / 2)], square.GetAxis(k), 1e-14);
        }

        var row = Values(square.Reconstruct(Matrix([Large, Large, Large, -Large], 4)));
        AssertClose([Large, Large, Large, -Large], row, 0, relative: 1e-14);
        Assert.Throws<OverflowException>(() => square.Reconstruct(Matrix([Large, Large, Large, Large], 4)));
        Assert.Throws<OverflowException>(() => square.Transform(Matrix([Large, Large, Large, Large], 4)));
    }

    [Fact]
    public void AnOverflowInOneColumnKeepsSmallValuesInTheOthers()
    {
        // The second column was constant, so its axis entry is 0, and the first value is the whole result.
        const double Large = 1.5e308;
        const double Small = 1e-305;
        var fitted = Transforms.PrincipalComponents(1).Fit(Matrix([-1, -Large, 1, -Large], 2), Token);
        Assert.Equal([1, 0], fitted.GetAxis(0));
        double[] rows = [Small, -Large, Small, Large];
        Assert.Equal([Small, Small], Values(fitted.Transform(Matrix(rows, 2))));
        var destination = new double[2];
        fitted.TransformInto(Matrix(rows, 2).AsReadOnlyTensorSpan(), destination);
        Assert.Equal([Small, Small], destination);

        // The first three terms of each sum overflow in the other direction. The last column is constant.
        double[] signs = [1, 1, 1, 1, 1, -1, 1, -1, 1, 1, -1, -1, 1, -1, -1, 1];
        double[] data = [.. Enumerable.Range(0, 8).SelectMany(row => signs.AsSpan(row % 4 * 4, 4).ToArray()
            .Select(sign => (row < 4 ? 4 - row : row - 8) * sign).Append(Small))];
        var square = Transforms.PrincipalComponents(4).Fit(Matrix(data, 5), Token);
        var row = Values(square.Reconstruct(Matrix([Large, Large, Large, -Large], 4)));
        AssertClose([Large, Large, Large, -Large, Small], row, 0, relative: 1e-14);
    }

    [Fact]
    public void LargeTermsThatCancelLeaveTheSmallOnes()
    {
        // The rows are ±2(1, 1) and ±(1, -1), moved by (3, 5). The axes are (1, 1)/√2 and (1, -1)/√2, up to rounding.
        double[] data = [5, 7, 1, 3, 4, 4, 2, 6];
        var fitted = Transforms.PrincipalComponents(2).Fit(Matrix(data, 2), Token);
        var (first, second) = (fitted.GetAxis(0).ToArray(), fitted.GetAxis(1).ToArray());

        // Neighboring doubles near 1e17 are 16 apart, and near half of that 8. So the products round by more than the
        // means. The difference of two similar axis entries is exact, so these forms of the sums do not lose digits.
        const double Far = 1e17;
        const double Gap = 48;
        var scores = Values(fitted.Transform(Matrix([Far, Gap - Far], 2)));
        AssertClose([(Far * (first[0] - first[1])) + (Gap * first[1]) - (3 * first[0]) - (5 * first[1])], scores.AsSpan(0, 1),
            0, relative: 1e-14);
        var restored = Values(fitted.Reconstruct(Matrix([Far, Gap - Far], 2)));
        AssertClose([3 + (Far * (first[0] - second[0])) + (Gap * second[0])], restored.AsSpan(0, 1), 0, relative: 1e-14);
    }

    [Fact]
    public void CancelingTermsKeepTheDigitsThatRoundingTheMeanDrops()
    {
        // The mean of each column is 2^53 + 1, which is not a double. The rows are ±3(1, 1) and ±(1, -1) from it.
        var large = Math.ScaleB(1, 53);
        double[] data = [large + 4, large + 4, large - 2, large - 2, large + 2, large, large, large + 2];
        var fitted = Transforms.PrincipalComponents(2).Fit(Matrix(data, 2), Token);
        var (first, second) = (fitted.GetAxis(0).ToArray(), fitted.GetAxis(1).ToArray());
        Assert.NotEqual(1, fitted.Means[0] - large);

        // The two values add up to 2^54 plus an extra part, and the two means add up to 2^54 + 2. A compensated sum has a
        // relative error of at most 2^-26. The larger distance needs an exact sum.
        foreach (var (exponent, extra, tolerance) in new[] { (70, Math.ScaleB(1, 20), Math.ScaleB(1, -26)), (100, 0, 1e-14) })
        {
            var far = Math.ScaleB(1, exponent);
            var scores = Values(fitted.Transform(Matrix([far, (2 * large) + extra - far], 2)));
            var rest = ((far - large) * (first[0] - first[1])) + (extra * first[1]);
            AssertClose([rest - first[0] - first[1]], scores.AsSpan(0, 1), 0, relative: tolerance);
        }

        // The components nearly cancel each other, and then the mean. One fused step gives what is left of the mean. In the
        // second case, neither step alone loses half of the digits.
        foreach (var (exponent, share) in new[] { (80, 0), (73, Math.ScaleB(1, -20)) })
        {
            var distance = Math.ScaleB(1, exponent);
            var gap = Math.ScaleB(Math.Round(Math.ScaleB(-large * Math.Sqrt(2) * (1 - share), 52 - exponent)), exponent - 52);
            var restored = Values(fitted.Reconstruct(Matrix([distance, gap - distance], 2)));
            var left = Math.FusedMultiplyAdd(gap, second[0], large) + 1 + (distance * (first[0] - second[0]));
            AssertClose([left], restored.AsSpan(0, 1), 0, relative: Math.ScaleB(1, -26));
        }
    }

    // The axis is 1 and the mean is distance + 1, which rounds to the distance. Adding the mean leaves only the 1.
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ASumThatTheMeanCancelsKeepsTheDigitsThatRoundingTheMeanDrops(int sign)
    {
        var distance = Math.ScaleB(sign, 55);
        double[] rows = [distance, distance, distance, distance, distance, distance, distance, distance + (8 * sign)];
        var fitted = Transforms.PrincipalComponents(1).Fit(Matrix(rows, 1), Token);
        var components = fitted.Transform(Matrix([sign], 1));
        Assert.Equal([-distance], Values(components));
        Assert.Equal([sign], Values(fitted.Reconstruct(components)));
    }

    [Fact]
    public void FitsThatKeepAWholeTieReconstructTheSameRows()
    {
        // Both nonzero variances are 1. The order of the rows can turn the axes in their plane.
        double[] data = [1, -1, 0, 0, 0, 1, -1, 0, -1, 0, 1, 0];
        double[] moved = [0, 1, -1, 0, -1, 0, 1, 0, 1, -1, 0, 0];
        var row = Matrix([3, 1, 5, 2], 4);
        foreach (var rows in new[] { data, moved })
        {
            var fitted = Transforms.PrincipalComponents(2).Fit(Matrix(rows, 4), Token);
            AssertClose([1, 1], fitted.ExplainedVariances, 1e-14);
            // The plane holds the rows that add up to 0, so the projection subtracts the mean of the first three values.
            AssertClose([0, -2, 2, 0], Values(fitted.Reconstruct(fitted.Transform(row))), 1e-14);
        }
    }

    [Fact]
    public void InvalidDataAreRefused()
    {
        var plan = Transforms.PrincipalComponents(1);
        Assert.Throws<ArgumentNullException>(() => plan.Fit(null!, Token));
        Refuse("features", () => plan.Fit(Matrix([], 2), Token));
        Refuse("features", () => plan.Fit(Tensor.Create<double>([], [3, 0]), Token));
        Refuse("features", () => plan.Fit(Tensor.Create(new double[8], [2, 2, 2]), Token));
        Refuse("features", () => plan.Fit(Tensor.Create(new double[4], [4]), Token));
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var error = Refuse("features", () => plan.Fit(Matrix([0, 1, 2, bad, 4, 5], 2), Token));
            Assert.Contains("row 1, column 1", error.Message, StringComparison.Ordinal);
        }

        var fitted = plan.Fit(Matrix([0, 1, 2, 5, 4, 5], 2), Token);
        Assert.Throws<ArgumentNullException>(() => fitted.Transform(null!));
        Assert.Throws<ArgumentNullException>(() => fitted.Reconstruct(null!));
        Refuse("features", () => fitted.Transform(Matrix([1, 2, 3], 3)));
        Refuse("features", () => fitted.Transform(Matrix([1, double.NaN], 2)));
        Refuse("components", () => fitted.Reconstruct(Matrix([1, 2], 2)));
        Refuse("components", () => fitted.Reconstruct(Tensor.Create(new double[3], [3])));
        Refuse("components", () => fitted.Reconstruct(Matrix([1, double.NaN], 1)));
        Assert.Equal("component", Assert.Throws<ArgumentOutOfRangeException>(() => fitted.GetAxis(1)).ParamName);
        Assert.Equal("component", Assert.Throws<ArgumentOutOfRangeException>(() => fitted.GetAxis(-1)).ParamName);

        double[] values = [1, 2, 3, 4, 5];
        Refuse("destination", () => fitted.TransformInto(new ReadOnlyTensorSpan<double>(values, [2, 2]), new double[1]));
        Refuse("destination", () => fitted.TransformInto(new ReadOnlyTensorSpan<double>(values, [2, 2]), new double[4]));
        Refuse("destination", () => fitted.TransformInto(new ReadOnlyTensorSpan<double>(values, [2, 2]), values.AsSpan(3, 2)));
        Assert.Equal([1, 2, 3, 4, 5], values);
    }

    [Fact]
    public void PaddedAndTransposedInputsGiveTheSameFit()
    {
        double[] data = [1, 5, 2, 2, 7, 1, 4, 4, 3, 3, 9, 8];
        var expected = Transforms.PrincipalComponents(2).Fit(Matrix(data, 3), Token);
        double[] padded = [1, 5, 2, double.NaN, 2, 7, 1, double.NaN, 4, 4, 3, double.NaN, 3, 9, 8];
        double[] transposed = [1, 2, 4, 3, 5, 7, 4, 9, 2, 1, 3, 8];
        foreach (var features in new[] { Tensor.Create(padded, [4, 3], [4, 1]), Tensor.Create(transposed, [4, 3], [1, 4]) })
        {
            var actual = Transforms.PrincipalComponents(2).FitSpan(features.AsReadOnlyTensorSpan(), Token);
            Assert.Equal(expected.Means, actual.Means);
            Assert.Equal(expected.ExplainedVariances, actual.ExplainedVariances);
            Assert.Equal(expected.GetAxis(1), actual.GetAxis(1));
            var destination = new double[8];
            actual.TransformInto(features.AsReadOnlyTensorSpan(), destination);
            Assert.Equal(Values(expected.Transform(Matrix(data, 3))), destination);
        }

        var components = Tensor.Create(new double[] { 1, 2, double.NaN, 3, 4 }, [2, 2], [3, 1]);
        Assert.Equal(Values(expected.Reconstruct(Matrix([1, 2, 3, 4], 2))), Values(expected.Reconstruct(components)));
    }

    [Fact]
    public void AFitOwnsItsStateAndAcceptsNoRows()
    {
        double[] data = [0, 0, 1, 1, 2, 2];
        var fitted = Transforms.PrincipalComponents(1).Fit(Matrix(data, 2), Token);
        Array.Fill(data, 100);
        AssertClose([Math.Sqrt(8)], Values(fitted.Transform(Matrix([3, 3], 2))), 1e-14);
        Assert.Equal([0, 1], fitted.Transform(Matrix([], 2)).Lengths);
        Assert.Equal([0, 2], fitted.Reconstruct(Matrix([], 1)).Lengths);
        fitted.TransformInto(Matrix([], 2).AsReadOnlyTensorSpan(), []);
    }

    [Fact]
    public void ACanceledFitCanRunAgain()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var plan = Transforms.PrincipalComponents(1);
        var features = Matrix([0, 0, 1, 1, 2, 2], 2);
        var error = Assert.Throws<OperationCanceledException>(() => plan.Fit(features, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Throws<OperationCanceledException>(() => plan.FitSpan(features.AsReadOnlyTensorSpan(), source.Token));
        Assert.Equal(1, plan.Fit(features, Token).Rank);
    }

    private static (Tensor<double> Features, int Columns, PrincipalComponents Plan) Load(JsonElement problem)
    {
        var columns = problem.GetProperty("columns").GetInt32();
        return (Matrix(ReferenceFile.Doubles(problem.GetProperty("features")), columns), columns,
            Transforms.PrincipalComponents(problem.GetProperty("components").GetInt32()));
    }

    // The decomposition has an error relative to the largest distances from the means.
    private static double ReconstructionTolerance(Tensor<double> features, ReadOnlySpan<double> means)
    {
        var values = Values(features);
        var largest = 0.0;
        for (var i = 0; i < values.Length; i++)
        {
            largest = Math.Max(largest, Math.Abs(values[i] - means[i % means.Length]));
        }

        return 1e-11 * largest;
    }

    private static void AssertSameProjection(FittedPrincipalComponents expected, FittedPrincipalComponents actual,
        Tensor<double> rows)
    {
        Assert.Equal(expected.Means, actual.Means);
        AssertClose(expected.ExplainedVariances, actual.ExplainedVariances, 0, relative: 1e-12);
        AssertClose(Projector(expected), Projector(actual), 1e-12);
        AssertClose(Values(expected.Reconstruct(expected.Transform(rows))),
            Values(actual.Reconstruct(actual.Transform(rows))), 1e-12);
    }

    // The sum of the products of each axis with itself. It does not depend on the choice of axes for a subspace.
    private static double[] Projector(FittedPrincipalComponents fitted)
    {
        var columns = fitted.FeatureCount;
        var result = new double[columns * columns];
        for (var k = 0; k < fitted.ComponentCount; k++)
        {
            var axis = fitted.GetAxis(k);
            for (var i = 0; i < result.Length; i++)
            {
                result[i] += axis[i / columns] * axis[i % columns];
            }
        }

        return result;
    }

    private static double[] Random(int rows, int columns, ulong seed)
    {
        // Shared parts give the components different variances, and the offsets give the columns different means.
        var random = new Philox(seed);
        var data = new double[rows * columns];
        for (var row = 0; row < rows; row++)
        {
            var (first, second) = (random.NextDouble() - 0.5, random.NextDouble() - 0.5);
            for (var column = 0; column < columns; column++)
            {
                data[(row * columns) + column] = column + (6 * first) + ((column % 3) * 3 * second) + random.NextDouble();
            }
        }

        return data;
    }

    private static double Dot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var sum = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            sum += x[i] * y[i];
        }

        return sum;
    }

    private static double Difference(double[] x, double[] y) => x.Zip(y, (a, b) => Math.Abs(a - b)).Max();

    private static Tensor<double> Matrix(double[] values, int columns) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    private static Tensor<double> Rows(Tensor<double> features, int[] rows) =>
        Matrix(DenseData.CopyRows(features.AsReadOnlyTensorSpan(), rows), (int)features.Lengths[1]);

    private static double[] Values(Tensor<double> tensor)
    {
        var values = new double[tensor.FlattenedLength];
        tensor.FlattenTo(values);
        return values;
    }

    private static ArgumentException Refuse(string parameter, Action call)
    {
        var error = Assert.ThrowsAny<ArgumentException>(call);
        Assert.Equal(parameter, error.ParamName);
        return error;
    }

    private static void AssertClose(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance,
        double relative = 0)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance + (relative * Math.Abs(expected[i])));
        }
    }

    // Fits the components and then a line, on the same training rows.
    private sealed class ComponentRegressor(PrincipalComponents components) : Regressor<ComponentModel>
    {
        protected override ComponentModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            var fitted = components.FitSpan(features, cancellationToken);
            var values = new double[targets.Length * fitted.ComponentCount];
            fitted.TransformInto(features, values);
            var line = Regressors.Ridge(0.01).Fit(Matrix(values, fitted.ComponentCount), targets.ToArray(), options, cancellationToken);
            return new ComponentModel(fitted, line);
        }
    }

    private sealed class ComponentModel(FittedPrincipalComponents components, RidgeRegressionModel line)
        : RegressionModel(components.FeatureCount)
    {
        public FittedPrincipalComponents Components { get; } = components;

        protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            var values = new double[destination.Length * Components.ComponentCount];
            Components.TransformInto(features, values);
            line.PredictInto(new ReadOnlyTensorSpan<double>(values, [destination.Length, Components.ComponentCount]), destination);
        }
    }
}
