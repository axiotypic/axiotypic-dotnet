// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>Compares links and fits with the 50-digit results in extended_models.json.</summary>
public sealed class ExtendedReferenceTests
{
    // Links lose at most a few digits, even where the mean or its complement is close to the smallest double.
    private const double LinkTolerance = 2e-13;

    private static readonly JsonElement s_reference = ReferenceFile.Load("extended_models.json");
    private static readonly JsonElement s_cases = s_reference.GetProperty("cases");
    private static readonly JsonElement s_links = s_reference.GetProperty("links");

    private static readonly MeanLink s_squareRoot =
        MeanLink.Custom("square root", Math.Sqrt, eta => eta > 0 ? eta * eta : double.NaN, eta => 2 * eta);

    private static readonly VarianceLaw s_negativeBinomial = VarianceLaw.Custom("negative binomial 4", mean => mean + mean * mean / 4,
        (y, mean) => 2 * ((y == 0 ? 0 : y * Math.Log(y / mean)) - (y + 4) * Math.Log((y + 4) / (mean + 4))), lowestMean: 0);

    private static readonly VarianceLaw s_power = VarianceLaw.Custom("power 1.5", mean => mean * Math.Sqrt(mean), lowestMean: 0);

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    public static TheoryData<string> LinkNames => ReferenceFile.Names(s_links);

    private static MeanLink FindLink(string name) => name switch
    {
        "identity" => MeanLink.Identity,
        "log" => MeanLink.Log,
        "logit" => MeanLink.Logit,
        "probit" => MeanLink.Probit,
        "cloglog" => MeanLink.Cloglog,
        "negative reciprocal" => MeanLink.NegativeReciprocal,
        _ => s_squareRoot,
    };

    private static VarianceLaw FindLaw(string name) => name switch
    {
        "constant" => VarianceLaw.Constant,
        "binomial" => VarianceLaw.Binomial,
        "poisson" => VarianceLaw.Poisson,
        "gamma" => VarianceLaw.Gamma,
        "power 1.5" => s_power,
        _ => s_negativeBinomial,
    };

    /// <summary>Builds the model that extended_models.py describes.</summary>
    internal static GlmSpec Read(JsonElement data)
    {
        double[]? Doubles(string key) => data.TryGetProperty(key, out var values) ? ReferenceFile.Doubles(values) : null;
        int[]? Counts(string key) => Doubles(key) is { } values ? Array.ConvertAll(values, value => (int)value) : null;
        var builder = new DesignMatrixBuilder();
        if (!data.TryGetProperty("intercept", out var intercept) || intercept.GetBoolean())
        {
            builder = builder.Intercept();
        }

        var columns = 0;
        foreach (var column in data.GetProperty("predictors").EnumerateArray())
        {
            builder = builder.Continuous($"x{++columns}", ReferenceFile.Doubles(column));
        }

        var frequency = Counts("frequencies") is { } counts ? ObservationWeights.Frequency(counts) : null;
        var precision = Doubles("precisions") is { } precisions ? ObservationWeights.Precision(precisions) : null;
        var weights = frequency is null ? precision
            : precision is null ? frequency : ObservationWeights.Combine(frequency, precision);
        var offset = Doubles("exposure") is { } exposure ? Offset.LogExposure(exposure)
            : Doubles("offset") is { } shifts ? Offset.Fixed(shifts) : null;
        var design = builder.Build();
        var link = FindLink(data.GetProperty("link").GetString()!);
        var response = Doubles("response")!;
        var model = data.GetProperty("model").GetString();
        Response bound = Counts("trials") is { } trials ? Response.Binomial(Counts("response"), trials)
            : model == "poisson" ? Response.Poisson(Counts("response")!) : Response.Gaussian(response);
        return model switch
        {
            "binomial" => GlmSpec.Create(design, bound, link, VarianceLaw.Binomial, offset, weights),
            "poisson" => GlmSpec.Create(design, bound, link, VarianceLaw.Poisson, offset, weights),
            "gaussian" => GlmSpec.Create(design, bound, link, VarianceLaw.Constant, offset, weights),
            "gamma" => GlmSpec.Gamma(design, (GaussianResponse)bound, link, offset, weights),
            "exponential" => GlmSpec.Exponential(design, (GaussianResponse)bound, link, offset, weights),
            _ => GlmSpec.Quasi(design, bound, link, FindLaw(data.GetProperty("law").GetString()!), offset, weights),
        };
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryFitAgreesWithMpmath(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var spec = Read(reference.GetProperty("data"));
        var fit = Glm.Fit(spec).GetFitOrThrow();
        Assert.Null(fit.Ordinary);
        Assert.Same(spec, fit.Specification);
        Near(ReferenceFile.Doubles(reference.GetProperty("coefficients")), fit.Coefficients.AsReadOnlySpan());
        Near(ReferenceFile.Doubles(reference.GetProperty("fittedValues")), fit.FittedValues);
        Near(reference.GetProperty("dispersion").GetDouble(), fit.Dispersion!.Value);
        var deviance = reference.GetProperty("deviance");
        Assert.Equal(deviance.ValueKind != JsonValueKind.Null, spec.Variance.HasUnitDeviance);
        if (spec.Variance.HasUnitDeviance)
        {
            Near(deviance.GetDouble(), fit.Deviance);
        }
        else
        {
            Assert.True(double.IsNaN(fit.Deviance));
        }

        var likelihood = reference.GetProperty("logLikelihood");
        if (likelihood.ValueKind == JsonValueKind.Null)
        {
            Assert.Null(fit.LogLikelihood);
        }
        else
        {
            Near(likelihood.GetDouble(), fit.LogLikelihood!.Value);
        }

        var covariance = reference.GetProperty("covariance");
        for (var i = 0; i < fit.Rank; i++)
        {
            for (var j = 0; j < fit.Rank; j++)
            {
                Near(covariance[i][j].GetDouble(), fit.Covariance[i, j]);
            }
        }
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    public void ALinkKeepsItsDigitsInTheTails(string name)
    {
        var reference = ReferenceFile.Find(s_links, name);
        var link = FindLink(name);
        foreach (var point in reference.GetProperty("points").EnumerateArray())
        {
            var predictor = point.GetProperty("predictor").GetDouble();
            var actual = link.Evaluate(predictor);
            Relative(point.GetProperty("mean").GetDouble(), link.GetMean(predictor), predictor);
            Relative(point.GetProperty("derivative").GetDouble(), link.GetMeanDerivative(predictor), predictor);
            if (point.TryGetProperty("complement", out var complement))
            {
                Relative(complement.GetDouble(), actual.Complement, predictor);
                Relative(point.GetProperty("rate").GetDouble(), actual.Rate, predictor);
                Relative(point.GetProperty("complementRate").GetDouble(), actual.ComplementRate, predictor);
                Relative(point.GetProperty("log").GetDouble(), actual.Log, predictor);
                Relative(point.GetProperty("logComplement").GetDouble(), actual.LogComplement, predictor);
            }
        }

        foreach (var point in reference.GetProperty("inverses").EnumerateArray())
        {
            var mean = point.GetProperty("mean").GetDouble();
            Relative(point.GetProperty("predictor").GetDouble(), link.GetPredictor(mean), mean);
        }

        // A subnormal number has fewer digits, so it only has to be the nearest one or a neighbor.
        static void Relative(double expected, double actual, double argument) => Assert.True(
            Math.Abs(actual - expected) <= LinkTolerance * Math.Abs(expected) + 2 * double.Epsilon,
            $"Expected {expected:R}, got {actual:R} at {argument:R}.");
    }
}
