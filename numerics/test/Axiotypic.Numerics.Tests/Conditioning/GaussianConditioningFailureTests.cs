// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using static Axiotypic.Numerics.Conditioning.GaussianConditioning;

namespace Axiotypic.Numerics.Conditioning;

public sealed class GaussianConditioningFailureTests
{
    private static ReadOnlyTensorSpan<double> View(double[] values, int rows = 1) => new(values, [rows, values.Length / rows]);

    private static void Fails(GaussianConditioningStatus expected, GaussianCovarianceResult result)
    {
        Assert.Equal(expected, result.Status);
        Assert.False(result.Succeeded);
        var error = Assert.Throws<InvalidOperationException>(() => result.Covariance[0, 0]);
        if (result is GaussianConditioningResult update)
        {
            foreach (var read in new Func<double>[] { () => update.Mean[0], () => update.Residual[0], () => update.LogDensity })
            {
                Assert.Equal(error.Message, Assert.Throws<InvalidOperationException>(() => read()).Message);
            }
        }
    }

    [Fact]
    public void TheWholeJointBlockMustBePositiveSemidefinite()
    {
        // Both implied posterior variances are positive, but the variance of their sum is -0.56.
        var prior = View([1, 0, 0, 1], 2);
        var cross = View([0.8, 0.8], 2);
        var innovation = View([1]);
        Fails(GaussianConditioningStatus.InvalidCovariance, Joint([0, 0], prior, cross, [0], innovation, [0]));
        Fails(GaussianConditioningStatus.InvalidCovariance, JointCovariance(prior, cross, innovation));
    }

    [Fact]
    public void APositiveInnovationCannotHideAnInvalidPriorOrError()
    {
        var bad = View([1, 2, 2, 1], 2);
        var good = View([5, 0, 0, 5], 2);
        var identity = View([1, 0, 0, 1], 2);
        Fails(GaussianConditioningStatus.InvalidCovariance, Linear([1, 2], bad, identity, [0, 0], good, [0, 1]));
        Fails(GaussianConditioningStatus.InvalidCovariance, Linear([1, 2], good, identity, [0, 0], bad, [0, 1]));
        Fails(GaussianConditioningStatus.InvalidCovariance, Linear([1], View([3]), View([1]), [0], View([-1]), [0]));
        Fails(GaussianConditioningStatus.InvalidCovariance, Joint([1], View([0]), View([double.Epsilon]), [0], View([1]), [0]));
        Fails(GaussianConditioningStatus.InvalidCovariance,
            Linear([0, 0], View([0, 1e-40, 1e-40, 1], 2), View([1, 0]), [0], View([1]), [3]));
    }

