// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using DiagnosisTrial;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Fits models with one known fault, and the same models with a fix, to many datasets.</summary>
/// <remarks>
/// A count below its limit means that a change to the library altered how a fault shows or whether its fix works. The advice of
/// <see cref="SamplingFinding"/> rests on both. docs/bayesian-diagnosis/README.md says how the limits were set.
/// </remarks>
[Trait("Tier", "Slow")]
public sealed class KnownFaultTests
{
    public static TheoryData<string> Names => [.. KnownFaults.All.Select(f => f.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public void TheFaultShowsItsSignAndTheFixRemovesIt(string name)
    {
        var fault = KnownFaults.All.Single(f => f.Name == name);
        var counts = KnownFaults.Count(fault, 301, TestContext.Current.CancellationToken);
        Assert.True(counts.Shown >= fault.Shown,
            $"Only {counts.Shown} of {fault.Faulty} fits with the fault showed its sign. The limit is {fault.Shown}.");
        Assert.True(counts.Clean >= fault.Clean,
            $"Only {counts.Clean} of {KnownFaults.Fixed} fits with the fix passed. The limit is {fault.Clean}.");
    }
}
