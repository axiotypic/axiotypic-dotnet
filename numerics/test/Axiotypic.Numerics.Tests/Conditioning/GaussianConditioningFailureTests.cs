// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using static Axiotypic.Numerics.Conditioning.GaussianConditioning;

namespace Axiotypic.Numerics.Conditioning;

public sealed class GaussianConditioningFailureTests
{
    private static ReadOnlyTensorSpan<double> View(double[] values, int rows = 1) => new(values, [rows, values.Length / rows]);

    private static void Fails(ConditioningStatus expected, (ConditioningStatus Status, GaussianUpdate? Update) result)
    {
        Assert.Equal(expected, result.Status);
        Assert.Null(result.Update);
    }

    [Fact]
    public void TheWholeJointBlockMustBePositiveSemidefinite()
    {
        // Both implied posterior variances are positive, but the variance of their sum is -0.56.
        var prior = View([1, 0, 0, 1], 2);
        var cross = View([0.8, 0.8], 2);
        var innovation = View([1]);
        Fails(ConditioningStatus.InvalidCovariance, Joint([0, 0], prior, cross, [0], innovation, [0]));
        var only = JointCovariance(prior, cross, innovation);
        Assert.Equal(ConditioningStatus.InvalidCovariance, only.Status);
        Assert.Equal(0, only.Covariance.RowCount);
    }

    [Fact]
    public void APositiveInnovationCannotHideAnInvalidPriorOrError()
    {
        var bad = View([1, 2, 2, 1], 2);
        var good = View([5, 0, 0, 5], 2);
        var identity = View([1, 0, 0, 1], 2);
        Fails(ConditioningStatus.InvalidCovariance, Linear([1, 2], bad, identity, [0, 0], good, [0, 1]));
        Fails(ConditioningStatus.InvalidCovariance, Linear([1, 2], good, identity, [0, 0], bad, [0, 1]));
        Fails(ConditioningStatus.InvalidCovariance, Linear([1], View([3]), View([1]), [0], View([-1]), [0]));
        Fails(ConditioningStatus.InvalidCovariance, Joint([1], View([0]), View([double.Epsilon]), [0], View([1]), [0]));
        Fails(ConditioningStatus.InvalidCovariance,
            Linear([0, 0], View([0, 1e-40, 1e-40, 1], 2), View([1, 0]), [0], View([1]), [3]));
    }

