// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Compares the uniformity test with mpmath and with ArviZ. The expected values come from
/// <c>ReferenceValues/uniformity.py</c>.
/// </summary>
public sealed class UniformityReferenceTests
{
    private const double RelativeTolerance = 1e-10;

    // ArviZ subtracts from 1 or 0.5 to find a small probability, which leaves an absolute error near 1e-15. So compare
    // absolute errors with it. A relative comparison would fail for the sample with half the true spread, where the p-value
    // is 1.5e-11.
    private const double ArviZTolerance = 1e-12;

    private static readonly JsonElement s_samples = ReferenceFile.Load("uniformity.json").GetProperty("samples");

    public static TheoryData<string> Samples => ReferenceFile.Names(s_samples);

    [Theory]
    [MemberData(nameof(Samples))]
    public void TheTestMatchesItsDefinition(string name)
    {
        var entry = ReferenceFile.Find(s_samples, name);
        var result = UniformityTest.PitValues(ReferenceFile.Doubles(entry.GetProperty("values")));

        AssertClose(entry.GetProperty("statistic").GetDouble(), result.Statistic);
        AssertClose(entry.GetProperty("pValue").GetDouble(), result.PValue);

        // A contribution is a difference, so its error depends on the largest one.
        var expected = ReferenceFile.Doubles(entry.GetProperty("contributions"));
        var scale = expected.Max(Math.Abs);
        Assert.Equal(expected.Length, result.Contributions.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], result.Contributions[i], RelativeTolerance * scale);
        }

        static void AssertClose(double expected, double actual)
        {
            Assert.Equal(expected, actual, RelativeTolerance * expected);
        }
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void ThePValueMatchesArviZ(string name)
    {
        var entry = ReferenceFile.Find(s_samples, name);
        var result = UniformityTest.PitValues(ReferenceFile.Doubles(entry.GetProperty("values")));

        Assert.Equal(entry.GetProperty("arviz").GetProperty("pValue").GetDouble(), result.PValue, ArviZTolerance);
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void TheContributionsMatchArviZ(string name)
    {
        // ArviZ gives a single value a contribution of 0, where the paper gives it the whole statistic. It also gives equal
        // values different contributions, which depend on their order.
        Assert.SkipWhen(name is "one" or "ties", "ArviZ defines these contributions in another way.");

        var entry = ReferenceFile.Find(s_samples, name);
        var expected = ReferenceFile.Doubles(entry.GetProperty("arviz").GetProperty("contributions"));
        var result = UniformityTest.PitValues(ReferenceFile.Doubles(entry.GetProperty("values")));

        // The rounding of a small probability in ArviZ carries over to its reciprocal. Only the smallest p-value has a
        // visible error. It is 2 parts in 10,000.
        var scale = expected.Max(Math.Abs) * (name == "half_spread" ? 1e-3 : RelativeTolerance);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], result.Contributions[i], scale);
        }
    }
}
