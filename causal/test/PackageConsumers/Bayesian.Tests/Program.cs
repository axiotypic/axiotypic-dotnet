// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Causal;
using Axiotypic.Causal.Bayesian;
using Axiotypic.Causal.Modeling;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;

// Numerical integration fixes the answers, and the rule fixes the seed. If a check fails, look for the cause.
// Another seed would hide it. See ReferenceValues/README.md in the tests of Axiotypic.Causal.Bayesian.
var comparison = TutoringStudy.Compare();
var prior = new Normal(0, 2);
var options = new NutsOptions(8128) { Chains = 4, Warmup = 500, Draws = 1000 };
var result = comparison.SampleLogistic(prior, options);
Console.WriteLine($"Seed {options.Seed}");

var posterior = result.Posterior;
Check(result.Report.Passed, Messages(result.Report));
var sampling = posterior.CheckSampling();
Check(sampling.Passed, sampling.ToString());
Check(posterior.Divergences == 0 && posterior.MaximumDepthHits == 0, "Expected no divergences or depth limit hits.");
var difference = posterior["difference"];
var chains = difference.ByChain();
Moment("difference", chains, 0.12773845577862591);
Moment("squared difference", [.. chains.Select(chain => chain.Select(x => x * x).ToArray())], 0.021459618978003588);

// Each draw predicts twice for the same students. Each level of prior attainment has half of them.
for (var chain = 0; chain < posterior.Chains; chain++)
{
    for (var i = 0; i < posterior.Draws; i++)
    {
        var draw = posterior.GetDraw(chain, i);
        double b0 = draw["beta", 0], b1 = draw["beta", 1], b2 = draw["beta", 2], b3 = draw["beta", 3];
        var control = (Probability(b0) + Probability(b0 + b2)) / 2;
        var treated = (Probability(b0 + b1) + Probability(b0 + b1 + b2 + b3)) / 2;
        Near(control, draw["control"]);
        Near(treated, draw["treated"]);
        Near(treated - control, draw["difference"]);
    }
}

Console.WriteLine($"{posterior.Chains * posterior.Draws} paired draws");

var rows = result.Summary;
Near(posterior["control"].Draws().Average(), rows[0].Value);
Near(posterior["treated"].Draws().Average(), rows[1].Value);
Near(difference.Draws().Average(), rows[2].Value);
Near(difference.Quantile(0.025), rows[2].Lower.GetValueOrDefault(double.NaN));
Near(difference.Quantile(0.975), rows[2].Upper.GetValueOrDefault(double.NaN));
Check(rows[2].Interval == EffectInterval.Credible, "The difference has a credible interval.");
Check(rows[2].Uncertainty is { Level: 0.95 }, "The row must carry the level of its interval.");
Check(rows[2].Treated == "tutoring = 1" && rows[2].Control == "tutoring = 0", rows[2].Treated);
Check(rows[2].Target == "All 200 training rows, equally weighted", rows[2].Target);
Console.WriteLine($"{rows[2].Interval} interval for {rows[2].Target}");

// A predictor that the check cannot see gives a separate report. The comparison and its fit keep the original check.
var unverified = comparison.Plan.Report.WithUnverifiedInput("extra");
Check(unverified.Result == ModelResult.Unverified, "The extra predictor is not in the report.");
Check(unverified.Diagnostics[^1].Code == ModelCode.UnverifiedInput, Messages(unverified));
Check(ReferenceEquals(result.Report, comparison.Plan.Report) && result.Report.Passed, "The fit must keep the original check.");
Console.WriteLine($"Reported {unverified.Diagnostics[^1].Code}");

// A canceled token stops the call before it samples.
try
{
    comparison.SampleLogistic(prior, options, new CancellationToken(canceled: true));
    Check(false, "A canceled call must not return a result.");
}
catch (OperationCanceledException)
{
    Console.WriteLine("Canceled before sampling");
}

static void Moment(string name, IReadOnlyList<double[]> chains, double expected)
{
    // Two comparisons share a false alarm rate of 0.001. The integration is accurate to 1e-12.
    const double Multiple = 3.480756404346213;
    double[] draws = [.. chains.SelectMany(chain => chain)];
    var size = ChainDiagnostics.EffectiveSampleSize(chains);
    var error = Math.Sqrt(Stats.Variance<double>(draws) / size + 1e-24);
    var distance = Math.Abs(Stats.Mean<double>(draws) - expected) / error;
    Check(ChainDiagnostics.RankNormalizedRHat(chains) <= 1.01, $"The chains disagree about the {name}.");
    Check(distance <= Multiple, $"The {name} is {distance.ToString("F2", CultureInfo.InvariantCulture)} standard errors away.");
    Console.WriteLine($"The mean {name} agrees with numerical integration");
}

static string Messages(ModelCheck report) => string.Join(" ", report.Diagnostics.Select(d => d.Message));

static double Probability(double logOdds) => 1 / (1 + Math.Exp(-logOdds));

static void Near(double expected, double actual) =>
    Check(Math.Abs(actual - expected) <= 1e-12, $"Expected {expected:R}, got {actual:R}.");

static void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
