// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>O-ring failures and profile inversion. See ReferenceValues/README.md for the source and tolerances.</summary>
public sealed class FlightTests
{
    private static readonly JsonElement s_fits = ReferenceFile.Load("binary_links.json").GetProperty("fits");
    private static readonly Flight[] s_flights = ReadFlights();
    private static readonly double[] s_levels = [0.05, 0.5, 0.95];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Links => ReferenceFile.Names(s_fits);

    [Fact]
    public void TheLikelihoodAloneRecoversTheTemperatureEffect()
    {
        Assert.Equal(23, s_flights.Length);
        Assert.Equal(7, s_flights.Sum(row => row.Failure));
        Assert.Equal(new Flight(75, 1, 21), s_flights[17]);
        Assert.Equal((70, 1), (s_flights[12].Temperature, s_flights[12].Failure));
        Assert.Equal((70, 1), (s_flights[13].Temperature, s_flights[13].Failure));

        var model = new Model();
        var center = model.FreeParameter("center");
        var slope = model.FreeParameter("slope");
        Observe(model, "logit", center, slope, s_flights);
        var options = new BestFitOptions(Seed: 1065) { Searches = 1 };
        var estimates = model.FitMaximumLikelihood(options, [[0, 0]], Token).GetFitOrThrow().Estimates;

        // Independent centered information in C07. The printed standard error of 0.1073 differs.
        Assert.Equal(15.043, estimates[0].Value - 65 * estimates[1].Value, 0.001);
        Assert.Equal(-0.2321627442, estimates[1].Value, 1e-6);
        Assert.Equal(0.1082365216, estimates[1].StandardError.GetValueOrDefault(double.NaN), 1e-6);
    }

    [Theory]
    [MemberData(nameof(Links))]
    public void ALineThroughTwoProbabilityAnchorsInvertsAtBothTemperatures(string link)
    {
        var model = new Model();
        var low = model.FreeParameter("low");
        var high = model.FreeParameter("high");
        var slope = (high - low) / 20;
        var center = (low + high) / 2;
        var p = Inverse(link, center + slope * Expr.Constant([-10, 10]));
        model.Observe("anchors", new Binomial(p), Response.Binomial([1, 0], 1));
        var point = new[] { Predictor(link, 0.8), Predictor(link, 0.35) };
        Assert.Equal(Math.Log(0.8 * 0.65), Density.Evaluate(model, point)[0], 1e-13);
        GraphTests.CheckGradient(model.Compile(), point, 1e-6);
        GraphTests.CheckGradient(FlightModel(link, s_flights).Compile(), point, 1e-6);
    }

    [Fact]
    public void AHorizontalLineReportsTheInvalidInverseResponseWithItsDraw()
    {
        var model = new Model();
        var center = model.Parameter("center", new Normal(0, 1));
        RecordPredictions(model, "logit", center, center - center);
        var error = Assert.Throws<ArithmeticException>(() => model.SamplePrior(2, 1065, Token));
        Assert.Equal("Invalid 'ld25' at chain 0, draw 0, element 0.", error.Message);
    }

    [Theory]
    [MemberData(nameof(Links))]
    public void SixProfilesWithAnAgeByInjuryInteractionRecoverEachProbability(string link)
    {
        // C42 uses the synthetic profiles from the prior checks. The last column is age times injury type.
        var designs = ReferenceFile.Load("probability_priors.json").GetProperty("designs");
        var design = ReferenceFile.Find(designs, "six profiles with an interaction");
        var values = design.GetProperty("anchors").EnumerateArray().SelectMany(ReferenceFile.Doubles).ToArray();
        var anchors = new ReadOnlyTensorSpan<double>(values, [6, 6]);
        double[] probabilities = [0.1, 0.8, 0.25, 0.95, 0.3, 0.6];
        var beta = new double[6];
        LuFactorization.Create(anchors).Solve([.. probabilities.Select(p => Predictor(link, p))], beta);

        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        var eta = Dot(anchors, Expr.Constant(beta));
        model.Deterministic("p", Inverse(link, eta));
        var predicted = model.SamplePrior(1, 1065, Token)["p"];
        for (var i = 0; i < probabilities.Length; i++)
        {
            Assert.Equal(probabilities[i], predicted.Draws(i)[0], 1e-12);
        }
    }

