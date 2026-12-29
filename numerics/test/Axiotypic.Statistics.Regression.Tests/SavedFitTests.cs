// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Regression;

public sealed class SavedFitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const string Schema =
        """{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[""" +
        """{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}],"terms":[[0]],"columns":["Intercept","x"]}""";

    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string VersionOneCount =
        """{"format":"axiotypic.regression-fit","version":1,"family":"poisson","link":"log","offset":"logExposure","observations":8""" +
        ""","iterations":5,"degreesOfFreedom":6,"deviance":3.5,"logLikelihood":-12.25""" +
        ""","coefficients":{"array":"coefficients"},"covariance":{"array":"covariance"},"covarianceFactor":{"array":"covarianceFactor"}""" +
        $$""","schema":{{Schema}}}""";

    private const string VersionOneGaussian =
        """{"format":"axiotypic.regression-fit","version":1,"family":"gaussian","link":"identity","observations":6""" +
        ""","iterations":0,"degreesOfFreedom":4,"deviance":16,"logLikelihood":-11.5""" +
        ""","residualVariance":4,"residualNorm":1,"residualExponent":2,"coefficients":{"array":"coefficients"},"covariance":{"array":"covariance"}""" +
        ""","solver":{"responseOrigin":3,"responseExponent":1,"weights":{"array":"weights"},"origins":{"array":"origins"}""" +
        ""","exponents":{"array":"exponents"},"rSquared":0.75,"fStatistic":12,"covarianceFactor":{"array":"covarianceFactor"}""" +
        ""","standardErrors":{"array":"standardErrors"},"statistics":{"array":"statistics"}}""" +
        $$""","schema":{{Schema}}}""";

    private static Dictionary<string, (Array Values, int[] Shape)> CountArrays() => new()
    {
        ["coefficients"] = (new[] { 0.5, 2 }, [2]),
        ["covariance"] = (new[] { 1d, 1, 1, 5 }, [2, 2]),
        ["covarianceFactor"] = (new[] { 1d, 0, 1, 2 }, [2, 2]),
    };

    // The prediction at x is 2 (3 + 1 + 0.5 (x / 2 - 1)), which is 7 + 0.5 x. The residual norm is 1 times 2 squared
    // and the standard deviation is 2. The factor rows are [2 (1 - 0.5), -2] for the intercept and [0.5, 1] for x.
    private static Dictionary<string, (Array Values, int[] Shape)> GaussianArrays() => new()
    {
        ["coefficients"] = (new[] { 7, 0.5 }, [2]),
        ["covariance"] = (new[] { 5, -1.5, -1.5, 1.25 }, [2, 2]),
        ["weights"] = (new[] { 1, 0.5 }, [2]),
        ["origins"] = (new[] { 0d, 1 }, [2]),
        ["covarianceFactor"] = (new[] { 1, 0, 0.5, 1 }, [2, 2]),
        ["standardErrors"] = (new[] { 2.23606797749979, 1.118033988749895 }, [2]),
        ["statistics"] = (new[] { 3.1304951684997055, 0.4472135954999579 }, [2]),
        ["exponents"] = (new[] { 0, 1 }, [2]),
    };

    [Fact]
    public void ACountFileHasTheDocumentedText()
    {
        // Later versions have the same fields for a fit like this one, and a loaded fit saves as the newest version.
        var fit = Load<PoissonFit>(Wrap(VersionOneCount, CountArrays()));
        var newest = Wrap(Newest(VersionOneCount), CountArrays());
        Assert.Equal(newest, Save(fit));
        Assert.Equal(newest, Save(Load<PoissonFit>(newest)));
        Assert.Equal((8, 5, 2, 6), (fit.ObservationCount, fit.Iterations, fit.Rank, fit.DegreesOfFreedom));
        Assert.Equal((3.5, -12.25), (fit.Deviance, fit.LogLikelihood));
        Assert.Equal((SavedTrainingData.None, false), (fit.TrainingData, fit.HasTrainingRows));
        Assert.Equal(Math.Exp(4.5) * 2, fit.PredictMean(Rows(fit, 2), Offset.LogExposure([2d]))[0], 1e-12);
        var test = fit.GetCoefficientTest(1);
        Assert.Equal((2, Math.Sqrt(5)), (test.Estimate, test.StandardError));
        Assert.Equal(5, fit.Covariance[1, 1]);
    }

    [Fact]
    public void AGaussianFileHasTheDocumentedText()
    {
        var fit = Load<GaussianFit>(Wrap(VersionOneGaussian, GaussianArrays()));
        var newest = Wrap(Newest(VersionOneGaussian), GaussianArrays());
        Assert.Equal(newest, Save(fit));
        Assert.Equal(newest, Save(Load<GaussianFit>(newest)));
        Assert.Equal((4, 2, 16, -11.5), (fit.ResidualVariance, fit.ResidualStandardDeviation, fit.ResidualSumOfSquares, fit.LogLikelihood));
        Assert.Equal([12d], fit.PredictMean(Rows(fit, 10)));
        var estimate = fit.Estimate(Contrast.Stack([.. fit.Schema.Columns.Select(Contrast.ForColumn)]));
        Assert.Equal(-1.5, estimate.Covariance[0, 1]);
        Assert.Equal(5, estimate.Covariance[0, 0], 1e-14); // The square of a rounded root.
        Assert.Equal(1.25, estimate.Covariance[1, 1], 1e-14);
        Assert.Equal(0.4472135954999579, fit.GetCoefficientTest(1).Statistic);
        Assert.Equal((12, 1, 4), (fit.OverallTest!.Value.Statistic, fit.OverallTest.Value.NumeratorDegreesOfFreedom, fit.OverallTest.Value.DenominatorDegreesOfFreedom));
    }

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        // Only a Gaussian mixed fit keeps values from its rows.
        Check(1, SavedTrainingData.None, File.ReadAllBytes(Path.Combine("SavedFits", "gaussian.v1.fit")));
        Check(2, SavedTrainingData.Derived, File.ReadAllBytes(Path.Combine("SavedFits", "mixed.v2.fit")));
        Check(3, SavedTrainingData.None, File.ReadAllBytes(Path.Combine("SavedFits", "counts.v3.fit")));
        Check(4, SavedTrainingData.None, File.ReadAllBytes(Path.Combine("SavedFits", "counts.v4.fit")));
        Check(5, SavedTrainingData.None, Save(FitExamples.All["poisson"]()));

        static void Check(int version, SavedTrainingData trainingData, byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            var info = SavedFileInfo.Read(stream);
            Assert.Equal(("axiotypic.regression-fit", version, trainingData, bytes.Length),
                (info.Format, info.Version, info.TrainingData, info.Length));
        }
    }

    // The library wrote these files while version 1 was the newest. Every later version of the library must read them.
    [Fact]
    public void FilesOfVersionOneStillLoad()
    {
        // Three observations of 1, 4 and 4 after the offsets, at x = -1, 0 and 1. The line is 3 + 1.5 x with a residual
        // sum of squares of 1.5 and one degree of freedom.
        var gaussian = Load<GaussianFit>(File.ReadAllBytes(Path.Combine("SavedFits", "gaussian.v1.fit")));
        Assert.Equal(6, gaussian.PredictMean(Rows(gaussian, 2), Offset.Fixed([0d]))[0], 1e-12);
        Assert.Equal(1.5, gaussian.ResidualVariance, 1e-12);
        Assert.Equal(3.5, Math.Pow(gaussian.Estimate(Contrast.Linear(gaussian.Schema, [1, 2]))[0].StandardError, 2), 1e-12);
        var slope = gaussian.GetCoefficientTest(1);
        Assert.Equal((1.5, Math.Sqrt(3)), (slope.Estimate, slope.Statistic), Within(1e-12));

        // ReferenceValues/linear_models.R fits the same counts.
        var poisson = Load<PoissonFit>(File.ReadAllBytes(Path.Combine("SavedFits", "poisson.v1.fit")));
        Assert.False(gaussian.HasTrainingRows || poisson.HasTrainingRows);
        var reference = ModelReference.Linear("poisson");
        reference.CheckVector("coefficients", poisson.Coefficients.AsReadOnlySpan(), 1e-9);
        reference.CheckMatrix("covariance", poisson.Covariance, 1e-8);
        reference.Check("deviance", poisson.Deviance, 1e-9);
        reference.Check("wald.pValue", poisson.WaldTest(Contrast.ForTerm(poisson.Schema.Term("g")).EqualTo()).PValue, 1e-7);

        static IEqualityComparer<(double, double)> Within(double tolerance) =>
            EqualityComparer<(double, double)>.Create((a, b) => Math.Abs(a.Item1 - b.Item1) <= tolerance && Math.Abs(a.Item2 - b.Item2) <= tolerance);
    }

    public static TheoryData<string> Examples => [.. FitExamples.All.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public void AReloadedFitKeepsEveryBit(string example)
    {
        var fit = FitExamples.All[example]();
        var bytes = Save(fit);
        using var forwardOnly = new ForwardOnlyStream(bytes);
        var loaded = GeneralizedLinearModel.Load<RegressionFit>(forwardOnly);
        Assert.Equal(fit.GetType(), loaded.GetType());
        Assert.Equal(bytes, Save(loaded));

        var expected = FitExamples.Results(fit);
        Assert.True(expected.Count > 25);
        Assert.Equal(expected, FitExamples.Results(loaded));
    }

    [Fact]
    public void TheExamplesReachEveryBranchOfTheFormat()
    {
        Assert.Contains("smallWeights", ContentText(Save(FitExamples.All["split response"]())), StringComparison.Ordinal);
        Assert.DoesNotContain("solver", ContentText(Save(FitExamples.All["intercept"]())), StringComparison.Ordinal);
        Assert.DoesNotContain("covarianceFactor", ContentText(Save(FitExamples.All["saturated"]())), StringComparison.Ordinal);
        Assert.Contains("\"residualVariance\":\"NaN\"", ContentText(Save(FitExamples.All["saturated"]())), StringComparison.Ordinal);
        Assert.Contains("\"logLikelihood\":\"Infinity\"", ContentText(Save(FitExamples.All["perfect"]())), StringComparison.Ordinal);
        Assert.Contains("\"offset\":\"logExposure\"", ContentText(Save(FitExamples.All["poisson"]())), StringComparison.Ordinal);
        Assert.Contains("\"offset\":\"fixed\"", ContentText(Save(FitExamples.All["gaussian"]())), StringComparison.Ordinal);
        Assert.True(double.IsInfinity(FitExamples.All["covariance out of range"]().Covariance[1, 1]));

        // The solver's statistic is more accurate than the ratio of the two rounded numbers beside it.
        var small = ((GaussianFit)FitExamples.All["slope below the normal range"]()).GetCoefficientTest(1);
        Assert.NotEqual(small.Estimate / small.StandardError, small.Statistic);
    }

    [Fact]
    public void OnlyTheDocumentedFieldsHoldNaNOrInfinity()
    {
        // The slope is zero, and its standard error is about 6e319.
        var flat = GeneralizedLinearModel.Fit(new RegressionSpec(
            new DesignMatrixBuilder().Continuous("x", [1e-320, -1e-320, 1e-320, -1e-320]).Build(),
                Response.Gaussian([1d, 1, -1, -1]), Link.Identity), Token).GetFitOrThrow();
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var fit in FitExamples.All.Values.Select(create => create()).Append(flat))
        {
            var bytes = Save(fit);
            Assert.Equal(bytes, Save(Load<RegressionFit>(bytes)));
            foreach (Match match in Regex.Matches(ContentText(bytes), "\"([A-Za-z]+)\":\"(NaN|-?Infinity)\""))
            {
                found.Add(match.Groups[1].Value + " " + match.Groups[2].Value);
            }

            var start = 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            using var header = JsonDocument.Parse(bytes.AsMemory(8, start - 8));
            foreach (var array in header.RootElement.EnumerateObject().Where(item => item.Name != "__metadata__" && item.Value.GetProperty("dtype").GetString() == "F64"))
            {
                var offsets = array.Value.GetProperty("data_offsets");
                for (var i = offsets[0].GetInt32(); i < offsets[1].GetInt32(); i += sizeof(double))
                {
                    var value = BinaryPrimitives.ReadDoubleLittleEndian(bytes.AsSpan(start + i));
                    if (!double.IsFinite(value))
                    {
                        found.Add(array.Name + " " + value.ToString(CultureInfo.InvariantCulture));
                    }
                }
            }
        }

        Assert.Equal(["covariance -Infinity", "covariance Infinity", "covariance NaN", "deviance Infinity", "fStatistic Infinity", "fStatistic NaN",
            "logLikelihood Infinity", "rSquared NaN", "residualVariance Infinity", "residualVariance NaN", "standardErrors Infinity",
            "statistics Infinity", "statistics NaN"], found);
    }

    [Theory]
    [InlineData("gaussian")]
    [InlineData("perfect")] // Without the rows, the lack of variance is not the first problem to report.
    [InlineData("saturated")]
    [InlineData("binomial")]
    [InlineData("poisson")]
    [InlineData("saturated poisson")]
    public void WhatNeedsTheTrainingRowsFailsWithANamedError(string example)
    {
        var fit = FitExamples.All[example]();
        var spec = fit.Specification;
        var reduced = GeneralizedLinearModel.Fit(spec.Without(spec.Design.Schema.Term("x")), Token).GetFitOrThrow();
        var loaded = Load<RegressionFit>(Save(fit));
        var small = Load<RegressionFit>(Save(reduced));
        Assert.Equal((true, true, false, false),
            (fit.HasTrainingRows, reduced.HasTrainingRows, loaded.HasTrainingRows, small.HasTrainingRows));

        Fails(() => loaded.Specification);
        Fails(() => loaded.FittedValues.Length);
        Fails(() => loaded.Residuals.Length);
        Fails(() => PairsBootstrap.ConfidenceIntervals(loaded, 10, seed: 1));
        Fails(() => PairsBootstrap.ConfidenceIntervals(loaded, 10, seed: 1, method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated));
        Fails(() => RegressionPermutationTest.Compare(small, spec, 10, seed: 1));
        foreach (var (a, b) in new[] { (small, fit), (reduced, loaded), (small, loaded) })
        {
            Fails(() => ParametricBootstrapTest.Compare(a, b, 10, seed: 1));
            if (a is GaussianFit first && b is GaussianFit second)
            {
                Fails(() => second.CompareNested(first));
            }
            else
            {
                Fails(() => LikelihoodRatioTest.Compare(a, b));
            }
        }

        if (loaded is CountFit count)
        {
            Fails(() => ScoreTest.Compare(small, spec));
            Fails(() => count.PearsonResiduals.Length);
            Fails(() => count.DevianceResiduals.Length);
            Fails(() => count.Leverage.Length);
        }
        else
        {
            Fails(() => RegressionPermutationTest.Compare(small, spec, 10, seed: 1, scheme: PermutationScheme.FreedmanLane));
        }

        static void Fails(Func<object> use) => Assert.StartsWith("TrainingDataRequired. ",
            Assert.Throws<InvalidOperationException>(use).Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void EveryValueForARowIsThereIfTheFitHasItsRows(string example)
    {
        // The value for the file is the same for both fits, so it cannot show which of them has the rows.
        var fit = FitExamples.All[example]();
        var loaded = Load<RegressionFit>(Save(fit));
        Assert.Equal((SavedTrainingData.None, SavedTrainingData.None), (fit.TrainingData, loaded.TrainingData));
        Assert.Equal((true, false), (fit.HasTrainingRows, loaded.HasTrainingRows));
        Assert.False(Load<RegressionFit>(Save(loaded)).HasTrainingRows);

        var rows = fit.ObservationCount;
        Assert.Equal((rows, rows, rows), (fit.Specification.Design.RowCount, fit.FittedValues.Length, fit.Residuals.Length));
        if (fit is CountFit count)
        {
            Assert.Equal((rows, rows, rows), (count.PearsonResiduals.Length, count.DevianceResiduals.Length, count.Leverage.Length));
        }
    }

    [Fact]
    public void AReloadedLineSaysThatItHasNoRows()
    {
        var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(
            new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 2, 3]).Build(), Response.Gaussian([3d, 4, 5]), Link.Identity)).GetFitOrThrow();
        var loaded = Load<GaussianFit>(Save(fit));
        Assert.Equal(3, CountResiduals(fit));
        Assert.Null(CountResiduals(loaded));
        Assert.Equal(6, loaded.PredictMean(Rows(loaded, 4))[0], 1e-12);
        Assert.Equal(fit.PredictMean(Rows(fit, 4)), loaded.PredictMean(Rows(loaded, 4)));

        static int? CountResiduals(RegressionFit fit) => fit.HasTrainingRows ? fit.Residuals.Length : null;
    }

    [Fact]
    public void AReloadedFitHasItsOwnSchema()
    {
        var fit = FitExamples.All["poisson"]();
        var loaded = Load<PoissonFit>(Save(fit));
        var rows = FitExamples.NewRows(loaded);
        Assert.Throws<ArgumentException>(() => loaded.Estimate(Contrast.ForColumn(fit.Schema.Columns[0])));
        Assert.Throws<ArgumentException>(() => loaded.PredictMean(FitExamples.NewRows(fit), Offset.LogExposure([1d, 1, 1])));

        // The rules for offsets are those of the training data.
        Assert.Throws<ArgumentException>(() => loaded.PredictMean(rows));
        Assert.Throws<ArgumentException>(() => loaded.PredictMean(rows, Offset.Fixed([1d, 1, 1])));
        Assert.Throws<ArgumentException>(() => loaded.PredictMean(rows, Offset.LogExposure([1d])));
        var plain = Load<BinomialFit>(Save(FitExamples.All["binomial"]()));
        Assert.Throws<ArgumentException>(() => plain.PredictMean(FitExamples.NewRows(plain), Offset.Fixed([1d, 1, 1])));
    }

    [Fact]
    public void WhatCannotBeSavedFailsBeforeTheFirstByte()
    {
        string[] keys = ["b", "a"];
        var k = Series.Create(["a", "b", "a", "b"], name: "k",
            categories: CategorySet.Create(new HashSet<string>(keys, StringComparer.InvariantCulture)));
        var fit = GeneralizedLinearModel.Fit(new RegressionSpec(
            new DesignMatrixBuilder().Intercept().Categorical(k, Coding.Treatment("a")).Build(),
                Response.Gaussian([1d, 2, 4, 3]), Link.Identity), Token).GetFitOrThrow();
        AssertRejected("UnsupportedComparer", fit, null);
        var gaussian = FitExamples.All["gaussian"]();
        AssertRejected("LimitExceeded", gaussian, new() { MaxColumns = 2 });
        AssertRejected("LimitExceeded", gaussian, new() { MaxFileBytes = 1000 });
        AssertRejected("LimitExceeded", gaussian, new() { MaxArrays = 5 });
        AssertRejected("LimitExceeded", gaussian, new() { MaxManifestBytes = 100 });
        Assert.Throws<ArgumentNullException>(() => gaussian.Save(null!));

        static void AssertRejected(string word, RegressionFit fit, SavedFileLimits? limits)
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => fit.Save(stream, limits));
            Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void NoTrainingRowIsInTheFile()
    {
        // Each response and predictor has digits of its own, and no fitted value can equal one of them by chance.
        double[] x = [0.123456789, 1.987654321, -2.192837465, 3.564738291, 4.918273645, -5.283746519];
        double[] y = [1.314159265, 0.271828183, 2.141421356, -7.173205081, 5.223606798, -6.264575131];
        var spec = new RegressionSpec(new DesignMatrixBuilder().Intercept().Continuous("x", x).Build(), Response.Gaussian(y), Link.Identity);
        var bytes = Save(GeneralizedLinearModel.Fit(spec, Token).GetFitOrThrow());
        foreach (var value in x.Concat(y))
        {
            Assert.Equal(-1, bytes.AsSpan().IndexOf(BitConverter.GetBytes(value)));
            Assert.DoesNotContain(JsonSerializer.Serialize(value), ContentText(bytes), StringComparison.Ordinal);
        }

        // Values that lie close together are measured from the one nearest zero, as the documentation says.
        var close = GeneralizedLinearModel.Fit(new RegressionSpec(
            new DesignMatrixBuilder().Intercept().Continuous("x", [2001d, 2003, 2002, 2007]).Build(),
                Response.Gaussian([101d, 103, 102, 104]), Link.Identity), Token).GetFitOrThrow();
        using var manifest = JsonDocument.Parse(ContentText(Save(close)));
        var solver = manifest.RootElement.GetProperty("solver");
        Assert.Equal(101, Math.ScaleB(solver.GetProperty("responseOrigin").GetDouble(), solver.GetProperty("responseExponent").GetInt32()));
    }

    [Theory]
    [InlineData("UnknownFormat", "axiotypic.regression-fit", "axiotypic.pipeline")]
    [InlineData("UnknownFormat", "axiotypic.design-schema", "axiotypic.regression-fit")]
    [InlineData("UnknownVersion", "\"version\":1,\"family\"", "\"version\":6,\"family\"")]
    [InlineData("UnknownVersion", "\"version\":1,\"family\"", "\"version\":6,\"later\":0,\"family\"")]
    [InlineData("UnknownVersion", "\"version\":1,\"family\"", "\"version\":0,\"family\"")]
    [InlineData("UnknownVersion", "\"version\":1,\"intercept\"", "\"version\":2,\"intercept\"")]
    [InlineData("InvalidValue", "\"version\":1,\"family\"", "\"version\":\"1\",\"family\"")]
    [InlineData("UnknownField", "\"iterations\"", "\"later\":0,\"iterations\"")]
    [InlineData("UnknownField", "\"iterations\"", "\"method\":\"laplace\",\"iterations\"")] // Version 1 has no mixed fits.
    [InlineData("UnsupportedContent", "\"version\":1,\"family\"", "\"version\":2,\"method\":\"laplace\",\"family\"")]
    [InlineData("UnknownField", "\"iterations\"", "\"residualVariance\":1,\"iterations\"")]
    [InlineData("MissingField", "\"deviance\":3.5,", "")]
    [InlineData("MissingField", "\"degreesOfFreedom\":6,", "")]
    [InlineData("RepeatedField", "\"iterations\":5", "\"iterations\":5,\"iterations\":5")]
    [InlineData("InvalidValue", "\"offset\":\"logExposure\"", "\"offset\":null")]
    [InlineData("UnknownType", "\"offset\":\"logExposure\"", "\"offset\":\"rate\"")]
    [InlineData("UnknownType", "\"family\":\"poisson\"", "\"family\":\"gamma\"")]
    [InlineData("UnknownType", "\"family\":\"poisson\"", "\"family\":\"multinomial\"")]
    [InlineData("UnknownType", "\"family\":\"poisson\"", "\"family\":\"Poisson\"")]
    [InlineData("UnknownType", "\"link\":\"log\"", "\"link\":\"probit\"")]
    [InlineData("InvalidValue", "\"link\":\"log\"", "\"link\":\"logit\"")]
    [InlineData("InvalidValue", "\"family\":\"poisson\",\"link\":\"log\"", "\"family\":\"binomial\",\"link\":\"logit\"")] // An exposure.
    [InlineData("InvalidValue", "\"observations\":8", "\"observations\":0")]
    [InlineData("InvalidValue", "\"observations\":8", "\"observations\":8.5")]
    [InlineData("InvalidValue", "\"observations\":8", "\"observations\":3000000000")]
    [InlineData("InvalidValue", "\"iterations\":5", "\"iterations\":0")]
    [InlineData("InvalidValue", "\"iterations\":5", "\"iterations\":-1")]
    [InlineData("InvalidValue", "\"deviance\":3.5", "\"deviance\":-1")]
    [InlineData("InvalidValue", "\"deviance\":3.5", "\"deviance\":\"NaN\"")]
    [InlineData("InvalidValue", "\"deviance\":3.5", "\"deviance\":1e999")]
    [InlineData("InvalidValue", "\"logLikelihood\":-12.25", "\"logLikelihood\":\"Infinity\"")]
    [InlineData("DimensionMismatch", "\"degreesOfFreedom\":6", "\"degreesOfFreedom\":5")]
    [InlineData("DimensionMismatch", "\"observations\":8,\"iterations\":5,\"degreesOfFreedom\":6", "\"observations\":1,\"iterations\":5,\"degreesOfFreedom\":-1")]
    [InlineData("DimensionMismatch", "\"terms\":[[0]],\"columns\":[\"Intercept\",\"x\"]", "\"terms\":[[0]],\"columns\":[\"Intercept\"]")]
    [InlineData("InvalidReference", "\"covariance\":{\"array\":\"covariance\"}", "\"covariance\":{\"array\":\"covarianceFactor\"}")]
    [InlineData("InvalidReference", "\"covariance\":{\"array\":\"covariance\"}", "\"covariance\":{\"array\":\"other\"}")]
    [InlineData("InvalidValue", "\"divisor\":1", "\"divisor\":0")]
    [InlineData("UnsupportedContent", "\"columns\":[\"Intercept\",\"x\"]", "\"columns\":[\"Intercept\",\"x\"],\"groups\":[{\"name\":\"g\",\"type\":\"int32\",\"comparer\":\"default\",\"keys\":[1]}]")]
    public void ABadCountFileFailsWithANamedError(string word, string old, string replacement) =>
        AssertWord(word, Wrap(Replace(VersionOneCount, old, replacement), CountArrays()));

    [Theory]
    [InlineData("InvalidValue", "\"link\":\"identity\"", "\"link\":\"log\"")]
    [InlineData("InvalidValue", "\"link\":\"identity\"", "\"link\":\"identity\",\"offset\":\"logExposure\"")]
    [InlineData("InvalidValue", "\"iterations\":0", "\"iterations\":1")]
    [InlineData("InvalidValue", "\"deviance\":16", "\"deviance\":16.000000000000004")]
    [InlineData("InvalidValue", "\"residualVariance\":4", "\"residualVariance\":5")]
    [InlineData("InvalidValue", "\"residualVariance\":4", "\"residualVariance\":\"NaN\"")]
    [InlineData("InvalidValue", "\"logLikelihood\":-11.5", "\"logLikelihood\":\"Infinity\"")]
    [InlineData("InvalidValue", "\"residualNorm\":1", "\"residualNorm\":2")]
    [InlineData("InvalidValue", "\"residualNorm\":1", "\"residualNorm\":-1")]
    [InlineData("InvalidValue", "\"residualNorm\":1", "\"residualNorm\":0")]
    [InlineData("InvalidValue", "\"residualNorm\":1", "\"residualNorm\":\"NaN\"")]
    [InlineData("LimitExceeded", "\"residualExponent\":2", "\"residualExponent\":2147483647")]
    [InlineData("LimitExceeded", "\"responseExponent\":1", "\"responseExponent\":-2049")]
    [InlineData("InvalidValue", "\"responseOrigin\":3", "\"responseOrigin\":\"NaN\"")]
    [InlineData("InvalidValue", "\"rSquared\":0.75", "\"rSquared\":1.5")]
    [InlineData("InvalidValue", "\"fStatistic\":12", "\"fStatistic\":-1")]
    [InlineData("InvalidValue", "\"fStatistic\":12", "\"fStatistic\":\"NaN\"")]
    [InlineData("MissingField", ",\"fStatistic\":12", "")]
    [InlineData("UnknownField", "\"rSquared\":0.75", "\"rSquared\":0.75,\"later\":0")]
    [InlineData("UnknownField", "\"observations\":6,\"iterations\":0,\"degreesOfFreedom\":4", "\"observations\":2,\"iterations\":0,\"degreesOfFreedom\":0")]
    public void ABadGaussianFileFailsWithANamedError(string word, string old, string replacement)
    {
        var arrays = GaussianArrays();
        var content = Replace(VersionOneGaussian, old, replacement);
        if (content.Contains("\"degreesOfFreedom\":0", StringComparison.Ordinal))
        {
            // A saturated fit has no covariance, so its file cannot have a factor either.
            arrays["covariance"] = (new[] { double.NaN, double.NaN, double.NaN, double.NaN }, [2, 2]);
        }

        AssertWord(word, Wrap(content, arrays));
    }

    [Theory]
    [InlineData(1e154)] // The variance is 1e308, which a double holds.
    [InlineData(1.3e154)]
    [InlineData(1e-154)]
    [InlineData(1e-160)] // The variance is below the normal range.
    public void ACovarianceNearTheEndsOfTheRangeMustMatchItsFactor(double error)
    {
        var variance = error * error;
        Assert.True(double.IsFinite(variance) && variance > 0);
        Assert.Equal(variance, Load<PoissonFit>(File(variance)).Covariance[0, 0]);
        AssertWord("InvalidValue", File(1));
        AssertWord("InvalidValue", File(0));
        AssertWord("InvalidValue", File(variance * 1.01));
        AssertWord("InvalidValue", File(double.PositiveInfinity));
        AssertWord("InvalidValue", File(variance, error * 1e-6)); // The factor gives zero for the pair.
        AssertWord("InvalidValue", File(variance, double.NaN));

        byte[] File(double saved, double pair = 0)
        {
            var arrays = CountArrays();
            arrays["covarianceFactor"] = (new[] { error, 0, 0, 1 }, [2, 2]);
            arrays["covariance"] = (new[] { saved, pair, pair, 1 }, [2, 2]);
            return Wrap(VersionOneCount, arrays);
        }
    }

    [Fact]
    public void ASmallRowIsCheckedAsStrictlyBesideALargeOne()
    {
        const double Small = 1e-320;
        const double Large = 1e150;
        _ = Load<PoissonFit>(File(Small * Large));
        AssertWord("InvalidValue", File(Small * Large * 1.001));

        static byte[] File(double pair)
        {
            var arrays = CountArrays();
            arrays["covarianceFactor"] = (new[] { Small, 0, Large, 1 }, [2, 2]);
            arrays["covariance"] = (new[] { 0, pair, pair, Large * Large }, [2, 2]);
            return Wrap(VersionOneCount, arrays);
        }
    }

    [Fact]
    public void EveryInfiniteVarianceOfAWideFitLoads()
    {
        // The factor is diagonal, so each variance depends on a different term of its sum. Each square is just too large
        // for a double, so no other part of the check is infinite.
        const int Columns = 17;
        int[] keys = [.. Enumerable.Range(0, Columns)];
        var design = new DesignMatrixBuilder().Categorical<int>("k", [.. keys, .. keys], keys, Coding.Indicators()).Build();
        double[] response = [.. keys.Select(_ => 1.5e154), .. keys.Select(_ => -1.5e154)];
        var fit = GeneralizedLinearModel.Fit(
            new RegressionSpec(design, Response.Gaussian(response), Link.Identity), Token).GetFitOrThrow();
        for (var i = 0; i < Columns; i++)
        {
            Assert.Equal(double.PositiveInfinity, fit.Covariance[i, i]);
        }

        var bytes = Save(fit);
        Assert.Equal(bytes, Save(Load<GaussianFit>(bytes)));
    }

    [Fact]
    public void ACovarianceIsInfiniteOnlyWhereADoubleCannotHoldIt()
    {
        // The first variance is 2e400. The factor gives 1e350 - 1e350 for the pair, so a direct sum is not a number.
        double[] factor = [1e200, 1e200, 1e150, -1e150];
        const double Infinity = double.PositiveInfinity;
        Assert.Equal(1e200 * Math.Sqrt(2), Load<PoissonFit>(File(Infinity, double.NaN, 2e300)).GetCoefficientTest(0).StandardError, 1e186);
        _ = Load<PoissonFit>(File(Infinity, 0, 2e300));
        AssertWord("InvalidValue", File(double.NaN, double.NaN, 2e300));
        AssertWord("InvalidValue", File(double.NegativeInfinity, double.NaN, 2e300));
        AssertWord("InvalidValue", File(double.MaxValue, double.NaN, 2e300));
        AssertWord("InvalidValue", File(Infinity, 1e300, Infinity));
        AssertWord("InvalidValue", File(Infinity, double.NaN, 1e300));

        byte[] File(double first, double pair, double second)
        {
            var arrays = CountArrays();
            arrays["covarianceFactor"] = (factor, [2, 2]);
            arrays["covariance"] = (new[] { first, pair, pair, second }, [2, 2]);
            return Wrap(VersionOneCount, arrays);
        }
    }

    [Theory]
    [InlineData("\"residualExponent\":2", "\"residualExponent\":-2149")]
    [InlineData("\"residualExponent\":2", "\"residualExponent\":2047")]
    public void AResidualNormOutsideTheRangeOfAFitFails(string old, string replacement) =>
        AssertWord("LimitExceeded", Wrap(Replace(VersionOneGaussian, old, replacement), GaussianArrays()));

    [Fact]
    public void AFitDoesNotCopyTheMatricesOfItsSolver()
    {
        // The identity and a row of zeros, so the solver itself allocates little else for each fit.
        const int Columns = 128;
        var builder = new DesignMatrixBuilder();
        for (var j = 0; j < Columns; j++)
        {
            var column = new double[Columns + 1];
            column[j] = 1;
            builder.Continuous(FormattableString.Invariant($"x{j}"), column);
        }

        var spec = new RegressionSpec(builder.Build(), Response.Gaussian([.. Enumerable.Repeat(1d, Columns + 1)]), Link.Identity);
        var solver = AllocationCounter.Allocated(() => MultipleLinearRegression.Fit(spec.Design.AsTensorSpan(),
            ((GaussianResponse)spec.Response).Values, includeIntercept: false));
        var fit = AllocationCounter.Allocated(() => GeneralizedLinearModel.FitGaussian(spec));

        // Either count can be too high, so the difference can be negative. If memory is short, a full collection empties
        // the shared pool, and the solver allocates its scratch arrays again. A background collection can add the unused
        // part of the thread's 8 KB block. Together they can add about 22 KB to a count. A copied matrix adds 128 KB.
        const int Limit = Columns * Columns * sizeof(double) / 4;
        Assert.InRange(fit - solver, -Limit, Limit);
    }

    [Theory]
    [InlineData(Link.Log)]
    [InlineData(Link.Identity)]
    public void ALoadedFitDoesNotCopyTheMatricesOfItsFile(Link link)
    {
        // One column for each key, so the text of the schema needs less memory than a matrix.
        const int Columns = 160;
        const int Matrix = Columns * Columns * sizeof(double);
        int[] keys = [.. Enumerable.Range(0, Columns)];
        var design = new DesignMatrixBuilder().Categorical<int>("k", [.. keys, 0], keys, Coding.Indicators()).Build();
        int[] response = [.. Enumerable.Repeat(1, Columns), 2];
        var spec = new RegressionSpec(design, link == Link.Log ? Response.Poisson(response)
            : Response.Gaussian([.. response.Select(value => (double)value)]), link);
        var bytes = Save(GeneralizedLinearModel.Fit(spec, Token).GetFitOrThrow());

        // The file holds the covariance and its factor, and the check of one against the other scales a copy of each.
        var allocated = AllocationCounter.Allocated(() => Load<RegressionFit>(bytes));
        Assert.InRange(allocated, 4 * Matrix, 5 * Matrix);
    }

    [Fact]
    public void ABadArrayFailsWithANamedError()
    {
        const double NaN = double.NaN;
        const double Infinity = double.PositiveInfinity;

        Count("InvalidValue", "covariance", [1d, 1, 1.0000000000000002, 5]); // Not symmetric in one bit.
        Count("InvalidValue", "covariance", [1d, -1, -1, 5]); // Symmetric, but the factor gives another matrix.
        Count("InvalidValue", "covariance", [1d, 1, 1, 5.00001]);
        Count("InvalidValue", "covariance", [-1d, 1, 1, 5]);
        Count("InvalidValue", "covariance", [NaN, NaN, NaN, NaN]);
        Count("InvalidValue", "covariance", [1d, 1, 1, Infinity]);
        Count("InvalidValue", "covarianceFactor", [1d, 0, 1, 3]);
        Count("InvalidValue", "covarianceFactor", [1d, 0, 1, NaN]);
        Count("InvalidValue", "covarianceFactor", [1d, 0, 1, Infinity]);
        Count("InvalidValue", "coefficients", [1d, NaN]);
        Count("DimensionMismatch", "coefficients", [1d, 2, 3]);
        Count("DimensionMismatch", "covariance", [1d, 1, 1, 5], 4);
        Count("DimensionMismatch", "covariance", [1d, 1, 5], 3, 1);
        Count("DimensionMismatch", "covarianceFactor", [1d, 0], 1, 2);
        Check("UnknownType", VersionOneCount, CountArrays(), "coefficients", Of(1, 2), []);
        Check("UnknownType", VersionOneCount, CountArrays(), "coefficients", Of(1f, 2), []);

        Gaussian("InvalidValue", "covariance", [5, -1.5, -1.4, 1.25]);
        Gaussian("InvalidValue", "covariance", [NaN, NaN, NaN, NaN]);
        Gaussian("InvalidValue", "covarianceFactor", [1, 0, 0.5, 1.1]);
        Gaussian("InvalidValue", "covarianceFactor", [1, 0, 0.5, NaN]);
        Gaussian("DimensionMismatch", "covarianceFactor", [1, 0, 0.5, 1, 1, 1], 2, 3);
        Gaussian("InvalidValue", "weights", [1, Infinity]);
        Gaussian("InvalidValue", "origins", [1d, 1]);
        Gaussian("InvalidValue", "origins", [0d, 2]); // The covariance of the intercept depends on it.
        Check("InvalidValue", VersionOneGaussian, GaussianArrays(), "exponents", Of(1, 1), []);
        Check("LimitExceeded", VersionOneGaussian, GaussianArrays(), "exponents", Of(0, int.MinValue), []);
        Gaussian("UnknownType", "exponents", [0d, 1]);
        Gaussian("InvalidValue", "standardErrors", [1d, -1]);
        Gaussian("InvalidValue", "standardErrors", [1d, NaN]);
        Gaussian("InvalidValue", "statistics", [1d, NaN]);

        static T[] Of<T>(params T[] values) => values;

        static void Count(string word, string name, double[] values, params int[] shape) =>
            Check(word, VersionOneCount, CountArrays(), name, values, shape);

        static void Gaussian(string word, string name, double[] values, params int[] shape) =>
            Check(word, VersionOneGaussian, GaussianArrays(), name, values, shape);

        static void Check(string word, string content, Dictionary<string, (Array Values, int[] Shape)> arrays, string name, Array values, int[] shape)
        {
            var old = arrays[name];
            arrays[name] = (values, shape.Length != 0 ? shape : old.Shape.Length == 1 ? [values.Length] : old.Shape);
            AssertWord(word, Wrap(content, arrays));
        }
    }

    [Fact]
    public void AFileCannotMixThePartsOfDifferentFits()
    {
        // An intercept alone has no solver state.
        var intercept = FitExamples.All["intercept"]();
        var arrays = new Dictionary<string, (Array Values, int[] Shape)>
        {
            ["coefficients"] = (intercept.Coefficients.AsReadOnlySpan().ToArray(), [1]),
            ["covariance"] = (new[] { intercept.Covariance[0, 0] }, [1, 1]),
        };
        var content = ContentText(Save(intercept));
        Assert.Equal(1, Load<GaussianFit>(Wrap(content, arrays)).Rank);
        AssertWord("UnknownField", Wrap(Replace(content, "\"schema\":", "\"solver\":{},\"schema\":"), arrays));

        // Without an intercept, nothing is measured from another origin.
        var slopes = Replace(Replace(Replace(VersionOneGaussian, "\"intercept\":true", "\"intercept\":false"),
            "\"divisor\":1}],\"terms\":[[0]]", "\"divisor\":1},{\"name\":\"z\",\"kind\":\"continuous\",\"type\":\"float64\",\"center\":0,\"divisor\":1}],\"terms\":[[0],[1]]"),
            "[\"Intercept\",\"x\"]", "[\"x\",\"z\"]");
        AssertWord("InvalidValue", Wrap(slopes, GaussianArrays()), text: "origins");
        AssertWord("InvalidValue", Wrap(Replace(slopes, "\"responseOrigin\":3", "\"responseOrigin\":0"), GaussianArrays()), text: "origins");
    }

    [Fact]
    public void AnArrayThatNothingUsesFails()
    {
        var arrays = CountArrays();
        arrays["later"] = (new[] { 1d }, [1]);
        AssertWord("InvalidReference", Wrap(VersionOneCount, arrays));
        arrays.Remove("later");
        arrays.Remove("covariance");
        AssertWord("InvalidReference", Wrap(VersionOneCount, arrays));
    }

    [Fact]
    public void ACutOrChangedFileFailsWithANamedError()
    {
        var bytes = Wrap(VersionOneGaussian, GaussianArrays());
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", bytes[..length]);
        }

        AssertWord("TrailingData", [.. bytes, 0]);
        AssertWord("InvalidValue", Wrap(VersionOneCount, CountArrays(), "derived"));
        AssertWord("InvalidValue", Wrap(VersionOneCount, CountArrays(), "rows"));

        // One changed bit in the data before the checksum.
        var changed = bytes.ToArray();
        changed[^40] ^= 1;
        AssertWord("Damaged", changed);
    }

    [Fact]
    public void VeryDeepOrLargeInputFailsBeforeItIsRead()
    {
        var deep = string.Concat(Enumerable.Repeat("[", 100_000)) + string.Concat(Enumerable.Repeat("]", 100_000));
        AssertWord("LimitExceeded", Wrap(Replace(VersionOneCount, "\"observations\":8", $"\"observations\":{deep}"), CountArrays()));

        var bytes = Wrap(VersionOneCount, CountArrays());
        AssertWord("LimitExceeded", bytes, new() { MaxFileBytes = bytes.Length - 1 });
        AssertWord("LimitExceeded", bytes, new() { MaxManifestBytes = 100 });
        AssertWord("LimitExceeded", bytes, new() { MaxArrays = 4 });
        AssertWord("LimitExceeded", bytes, new() { MaxColumns = 1 });
        Assert.Equal(2, GeneralizedLinearModel.Load<PoissonFit>(new MemoryStream(bytes), new() { MaxFileBytes = bytes.Length, MaxColumns = 2, MaxArrays = 5 }).Rank);

        // A header that claims an enormous length, and one that claims an enormous matrix.
        AssertWord("LimitExceeded", [.. BitConverter.GetBytes(long.MaxValue), .. new byte[100]]);
        var text = Encoding.UTF8.GetString(bytes.AsSpan(8, (int)BinaryPrimitives.ReadInt64LittleEndian(bytes)));
        var claim = Pad(text.TrimEnd().Replace("[2,2]", "[2000000000,2000000000]", StringComparison.Ordinal));
        AssertWord("LimitExceeded", [.. BitConverter.GetBytes((long)claim.Length), .. claim, .. new byte[100]]);
    }

    [Fact]
    public void AFileOfAnotherKindFails()
    {
        using var schema = new MemoryStream();
        FitExamples.All["gaussian"]().Schema.Save(schema);
        AssertWord("UnknownFormat", schema.ToArray());
        AssertWord("Truncated", []);
        Assert.Throws<FormatException>(() => Load<RegressionFit>(Encoding.UTF8.GetBytes("""{"coefficients":[1,2,3],"family":"gaussian"}""")));
        Assert.Throws<FormatException>(() => DesignSchema.Load(new MemoryStream(Save(FitExamples.All["gaussian"]()))));

        var poisson = Wrap(VersionOneCount, CountArrays());
        var error = Assert.Throws<FormatException>(() => Load<GaussianFit>(poisson));
        Assert.StartsWith("UnsupportedContent. ", error.Message, StringComparison.Ordinal);
        Assert.IsType<PoissonFit>(Load<CountFit>(poisson));
        Assert.Throws<ArgumentNullException>(() => GeneralizedLinearModel.Load<RegressionFit>(null!));
    }

    private static string Newest(string content) => Replace(content, "\"version\":1,\"family\"", "\"version\":5,\"family\"");

    private static DesignMatrix Rows(RegressionFit fit, double x) =>
        fit.Schema.Transform(new ReadOnlyDataFrame([ReadOnlySeries.Create([x], name: "x")]));

    private static void AssertWord(string word, byte[] bytes, SavedFileLimits? limits = null, string text = "")
    {
        using var stream = new MemoryStream(bytes);
        var error = Assert.Throws<FormatException>(() => GeneralizedLinearModel.Load<RegressionFit>(stream, limits));
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
        Assert.Contains(text, error.Message, StringComparison.Ordinal);
    }

    private static TFit Load<TFit>(byte[] bytes) where TFit : RegressionFit
    {
        using var stream = new MemoryStream(bytes);
        return GeneralizedLinearModel.Load<TFit>(stream);
    }

    private static byte[] Save(RegressionFit fit)
    {
        using var stream = new MemoryStream();
        fit.Save(stream);
        return stream.ToArray();
    }
}
