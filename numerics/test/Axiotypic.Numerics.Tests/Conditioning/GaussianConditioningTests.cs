// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using static Axiotypic.Numerics.Conditioning.GaussianConditioning;

namespace Axiotypic.Numerics.Conditioning;

public sealed class GaussianConditioningTests
{
    // Absolute tolerance for the hand calculations in docs/bayesian-compendium-plan.md.
    private const double Tolerance = 1e-12;

    private static ReadOnlyTensorSpan<double> View(double[] values, int rows = 1) => new(values, [rows, values.Length / rows]);

    private static GaussianUpdate Success((ConditioningStatus Status, GaussianUpdate? Update) result)
    {
        Assert.Equal(ConditioningStatus.Success, result.Status);
        Assert.NotNull(result.Update);
        return result.Update;
    }

    private static void CheckCovariance(NumericMatrix<double> matrix, params double[] expected)
    {
        Assert.Equal(matrix.RowCount, matrix.ColumnCount);
        Assert.Equal(expected.Length, matrix.RowCount * matrix.ColumnCount);
        for (var i = 0; i < matrix.RowCount; i++)
        {
            for (var j = 0; j < matrix.ColumnCount; j++)
            {
                Assert.Equal(expected[i * matrix.ColumnCount + j], matrix[i, j], Tolerance);
                Assert.Equal(matrix[i, j], matrix[j, i]);
            }
        }
    }

    [Fact]
    public void ThePriorPrecisionCheckAgreesWithBothRepresentationsAndAStatePermutation()
    {
        var prior = View([4, 1, 1, 2], 2);
        var linear = Success(Linear([0, 0], prior, View([1, 0]), [0], View([1]), [5]));
        var joint = Success(Joint([0, 0], prior, View([4, 1], 2), [0], View([5]), [5]));
        foreach (var result in new[] { linear, joint })
        {
            Assert.Equal(5, Assert.Single(result.Residual));
            Assert.Equal(4, result.Mean[0], Tolerance);
            Assert.Equal(1, result.Mean[1], Tolerance);
            CheckCovariance(result.Covariance, 0.8, 0.2, 0.2, 1.8);
            Assert.Equal(-4.223657489421723, result.LogDensity, Tolerance);
        }

        var swapped = Success(Linear([0, 0], View([2, 1, 1, 4], 2), View([0, 1]), [0], View([1]), [5]));
        Assert.Equal(1, swapped.Mean[0], Tolerance);
        Assert.Equal(4, swapped.Mean[1], Tolerance);
        CheckCovariance(swapped.Covariance, 1.8, 0.2, 0.2, 0.8);
        Assert.Equal(linear.LogDensity, swapped.LogDensity, Tolerance);
    }

    [Fact]
    public void SeparateNoiseSurvivesCancellationButCannotBeRecoveredFromRoundedBlocks()
    {
        const double Prior = 1e16;
        var variance = View([Prior]);
        var linear = Success(Linear([0], variance, View([1]), [0], View([1]), [2]));
        var joint = Success(Joint([0], variance, variance, [0], variance, [2]));
        var gain = Prior / (Prior + 1);
        Assert.Equal(0, Prior - gain * Prior);
        CheckCovariance(linear.Covariance, 1 / (1 / Prior + 1));
        CheckCovariance(joint.Covariance, 0);
        // 2 × 10¹⁶ / (10¹⁶ + 1) rounds to the double just below two.
        Assert.Equal(Math.BitDecrement(2), linear.Mean[0]);
        Assert.Equal(2, joint.Mean[0]);
        Assert.Equal(linear.LogDensity, joint.LogDensity, Tolerance);
    }

    [Fact]
    public void TheJointSchurComplementKeepsTheProductRemainder()
    {
        // These integer inputs are exactly representable. The square of the cross term rounds up by seven.
        var prior = View([90_000_001_800_000_016]);
        var cross = View([300_000_003]);
        var result = Success(Joint([0], prior, cross, [0], View([1]), [0]));
        CheckCovariance(result.Covariance, 7);
        var only = JointCovariance(prior, cross, View([1]));
        Assert.Equal(ConditioningStatus.Success, only.Status);
        CheckCovariance(only.Covariance, 7);

        var block = Success(Joint([0], prior, View([300_000_003, 0]), [0, 0], View([1, 0, 0, 1], 2), [0, 0]));
        CheckCovariance(block.Covariance, 7);
    }

