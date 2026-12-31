// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares <see cref="MannWhitneyTest"/> with <c>rank_tests.py</c>, which counts label assignments in whole numbers and
/// calculates the normal approximations with 50 digits.
/// </summary>
public sealed class MannWhitneyTestReferenceTests
{
    // Half the distance from one to the next double, which is the largest relative error of one rounding.
    private const double Rounding = 1.0 / (1L << 53);

    // The normal quantile is a square root of a ratio that rounds a few times. A relative error e in it changes a tail by
    // about e times its square, which is below 1000 in every case.
    private const double NormalTolerance = 1e-12;

    private static readonly JsonElement s_reference = ReferenceFile.Load("rank_tests.json");

    public static TheoryData<string> ExactNames => ReferenceFile.Names(s_reference.GetProperty("exact"));

    public static TheoryData<string> LargeNames => ReferenceFile.Names(s_reference.GetProperty("large"));

    [Fact]
    public void TheReferences_CoverBothSidesOfTheLimit()
    {
        Assert.Equal(22, ExactNames.Count);
        Assert.Equal(4, LargeNames.Count);
    }

    [Theory]
    [MemberData(nameof(ExactNames))]
    public void ExactPValues_CountTheLabelAssignments(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("exact"), name);
        var (x, y) = (Values(reference, "x"), Values(reference, "y"));
        var tolerance = ExactTolerance(x.Length, y.Length);
        Check(reference, "exact", x, y, RankTestMethod.Automatic, RankTestMethod.Exact, tolerance);
        CheckApproximations(reference, x, y);
    }

    [Theory]
    [MemberData(nameof(LargeNames))]
    public void LargeSamples_MatchTheNormalApproximations(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("large"), name);
        var (x, y) = (Values(reference, "x"), Values(reference, "y"));
        const RankTestMethod WithCorrection = RankTestMethod.NormalWithContinuityCorrection;
        Check(reference, "withCorrection", x, y, RankTestMethod.Automatic, WithCorrection, NormalTolerance);
        CheckApproximations(reference, x, y);
    }

    private static void CheckApproximations(JsonElement reference, double[] x, double[] y)
    {
        foreach (var (method, property) in new[]
        {
            (RankTestMethod.NormalWithContinuityCorrection, "withCorrection"),
            (RankTestMethod.NormalWithoutContinuityCorrection, "withoutCorrection"),
        })
        {
            Check(reference, property, x, y, method, method, NormalTolerance);
        }
    }

    private static void Check(JsonElement reference, string property, double[] x, double[] y,
        RankTestMethod method, RankTestMethod used, double tolerance)
    {
        var u = reference.GetProperty("u").GetDouble();
        var expected = reference.GetProperty(property);
        CheckOne("twoSided", AlternativeHypothesis.TwoSided, AlternativeHypothesis.TwoSided);
        CheckOne("greater", AlternativeHypothesis.Greater, AlternativeHypothesis.Less);
        CheckOne("less", AlternativeHypothesis.Less, AlternativeHypothesis.Greater);

        void CheckOne(string tail, AlternativeHypothesis alternative, AlternativeHypothesis opposite)
        {
            var pValue = expected.GetProperty(tail).GetDouble();
            var test = MannWhitneyTest.TwoSample(x, y, alternative, method);
            var swapped = MannWhitneyTest.TwoSample(y, x, opposite, method);
            Assert.Equal((u, used), (test.Statistic, test.Method));
            Assert.Equal(((double)x.Length * y.Length) - u, swapped.Statistic);
            Assert.Equal(pValue, test.PValue, tolerance * pValue);
            Assert.Equal(pValue, swapped.PValue, tolerance * pValue);
        }
    }

    /// <summary>
    /// Gets zero if every count of assignments fits in a double. Then the p-value is the correct fraction, rounded once.
    /// </summary>
    /// <remarks>
    /// Otherwise each count adds and multiplies positive numbers. For a value with t observations, no term rounds more than
    /// 2t + 1 times, which gives at most three roundings for each of the n observations. The compensated sum of a tail adds
    /// two. Both parts of the fraction have this error, and dividing them rounds once more.
    /// </remarks>
    private static double ExactTolerance(int first, int second)
    {
        var assignments = BigInteger.One;
        for (var i = 1; i <= Math.Min(first, second); i++)
        {
            assignments = assignments * (first + second + 1 - i) / i;
        }

        return assignments <= 1L << 53 ? 0.0 : ((6.0 * (first + second)) + 5.0) * Rounding;
    }

    private static double[] Values(JsonElement reference, string property)
    {
        var sample = reference.GetProperty(property);
        if (sample.ValueKind == JsonValueKind.Array)
        {
            return ReferenceFile.Doubles(sample);
        }

        var multiplier = sample.GetProperty("multiplier").GetInt64();
        var modulus = sample.GetProperty("modulus").GetInt64();
        var offset = sample.GetProperty("offset").GetDouble();
        return [.. Enumerable.Range(0, sample.GetProperty("count").GetInt32()).Select(i => (i * multiplier % modulus) + offset)];
    }
}
