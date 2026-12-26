// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public sealed class ExactProductSumTests
{
    [Fact]
    public void IntegerQuotientsRoundOnceEvenJustPastAHalfwayPoint()
    {
        // Halfway between 1 and its successor. One more unit in the numerator must change the result.
        var divisor = BigInteger.One << 140;
        var halfway = divisor + (divisor >> 53);
        Assert.Equal(1, ExactUnits.Divide(halfway, divisor));
        Assert.Equal(Math.BitIncrement(1), ExactUnits.Divide(halfway + 1, divisor));
        Assert.Equal(-Math.BitIncrement(1), ExactUnits.Divide(-halfway - 1, divisor));

        // The smallest normal has the same spacing as the subnormals below it.
        var normal = Math.ScaleB(1, -1022);
        Assert.Equal(normal, ExactUnits.Divide(halfway, divisor << 1022));
        Assert.Equal(Math.BitIncrement(normal), ExactUnits.Divide(halfway + 1, divisor << 1022));
        Assert.Equal(double.Epsilon, ExactUnits.Divide(divisor + 1, divisor << 1075));
        Assert.Equal(0, ExactUnits.Divide(divisor, divisor << 1075));
    }

    [Fact]
    public void CombiningAccumulatorsPreservesRemaindersAcrossDifferentBinaryScales()
    {
        var positive = new ExactProductSum();
        positive.AddProduct(double.MaxValue, 2);
        var negative = new ExactProductSum();
        negative.AddProduct(-double.MaxValue, 2);
        negative.AddProduct(double.Epsilon, 1);
        var reversed = negative;
        reversed.Add(positive);
        positive.Add(negative);
        Assert.Equal(double.Epsilon, positive.GetSum());
        Assert.Equal(positive.GetSum(), reversed.GetSum());
    }

    [Fact]
    public void AddingQuotientsReusesCommonFactorsAcrossDifferentBinaryScales()
    {
        var sum = new ExactProductSum();
        var divisor = BigInteger.One;
        var numerator = new ExactProductSum();
        numerator.AddProduct(1, 1, 2048);
        var denominator = new ExactProductSum();
        denominator.AddProduct(6, 1, 2048);
        sum.AddQuotient(numerator, denominator, ref divisor);
        Assert.Equal(new BigInteger(3), divisor);

        // 1/6 + 1/12 − 1/9 − 1/15 = 13/180. Store only the odd part of 180.
        var one = ExactProductSum.FromFixedPoint(1, 0);
        var negative = ExactProductSum.FromFixedPoint(-1, 0);
        sum.AddQuotient(one, ExactProductSum.FromFixedPoint(12, 0), ref divisor);
        sum.AddQuotient(negative, ExactProductSum.FromFixedPoint(9, 0), ref divisor);
        sum.AddQuotient(negative, ExactProductSum.FromFixedPoint(15, 0), ref divisor);
        Assert.Equal(new BigInteger(45), divisor);
        Assert.Equal(13.0 / 180, sum.GetSum(ExactProductSum.FromFixedPoint(divisor, 0)));
    }

    [Fact]
    public void AddingQuotientsCancelsEffectsOutsideTheDoubleRangeBeforeRounding()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(double.Epsilon, 1);
        var divisor = BigInteger.One;
        var numerator = new ExactProductSum();
        numerator.AddProduct(double.MaxValue, 1);
        var denominator = new ExactProductSum();
        denominator.AddProduct(double.Epsilon, 3);
        sum.AddQuotient(numerator, denominator, ref divisor);
        numerator.Multiply(-5);
        denominator.Multiply(5);
        sum.AddQuotient(numerator, denominator, ref divisor);
        Assert.Equal(double.Epsilon, sum.GetSum(ExactProductSum.FromFixedPoint(divisor, 0)));
    }

    [Fact]
    public void MultiplyingAccumulatorsPreservesBothRemaindersBeforeSubtraction()
    {
        var left = new ExactProductSum();
        left.AddProduct(1, 1, 1024);
        left.AddProduct(1, 1);
        var right = new ExactProductSum();
        right.AddProduct(1, 1, 1024);
        right.AddProduct(-1, 1);
        left.Multiply(right);
        left.AddProduct(-1, 1, 2048);
        Assert.Equal(-1, left.GetSum());
    }

    [Fact]
    public void ExactDivisionRetainsRemaindersOutsideTheDoubleRange()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(-3, 1, 2048);
        sum.AddProduct(-3, 1, -2048);
        var divisor = new ExactProductSum();
        divisor.AddProduct(12, 1, -1500);
        sum.DivideExact(divisor);

        // Cancel the leading term of −(2^3546 + 2^−550) before rounding.
        sum.AddProduct(1, 1, 3546);
        Assert.Equal(-Math.ScaleB(1, -550), sum.GetSum());
        sum.DivideExact(ExactProductSum.FromFixedPoint(-2, 0));
        Assert.Equal(Math.ScaleB(1, -551), sum.GetSum());
        sum.AddProduct(-1, 1, -551);
        sum.DivideExact(divisor);
        Assert.Equal(0, sum.GetSum());
    }

    [Fact]
    public void ExactDivisionRejectsInvalidDivisorsWithoutRoundingTheDividend()
    {
        var sum = ExactProductSum.FromFixedPoint(1, 0);
        Assert.Throws<InvalidOperationException>(() => sum.DivideExact(ExactProductSum.FromFixedPoint(3, 0)));
        Assert.Throws<ArgumentOutOfRangeException>("divisor", () => sum.DivideExact(default));
        Assert.Equal(1, sum.GetSum());
    }

    [Fact]
    public void FixedPointDivisionRetainsRemaindersBelowDoublePrecision()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(3, 1, 2048);
        sum.AddProduct(1, 1, 1900);
        var divisor = new ExactProductSum();
        divisor.AddProduct(3, 1, 2048);
        var quotient = sum.DivideToFixedPoint(divisor, 150);
        Assert.Equal((BigInteger.One << 150) + 1, quotient);
        var residual = ExactProductSum.FromFixedPoint(quotient, 150);
        residual.AddProduct(-1, 1);
        Assert.Equal(Math.ScaleB(1, -150), residual.GetSum());

        var negative = ExactProductSum.FromFixedPoint(-7, 3);
        var one = ExactProductSum.FromFixedPoint(1, 0);
        Assert.Equal(new BigInteger(-3), negative.DivideToFixedPoint(one, 2));
    }

    [Fact]
    public void AccumulatorDivisionKeepsTheDenominatorUntilTheFinalRounding()
    {
        var numerator = new ExactProductSum();
        numerator.AddProduct(1, 1, 2048);
        numerator.AddProduct(1, 1, 2048 - 53);
        var denominator = new ExactProductSum();
        denominator.AddProduct(1, 1, 2048);
        // The exact quotient is halfway between 1 and its successor.
        // Even a change below the precision of the divisor breaks the tie.
        Assert.Equal(1, numerator.GetSum(denominator));
        denominator.AddProduct(-1, 1, 2048 - 100);
        Assert.Equal(Math.BitIncrement(1), numerator.GetSum(denominator));
        denominator.Multiply(-1);
        Assert.Equal(-Math.BitIncrement(1), numerator.GetSum(denominator));
    }

    [Fact]
    public void AccumulatorDivisionRoundsSubnormalQuotientsWithoutDoubleRounding()
    {
        var numerator = new ExactProductSum();
        numerator.AddProduct(1, 1, -2149);
        var denominator = new ExactProductSum();
        denominator.AddProduct(1, 1, -1074);
        Assert.Equal(0, numerator.GetSum(denominator));
        denominator.AddProduct(-1, 1, -1200);
        Assert.Equal(double.Epsilon, numerator.GetSum(denominator));
    }

    [Fact]
    public void NormalizedDivisionPreservesExponentsBeyondTheDoubleRange()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(double.Epsilon, double.Epsilon);
        Assert.Equal((-4.0 / 3, -2150), sum.GetNormalizedSum(-3));
        Assert.Equal((1.0, -1074), sum.GetNormalizedSum(double.Epsilon));
        Assert.Equal(double.Epsilon, sum.GetSum(double.Epsilon));

        sum.AddProduct(1, 1, 2048);
        Assert.Equal((4.0 / 3, 2046), sum.GetNormalizedSum(3));
        Assert.Equal(double.PositiveInfinity, sum.GetSum());
        sum.AddProduct(1, -1, 2048);
        Assert.Equal((1.0, -2148), sum.GetNormalizedSum());
        sum.AddProduct(-double.Epsilon, double.Epsilon);
        Assert.Equal((0.0, 0), sum.GetNormalizedSum());
    }

    [Fact]
    public void NormalizationAccountsForRoundingIntoTheNextPowerOfTwo()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(2, 1);
        sum.AddProduct(-1, 1, -53);
        Assert.Equal((1.0, 1), sum.GetNormalizedSum());

        sum.AddProduct(-double.Epsilon, 1);
        Assert.Equal((Math.BitDecrement(2), 0), sum.GetNormalizedSum());
    }

    [Fact]
    public void SubnormalResultsAreRoundedDirectlyToTheirFinalSpacing()
    {
        var sum = new ExactProductSum();
        sum.AddProduct(double.Epsilon, 0.5);
        Assert.Equal(0, sum.GetSum());
        sum.AddProduct(double.Epsilon, double.Epsilon);
        Assert.Equal((1.0, -1075), sum.GetNormalizedSum());
        Assert.Equal(double.Epsilon, sum.GetSum());
    }
}
