// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using DiagnosisTrial;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Fits models with one known fault, and the same models with a fix, to many datasets.</summary>
/// <remarks>
/// A count below its limit means that a change to the library altered how a fault shows or whether its fix works. The advice of
/// <see cref="SamplingFinding"/> rests on both. docs/bayesian-diagnosis/README.md says how the limits were set.
/// </remarks>
public sealed class KnownFaultTests
{
    // The first dataset. The seed of each fit is the number of its dataset plus 1000.
    private const int First = 301;

    public static TheoryData<string> Names => [.. KnownFaults.All.Select(f => f.Name)];

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Names))]
    public void TheFaultShowsItsSignAndTheFixRemovesIt(string name)
    {
        var fault = KnownFaults.All.Single(f => f.Name == name);
        var counts = KnownFaults.Count(fault, First, TestContext.Current.CancellationToken);
        var replay = $"To repeat it, run: dotnet run --file docs/bayesian-diagnosis/Trial.cs -c Release -- faults {First} 1";
        Assert.True(counts.Shown >= fault.Shown,
            $"Only {counts.Shown} of {fault.Faulty} fits with the fault showed its sign. The limit is {fault.Shown}. {replay}");
        Assert.True(counts.Clean >= fault.Clean,
            $"Only {counts.Clean} of {KnownFaults.Fixed} fits with the fix were clean. The limit is {fault.Clean}. {replay}");
    }

    [Theory]
    [InlineData(double.NaN, false)]
    [InlineData(1.02, true)]
    [InlineData(double.PositiveInfinity, true)]
    public void AnUndefinedValueIsNotTheSignOfAFault(double rhat, bool shows)
    {
        SamplingFinding[] findings = [new(SamplingDiagnostic.RankNormalizedRHat, rhat, 1.01, null, 0)];
        Assert.Equal(shows, KnownFaults.Shows(findings, SamplingDiagnostic.RankNormalizedRHat));
        Assert.False(KnownFaults.Shows(findings, SamplingDiagnostic.BulkEffectiveSampleSize));
    }
}
