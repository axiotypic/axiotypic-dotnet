// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Formulas;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

/// <summary>
/// Compares fits to six published datasets with R's glm. <c>real_data.R</c> writes the data and the results, and
/// <c>ReferenceValues/README.md</c> gives the sources and the reason for the tolerance.
/// </summary>
public sealed class RealDataTests
{
    // The unit is the standard error for a coefficient or a standard error, and the size of the value for the deviance
    // and the log likelihood. glm agreed with a fit to 50 digits within 5.1e-14 of these units when this was set, and
    // real_data.R allows 5e-13 between platforms.
    private const double Tolerance = 5e-12;

    private static readonly JsonElement s_cases = ReferenceFile.Load("real_data.json").GetProperty("cases");

    // The tests take these from here and not from the file, so that they fail if the file loses a dataset, a row or a
    // coefficient.
    private static readonly Dictionary<string, Dataset> s_datasets = new()
    {
        ["smallpoxHampstead"] = new(HampsteadModel, TableRows: 8, Observations: 8,
            ["(Intercept)", "sexfemale", "vaccinatedyes", "ageolder", "vaccinatedyes:ageolder"]),
        ["typhoidOfficers"] = new(TyphoidModel, TableRows: 17, Observations: 187,
            ["(Intercept)", "inoculatedonce", "inoculatedtwice", "age"]),
        ["smallpoxIndia"] = new(IndiaModel, TableRows: 15, Observations: 15, ["(Intercept)", "year"]),
        ["smallpoxEgypt"] = new(EgyptModel, TableRows: 8, Observations: 8, ["(Intercept)", "I(year - 1882)"]),
        ["yeastCells"] = new(YeastModel, TableRows: 36, Observations: 1600,
            ["(Intercept)", "distributionII", "distributionIII", "distributionIV"]),
        ["alphaParticles"] = new(AlphaModel, TableRows: 60, Observations: 60,
            ["(Intercept)", "experimentII", "experimentIII", "experimentIV", "particles",
                "experimentII:particles", "experimentIII:particles", "experimentIV:particles"]),
    };

    public static TheoryData<string> Names => [.. s_datasets.Keys];

