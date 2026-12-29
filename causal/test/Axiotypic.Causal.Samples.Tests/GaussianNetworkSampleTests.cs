// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Causal.Samples;

[Trait("Tier", "Functional")]
public sealed class GaussianNetworkSampleTests
{
    [Theory]
    [InlineData("GaussianNetwork.cs")]
    [InlineData("GaussianNetwork.fsx")]
    public async Task TheProgramSeparatesObservingFromSetting(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Equal([
            "Does knowing M change what X tells us about Y?",
            "==============================================",
            "",
            "Network       Cov(X, Y)  Blocked  Cov(X, Y | M)  Blocked by M",
            "------------  ---------  -------  -------------  ------------",
            "Chain                 6  False                0  True",
            "Fork                  6  False                0  True",
            "Collider              0  True         -0.428571  False",
            "Cancellation          0  False             -1.2  False",
            "",
            "Some numbers are rounded to 6 significant digits or to a whole number.",
            "",
            "What happens to Y in the fork?",
            "==============================",
            "",
            "Case           Mean of Y  Variance of Y",
            "-------------  ---------  -------------",
            "Know nothing           5             10",
            "Observe X = 3        7.4            2.8",
            "Set X to 3             5             10",
            "",
            "How far are 262,144 draws from the exact answers?",
            "=================================================",
            "",
        ], lines[..24]);

        // The other tests of this sample check the draws. Here the two languages must agree with each other.
        Assert.Equal(await SampleProgram.OutputAsync("GaussianNetwork.cs"), lines);
        Assert.Equal(30, lines.Length);
        Assert.All(lines[26..], line => Assert.All(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[2..],
            error => Assert.InRange(double.Parse(error, CultureInfo.InvariantCulture), 0, 0.02)));
    }
}
