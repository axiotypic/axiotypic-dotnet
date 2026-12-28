// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

/// <summary>
/// Tests the estimated reciprocal condition numbers of <see cref="LuFactorization"/> and
/// <see cref="CholeskyFactorization"/> against exact values and LAPACK.
/// </summary>
public sealed class ReciprocalConditionTests
{
    private const double Epsilon = 2.220446049250313e-16;

    private static readonly JsonElement s_reference = ReferenceFile.Load("reciprocal_condition.json");

    public static TheoryData<string> General => ReferenceFile.Names(s_reference.GetProperty("general"));
    public static TheoryData<string> PositiveDefinite =>
        ReferenceFile.Names(s_reference.GetProperty("positive_definite"));

    private static ReadOnlyTensorSpan<double> View(double[] matrix)
    {
        var order = (int)Math.Sqrt(matrix.Length);
        return new ReadOnlyTensorSpan<double>(matrix, [order, order]);
    }

    private static double EstimateLu(double[] matrix) =>
        LuFactorization.Create(View(matrix)).EstimateReciprocalConditionNumber();

    private static double EstimateCholesky(double[] matrix) =>
        CholeskyFactorization.Create(View(matrix)).EstimateReciprocalConditionNumber();

    private static double EstimatePivoted(double[] matrix) =>
        CholeskyFactorization.CreatePivoted(View(matrix), 0).Factor.EstimateReciprocalConditionNumber();

    private static void Check(JsonElement test, string method, double actual)
    {
        // The computed factors are exact for a matrix that differs from the original by about n rounding errors. The
        // reciprocal condition number is the relative distance to the nearest singular matrix, so it changes by about
        // the same amount. Allow ten times as much.
        var tolerance = 10 * test.GetProperty("n").GetInt32() * Epsilon;
        Assert.InRange(actual, Math.Max(0, test.GetProperty("exact").GetDouble() - tolerance), 1);
        Assert.Equal(test.GetProperty(method).GetDouble(), actual, tolerance);
    }

    [Theory]
    [MemberData(nameof(General))]
    public void LuEstimatesAgreeWithExactValuesAndLapack(string name)
    {
        var test = ReferenceFile.Find(s_reference.GetProperty("general"), name);
        Check(test, "lu", EstimateLu(ReferenceFile.Doubles(test.GetProperty("a"))));
    }

    [Theory]
    [MemberData(nameof(PositiveDefinite))]
    public void PositiveDefiniteEstimatesAgreeWithExactValuesAndLapack(string name)
    {
        var test = ReferenceFile.Find(s_reference.GetProperty("positive_definite"), name);
        var matrix = ReferenceFile.Doubles(test.GetProperty("a"));
        Check(test, "lu", EstimateLu(matrix));
        Check(test, "cholesky", EstimateCholesky(matrix));
        Check(test, "cholesky", EstimatePivoted(matrix));
    }

    [Fact]
    public void TheEstimateCanMissANearlySingularMatrixAsLapackDoes()
    {
        var test = ReferenceFile.Find(s_reference.GetProperty("missed"), "missed");
        var matrix = ReferenceFile.Doubles(test.GetProperty("a"));
        Assert.InRange(test.GetProperty("exact").GetDouble(), 0, 3e-13);
        Check(test, "cholesky", EstimateCholesky(matrix));

        // The factors of the other methods lead to other steps, which show the problem.
        Check(test, "lu", EstimateLu(matrix));
        Assert.InRange(EstimatePivoted(matrix), test.GetProperty("exact").GetDouble(), 1e-12);
    }

    [Theory]
    [InlineData(128)]
    [InlineData(200)]
    public void LargeEntriesInTheFactorsDoNotChangeTheEstimate(int order)
    {
        // The last column of U holds 1, 2, 4 and so on, up to 2^(order - 1). The factors are exact. Each column of the
        // inverse has a sum of 1, so the exact result is 1 / order.
        var matrix = new double[order * order];
        for (var i = 0; i < order; i++)
        {
            matrix.AsSpan(i * order, i).Fill(-1);
            matrix[i * order + i] = 1;
            matrix[i * order + order - 1] = 1;
        }

        Assert.Equal(1.0 / order, EstimateLu(matrix), 1e-15);
    }

