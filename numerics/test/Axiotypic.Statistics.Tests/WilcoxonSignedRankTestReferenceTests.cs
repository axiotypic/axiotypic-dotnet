// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares <see cref="WilcoxonSignedRankTest"/> with <c>signed_ranks.py</c>, which counts sign assignments in whole
/// numbers and calculates the normal approximations with 50 digits.
/// </summary>
public sealed class WilcoxonSignedRankTestReferenceTests
{
    // Half the distance from one to the next double, which is the largest relative error of one rounding.
    private const double Rounding = 1.0 / (1L << 53);

    // The normal quantile is a square root of a ratio that rounds a few times. A relative error e in it changes a tail
    // by about e times its square, which is at most about 1000 in every case.
    private const double NormalTolerance = 1e-12;

    private static readonly JsonElement s_reference = ReferenceFile.Load("signed_ranks.json");

    public static TheoryData<string> ExactNames => ReferenceFile.Names(s_reference.GetProperty("exact"));

    public static TheoryData<string> LargeNames => ReferenceFile.Names(s_reference.GetProperty("large"));

    [Fact]
    public void TheReferences_CoverBothSidesOfTheLimit()
    {
        Assert.Equal(20, ExactNames.Count);
        Assert.Equal(4, LargeNames.Count);
    }

    [Theory]
    [MemberData(nameof(ExactNames))]
    public void ExactPValues_CountTheSignAssignments(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("exact"), name);
        var (x, y) = Pairs(reference);
        var count = x.Zip(y).Count(pair => pair.First != pair.Second);

        // With up to 53 differences, every count fits in a double and nothing rounds. Otherwise each difference rounds
        // each count at most once. The compensated sum, the subtraction from one and the reference add less than five.
        var tolerance = count <= 53 ? 0.0 : (count + 5.0) * Rounding;
        Check(reference, "exact", x, y, RankTestMethod.Automatic, RankTestMethod.Exact, tolerance);
        CheckApproximations(reference, x, y);
    }

    [Theory]
    [MemberData(nameof(LargeNames))]
    public void LargeSamples_MatchTheNormalApproximations(string name)
    {
        var reference = ReferenceFile.Find(s_reference.GetProperty("large"), name);
        var (x, y) = Pairs(reference);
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
        var positive = reference.GetProperty("positive").GetDouble();
        var negative = reference.GetProperty("negative").GetDouble();
        var differences = x.Zip(y, (a, b) => a - b).ToArray();
        var expected = reference.GetProperty(property);
        CheckOne("twoSided", AlternativeHypothesis.TwoSided, AlternativeHypothesis.TwoSided);
        CheckOne("greater", AlternativeHypothesis.Greater, AlternativeHypothesis.Less);
        CheckOne("less", AlternativeHypothesis.Less, AlternativeHypothesis.Greater);

        void CheckOne(string tail, AlternativeHypothesis alternative, AlternativeHypothesis opposite)
        {
            var pValue = expected.GetProperty(tail).GetDouble();
            var test = WilcoxonSignedRankTest.Paired<double>(x, y, alternative, method);
            var swapped = WilcoxonSignedRankTest.Paired<double>(y, x, opposite, method);
            Assert.Equal((positive, negative, used), (test.PositiveRankSum, test.NegativeRankSum, test.Method));
            Assert.Equal(pValue, test.PValue, tolerance * pValue);
            Assert.Equal(test, WilcoxonSignedRankTest.OneSample<double>(differences, alternative, method));
            Assert.Equal((negative, positive), (swapped.PositiveRankSum, swapped.NegativeRankSum));
            Assert.Equal(test.PValue, swapped.PValue);
        }
    }

    /// <summary>Gets the two samples. If the file gives only differences, the second sample is all zeros.</summary>
    private static (double[] First, double[] Second) Pairs(JsonElement reference)
    {
        if (reference.TryGetProperty("differences", out var differences))
        {
            var values = Values(differences);
            return (values, new double[values.Length]);
        }

        return (Values(reference.GetProperty("x")), Values(reference.GetProperty("y")));
    }

    private static double[] Values(JsonElement sample)
    {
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
