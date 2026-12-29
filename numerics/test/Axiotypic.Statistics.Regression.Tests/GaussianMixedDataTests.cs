// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Gaussian mixed models on NIST measurements. ReferenceValues/README.md gives the sources and tolerances.</summary>
public sealed class GaussianMixedDataTests
{
    private static readonly JsonElement s_r = ReferenceFile.Load("gaussian_mixed.json").GetProperty("cases");
    private static readonly JsonElement s_julia = ReferenceFile.Load("gaussian_mixed_julia.json").GetProperty("cases");

    [Theory]
    [InlineData("calibration", "nlme", 217, 14, 24)]
    [InlineData("probes", "lme4", 300, 5, 5)]
    [InlineData("instruments", "lme4", 25, 5)]
    public void TheFitAgreesWithBothEngines(string name, string engine, int observations, params int[] levels)
    {
        var entry = ReferenceFile.Find(s_r, name);
        var boundary = name == "instruments";
        Assert.Equal(engine, entry.GetProperty("engine").GetString());
        Assert.Equal(boundary ? "ML" : "REML", entry.GetProperty("method").GetString());
        foreach (var field in (string[])["url", "sha256", "retrieved", "license"])
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("source").GetProperty(field).GetString()));
        }

        var r = Read(entry);
        var julia = Read(ReferenceFile.Find(s_julia, name));
        Compare(name, $"{engine} and MixedModels.jl", r, julia, 1);
        if (boundary)
        {
            Assert.Equal(0, Assert.Single(r.GroupVariances));
        }
        else
        {
            Assert.All(r.GroupVariances, variance => Assert.True(variance > 0));
        }

        var model = Model(name, entry);
        var method = boundary ? MixedModelMethod.MaximumLikelihood : MixedModelMethod.RestrictedMaximumLikelihood;
        var fit = GeneralizedLinearMixedModel.Fit(model, method, tolerance: 1e-8).GetFitOrThrow();
        Assert.Equal(observations, fit.ObservationCount);
        Assert.Equal(name == "probes" ? 2 : 1, fit.Rank);
        Assert.Equal(levels, fit.Varying.Select(block => block.Groups.Count));
        Assert.Equal(boundary, fit.IsSingular);

        var actual = new Estimates(fit.Coefficients.AsReadOnlySpan().ToArray(),
            [.. Enumerable.Range(0, fit.Rank).Select(i => Math.Sqrt(fit.Covariance[i, i]))],
            [.. fit.Varying.Select(block => block.Covariance[0, 0])],
            fit.Dispersion, fit.LogLikelihood, fit.FittedValues[0]);
        Compare(name, $"{engine} and .NET", r, actual, 10);
        Compare(name, "MixedModels.jl and .NET", julia, actual, 10);
    }

    internal static RegressionSpec Model(string name, JsonElement entry)
    {
        var data = entry.GetProperty("data");
        var values = ReferenceFile.Doubles(data.GetProperty("value"));
        var intercept = new DesignMatrixBuilder(values.Length).Intercept().Build();
        var design = name == "probes"
            ? new DesignMatrixBuilder().Intercept().Continuous("run", ReferenceFile.Doubles(data.GetProperty("run"))).Build()
            : intercept;
        var model = new RegressionSpec(design, Response.Gaussian(values), Link.Identity);
        string[] groups = name switch
        {
            "calibration" => ["year", "half"],
            "probes" => ["wafer", "probe"],
            "instruments" => ["instrument"],
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
        Assert.Equal(groups, entry.GetProperty("groups").Deserialize<string[]>());
        foreach (var group in groups)
        {
            var keys = Column(group);
            if (group == "half")
            {
                // The two labels repeat each year. A half-year belongs to just one year.
                keys = [.. Column("year").Zip(keys, (year, half) => (2 * year) + half)];
            }

            var index = GroupIndex.Create(Series.Create(keys, name: group), keys.Distinct().ToArray());
            model = model.WithVarying(index, intercept);
        }

        return model;

        int[] Column(string field) => data.GetProperty(field).Deserialize<int[]>()!;
    }

    private static Estimates Read(JsonElement entry) => new(
        ReferenceFile.Doubles(entry.GetProperty("coefficients")),
        ReferenceFile.Doubles(entry.GetProperty("standardErrors")),
        ReferenceFile.Doubles(entry.GetProperty("groupVariances")),
        entry.GetProperty("dispersion").GetDouble(),
        entry.GetProperty("logLikelihood").GetDouble(),
        entry.GetProperty("firstFittedValue").GetDouble());

    private static void Compare(string name, string engines, Estimates expected, Estimates actual, double multiplier)
    {
        // The two engines agree more closely on the likelihood than on where it reaches its maximum.
        var relative = name == "instruments" ? 1e-12 : 1e-7;
        var spread = name == "probes" ? 2e-5 : relative;
        Vector("coefficient", expected.Coefficients, actual.Coefficients, relative);
        Vector("standard error", expected.StandardErrors, actual.StandardErrors, spread);
        Vector("group variance", expected.GroupVariances, actual.GroupVariances, spread);
        Check("residual variance", expected.Dispersion, actual.Dispersion, relative);
        Check("log likelihood", expected.LogLikelihood, actual.LogLikelihood, Math.Min(relative, 1e-10));
        Check("first fitted value", expected.FirstFittedValue, actual.FirstFittedValue, relative);

        void Vector(string field, double[] left, double[] right, double tolerance)
        {
            Assert.Equal(left.Length, right.Length);
            for (var i = 0; i < left.Length; i++)
            {
                Check($"{field} {i}", left[i], right[i], tolerance);
            }
        }

        void Check(string field, double left, double right, double tolerance)
        {
            var limit = multiplier * tolerance * Math.Abs(left);
            Assert.True(Math.Abs(left - right) <= limit,
                $"{name}, {field}, {engines}: {left:R} and {right:R}. Largest difference allowed: {limit:E2}.");
        }
    }

    private sealed record Estimates(double[] Coefficients, double[] StandardErrors, double[] GroupVariances,
        double Dispersion, double LogLikelihood, double FirstFittedValue);
}
