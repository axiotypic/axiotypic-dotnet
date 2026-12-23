// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>The C# half of a check that a fit saved in one language gives the same results in the other.</summary>
/// <remarks>
/// The F# test project starts each test here in a new process, and gives both languages one folder. The files in it are
/// <c>*.fit</c>, and <c>*.bits</c> for the predictions, intervals and tests of the fit before it was saved.
/// Run alone, each test uses its own folder and does both halves.
/// </remarks>
public sealed class FitExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_FIT_EXCHANGE";

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(6, Directory.GetFiles(folder).Length);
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

        void Write<TFit>(string name, TFit fit, Func<TFit, byte[]> bits) where TFit : RegressionFit
        {
            Assert.Equal(FitStatus.Success, fit.Status);
            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), bits(fit));
            using var file = File.Create(Path.Combine(folder, name + ".fit"));
            fit.Save(file);
        }
    }

    private static DesignMatrix NewRows(RegressionFit fit) => fit.Schema.Transform(new ReadOnlyDataFrame(
    [
        ReadOnlySeries.Create([1 / 3d, -0.0, double.NaN, 40], name: "x"),
        ReadOnlySeries.Create(["C", "b", "a", "A"], name: "k"),
    ]));

    // Predictions, then the test of each coefficient, then the joint test of the category.
    private static byte[] GaussianBits(GaussianFit fit)
    {
        var rows = NewRows(fit);
        PredictionInterval[] intervals = [.. fit.GetConfidenceIntervals(rows), .. fit.GetPredictionIntervals(rows, level: 0.8)];
        var tests = Enumerable.Range(0, fit.Rank).Select(fit.GetCoefficientTest);
        return Bytes([.. fit.PredictMean(rows), .. intervals.SelectMany(item => new[] { item.Mean, item.Lower, item.Upper }),
            .. tests.SelectMany(test => new[] { test.Estimate, test.StandardError, test.Statistic, test.PValue }), .. Joint(fit)]);
    }

    private static byte[] CountBits(CountFit fit)
    {
        var offset = fit is PoissonFit ? Offset.LogExposure([1d, 2, 3, 0.5]) : null;
        var tests = Enumerable.Range(0, fit.Rank).Select(fit.GetCoefficientTest);
        return Bytes([.. fit.PredictMean(NewRows(fit), offset), .. tests.SelectMany(test =>
        {
            var (lower, upper) = test.GetConfidenceInterval();
            return new[] { test.Estimate, test.StandardError, test.Statistic, test.PValue, lower, upper };
        }), .. Joint(fit)]);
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
