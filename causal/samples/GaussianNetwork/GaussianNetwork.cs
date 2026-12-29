#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal/Axiotypic.Causal.csproj
#:project ../../../numerics/src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
#:include Networks.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Samples;
using Axiotypic.Content;

var networks = new (string Name, Network Network, int Seed)[]
{
    ("Chain", Network.Chain, 82501),
    ("Fork", Network.Fork, 82502),
    ("Collider", Network.Collider, 82503),
    ("Cancellation", Network.Cancellation, 82504),
};

using var page = new ConsoleContentWriter(Console.Out);
page.WriteHeading(1, "Does knowing M change what X tells us about Y?");
page.WriteTable(networks,
    new("Network", row => row.Name),
    new("Cov(X, Y)", row => Rounded(row.Network.Joint().CovarianceOf("X", "Y"))),
    new("Blocked", row => row.Network.Separates("X", "Y")),
    new("Cov(X, Y | M)", row => Rounded(row.Network.Joint().Given("M", 1).CovarianceOf("X", "Y"))),
    new("Blocked by M", row => row.Network.Separates("X", "Y", "M")));

page.WriteHeading(1, "What happens to Y in the fork?");
var fork = Network.Fork.Joint();
page.WriteTable(
    new[]
    {
        (Case: "Know nothing", Joint: fork),
        (Case: "Observe X = 3", Joint: fork.Given("X", 3)),
        (Case: "Set X to 3", Joint: Network.Fork.Set("X", 3).Joint()),
    },
    new("Case", row => row.Case),
    new("Mean of Y", row => Rounded(row.Joint.MeanOf("Y"))),
    new("Variance of Y", row => Rounded(row.Joint.VarianceOf("Y"))));

page.WriteHeading(1, "How far are 262,144 draws from the exact answers?");
page.WriteTable(
    networks.Select(row => (row.Name, row.Seed, Errors: row.Network.Joint().LargestErrors(row.Network.Draw(262_144, row.Seed)))),
    new("Network", row => row.Name),
    new("Seed", row => row.Seed) { Format = "D" },
    new("Mean error", row => row.Errors.Mean) { Format = "F6" },
    new("Covariance error", row => row.Errors.Covariance) { Format = "F6" });

// Drop rounding errors, and the sign that they can leave on a zero.
static double Rounded(double value) => Math.Round(value, 12) + 0.0;