    [Theory]
    [MemberData(nameof(Links))]
    [Trait("Tier", "Slow")]
    public void FullAndDeletionFitsMatchIndependentIntegration(string link)
    {
        var reference = ReferenceFile.Find(s_fits, link);
        var slopes = ReferenceFile.Doubles(reference.GetProperty("means"));
        Assert.Equal(s_flights.Length + 1, slopes.Length);
        for (var omitted = 0; omitted < slopes.Length; omitted++)
        {
            // Case zero retains every flight. Drop a row by its original case number, even for identical observations.
            var rows = s_flights.Where((_, i) => i + 1 != omitted).ToArray();
            var model = FlightModel(link, rows);
            var detailed = omitted is 0 or 18;
            var options = new NutsOptions(1065) { Chains = 4, Warmup = 750, Draws = detailed ? 5000 : 1200, TargetAcceptance = 0.95 };
            var fit = model.Sample(options, cancellationToken: Token);
            var label = $"{link}, omission {omitted}, seed {options.Seed}";
            var summary = fit["slope"].Summary(0, 0.9, Token);
            Assert.True(fit.Divergences == 0 && fit.MaximumDepthHits == 0,
                $"{label}: {fit.Divergences} divergences, {fit.MaximumDepthHits} depth hits");
            CheckMean(summary, slopes[omitted], detailed, label);
            if (detailed)
            {
                var expected = reference.GetProperty("summaries").EnumerateArray()
                    .Single(item => item.GetProperty("case").GetInt32() == omitted);
                CheckMean(fit["p65"].Summary(0, 0.9, Token), expected.GetProperty("probability").GetDouble(), true, label);
                CheckQuantiles(fit["slope"], expected.GetProperty("slope"), 0.0005, label);
                CheckQuantiles(fit["ld25"], expected.GetProperty("ld25"), 0.02, label);
                CheckPredictions(model, fit, rows, link, label);
            }
        }
    }

    // Use the two predictors as coordinates. The priors on p55 and p75 are Beta(1, a) and Beta(a, 1).
    // Include dp/dx for each link and omit only constants. The prior never depends on which flights are present.
    private static Model FlightModel(string link, Flight[] rows)
    {
        const double A = 0.577;
        var model = new Model();
        var low = model.FreeParameter("low");
        var high = model.FreeParameter("high");
        model.AddLogDensity(link switch
        {
            "logit" => LogLogistic(low) + A * LogLogistic(-low) + A * LogLogistic(high) + LogLogistic(-high),
            "probit" => -0.5 * (low * low + high * high) + (A - 1) * (LogPhi(-low) + LogPhi(high)),
            "cloglog" => low - A * Exp(low) + high - Exp(high) + (A - 1) * LogInverseCloglog(high),
            _ => throw new ArgumentOutOfRangeException(nameof(link)),
        });
        var slope = model.Deterministic("slope", (high - low) / 20);
        var center = model.Deterministic("center", (low + high) / 2);
        Observe(model, link, center, slope, rows);
        RecordPredictions(model, link, center, slope);
        return model;
    }

    private static void Observe(Model model, string link, Expr center, Expr slope, Flight[] rows)
    {
        double[] offsets = [.. rows.Select(row => (double)row.Temperature - 65)];
        model.Observe("flights", new Binomial(Inverse(link, center + slope * offsets)),
            Response.Binomial([.. rows.Select(row => row.Failure)], 1));
    }

    private static void RecordPredictions(Model model, string link, Expr center, Expr slope)
    {
        var p = model.Deterministic("p65", Inverse(link, center));
        model.Deterministic("ld25", 65 + (Predictor(link, 0.25) - center) / slope);
        model.Outcome("next", new Binomial(p), [1]);
    }

    private static Expr Inverse(string link, Expr x) => link switch
    {
        "logit" => Logistic(x),
        "probit" => Phi(x),
        "cloglog" => InverseCloglog(x),
        _ => throw new ArgumentOutOfRangeException(nameof(link)),
    };

    private static double Predictor(string link, double p) => link switch
    {
        "logit" => Math.Log(p / (1 - p)),
        "probit" => NormalDistribution.Standard.Quantile(p),
        "cloglog" => Math.Log(-Math.Log(1 - p)),
        _ => throw new ArgumentOutOfRangeException(nameof(link)),
    };

