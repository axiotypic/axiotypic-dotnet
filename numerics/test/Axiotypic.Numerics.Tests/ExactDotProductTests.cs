// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed class ExactDotProductTests
{
    [Fact]
    public void CancelingMaximaLeaveTheSmallestPossibleProduct()
    {
        var m = double.MaxValue;
        var u = double.Epsilon;
        var actual = Dot([m, u, -m], [m, -u, m]);
        Assert.Equal((-1.0, -2148), actual.GetNormalizedSum());
    }

    [Fact]
    public void AllBinaryExponentsMatchIndividualExactProducts()
    {
        var left = new double[4096];
        var right = new double[4096];
        var products = new ExactProductSum();
        var sum = new ExactProductSum();
        for (var i = 0; i < left.Length; i++)
        {
            // Vary both signs, the alignment within a bin and the low bits.
            var e = i % 2047;
            left[i] = Math.ScaleB((i & 1) == 0 ? 1.3 : -1.7, e - 1023);
            right[i] = Math.ScaleB((i & 2) == 0 ? -1.1 : 1.9, (i * 31 % 2047) - 1023);
            products.AddProduct(-left[i], right[i]);
            sum.AddProduct(-left[i], 1);
        }

        var token = TestContext.Current.CancellationToken;
        products.Add(Dot(left, right));
        sum.Add(ExactDotProduct.Sum(left, token));
        Assert.Equal(int.MinValue, products.MagnitudeExponent);
        Assert.Equal(int.MinValue, sum.MagnitudeExponent);
    }

    [Fact]
    public void ManyNegativeProductsCanShareTheSameBin()
    {
        var values = new double[65537];
        Array.Fill(values, double.BitDecrement(2));
        var opposite = new double[values.Length];
        Array.Fill(opposite, -double.BitIncrement(1));
        var expected = new ExactProductSum();
        expected.AddProduct(-values[0], opposite[0]);
        expected.Multiply(values.Length);
        expected.Add(Dot(values, opposite));
        Assert.Equal(int.MinValue, expected.MagnitudeExponent);
    }

    private static ExactProductSum Dot(double[] left, double[] right)
    {
        using var columns = new ExactColumns(left.Length, 2);
        columns.Set(0, left);
        columns.Set(1, right);
        var result = columns.Dot(0, 1, TestContext.Current.CancellationToken);
        var difference = ExactDotProduct.Compute(left, right);
        difference.Multiply(-1);
        difference.Add(result);
        Assert.Equal(0, difference.Sign);
        return result;
    }
}
