// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The C# half of a check that a fit saved in one language gives the same results in the other.</summary>
/// <remarks>
/// The F# test project starts each test here in a new process, and gives both languages one folder. The files in it are
/// <c>*.fit</c>, and <c>*.bits</c> for the predictions, intervals and tests of the fit before it was saved. Each fit also
/// gives a small predictor, <c>*.predictor</c>, and <c>*.means</c> for what the fit predicts.
/// Run alone, each test uses its own folder and <see cref="Load"/> writes the files before reading them.
/// </remarks>
public sealed class FitExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_FIT_EXCHANGE";

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(20, Directory.GetFiles(folder).Length);
    });

    [Fact]
    public void Load() => InFolder(folder =>
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is null)
        {
            SaveAll(folder);
        }

        Check<GaussianFit>("gaussian", GaussianBits);
        Check<BinomialFit>("binomial", CountBits);
        Check<PoissonFit>("poisson", CountBits);
        CheckMixed("mixedGaussian");
        CheckMixed("mixedPoisson");

        foreach (var name in (ReadOnlySpan<string>)["gaussian", "binomial", "poisson", "mixedGaussian", "mixedPoisson"])
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".predictor"));
            var predictor = RegressionPredictor.Load(file);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".means")), Bytes(predictor.Predict(NewRows)));
        }

        void CheckMixed(string name)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".fit"));
            var fit = GeneralizedLinearMixedModel.Load(file);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), MixedBits(fit));
            var error = Assert.Throws<InvalidOperationException>(() => ParametricBootstrapTest.Compare(fit, fit, 10, seed: 1));
            Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal);
        }

        void Check<TFit>(string name, Func<TFit, byte[]> bits) where TFit : RegressionFit
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".fit"));
            var fit = GeneralizedLinearModel.Load<TFit>(file);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), bits(fit));
            var error = Assert.Throws<InvalidOperationException>(() => PairsBootstrap.ConfidenceIntervals(fit, 10, seed: 1));
            Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal);
        }
    });

    private static void SaveAll(string folder)
    {
        double[] x = [0.1, 0.2, 0.7, 1.3, 1.9, 2.2, 2.9, 3.1, 3.3];
        var categories = CategorySet.Create(new HashSet<string>(["a", "b", "c"], StringComparer.OrdinalIgnoreCase));
        var k = Series.Create(["a", "b", "A", "c", "B", "a", "C", "b", "c"], name: "k", categories: categories);
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("x", x, Center.Mean, Scale.SampleStandardDeviation)
            .Categorical(k, Coding.Treatment("b"), ["c", "b", "a"]).Build();
        Write("gaussian", GeneralizedLinearModel.FitGaussian(new RegressionSpec(design,
            Response.Gaussian([2.1, 2.8, 3.0, 2.3, 3.1, 3.9, 2.4, 3.6, 4.1]), Link.Identity)), GaussianBits);
        Write("binomial", GeneralizedLinearModel.FitBinomial(new RegressionSpec(design,
            Response.Binomial([2, 3, 4, 3, 5, 7, 4, 6, 8], 10), Link.Logit)), CountBits);
        Write("poisson", GeneralizedLinearModel.FitPoisson(new RegressionSpec(design,
            Response.Poisson([0, 2, 4, 3, 1, 5, 7, 10, 6]), Link.Log, Offset.LogExposure([1d, 2, 1, 1, 1, 2, 2, 1, 3]))), CountBits);

        // Eight schools with five rows each. No row has the school "s8".
        const int Rows = 40;
        double[] time = [.. Enumerable.Range(0, Rows).Select(i => (double)(i % 5))];
        double[] eta = [.. Enumerable.Range(0, Rows).Select(i => (0.3 * time[i]) + Math.Sin(1.7 * (i / 5)) +
            (0.4 * time[i] * Math.Cos(2.1 * (i / 5))) + (0.5 * Math.Sin(12.9898 * i)))];
        var schools = GroupIndex.Create(Series.Create([.. Enumerable.Range(0, Rows).Select(i => "s" + (i / 5))], name: "school"),
            [.. Enumerable.Range(0, 9).Select(g => "s" + g)]);
        var line = new DesignMatrixBuilder().Intercept().Continuous("time", time, Center.Mean).Build();
        WriteMixed("mixedGaussian", new RegressionSpec(line, Response.Gaussian(eta), Link.Identity).WithVarying(schools, line), true);
        WriteMixed("mixedPoisson", new RegressionSpec(line, Response.Poisson([.. eta.Select(v => (int)(3 * Math.Exp(v)))]), Link.Log)
            .WithVarying(schools, line, Covariance.Diagonal), false);

        void WriteMixed(string name, RegressionSpec spec, bool includeKenwardRoger)
        {
            var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), MixedBits(fit));
            using var file = File.Create(Path.Combine(folder, name + ".fit"));
            fit.Save(file, includeKenwardRoger: includeKenwardRoger);
            var schools = fit.Varying[0];
            var mapped = schools.ForRows(schools.Schema.Transform(NewRows), ((GroupIndex<string>)schools.Groups).Map(NewRows.Column<string>("school").AsReadOnlySpan()));
            WritePredictor(name, fit.ToPredictor(), fit.PredictMean(fit.Schema.Transform(NewRows), [mapped]));
        }

        void Write<TFit>(string name, FitResult<TFit> result, Func<TFit, byte[]> bits) where TFit : RegressionFit
        {
            var fit = result.GetFitOrThrow();
            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits(fit));
            using var file = File.Create(Path.Combine(folder, name + ".fit"));
            fit.Save(file);
            var offset = fit is PoissonFit ? Offset.LogExposure(NewRows.Column<double>("exposure")) : null;
            WritePredictor(name, fit.ToPredictor(), fit.PredictMean(fit.Schema.Transform(NewRows), offset));
        }

        void WritePredictor(string name, RegressionPredictor predictor, double[] means)
        {
            File.WriteAllBytes(Path.Combine(folder, name + ".means"), Bytes(means));
            using var file = File.Create(Path.Combine(folder, name + ".predictor"));
            predictor.Save(file);
        }
    }

    private static ReadOnlyDataFrame NewRows { get; } =
    [
        ReadOnlySeries.Create([1 / 3d, -0.0, double.NaN, 40], name: "x"),
        ReadOnlySeries.Create(["C", "b", "a", "A"], name: "k"),
        ReadOnlySeries.Create([1d, 2, 3, 0.5], name: "exposure"),
        ReadOnlySeries.Create([1 / 3d, 40, double.NaN, 2], name: "time"),
        ReadOnlySeries.Create(["s7", "s0", "s1", "s8"], name: "school"),
    ];

    // Predictions, then the test of each coefficient, then the joint test of the category.
    private static byte[] GaussianBits(GaussianFit fit)
    {
        var rows = fit.Schema.Transform(NewRows);
        FittedInterval[] intervals = [.. fit.GetConfidenceIntervals(rows), .. fit.GetPredictionIntervals(rows, level: 0.8)];
        var tests = Enumerable.Range(0, fit.Rank).Select(fit.GetCoefficientTest);
        return Bytes([.. fit.PredictMean(rows), .. intervals.SelectMany(item => new[] { item.Mean, item.Lower, item.Upper }),
            .. tests.SelectMany(test => new[] { test.Estimate, test.StandardError, test.Statistic, test.PValue }), .. Joint(fit)]);
    }

    private static byte[] CountBits(CountFit fit)
    {
        var offset = fit is PoissonFit ? Offset.LogExposure([1d, 2, 3, 0.5]) : null;
        var tests = Enumerable.Range(0, fit.Rank).Select(fit.GetCoefficientTest);
        var rows = fit.Schema.Transform(NewRows);
        var intervals = fit.GetConfidenceIntervals(rows, offset, level: 0.9);
        return Bytes([.. fit.PredictMean(rows, offset), .. intervals.SelectMany(item => new[] { item.Mean, item.Lower, item.Upper }), .. tests.SelectMany(test =>
        {
            var (lower, upper) = test.GetConfidenceInterval();
            return new[] { test.Estimate, test.StandardError, test.Statistic, test.PValue, lower, upper };
        }), .. Joint(fit)]);
    }

    // Predictions for known groups and for the population, then the tests of the slope if the fit is Gaussian.
    private static byte[] MixedBits(MixedModelFit fit)
    {
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1 / 3d, 40, 2], name: "time")];
        var rows = fit.Schema.Transform(frame);
        var schools = fit.Varying[0];
        var mapped = schools.ForRows(schools.Schema.Transform(frame), ((GroupIndex<string>)schools.Groups).Map(["s7", "s0", "s8"]));
        double[] values = [.. fit.PredictMean(rows, [mapped]), .. fit.PredictPopulationMean(rows), fit.Dispersion, fit.LogLikelihood];
        if (fit.Method == MixedModelMethod.Laplace)
        {
            return Bytes(values);
        }

        var test = fit.GetCoefficientTest(1);
        var (lower, upper) = test.GetConfidenceInterval();
        var adjusted = fit.KenwardRoger.GetCoefficientTest(1);
        return Bytes([.. values, test.Estimate, test.StandardError, test.DegreesOfFreedom, test.PValue, lower, upper,
            adjusted.StandardError, adjusted.DegreesOfFreedom, adjusted.PValue]);
    }

    private static double[] Joint(RegressionFit fit)
    {
        var test = fit.WaldTest(Contrast.ForTerm(fit.Schema.Term("k")).EqualTo());
        return [test.Statistic, test.PValue, fit.DegreesOfFreedom, fit.Deviance, fit.LogLikelihood];
    }

    private static byte[] Bytes(double[] values) => [.. values.SelectMany(BitConverter.GetBytes)];

    private static void InFolder(Action<string> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(shared);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-fit-");
        try
        {
            test(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
