// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Bayesian.Samples.Launches;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The launches of the sample, and results for them from the integrals in <c>flight_sensitivity.py</c>.</summary>
internal static class LaunchReference
{
    /// <summary>A simulation must agree with an integral within this many standard errors.</summary>
    public const double Errors = 4;

    /// <summary>The limit for a test with many comparisons. Correct errors pass 100 of them with a chance above 0.9999.</summary>
    public const double ManyErrors = 5;

    private static readonly JsonElement s_values = ReferenceFile.Load("flight_sensitivity.json");

    /// <summary>Gets the 23 launches by temperature. Case 18 of the book has index 17.</summary>
    public static Flight[] Flights { get; } =
        LaunchModel.Read(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "Flights.csv"));

    public static TheoryData<string> Links => ["logit", "probit", "cloglog"];

    public static JsonElement Profiles => s_values.GetProperty("profiles");

    public static LinkCurve Curve(string name) => LinkCurve.All.Single(link => link.Name == name);

    public static JsonElement Link(string name) => ReferenceFile.Find(s_values.GetProperty("links"), name);

    public static JsonElement Prior(string link, string prior) =>
        ReferenceFile.Find(s_values.GetProperty("priors"), $"{link}, {prior}");

    public static double Number(this JsonElement item, string name) => item.GetProperty(name).GetDouble();

    public static double[] Numbers(this JsonElement item, string name) => ReferenceFile.Doubles(item.GetProperty(name));

    public static Flight[] Without(int omitted) => [.. Flights.Where((_, i) => i != omitted)];

    /// <summary>Checks a deterministic result. The margin is 1e-10, and 1e-8 of the expected size.</summary>
    public static void AssertClose(double expected, double actual) =>
        Assert.Equal(expected, actual, 1e-10 + (1e-8 * Math.Abs(expected)));

    /// <summary>Checks a simulated result against an integral.</summary>
    public static void AssertWithin(double expected, double actual, double standardError, string label, double errors = Errors) =>
        Assert.True(standardError > 0 && Math.Abs(actual - expected) <= errors * standardError,
            $"{label}: expected {expected}, found {actual} with standard error {standardError}");

    /// <summary>Gets the posterior of a chance from a number of events, and the exact log chance of that number.</summary>
    public static (BetaDistribution Posterior, double LogEvidence) Update(BetaDistribution prior, int events, int trials)
    {
        var posterior = new BetaDistribution(prior.Alpha + events, prior.Beta + trials - events);
        return (posterior, LogBeta(posterior.Alpha, posterior.Beta) - LogBeta(prior.Alpha, prior.Beta)
            - Math.Log(trials + 1) - LogBeta(events + 1, trials - events + 1));
    }

    /// <summary>Gets ln B(a, b). The beta density at one half is 0.5^(a + b − 2) / B(a, b).</summary>
    public static double LogBeta(double a, double b) =>
        ((a + b - 2) * Math.Log(0.5)) - new BetaDistribution(a, b).LogDensity(0.5);
}
