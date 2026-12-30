// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>Compares fits with weights with the 50-digit results in weighted_models.json.</summary>
public sealed class WeightedReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("weighted_models.json").GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    private static GlmSpec Read(JsonElement data)
    {
        double[]? Doubles(string name) => data.TryGetProperty(name, out var values) ? ReferenceFile.Doubles(values) : null;
        int[]? Counts(string name) => Doubles(name) is { } values ? Array.ConvertAll(values, value => (int)value) : null;
        var columns = 0;
        var builder = new DesignMatrixBuilder();
        if (!data.TryGetProperty("intercept", out var intercept) || intercept.GetBoolean())
        {
            builder = builder.Intercept();
        }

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
        return data.GetProperty("family").GetString() switch
        {
            "gaussian" => GlmSpec.Create(design, Response.Gaussian(Doubles("response")), MeanLink.Identity,
                VarianceLaw.Constant, offset, weights),
            "binomial" => GlmSpec.Create(design, Response.Binomial(Counts("response"), Counts("trials")), MeanLink.Logit,
                VarianceLaw.Binomial, offset, weights),
            _ => GlmSpec.Create(design, Response.Poisson(Counts("response")), MeanLink.Log, VarianceLaw.Poisson, offset,
                weights),
        };
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryNumberAgreesWithMpmath(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var spec = Read(reference.GetProperty("data"));
        var fit = Glm.Fit(spec).GetFitOrThrow();
        Assert.Null(fit.Ordinary);
        Assert.Same(spec, fit.Specification);
        Near(ReferenceFile.Doubles(reference.GetProperty("coefficients")), fit.Coefficients.AsReadOnlySpan());
        Near(ReferenceFile.Doubles(reference.GetProperty("fittedValues")), fit.FittedValues);
        Near(reference.GetProperty("deviance").GetDouble(), fit.Deviance);
        Near(reference.GetProperty("dispersion").GetDouble(), fit.Dispersion!.Value);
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
}
