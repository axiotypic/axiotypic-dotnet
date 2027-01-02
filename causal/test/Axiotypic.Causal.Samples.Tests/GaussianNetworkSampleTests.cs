// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Causal.Samples;

[Trait("Tier", "Functional")]
public sealed class GaussianNetworkSampleTests
{
    [Fact]
    public async Task BothProgramsSeparateObservingFromSetting()
    {
        var lines = await SampleProgram.OutputAsync("GaussianNetwork.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("GaussianNetwork.fsx"));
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

        Assert.Collection(lines[26..],
            line => CheckDraws(line, "Chain", "82501"),
            line => CheckDraws(line, "Fork", "82502"),
            line => CheckDraws(line, "Collider", "82503"),
            line => CheckDraws(line, "Cancellation", "82504"));

        static void CheckDraws(string line, string network, string seed)
        {
            var cells = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(4, cells.Length);
            Assert.Equal(network, cells[0]);
            Assert.Equal(seed, cells[1]);
            Assert.All(cells[2..], error => Assert.InRange(double.Parse(error, CultureInfo.InvariantCulture), 0, 0.02));
        }
    }
}