    [Fact]
    public void AnExactLinearDependenceIsSingularEvenAfterScaling()
    {
        // The third measurement is the exact sum of the first two. Scaling its variance of 2 introduces sqrt(2).
        var prior = View([1, 0, 0, 1], 2);
        var design = View([1, 0, 0, 1, 1, 1], 3);
        var noise = View(new double[9], 3);
        Fails(GaussianConditioningStatus.SingularInnovation, Linear([0, 0], prior, design, [0, 0, 0], noise, [1, 2, 3]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APositivePivotCanRoundToZeroAfterDiagonalScaling(bool reverse)
    {
        // det(S) = 2⁻⁵², but sqrt(1 + 2⁻⁵²) rounds to one in binary64.
        var innovation = reverse ? View([Math.BitIncrement(1), 1, 1, 1], 2) : View([1, 1, 1, Math.BitIncrement(1)], 2);
        Fails(GaussianConditioningStatus.LossOfPrecision, Joint([0], View([1]), View([0, 0]), [0, 0], innovation, [0, 0]));
        Fails(GaussianConditioningStatus.LossOfPrecision, JointCovariance(View([1]), View([0, 0]), innovation));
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
            Fails(GaussianConditioningStatus.SingularInnovation, Joint([0], prior, independent, [0, 0], exact, [0, 0]));
            var close = scale * (1 - Math.ScaleB(1, -48));
            var unresolved = View([scale * scale, close, close, 1], 2);
            Fails(GaussianConditioningStatus.LossOfPrecision, Joint([0], prior, independent, [0, 0], unresolved, [0, 0]));
            var lower = scale * (1 - Math.ScaleB(1, -40));
            var usable = View([scale * scale, lower, lower, 1], 2);
            var result = Joint([0], prior, independent, [0, 0], usable, [0, 0]);
            Assert.Equal(GaussianConditioningStatus.Success, result.Status);
            Assert.Equal(1, result.Covariance[0, 0]);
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
                Assert.Equal(GaussianConditioningStatus.Success, result.Status);
                Assert.Equal(correlation, result.Covariance[0, 1]);
            }
            else
            {
                Fails(GaussianConditioningStatus.InvalidCovariance, result);
            }
        }
    }

    [Fact]
    public void RescalingTheObservationChangesOnlyTheDensityUnitsAndResidual()
    {
        foreach (var scale in new[] { Math.ScaleB(1, -400), Math.ScaleB(1, 400) })
        {
            var result = Linear([1], View([4]), View([scale]), [scale], View([scale * scale]), [7 * scale]);
            Assert.Equal(GaussianConditioningStatus.Success, result.Status);
            Assert.Equal(5 * scale, result.Residual[0]);
            Assert.Equal(5, result.Mean[0], 1e-12);
            Assert.Equal(0.8, result.Covariance[0, 0], 1e-12);
            Assert.Equal(-4.223657489421723 - Math.Log(scale), result.LogDensity, 1e-12);
        }
    }

    private static void Rejects(string parameter, string message, Action condition)
    {
        var error = Assert.Throws<NumericsArgumentException>(condition);
        Assert.Equal(parameter, error.ParamName);
        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInputWithTheWrongShapeIsRejectedByName()
    {
        double[] one = [1];
        double[] pair = [1, 0, 0, 1];
        const string Square = "Expected a nonempty square matrix.";
        const string Rank = "Expected a rank-two tensor.";
        const string Length = "The vector needs an entry for each row of the covariance that goes with it.";
        const string Design = "The design needs a row for each observed entry";
        const string Cross = "The cross-covariance needs a row for each entry of the vector";
        Rejects("covariance", Rank, () => Linear([0], default, View(one), [0], View(one), [1]));
        Rejects("covariance", Square, () => Linear([0], View([1, 1]), View(one), [0], View(one), [1]));
        Rejects("covariance", Square, () => Linear([], new(one, [0, 0]), View(one), [0], View(one), [1]));
        Rejects("errorCovariance", Square, () => Linear([0], View(one), new(one, [0, 1]), [], new(one, [0, 0]), []));
        Rejects("errorCovariance", Square, () => LinearCovariance(View(one), View(one), View([1, 1], 2)));
        Rejects("design", Rank, () => Linear([0], View(one), new(one, [1]), [0], View(one), [1]));
        // The transpose of a valid design.
        Rejects("design", Design, () => Linear([0, 0], View(pair, 2), View([1, 0], 2), [0], View(one), [1]));
        Rejects("design", Design, () => LinearCovariance(View(pair, 2), View([1, 0], 2), View(one)));
        Rejects("mean", Length, () => Linear([0], View(pair, 2), View([1, 0]), [0], View(one), [1]));
        Rejects("offset", Length, () => Linear([0], View(one), View(one), [], View(one), [1]));
        Rejects("observation", Length, () => Linear([0], View(one), View(one), [0], View(one), [1, 2]));

        Rejects("covariance", Square, () => Joint([0], View([1, 1]), View(one), [0], View(one), [1]));
        Rejects("observationCovariance", Square, () => JointCovariance(View(one), View(one), View([1, 1])));
        Rejects("crossCovariance", Rank, () => Joint([0], View(one), new(one, [1]), [0], View(one), [1]));
        Rejects("crossCovariance", Cross, () => Joint([0], View(one), View([0, 0], 2), [0, 0], View(pair, 2), [1, 2]));
        Rejects("crossCovariance", Cross, () => JointCovariance(View(one), View([0, 0], 2), View(pair, 2)));
        Rejects("mean", Length, () => Joint([0, 0], View(one), View(one), [0], View(one), [1]));
        Rejects("observationMean", Length, () => Joint([0], View(one), View(one), [0, 0], View(one), [1]));
        Rejects("observation", Length, () => Joint([0], View(one), View(one), [0], View(one), []));
    }

    [Fact]
    public void AMatrixTooLargeToCopyIsRejectedBeforeAnyEntryIsRead()
    {
        // These views repeat one NaN, so they need no storage. 40,000² entries fit in an array, and 80,000² do not.
        double[] missing = [double.NaN];
        const string TooLarge = "The matrix has too many entries.";
        const int Order = 40_000;
        Rejects("covariance", TooLarge, () => LinearCovariance(new(missing, [2 * Order, 2 * Order], [0, 0]),
            new(missing, [1, 2 * Order], [0, 0]), View(missing)));
        Rejects("observationCovariance", TooLarge, () => JointCovariance(new(missing, [Order, Order], [0, 0]),
            new(missing, [Order, Order], [0, 0]), new(missing, [Order, Order], [0, 0])));
    }

    [Fact]
    public void BothTrianglesOfACovarianceMustAgreeExactly()
    {
        const string Symmetric = "The matrix must be symmetric.";
        double[] one = [1];
        double[] pair = [1, 0, 0, 1];
        foreach (var asymmetric in new double[][] { [1, double.Epsilon, 0, 1], [1, 0, double.Epsilon, 1] })
        {
            Rejects("covariance", Symmetric, () => Linear([0, 1], View(asymmetric, 2), View([0, 0]), [0], View(one), [0]));
            Rejects("covariance", Symmetric, () => Joint([0, 1], View(asymmetric, 2), View([0, 0], 2), [0], View(one), [0]));
            Rejects("errorCovariance", Symmetric, () => LinearCovariance(View(one), View([1, 1], 2), View(asymmetric, 2)));
            Rejects("observationCovariance", Symmetric, () => JointCovariance(View(one), View([0, 0]), View(asymmetric, 2)));
        }

        // The design and the cross-covariance are not symmetric, even when they are square.
        Assert.True(LinearCovariance(View(pair, 2), View([1, 2, 0, 1], 2), View(pair, 2)).Succeeded);
        Assert.True(JointCovariance(View(pair, 2), View([0, 0.5, 0, 0], 2), View(pair, 2)).Succeeded);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void EveryInputMustBeFinite(double value)
    {
        double[] one = [1];
        double[] bad = [value];
        const string Finite = "All entries must be finite.";
        Rejects("mean", Finite, () => Linear(bad, View(one), View(one), [0], View(one), [1]));
        Rejects("covariance", Finite, () => Linear([0], View(bad), View(one), [0], View(one), [1]));
        Rejects("design", Finite, () => Linear([0], View(one), View(bad), [0], View(one), [1]));
        Rejects("offset", Finite, () => Linear([0], View(one), View(one), bad, View(one), [1]));
        Rejects("errorCovariance", Finite, () => Linear([0], View(one), View(one), [0], View(bad), [1]));
        Rejects("observation", Finite, () => Linear([0], View(one), View(one), [0], View(one), bad));
        Rejects("mean", Finite, () => Joint(bad, View(one), View(one), [0], View(one), [1]));
        Rejects("covariance", Finite, () => Joint([0], View(bad), View(one), [0], View(one), [1]));
        Rejects("crossCovariance", Finite, () => Joint([0], View(one), View(bad), [0], View(one), [1]));
        Rejects("observationMean", Finite, () => Joint([0], View(one), View(one), bad, View(one), [1]));
        Rejects("observationCovariance", Finite, () => Joint([0], View(one), View(one), [0], View(bad), [1]));
        Rejects("observation", Finite, () => Joint([0], View(one), View(one), [0], View(one), bad));
        Rejects("covariance", Finite, () => LinearCovariance(View(bad), View(one), View(one)));
        Rejects("crossCovariance", Finite, () => JointCovariance(View(one), View(bad), View(one)));
    }

    [Fact]
    public void EachFailureSaysWhyThereIsNoResult()
    {
        static string Message(GaussianCovarianceResult result) =>
            Assert.Throws<InvalidOperationException>(() => result.Covariance[0, 0]).Message;

        Assert.Contains("No random vector can have", Message(LinearCovariance(View([-1]), View([1]), View([1]))),
            StringComparison.Ordinal);
        Assert.Contains("certain before it was seen", Message(LinearCovariance(View([0]), View([1]), View([0]))),
            StringComparison.Ordinal);
        Assert.Contains("Double precision", Message(LinearCovariance(View([double.MaxValue]), View([1]),
            View([double.MaxValue]))), StringComparison.Ordinal);
    }

    [Fact]
    public void NumericalOverflowNeverPublishesAPartialUpdate()
    {
        var unit = View([1]);
        var huge = View([double.MaxValue]);
        Fails(GaussianConditioningStatus.LossOfPrecision, Linear([0], huge, unit, [0], huge, [0]));
        Fails(GaussianConditioningStatus.LossOfPrecision, Linear([0], unit, unit, [0], unit, [double.MaxValue]));
        Fails(GaussianConditioningStatus.LossOfPrecision, Joint([0], unit, unit, [-double.MaxValue], unit, [double.MaxValue]));
        Fails(GaussianConditioningStatus.LossOfPrecision, LinearCovariance(huge, unit, huge));
    }

    [Fact]
    public void AResultKeepsItsValuesWhenTheInputsChange()
    {
        double[] mean = [1];
        double[] covariance = [4];
        double[] relation = [1];
        double[] location = [2];
        double[] error = [1];
        double[] observation = [8];
        double[][] inputs = [mean, covariance, relation, location, error, observation];
        var linear = Linear(mean, View(covariance), View(relation), location, View(error), observation);
        var joint = Joint(mean, View(covariance), View(relation), location, View(error), observation);
        var linearOnly = LinearCovariance(View(covariance), View(relation), View(error));
        var jointOnly = JointCovariance(View(covariance), View(relation), View(error));
        Fails(GaussianConditioningStatus.InvalidCovariance, Joint(mean, View(covariance), View([3]), location, View(error), observation));
        Assert.Equal(new double[] { 1, 4, 1, 2, 1, 8 }, inputs.Select(input => input[0]));

        foreach (var input in inputs)
        {
            input[0] = double.NaN;
        }

        // Linear: v = 8 − 1 − 2 = 5 and S = 5. Joint: v = 8 − 2 = 6 and S = 1.
        Assert.Equal<double>([5], linear.Residual);
        Assert.Equal<double>([5], linear.Mean);
        Assert.Equal(0.8, linear.Covariance[0, 0], 1e-12);
        Assert.Equal(-4.223657489421723, linear.LogDensity, 1e-12);
        Assert.Equal<double>([6], joint.Residual);
        Assert.Equal<double>([7], joint.Mean);
        Assert.Equal(3, joint.Covariance[0, 0]);
        Assert.Equal(-0.5 * (Math.Log(2 * Math.PI) + 36), joint.LogDensity, 1e-12);
        Assert.Equal(0.8, linearOnly.Covariance[0, 0], 1e-12);
        Assert.Equal(3, jointOnly.Covariance[0, 0]);
    }

    [Fact]
    public void NoiseSmallerThanOneUlpStillBreaksAnExactDependence()
    {
        // det(S) = 2⁻⁵⁴ even though 1 + 2⁻⁵⁴ rounds to one.
        var prior = View([1]);
        var design = View([1, 1], 2);
        var noise = View([0, 0, 0, Math.ScaleB(1, -54)], 2);
        Fails(GaussianConditioningStatus.LossOfPrecision, Linear([0], prior, design, [0, 0], noise, [0, 0]));
        Fails(GaussianConditioningStatus.LossOfPrecision, LinearCovariance(prior, design, noise));
        Fails(GaussianConditioningStatus.SingularInnovation, Linear([0], prior, design, [0, 0], View(new double[4], 2), [0, 0]));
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
        var expected = singular ? GaussianConditioningStatus.SingularInnovation : GaussianConditioningStatus.LossOfPrecision;
        var prior = View([1]);
        var design = View([0, 0, 0], 3);
        var cross = View([0, 0, 0]);
        Fails(expected, Linear([0], prior, design, [0, 0, 0], covariance, [0, 0, 0]));
        Fails(expected, Joint([0], prior, cross, [0, 0, 0], covariance, [0, 0, 0]));
        Fails(expected, LinearCovariance(prior, design, covariance));
        Fails(expected, JointCovariance(prior, cross, covariance));
    }
}