    [Fact]
    public void NonunitDesignPreservesTheNoiseAtLargePriorVariance()
    {
        var prior = Math.ScaleB(1, 108);
        var result = Success(Linear([0], View([prior]), View([49]), [0], View([1]), [0]));
        CheckCovariance(result.Covariance, 1 / (1 / prior + 49 * 49));
    }

    [Fact]
    public void ARepeatedExactNonunitObservationIsSingular()
    {
        var design = View([49]);
        var noise = View([0]);
        var first = Success(Linear([0], View([1]), design, [0], noise, [49]));
        Assert.Equal(0, first.Covariance[0, 0]);
        var repeated = Linear(first.Mean, first.Covariance.AsTensorSpan(), design, [0], noise, [49]);
        Assert.Equal(ConditioningStatus.SingularInnovation, repeated.Status);
        Assert.Null(repeated.Update);
    }

    [Fact]
    public void AnExactObservationOverridesALargePriorMeanInBothRepresentations()
    {
        var variance = View([1e32]);
        var linear = Success(Linear([1e16], variance, View([1]), [0], View([0]), [1]));
        var joint = Success(Joint([1e16], variance, variance, [1e16], variance, [1]));
        var nonunit = Success(Linear([1e16], variance, View([49]), [0], View([0]), [49]));
        foreach (var result in new[] { linear, joint, nonunit })
        {
            Assert.Equal(1, result.Mean[0], Tolerance);
            Assert.Equal(0, result.Covariance[0, 0]);
        }
    }

    [Fact]
    public void CancellingOffsetPreservesTheObservationAndItsDensity()
    {
        var unit = View([1]);
        var linear = Success(Linear([1e16], unit, unit, [-1e16], unit, [1]));
        var joint = Success(Joint([1e16], unit, unit, [0], View([2]), [1]));
        Assert.Equal(1, linear.Residual[0]);
        Assert.Equal(-0.5 * (Math.Log(4 * Math.PI) + 0.5), linear.LogDensity, Tolerance);
        Assert.Equal(joint.LogDensity, linear.LogDensity, Tolerance);
    }

    [Fact]
    public void SubnormalErrorVarianceKeepsTheSignalInTheInnovation()
    {
        // Change observation units by 2⁻⁵³⁷. The noise still fits in a double, but the signal variance alone does not.
        var scale = Math.ScaleB(1, -537);
        var design = View([0.5 * scale]);
        var noise = View([double.Epsilon]);
        var result = Success(Linear([0], View([1]), design, [0], noise, [0.5 * scale]));
        Assert.Equal(0.5 * scale, result.Residual[0]);
        Assert.Equal(0.2, result.Mean[0], Tolerance);
        CheckCovariance(result.Covariance, 0.8);
        Assert.Equal(-0.5 * (Math.Log(2.5 * Math.PI) + 0.2) - Math.Log(scale), result.LogDensity, Tolerance);
        var only = LinearCovariance(View([1]), design, noise);
        Assert.Equal(ConditioningStatus.Success, only.Status);
        CheckCovariance(only.Covariance, 0.8);
    }