    [Fact]
    public void TheFileHasEachDatasetOnce()
    {
        Assert.Equal(s_datasets.Keys, s_cases.EnumerateArray().Select(e => e.GetProperty("name").GetString()!));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void EachDatasetHasASourceAndEveryRow(string name)
    {
        var entry = ReferenceFile.Find(s_cases, name);
        foreach (var field in (string[])["citation", "doi", "scan", "retrieved", "license"])
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty("source").GetProperty(field).GetString()));
        }

        Assert.All(entry.GetProperty("data").EnumerateObject(),
            column => Assert.Equal(s_datasets[name].TableRows, column.Value.GetArrayLength()));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void TheFitMatchesRGlm(string name)
    {
        var (model, _, observations, terms) = s_datasets[name];
        var entry = ReferenceFile.Find(s_cases, name);
        Assert.Equal(terms, Strings(entry.GetProperty("terms")));

        var fit = GeneralizedLinearModel.Fit(model(entry.GetProperty("data")),
            TestContext.Current.CancellationToken).GetFitOrThrow();
        Assert.Equal(observations, fit.ObservationCount);
        Assert.Equal(terms.Length, fit.Rank);

        var coefficients = ReferenceFile.Doubles(entry.GetProperty("coefficients"));
        var errors = ReferenceFile.Doubles(entry.GetProperty("standardErrors"));
        Assert.Equal(terms.Length, coefficients.Length);
        Assert.Equal(terms.Length, errors.Length);
        Assert.Equal(terms.Length, fit.Coefficients.AsReadOnlySpan().Length);
        for (var i = 0; i < terms.Length; i++)
        {
            Check($"coefficient of {terms[i]}", coefficients[i], fit.Coefficients[i], errors[i]);
            Check($"standard error of {terms[i]}", errors[i], Math.Sqrt(fit.Covariance[i, i]), errors[i]);
        }

        var deviance = entry.GetProperty("deviance").GetDouble();
        var logLikelihood = entry.GetProperty("logLikelihood").GetDouble();
        Check("deviance", deviance, fit.Deviance, Math.Abs(deviance));
        Check("log likelihood", logLikelihood, fit.LogLikelihood, Math.Abs(logLikelihood));

        void Check(string result, double expected, double actual, double unit)
        {
            // The unit comes from the file. A negative one would let any difference pass.
            Assert.True(double.IsFinite(unit) && unit > 0, $"{name}, {result}: the unit is {unit:R}.");
            var difference = Math.Abs(actual - expected) / unit;
            Assert.True(difference <= Tolerance, $"{name}, {result}: R gives {expected:R}, got {actual:R}. "
                + $"The difference is {difference:E1} units, and the tolerance is {Tolerance:E1}.");
        }
    }

    private static RegressionSpec HampsteadModel(JsonElement data)
    {
        var sex = Factor(data, "sex", ["male", "female"]);
        var vaccinated = Factor(data, "vaccinated", ["no", "yes"]);
        var age = Factor(data, "age", ["younger", "older"]);
        return Binomial(Integers(data, "deaths"), Integers(data, "cases"))
            .On(Intercept + sex + vaccinated * age);
    }

    private static RegressionSpec TyphoidModel(JsonElement data)
    {
        // One row for each officer, with the cases first in each group.
        var officers = Column<int>(data, "officers");
        var cases = Column<int>(data, "cases");
        var inoculated = Factor(data, "inoculated", ["never", "once", "twice"], officers);
        var age = Series.Create(Repeat(Column<double>(data, "age"), officers), name: "age");
        var attacked = Series.Create(
            officers.SelectMany((n, group) => Enumerable.Range(0, n).Select(i => i < cases[group] ? 1 : 0)).ToArray(),
            name: "attacked");
        return Bernoulli(attacked).On(Intercept + inoculated + age);
    }

    private static RegressionSpec IndiaModel(JsonElement data)
    {
        var year = Series.Create(Column<double>(data, "year"), name: "year");
        return Binomial(Integers(data, "deaths"), Integers(data, "cases")).On(Intercept + year);
    }

    private static RegressionSpec EgyptModel(JsonElement data)
    {
        var year = Series.Create(Array.ConvertAll(Column<double>(data, "year"), y => y - 1882), name: "year");
        return Poisson(Integers(data, "admissions"))
            .On(Intercept + year, offset: Offset.LogExposure(Column<double>(data, "strength")));
    }

    private static RegressionSpec YeastModel(JsonElement data)
    {
        // One row for each square of the slide.
        var squares = Column<int>(data, "squares");
        var distribution = Factor(data, "distribution", ["I", "II", "III", "IV"], squares);
        var cells = Series.Create(Repeat(Column<int>(data, "cells"), squares), name: "cells");
        return Poisson(cells).On(Intercept + distribution);
    }

    private static RegressionSpec AlphaModel(JsonElement data)
    {
        // The 60 cells are the frequencies of one table, not independent observations. This fit checks the arithmetic of
        // the library. It is not a model of the experiment. The offset is minus the log of the factorial of the number
        // of particles.
        var particles = Column<double>(data, "particles");
        var offset = Array.ConvertAll(particles, k => -Enumerable.Range(1, (int)k).Sum(i => Math.Log(i)));
        var experiment = Factor(data, "experiment", ["I", "II", "III", "IV"]);
        return Poisson(Integers(data, "intervals")).On(
            Intercept + experiment * Continuous(Series.Create(particles, name: "particles")),
            offset: Offset.Fixed(offset));
    }

    /// <summary>Reads a factor. The first level is the reference, as it is in R.</summary>
    private static SeriesEffect Factor(JsonElement data, string name, string[] levels, int[]? counts = null)
    {
        var values = Strings(data.GetProperty(name));
        // Without explicit levels, the design would sort them.
        return Categorical(Series.Create(counts is null ? values : Repeat(values, counts), name: name), levels: levels);
    }

    private static Series<int> Integers(JsonElement data, string name) =>
        Series.Create(Column<int>(data, name), name: name);

    private static T[] Column<T>(JsonElement data, string name) => data.GetProperty(name).Deserialize<T[]>()!;

    private static string[] Strings(JsonElement array) => array.Deserialize<string[]>()!;

    private static T[] Repeat<T>(T[] values, int[] counts) =>
        [.. values.Zip(counts).SelectMany(pair => Enumerable.Repeat(pair.First, pair.Second))];

    private sealed record Dataset(Func<JsonElement, RegressionSpec> Model, int TableRows, int Observations,
        string[] Terms);
}