    [Theory]
    [InlineData(-1000)]
    [InlineData(-530)]
    [InlineData(-37)]
    [InlineData(400)]
    [InlineData(1000)]
    [InlineData(1019)]
    public void TheEstimateDoesNotDependOnTheScaleOfTheMatrix(int exponent)
    {
        // At the largest scale the largest column has a sum above the range of double precision.
        double[] matrix = [16, 1, 12, 1, 9, 12, 12, 12, 30];
        var scaled = Array.ConvertAll(matrix, value => Math.ScaleB(value, exponent));
        Assert.Equal(exponent == 1019, double.IsInfinity(scaled[2] + scaled[5] + scaled[8]));
        Assert.Equal(EstimateLu(matrix), EstimateLu(scaled), 1e-14);
        Assert.Equal(EstimateCholesky(matrix), EstimateCholesky(scaled), 1e-14);
        Assert.Equal(EstimatePivoted(matrix), EstimatePivoted(scaled), 1e-14);
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e-300)]
    public void AWideRangeOfUnitsGivesASmallEstimate(double unit)
    {
        // For a diagonal matrix the result is the smallest entry over the largest.
        double[] matrix = [1, 0, 0, unit];
        Assert.Equal(1, EstimateLu(matrix) / unit, 1e-14);
        Assert.Equal(1, EstimateCholesky(matrix) / unit, 1e-14);
    }

    [Theory]
    [InlineData(1, 5e-308, 5e-308)]
    [InlineData(2, 1e-307, 5e-308)]
    [InlineData(1e300, 1e-8, 1e-308)] // The result is subnormal, but the condition number is within the range.
    public void AConditionNumberNearTheEndOfTheRangeIsNotZero(double first, double others, double expected)
    {
        const int Order = 8;
        var matrix = new double[Order * Order];
        for (var i = 0; i < Order; i++)
        {
            matrix[i * Order + i] = i == 0 ? first : others;
        }

        Assert.Equal(1, EstimateLu(matrix) / expected, 1e-12);
        Assert.Equal(1, EstimateCholesky(matrix) / expected, 1e-12);
        Assert.Equal(1, EstimatePivoted(matrix) / expected, 1e-12);
    }

    [Fact]
    public void AMultipleOfTheIdentityGivesOneAtTheEndsOfTheRange()
    {
        // At the smallest number, a vector of the same size as the matrix has no room for fractions.
        foreach (var scale in new[] { double.Epsilon, 1, double.MaxValue })
        {
            double[] matrix = [scale, 0, 0, 0, scale, 0, 0, 0, scale];
            Assert.Equal(1, EstimateLu(matrix), 1e-14);
            Assert.Equal(1, EstimateCholesky(matrix), 1e-14);
            Assert.Equal(1, EstimatePivoted(matrix), 1e-14);
        }
    }

    [Theory]
    [InlineData(1e200, 1e-200)] // The norms are finite, but their product is not.
    [InlineData(1, double.Epsilon)] // The inverse has an infinite entry.
    [InlineData(1e300, 1e-10)] // The reciprocal is a subnormal number.
    public void AConditionNumberOutsideTheRangeGivesZero(double first, double second)
    {
        double[] matrix = [first, 0, 0, second];
        Assert.Equal(0, EstimateLu(matrix));
        Assert.Equal(0, EstimateCholesky(matrix));
        Assert.Equal(0, EstimatePivoted(matrix));
    }

    [Fact]
    public void AZeroPivotGivesZeroAndARectangularMatrixIsRejected()
    {
        Assert.Equal(0, EstimateLu([1, 2, 2, 4]));
        Assert.Equal(0, EstimateLu([0]));
        var lu = LuFactorization.Create(new ReadOnlyTensorSpan<double>([1, 2, 3, 4, 5, 6], [2, 3]));
        Assert.Throws<InvalidOperationException>(() => lu.EstimateReciprocalConditionNumber());
    }

    [Fact]
    public void ARoundedSingularMatrixHasNoZeroPivotButASmallEstimate()
    {
        // SciPy's solve rejects or warns about both. Neither has an exact zero pivot here.
        double[] matrix = [1, 2, 3, 4, 5, 6, 7, 8, 9];
        foreach (var singular in new[] { matrix, Array.ConvertAll(matrix, value => value / 10) })
        {
            var lu = LuFactorization.Create(View(singular));
            Assert.False(lu.HasZeroPivot);
            Assert.InRange(lu.EstimateReciprocalConditionNumber(), 0, Epsilon);
        }
    }

    [Fact]
    public void TheEstimateLeavesTheFactorsUnchanged()
    {
        double[] matrix = [4, 2, -2, 2, 10, 5, -2, 5, 14];
        var lu = LuFactorization.Create(View(matrix));
        var cholesky = CholeskyFactorization.Create(View(matrix));
        double[] rightHandSide = [2, 37, 50];
        var (fromLu, fromCholesky) = (lu.Solve(rightHandSide), cholesky.Solve(rightHandSide));
        Assert.Equal(lu.EstimateReciprocalConditionNumber(), lu.EstimateReciprocalConditionNumber());
        Assert.Equal(cholesky.EstimateReciprocalConditionNumber(), cholesky.EstimateReciprocalConditionNumber());
        Assert.Equal(fromLu, lu.Solve(rightHandSide));
        Assert.Equal(fromCholesky, cholesky.Solve(rightHandSide));
    }
}
