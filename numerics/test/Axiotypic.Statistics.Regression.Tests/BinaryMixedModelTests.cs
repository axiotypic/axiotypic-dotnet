// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks two logistic fits with a random intercept per participant. See ReferenceValues/README.md.</summary>
public sealed class BinaryMixedModelTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("binary_mixed.json").GetProperty("cases");
    private static readonly JsonElement s_julia = ReferenceFile.Load("binary_mixed_julia.json").GetProperty("cases");

    [Fact]
    public void BothFitsHaveTheSameDatasetsAndEachDatasetNamesItsSource()
    {
        string[] names = ["factory", "faces"];
        Assert.Equal(names, s_data.EnumerateArray().Select(entry => entry.GetProperty("name").GetString()));
        Assert.Equal(names, s_julia.EnumerateArray().Select(entry => entry.GetProperty("name").GetString()));
        foreach (var entry in s_data.EnumerateArray())
        {
            var source = entry.GetProperty("source");
            foreach (var field in (string[])["citation", "doi", "version", "file", "sha256", "retrieved", "license", "changes"])
            {
                Assert.False(string.IsNullOrWhiteSpace(source.GetProperty(field).GetString()));
            }
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("factory", 279, 4, 711)]
    [InlineData("faces", 35, 390, 12153)]
    public void TheLaplaceFitMatchesBothEngines(string name, int participants, int trials, int successes)
    {
        var entry = ReferenceFile.Find(s_data, name);
        var r = entry.GetProperty("glmmTMB");
        var julia = ReferenceFile.Find(s_julia, name);
        // Check agreement first. Near the maximum, small changes in the parameters barely change the log likelihood.
        foreach (var field in (string[])["intercept", "slope", "variance", "firstMode", "logLikelihood"])
        {
            Check(field, "glmmTMB", r, "MixedModels.jl", julia.GetProperty(field).GetDouble(), 1);
        }

        var spec = Model(entry.GetProperty("data"), participants, trials, successes);
        var fit = GeneralizedLinearMixedModel.Fit(spec, tolerance: 1e-8).GetFitOrThrow();
        Assert.Equal(MixedModelMethod.Laplace, fit.Method);
        Assert.Equal(participants * trials, fit.ObservationCount);
        Assert.False(fit.IsSingular);
        var effects = Assert.Single(fit.Varying);
        Assert.Equal(participants, effects.Groups.Count);
        Compare("intercept", fit.Coefficients[0]);
        Compare("slope", fit.Coefficients[1]);
        Compare("variance", effects.Covariance[0, 0]);
        Compare("firstMode", effects.Modes[0, 0]);
        Compare("logLikelihood", fit.LogLikelihood);

        // glmmTMB takes second derivatives. MixedModels.jl takes the variance as known.
        Assert.Equal(MixedCovarianceMethod.Curvature, fit.CovarianceMethod);
        for (var i = 0; i < 2; i++)
        {
            for (var j = 0; j < 2; j++)
            {
                Assert.Equal(r.GetProperty("covariance")[i][j].GetDouble(), fit.Covariance[i, j], 1e-6);
            }
        }

        void Compare(string field, double value)
        {
            Check(field, "glmmTMB", r, "Regression", value, 10);
            Check(field, "MixedModels.jl", julia, "Regression", value, 10);
        }

        void Check(string field, string engine, JsonElement reference, string other, double actual, int multiple)
        {
            var expected = reference.GetProperty(field).GetDouble();
            var tolerance = multiple * (field == "logLikelihood" ? 1e-9 : 1e-6);
            Assert.True(Math.Abs(expected - actual) <= tolerance,
                $"{name}, {field}: {engine} gives {expected:R}, {other} gives {actual:R}. Tolerance {tolerance:E1}.");
        }
    }

    [Fact]
    public void WithFourTrialsPerPersonLaplaceUnderestimatesTheLogLikelihood()
    {
        var entry = ReferenceFile.Find(s_data, "factory");
        var integrated = entry.GetProperty("integratedLogLikelihood").GetDouble();
        var quadrature = ReferenceFile.Find(s_julia, "factory").GetProperty("integratedLogLikelihood").GetDouble();
        Assert.InRange(Math.Abs(integrated - quadrature), 0, 1e-9);
        var error = entry.GetProperty("laplaceError").GetDouble();
        Assert.Equal(entry.GetProperty("glmmTMB").GetProperty("logLikelihood").GetDouble() - integrated, error, 10);
        Assert.InRange(error, -0.10, -0.09);
    }

    private static RegressionSpec Model(JsonElement data, int participants, int trials, int successes)
    {
        // Expand each count into individual Bernoulli observations. Grouped binomial counts would change the
        // likelihood by a combinatorial factor.
        var groups = new int[participants * trials];
        var x = new double[groups.Length];
        var y = new int[groups.Length];
        var failures0 = Counts("failures0");
        var successes0 = Counts("successes0");
        var failures1 = Counts("failures1");
        var successes1 = Counts("successes1");
        var row = 0;
        for (var group = 0; group < participants; group++)
        {
            Add(failures0[group], 0, 0);
            Add(successes0[group], 0, 1);
            Add(failures1[group], 1, 0);
            Add(successes1[group], 1, 1);
            Assert.Equal((group + 1) * trials, row);

            void Add(int count, int predictor, int outcome)
            {
                groups.AsSpan(row, count).Fill(group);
                x.AsSpan(row, count).Fill(predictor);
                y.AsSpan(row, count).Fill(outcome);
                row += count;
            }
        }

        Assert.Equal(successes, y.Sum());
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var subjects = GroupIndex.Create(Series.Create(groups, name: "subject"), [.. Enumerable.Range(0, participants)]);
        return new RegressionSpec(design, Response.Bernoulli(y), Link.Logit)
            .WithVarying(subjects, new DesignMatrixBuilder(row).Intercept().Build());

        int[] Counts(string field)
        {
            var counts = data.GetProperty(field).Deserialize<int[]>()!;
            Assert.Equal(participants, counts.Length);
            Assert.All(counts, count => Assert.InRange(count, 0, trials));
            return counts;
        }
    }
}