    [Fact]
    public void ASubnormalRowRetainsItsCorrelationWithAnUnscaledRow()
    {
        // Change the first observation's units in the 15/16 example. Only its variance is subnormal.
        var scale = Math.ScaleB(1, -538);
        var design = View([scale, 1], 2);
        var noise = View([double.Epsilon, scale, scale, 3], 2);
        var result = Success(Linear([1], View([1]), design, [scale, -1], noise, [3 * scale, -1]));
        Assert.Equal(new[] { scale, -1 }, result.Residual);
        Assert.Equal(15.0 / 16, result.Mean[0], Tolerance);
        CheckCovariance(result.Covariance, 11.0 / 16);
        Assert.Equal(-3.630421427529236 - Math.Log(scale), result.LogDensity, Tolerance);
        var only = LinearCovariance(View([1]), design, noise);
        Assert.Equal(ConditioningStatus.Success, only.Status);
        CheckCovariance(only.Covariance, 11.0 / 16);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CorrelatedErrorsAgreeWithWhitenedRowsInEitherOrder(bool reverse)
    {
        var prior = View([1]);
        var design = View([1, 1], 2);
        var noise = reverse ? View([3, 1, 1, 4], 2) : View([4, 1, 1, 3], 2);
        double[] y = reverse ? [-1, 3] : [3, -1];
        double[] b = reverse ? [-1, 1] : [1, -1];
        var block = Success(Linear([1], prior, design, b, noise, y));
        Assert.Equal(reverse ? -1 : 1, block.Residual[0]);
        Assert.Equal(reverse ? 1 : -1, block.Residual[1]);
        Assert.Equal(15.0 / 16, block.Mean[0], Tolerance);
        CheckCovariance(block.Covariance, 11.0 / 16);
        Assert.Equal(-3.630421427529236, block.LogDensity, Tolerance);

        // Solve L z = input by hand for the two possible row orders. det(R) = 11.
        var firstScale = Math.Sqrt(reverse ? 3 : 4);
        var secondScale = Math.Sqrt(11) / firstScale;
        var first = Success(Linear([1], prior, View([1 / firstScale]), [b[0] / firstScale], prior, [y[0] / firstScale]));
        double Second(double left, double right) => (right - left / firstScale / firstScale) / secondScale;

        var second = Success(Linear(first.Mean, first.Covariance.AsTensorSpan(), View([Second(1, 1)]),
            [Second(b[0], b[1])], prior, [Second(y[0], y[1])]));
        Assert.Equal(block.Mean[0], second.Mean[0], Tolerance);
        Assert.Equal(block.Covariance[0, 0], second.Covariance[0, 0], Tolerance);
        var whiteDensity = first.LogDensity + second.LogDensity;
        Assert.Equal(-2.431473791130051, whiteDensity, Tolerance);
        Assert.Equal(block.LogDensity, whiteDensity - Math.Log(firstScale) - Math.Log(secondScale), Tolerance);
    }

    [Fact]
    public void CovarianceNeedsNeitherAReadingNorAMean()
    {
        var prior = View([1]);
        var design = View([1, 1], 2);
        var noise = View([4, 1, 1, 3], 2);
        var innovation = View([5, 2, 2, 4], 2);
        var cross = View([1, 1]);
        var linear = LinearCovariance(prior, design, noise);
        var joint = JointCovariance(prior, cross, innovation);
        Assert.Equal(ConditioningStatus.Success, linear.Status);
        Assert.Equal(ConditioningStatus.Success, joint.Status);

        foreach (var y in new double[][] { [3, -1], [2, 0] })
        {
            var observed = Success(Linear([1], prior, design, [1, -1], noise, y));
            var supplied = Success(Joint([1], prior, cross, [2, 0], innovation, y));
            Assert.Equal(y[0] == 2 ? 1 : 15.0 / 16, observed.Mean[0], Tolerance);
            Assert.Equal(observed.Mean[0], supplied.Mean[0], Tolerance);
            Assert.Equal(observed.Residual, supplied.Residual);
            Assert.Equal(observed.LogDensity, supplied.LogDensity, Tolerance);
            Assert.Equal(observed.Covariance[0, 0], linear.Covariance[0, 0]);
            Assert.Equal(supplied.Covariance[0, 0], joint.Covariance[0, 0]);
            Assert.Equal(11.0 / 16, joint.Covariance[0, 0], Tolerance);
        }

        var independent = LinearCovariance(prior, design, View([4, 0, 0, 3], 2));
        Assert.Equal(ConditioningStatus.Success, independent.Status);
        CheckCovariance(independent.Covariance, 12.0 / 19);
    }

    [Fact]
    public void IndependentRowsMatchOneBlockAndAccumulateThePredictiveLogDensities()
    {
        var prior = View([3, 1, 1, 2], 2);
        var block = Success(Linear([1, 2], prior, View([1, 1, 1, -1], 2), [2, -1], View([2, 0, 0, 4], 2), [7, 3]));
        // det(S) = 62. Solving the two normal equations gives S⁻¹v = [9, 43]ᵀ / 62.
        var joint = Success(Joint([1, 2], prior, View([4, 2, 3, -1], 2), [5, -2], View([9, 1, 1, 7], 2), [7, 3]));
        foreach (var result in new[] { block, joint })
        {
            Assert.Equal(new double[] { 2, 5 }, result.Residual);
            Assert.Equal(92.0 / 31, result.Mean[0], Tolerance);
            Assert.Equal(54.0 / 31, result.Mean[1], Tolerance);
            CheckCovariance(result.Covariance, 27.0 / 31, -1.0 / 31, -1.0 / 31, 23.0 / 31);
            Assert.Equal(-Math.Log(2 * Math.PI) - 0.5 * (Math.Log(62) + 233.0 / 62), result.LogDensity, Tolerance);
        }

        var first = Success(Linear([1, 2], prior, View([1, 1]), [2], View([2]), [7]));
        var second = Success(Linear(first.Mean, first.Covariance.AsTensorSpan(), View([1, -1]), [-1], View([4]), [3]));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(block.Mean[i], second.Mean[i], Tolerance);
            for (var j = 0; j < 2; j++)
            {
                Assert.Equal(block.Covariance[i, j], second.Covariance[i, j], Tolerance);
            }
        }

        Assert.Equal(block.LogDensity, first.LogDensity + second.LogDensity, Tolerance);
    }

