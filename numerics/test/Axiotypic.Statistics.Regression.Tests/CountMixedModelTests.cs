// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Formulas;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks Poisson mixed models against glmmTMB and MixedModels.jl on two published tables.</summary>
public sealed class CountMixedModelTests
{
    private static readonly JsonElement s_tables = ReferenceFile.Load("real_data.json").GetProperty("cases");

    [Fact]
    public void DeathCountsMatchBothEnginesWithTheNumberOfCasesAsExposure()
    {
        const string Name = "smallpoxHampstead";
        var table = ReferenceFile.Find(s_tables, Name).GetProperty("data");
        var deaths = Series.Create(Column<int>(table, "deaths"), name: "deaths");
        var vaccinated = Categorical(Series.Create(Column<string>(table, "vaccinated"), name: "vaccinated"),
            levels: ["no", "yes"]);
        var strata = Column<string>(table, "sex").Zip(Column<string>(table, "age"),
            (sex, age) => $"{sex} {age}").ToArray();
        var spec = Poisson(deaths).On(Intercept + vaccinated + RandomIntercept(strata),
            offset: Offset.LogExposure(Column<double>(table, "cases")));

        CheckFit(Name, spec, observations: 8);
    }

    [Fact]
    public void ParticleCountsMatchBothEnginesWithSmallPositiveVarianceBetweenExperiments()
    {
        const string Name = "alphaParticles";
        var table = ReferenceFile.Find(s_tables, Name).GetProperty("data");
        // Restore one count per interval, including the intervals with no particles.
        var intervals = Column<int>(table, "intervals");
        var particles = Series.Create(Expand(Column<int>(table, "particles"), intervals), name: "particles");
        var experiments = Expand(Column<string>(table, "experiment"), intervals);
        var spec = Poisson(particles).On(Intercept + RandomIntercept(experiments));

        var fit = CheckFit(Name, spec, observations: 2608);
        Assert.InRange(fit.Varying[0].Covariance[0, 0], 0.0004, 0.0005);
    }

    private static MixedModelFit CheckFit(string name, RegressionSpec spec, int observations)
    {
        var reference = ModelReference.CountMixed(name);
        // Require the engines to agree before testing the library. The limits in count_mixed.R come from the
        // precision of the two fits. Allow ten times those limits for a third optimizer.
        Check("glmmTMB", reference.Vector("mixedModels.coefficients"), reference.Number("mixedModels.variance"),
            reference.Vector("mixedModels.modes"), reference.Number("mixedModels.logLikelihood"), 1);

        var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
        Assert.Equal(MixedModelMethod.Laplace, fit.Method);
        Assert.Equal(observations, fit.ObservationCount);
        Assert.False(fit.IsSingular);
        var effects = Assert.Single(fit.Varying);
        Assert.Equal(4, effects.Groups.Count);
        double[] modes = [.. Enumerable.Range(0, effects.Groups.Count).Select(i => effects.Modes[i, 0])];
        foreach (var engine in (string[])["glmmTMB", "mixedModels"])
        {
            Check(engine, fit.Coefficients.AsReadOnlySpan(), effects.Covariance[0, 0], modes, fit.LogLikelihood, 10);
        }

        // glmmTMB takes second derivatives. MixedModels.jl takes the variance as known.
        Assert.Equal(MixedCovarianceMethod.Curvature, fit.CovarianceMethod);
        reference.CheckMatrix("glmmTMB.covariance", fit.Covariance, 2e-7);
        return fit;

        void Check(string engine, ReadOnlySpan<double> coefficients, double variance, ReadOnlySpan<double> modes,
            double logLikelihood, double factor)
        {
            reference.CheckVector($"{engine}.coefficients", coefficients, factor * 1e-6);
            reference.Check($"{engine}.variance", variance, factor * 2e-8);
            reference.CheckVector($"{engine}.modes", modes, factor * 1e-6);
            reference.Check($"{engine}.logLikelihood", logLikelihood, factor * 1e-9);
        }
    }

    // Match the order of the group modes in both references.
    private static SeriesTerms RandomIntercept(string[] keys) =>
        Varying(Intercept, Series.Create(keys, name: "group"), levels: [.. keys.Distinct()]);

    private static T[] Column<T>(JsonElement table, string name) => table.GetProperty(name).Deserialize<T[]>()!;

    private static T[] Expand<T>(T[] values, int[] counts) =>
        [.. values.Zip(counts).SelectMany(pair => Enumerable.Repeat(pair.First, pair.Second))];
}