    private static double Probability(string link, double x) => link switch
    {
        "logit" => 1 / (1 + Math.Exp(-x)),
        "probit" => NormalDistribution.Standard.CumulativeProbability(x),
        "cloglog" => 1 - Math.Exp(-Math.Exp(x)),
        _ => throw new ArgumentOutOfRangeException(nameof(link)),
    };

    private static void CheckMean(ElementSummary summary, double expected, bool detailed, string label)
    {
        var error = summary.MonteCarloStandardError;
        Assert.True(summary.EffectiveSampleSize >= (detailed ? 2000 : 300)
            && summary.RankNormalizedRHat <= (detailed ? 1.01 : 1.025)
            && Math.Abs(summary.Mean - expected) <= 6 * error,
            $"{label}, expected {expected}, MCSE {error}, {summary}");
    }

    private static void CheckQuantiles(VariableDraws draws, JsonElement reference, double gridError, string label)
    {
        // QuantilePrecision uses the indicators in chain order to estimate the error of each endpoint.
        foreach (var (level, value) in s_levels.Zip(ReferenceFile.Doubles(reference)))
        {
            var result = draws.QuantilePrecision(level);
            Assert.True(result.Failure is null && result.EffectiveSampleSize >= 500
                && Math.Abs(result.Estimate - value) <= 6 * result.MonteCarloStandardError + gridError,
                $"{label}, {draws.Name} at {level}, expected {value}, found {result.Estimate}, " +
                $"MCSE {result.MonteCarloStandardError}, ESS {result.EffectiveSampleSize}, failure {result.Failure}");
        }
    }

    private static void CheckPredictions(Model model, Posterior fit, Flight[] rows, string link, string label)
    {
        var expected = model.PredictExpectedResponse(fit, Token)["next"].ByChain();
        var simulated = model.Simulate(fit, 2065, Token)["next"].ByChain();
        var terms = model.LogLikelihood(fit, "flights", Token).AsTensorSpan();
        double residual = 0, variance = 0, squared = 0, squaredVariance = 0;
        for (var chain = 0; chain < fit.Chains; chain++)
        {
            for (var draw = 0; draw < fit.Draws; draw++)
            {
                var pair = fit.GetDraw(chain, draw);
                var center = pair["center"];
                var slope = pair["slope"];
                var p = pair["p65"];
                Assert.Equal(Probability(link, center), p, 2e-14);
                Assert.Equal(p, expected[chain][draw], 2e-14);
                Assert.Equal(0.25, Probability(link, center + slope * (pair["ld25"] - 65)), 1e-12);
                var y = simulated[chain][draw];
                Assert.True(y is 0 or 1);
                var v = p * (1 - p);
                residual += y - p;
                variance += v;
                squared += (y - p) * (y - p) - v;
                squaredVariance += v * (1 - 2 * p) * (1 - 2 * p);

                if (draw == 0)
                {
                    for (var i = 0; i < rows.Length; i++)
                    {
                        var probability = Probability(link, center + slope * (rows[i].Temperature - 65));
                        var likelihood = rows[i].Failure == 1 ? probability : 1 - probability;
                        Assert.Equal(likelihood, Math.Exp(terms[chain, draw, i]), 1e-13);
                    }
                }
            }
        }

        // Conditional on the fitted draws, the simulations are independent Bernoulli trials with different p.
        Assert.True(Math.Abs(residual) <= 6 * Math.Sqrt(variance), label);
        Assert.True(Math.Abs(squared) <= 6 * Math.Sqrt(squaredVariance), label);
    }

    private static Flight[] ReadFlights()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "o-ring-erosion-or-blowby.data");
        return [.. File.ReadLines(path).Select(line =>
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int Field(int column) => int.Parse(fields[column], CultureInfo.InvariantCulture);
            return new Flight(Field(2), Field(1) > 0 ? 1 : 0, Field(4));
        }).OrderBy(row => row.Temperature).ThenBy(row => row.Failure).ThenBy(row => row.Launch)];
    }

    private sealed record Flight(int Temperature, int Failure, int Launch);
}