    [Fact]
    public void RepeatedUpdatesMatchTheScalarPrecisionAndTheJointDensity()
    {
        const int Count = 64;
        var posterior = new NumericMatrix<double>(new double[] { 1 }, 1, 1);
        double[] mean = [0];
        var density = 0.0;
        for (var i = 1; i <= Count; i++)
        {
            var result = Success(Linear(mean, posterior.AsTensorSpan(), View([1]), [0], View([1]), [2]));
            mean = result.Mean;
            posterior = result.Covariance;
            density += result.LogDensity;
            Assert.Equal(1.0 / (1 + i), posterior[0, 0], Tolerance);
            Assert.Equal(2.0 * i / (1 + i), mean[0], Tolerance);
        }

        // The batch covariance I + 11ᵀ has eigenvalue 1 + Count along the constant response and 1 elsewhere.
        Assert.Equal(-0.5 * (Count * Math.Log(2 * Math.PI) + Math.Log(1 + Count) + 4.0 * Count / (1 + Count)),
            density, Tolerance);
    }

    [Fact]
    public void ReobservingANoiselessQuantityWithNonunitVarianceIsSingular()
    {
        var prior = View([3]);
        var observed = Success(Joint([0], prior, prior, [0], prior, [2]));
        Assert.Equal(0, observed.Covariance[0, 0]);
        Assert.Equal(2, observed.Mean[0]);
        var repeated = LinearCovariance(observed.Covariance.AsTensorSpan(), View([1]), View([0]));
        Assert.Equal(ConditioningStatus.SingularInnovation, repeated.Status);
    }