    [Fact]
    public void AnExactLinearDependenceIsSingularEvenAfterScaling()
    {
        // The third measurement is the exact sum of the first two. Scaling its variance of 2 introduces sqrt(2).
        var prior = View([1, 0, 0, 1], 2);
        var design = View([1, 0, 0, 1, 1, 1], 3);
        var noise = View(new double[9], 3);
        Fails(ConditioningStatus.SingularInnovation, Linear([0, 0], prior, design, [0, 0, 0], noise, [1, 2, 3]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APositivePivotCanRoundToZeroAfterDiagonalScaling(bool reverse)
    {
        // det(S) = 2⁻⁵², but sqrt(1 + 2⁻⁵²) rounds to one in binary64.
        var innovation = reverse ? View([Math.BitIncrement(1), 1, 1, 1], 2) : View([1, 1, 1, Math.BitIncrement(1)], 2);
        Fails(ConditioningStatus.LossOfPrecision, Joint([0], View([1]), View([0, 0]), [0, 0], innovation, [0, 0]));
        var only = JointCovariance(View([1]), View([0, 0]), innovation);
        Assert.Equal(ConditioningStatus.LossOfPrecision, only.Status);
        Assert.Equal(0, only.Covariance.RowCount);
    }

    [Fact]
    public void TheScaledInnovationSeparatesSingularFromUnreliableAndUsable()
    {
        // Eigenvalues 1 ± correlation. The threshold near one is about 2⁻⁴⁵.
        foreach (var scale in new[] { 1.0, Math.ScaleB(1, -400), Math.ScaleB(1, 400) })
        {
            var independent = View([0, 0]);
            var prior = View([1]);
            var exact = View([scale * scale, scale, scale, 1], 2);
            Fails(ConditioningStatus.SingularInnovation, Joint([0], prior, independent, [0, 0], exact, [0, 0]));
            var close = scale * (1 - Math.ScaleB(1, -48));
            var unresolved = View([scale * scale, close, close, 1], 2);
            Fails(ConditioningStatus.LossOfPrecision, Joint([0], prior, independent, [0, 0], unresolved, [0, 0]));
            var lower = scale * (1 - Math.ScaleB(1, -40));
            var usable = View([scale * scale, lower, lower, 1], 2);
            var result = Joint([0], prior, independent, [0, 0], usable, [0, 0]);
            Assert.Equal(ConditioningStatus.Success, result.Status);
            Assert.NotNull(result.Update);
            Assert.Equal(1, result.Update.Covariance[0, 0]);
        }
    }

    [Fact]
    public void NumericalZeroModesAreAllowedInThePriorWithoutEditingItsEigenvalues()
    {
        foreach (var exponent in new[] { -48, -40 })
        {
            var correlation = 1 + Math.ScaleB(1, exponent);
            var prior = View([1, correlation, correlation, 1], 2);
            var result = LinearCovariance(prior, View([0, 0]), View([1]));
            if (exponent == -48)
            {
                Assert.Equal(ConditioningStatus.Success, result.Status);
                Assert.Equal(correlation, result.Covariance[0, 1]);
            }
            else
            {
                Assert.Equal(ConditioningStatus.InvalidCovariance, result.Status);
                Assert.Equal(0, result.Covariance.RowCount);
            }
        }
    }

    [Fact]
    public void RescalingTheObservationChangesOnlyTheDensityUnitsAndResidual()
    {
        foreach (var scale in new[] { Math.ScaleB(1, -400), Math.ScaleB(1, 400) })
        {
            var result = Linear([1], View([4]), View([scale]), [scale], View([scale * scale]), [7 * scale]);
            Assert.Equal(ConditioningStatus.Success, result.Status);
            Assert.NotNull(result.Update);
            Assert.Equal(5 * scale, result.Update.Residual[0]);
            Assert.Equal(5, result.Update.Mean[0], 1e-12);
            Assert.Equal(0.8, result.Update.Covariance[0, 0], 1e-12);
            Assert.Equal(-4.223657489421723 - Math.Log(scale), result.Update.LogDensity, 1e-12);
        }
    }

    [Fact]
    public void BothTrianglesAndEveryDimensionAreChecked()
    {
        var unit = View([1]);
        var pair = View([1, 0, 0, 1], 2);
        var asymmetric = View([1, double.Epsilon, 0, 1], 2);
        var wrongRank = new ReadOnlyTensorSpan<double>(new double[] { 1 }, [1]);
        const ConditioningStatus Invalid = ConditioningStatus.InvalidInput;
        Fails(Invalid, Linear([0], default, unit, [0], unit, [1]));
        Fails(Invalid, Linear([0], unit, wrongRank, [0], unit, [1]));
        Fails(Invalid, Linear([0], unit, View([1, 1]), [0], unit, [1]));
        Fails(Invalid, Linear([0], pair, View([1, 0]), [0], unit, [1]));
        Fails(Invalid, Linear([0], unit, unit, [], unit, [1]));
        Fails(Invalid, Linear([0], unit, unit, [0], unit, []));
        Fails(Invalid, Joint([0], unit, View([0, 0], 2), [0, 0], pair, [1, 2]));
        Fails(Invalid, Joint([0, 1], asymmetric, View([0, 0], 2), [0], unit, [0]));
        Fails(Invalid, Joint([0], unit, View([0, 0]), [0, 0], asymmetric, [0, 0]));
        Assert.Equal(Invalid, LinearCovariance(unit, View([1, 1], 2), asymmetric).Status);
        Assert.Equal(Invalid, JointCovariance(unit, unit, View([1, 1])).Status);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void EveryInputMustBeFinite(double bad)
    {
        var unit = View([1]);
        var invalid = View([bad]);
        const ConditioningStatus Invalid = ConditioningStatus.InvalidInput;
        Fails(Invalid, Linear([bad], unit, unit, [0], unit, [1]));
        Fails(Invalid, Linear([0], invalid, unit, [0], unit, [1]));
        Fails(Invalid, Linear([0], unit, invalid, [0], unit, [1]));
        Fails(Invalid, Linear([0], unit, unit, [bad], unit, [1]));
        Fails(Invalid, Linear([0], unit, unit, [0], invalid, [1]));
        Fails(Invalid, Linear([0], unit, unit, [0], unit, [bad]));
        Fails(Invalid, Joint([0], unit, invalid, [0], unit, [1]));
    }

    [Fact]
    public void NumericalOverflowNeverPublishesAPartialUpdate()
    {
        var unit = View([1]);
        var huge = View([double.MaxValue]);
        Fails(ConditioningStatus.LossOfPrecision, Linear([0], huge, unit, [0], huge, [0]));
        Fails(ConditioningStatus.LossOfPrecision, Linear([0], unit, unit, [0], unit, [double.MaxValue]));
        Fails(ConditioningStatus.LossOfPrecision, Joint([0], unit, unit, [-double.MaxValue], unit, [double.MaxValue]));
        var result = LinearCovariance(huge, unit, huge);
        Assert.Equal(ConditioningStatus.LossOfPrecision, result.Status);
        Assert.Equal(0, result.Covariance.RowCount);
    }

    [Fact]
    public void InputsArePreservedOnFailureAndResultsHaveIndependentStorage()
    {
        double[] mean = [1];
        double[] prior = [4];
        double[] design = [1];
        double[] offset = [2];
        double[] noise = [1];
        double[] observation = [8];
        var result = Linear(mean, View(prior), View(design), offset, View(noise), observation);
        Assert.Equal(ConditioningStatus.Success, result.Status);
        Assert.NotNull(result.Update);
        var covariance = result.Update.Covariance;
        covariance[0, 0] = -1;
        result.Update.Mean[0] = -1;
        result.Update.Residual[0] = -1;
        Fails(ConditioningStatus.InvalidCovariance, Joint(mean, View(prior), View([3]), offset, View(noise), observation));
        Assert.Equal(1, mean[0]);
        Assert.Equal(4, prior[0]);
        Assert.Equal(1, design[0]);
        Assert.Equal(2, offset[0]);
        Assert.Equal(1, noise[0]);
        Assert.Equal(8, observation[0]);
    }

    [Fact]
    public void NoiseSmallerThanOneUlpStillBreaksAnExactDependence()
    {
        // det(S) = 2⁻⁵⁴ even though 1 + 2⁻⁵⁴ rounds to one.
        var prior = View([1]);
        var design = View([1, 1], 2);
        var noise = View([0, 0, 0, Math.ScaleB(1, -54)], 2);
        Fails(ConditioningStatus.LossOfPrecision, Linear([0], prior, design, [0, 0], noise, [0, 0]));
        var only = LinearCovariance(prior, design, noise);
        Assert.Equal(ConditioningStatus.LossOfPrecision, only.Status);
        Assert.Equal(0, only.Covariance.RowCount);
        Fails(ConditioningStatus.SingularInnovation, Linear([0], prior, design, [0, 0], View(new double[4], 2), [0, 0]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AThirdIndependentObservationPreservesTheRankDiagnosis(bool singular)
    {
        // One block is exactly singular. The other has determinant 2⁻⁵² and a positive unresolved pivot.
        var covariance = singular
            ? View([2, 2, 0, 2, 2, 0, 0, 0, 1], 3)
            : View([Math.BitIncrement(1), 1, 0, 1, 1, 0, 0, 0, 1], 3);
        var expected = singular ? ConditioningStatus.SingularInnovation : ConditioningStatus.LossOfPrecision;
        var prior = View([1]);
        var design = View([0, 0, 0], 3);
        var cross = View([0, 0, 0]);
        Fails(expected, Linear([0], prior, design, [0, 0, 0], covariance, [0, 0, 0]));
        Fails(expected, Joint([0], prior, cross, [0, 0, 0], covariance, [0, 0, 0]));
        var linear = LinearCovariance(prior, design, covariance);
        var joint = JointCovariance(prior, cross, covariance);
        Assert.Equal(expected, linear.Status);
        Assert.Equal(expected, joint.Status);
        Assert.Equal(0, linear.Covariance.RowCount);
        Assert.Equal(0, joint.Covariance.RowCount);
    }
}