    [Fact]
    public void AnExactReadingRemovesTheOnlyUncertainDirection()
    {
        var prior = View([1, 1, 1, 1], 2);
        var design = View([1, 0]);
        var linear = Success(Linear([0, 0], prior, design, [0], View([0]), [3]));
        var joint = Success(Joint([0, 0], prior, View([1, 1], 2), [0], View([1]), [3]));
        foreach (var result in new[] { linear, joint })
        {
            Assert.Equal(new double[] { 3, 3 }, result.Mean);
            CheckCovariance(result.Covariance, 0, 0, 0, 0);
            var repeated = Linear(result.Mean, result.Covariance.AsTensorSpan(), design, [0], View([0]), [3]);
            Assert.Equal(ConditioningStatus.SingularInnovation, repeated.Status);
            Assert.Null(repeated.Update);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnIndependentRowPreservesAnExactJointConstraint(bool reverse)
    {
        // C² = P S for the informative row. Its gain 10⁸/3 is not a binary fraction.
        var prior = View([1e16]);
        var cross = reverse ? View([0, 3e8]) : View([3e8, 0]);
        var innovation = reverse ? View([1, 0, 0, 9], 2) : View([9, 0, 0, 1], 2);
        double[] location = reverse ? [0, 3e8] : [3e8, 0];
        var result = Success(Joint([1e16], prior, cross, location, innovation, [0, 0]));
        var scalar = Success(Joint([1e16], prior, View([3e8]), [3e8], View([9]), [0]));
        Assert.Equal(0, result.Mean[0]);
        Assert.Equal(scalar.Mean[0], result.Mean[0]);
        Assert.Equal(0, result.Covariance[0, 0]);
        var only = JointCovariance(prior, cross, innovation);
        Assert.Equal(ConditioningStatus.Success, only.Status);
        Assert.Equal(0, only.Covariance[0, 0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AnIndependentRowPreservesTheJosephUpdateAtLargeVariance(double error)
    {
        var p = Math.ScaleB(1, 108);
        var prior = View([p]);
        var design = View([49, 0], 2);
        var noise = View([error, 0, 0, 1], 2);
        var result = Success(Linear([1e16], prior, design, [0, 0], noise, [49, 0]));
        var only = LinearCovariance(prior, design, noise);
        Assert.Equal(ConditioningStatus.Success, only.Status);
        CheckCovariance(result.Covariance, error / (error / p + 49 * 49));
        Assert.Equal(result.Covariance[0, 0], only.Covariance[0, 0]);
        Assert.Equal(1, result.Mean[0], Tolerance);
        if (error == 0)
        {
            Assert.Equal(0, result.Covariance[0, 0]);
            var repeated = Linear(result.Mean, result.Covariance.AsTensorSpan(), design, [0, 0], noise, [49, 0]);
            Assert.Equal(ConditioningStatus.SingularInnovation, repeated.Status);
            Assert.Null(repeated.Update);
        }
    }

    [Fact]
    public void EquivalentDesignsOnARankOnePriorPreserveTheMeasurement()
    {
        // All three states are the same random variable. The design coefficients sum to one.
        var prior = View([1, 1, 1, 1, 1, 1, 1, 1, 1], 3);
        var design = View([1e16, 1, -1e16]);
        var result = Success(Linear([0, 0, 0], prior, design, [0], View([1]), [2]));
        var direct = Success(Linear([0, 0, 0], prior, View([0, 1, 0]), [0], View([1]), [2]));
        Assert.Equal(new double[] { 1, 1, 1 }, result.Mean);
        Assert.Equal(direct.Mean, result.Mean);
        Assert.Equal(-0.5 * (Math.Log(4 * Math.PI) + 2), result.LogDensity, Tolerance);
        CheckCovariance(result.Covariance, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5);
        var only = LinearCovariance(prior, design, View([1]));
        Assert.Equal(ConditioningStatus.Success, only.Status);
        Assert.Equal(0.5, only.Covariance[0, 1]);
    }

    [Fact]
    public void AZeroVarianceContrastCannotHideASubnormalInnovation()
    {
        // x₁ = x₂ exactly, so only x₃ contributes. S = 1.25 × 2⁻¹⁰⁷⁴.
        var scale = Math.ScaleB(1, -537);
        var prior = View([1, 1, 0, 1, 1, 0, 0, 0, 1], 3);
        var design = View([1, -1, 0.5 * scale]);
        var result = Success(Linear([0, 0, 0], prior, design, [0], View([double.Epsilon]), [0.5 * scale]));
        Assert.Equal(0.5 * scale, result.Residual[0]);
        Assert.Equal(0.2, result.Mean[2], Tolerance);
        CheckCovariance(result.Covariance, 1, 1, 0, 1, 1, 0, 0, 0, 0.8);
        Assert.Equal(-0.5 * (Math.Log(2.5 * Math.PI) + 0.2) - Math.Log(scale), result.LogDensity, Tolerance);
    }

    [Theory]
    [InlineData(-400)]
    [InlineData(0)]
    [InlineData(400)]
    public void FourCorrelatedObservationsShareOneSolveAcrossBothStateCoordinates(int exponent)
    {
        // Before rescaling, S = I + 2uuᵀ for u = (1,1,1,1). Its determinant is 9,
        // S⁻¹ = I − 2uuᵀ/9 and yᵀS⁻¹y = 7 − 2 × 3²/9 = 5.
        var scale = Math.ScaleB(1, exponent);
        var variance = scale * scale;
        var prior = View([1, 0.5, 0.5, 1], 2);
        var design = View([scale, 0, scale, 0, scale, 0, scale, 0], 4);
        var cross = View([scale, scale, scale, scale, scale / 2, scale / 2, scale / 2, scale / 2], 2);
        var noise = new double[16];
        var innovation = new double[16];
        for (var i = 0; i < 16; i++)
        {
            noise[i] = i % 5 == 0 ? 2 * variance : variance;
            innovation[i] = noise[i] + variance;
        }

        double[] readings = [scale, 2 * scale, -scale, scale];
        var linear = Success(Linear([0, 0], prior, design, new double[4], View(noise, 4), readings));
        var joint = Success(Joint([0, 0], prior, cross, new double[4], View(innovation, 4), readings));
        foreach (var result in new[] { linear, joint })
        {
            Assert.Equal(readings, result.Residual);
            Assert.Equal(1.0 / 3, result.Mean[0], Tolerance);
            Assert.Equal(1.0 / 6, result.Mean[1], Tolerance);
            CheckCovariance(result.Covariance, 5.0 / 9, 5.0 / 18, 5.0 / 18, 8.0 / 9);
            var expected = -0.5 * (4 * Math.Log(2 * Math.PI) + Math.Log(9) + 5) - 4 * Math.Log(scale);
            Assert.Equal(expected, result.LogDensity, Tolerance);
        }
    }
}
