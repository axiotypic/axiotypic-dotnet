// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Regression;

public sealed class SavedMixedFitTests
{
    // Version 2 of the format, written out by hand. Every later version of the library must still read it.
    private const string VersionTwo =
        """{"format":"axiotypic.regression-fit","version":2,"method":"restrictedMaximumLikelihood","family":"gaussian","link":"identity","observations":12""" +
        ""","iterations":7,"projectedGradientNorm":0,"factorization":"sparse","dispersion":1,"logLikelihood":-21.5,"coefficients":{"array":"coefficients"}""" +
        ""","covariance":{"array":"covariance"},"covarianceFactor":{"array":"covarianceFactor"},"varying":[{"singular":false,"covariance":{"array":"varying.0.covariance"},"modes":{"array":"varying.0.modes"}}]""" +
        ""","satterthwaite":{"root":{"array":"satterthwaite.root"},"products":{"array":"satterthwaite.products"},"scales":{"array":"satterthwaite.scales"}""" +
        ""","information":{"array":"satterthwaite.information"}},"kenwardRoger":{"covariance":{"array":"kenwardRoger.covariance"},"covarianceFactor":{"array":"kenwardRoger.covarianceFactor"}""" +
        ""","derivatives":{"array":"kenwardRoger.derivatives"},"weights":{"array":"kenwardRoger.weights"}},"schema":""" +
        """{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[],"terms":[],"columns":["Intercept"]""" +
        ""","groups":[{"name":"school","type":"int32","comparer":"default","keys":[3,1,2,4]}],"varying":[{"group":0,"covariance":"unstructured"}]}}""";

    private const string Counts =
        """{"format":"axiotypic.regression-fit","version":2,"method":"laplace","family":"poisson","link":"log","offset":"logExposure","observations":12""" +
        ""","iterations":7,"projectedGradientNorm":1E-07,"factorization":"dense","dispersion":1,"logLikelihood":-21.5,"coefficients":{"array":"coefficients"}""" +
        ""","covariance":{"array":"covariance"},"covarianceFactor":{"array":"covarianceFactor"},"varying":[{"singular":true,"covariance":{"array":"varying.0.covariance"},"modes":{"array":"varying.0.modes"}}],"schema":""" +
        """{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}]""" +
        ""","terms":[[0]],"columns":["Intercept","x"],"groups":[{"name":"school","type":"int32","comparer":"default","keys":[3,1,2]}],"varying":[{"group":0,"covariance":"diagonal"}]}}""";

    // Version 5 can add the errors of the modes. A fit from an earlier file has none, even in a file of this version.
    private static string Newest(string content, string formula = "knownVariances") =>
        Replace(VersionFour(content, formula), "\"version\":4,\"method\"", "\"version\":5,\"method\"");

    // Version 4 names the formula for the covariance.
    private static string VersionFour(string content, string formula = "knownVariances") => Replace(
        VersionThree(content), "\"version\":3,\"method\"", "\"version\":4,\"method\"")
        .Replace("\"coefficients\":", $"\"covarianceMethod\":\"{formula}\",\"coefficients\":", StringComparison.Ordinal);

    private static string VersionThree(string content) => Replace(content, "\"version\":2,\"method\"", "\"version\":3,\"method\"");

    // Quadrature needs a block with one column, which has a design of its own.
    private static readonly string s_quadrature = Replace(
        Replace(Counts, "\"method\":\"laplace\"", "\"method\":\"adaptiveQuadrature\",\"quadratureOrder\":9"),
        "\"varying\":[{\"group\":0,\"covariance\":\"diagonal\"}]",
        "\"designs\":[{\"intercept\":true,\"inputs\":[],\"terms\":[],\"columns\":[\"Intercept\"]}]" +
        ",\"varying\":[{\"group\":0,\"design\":0,\"covariance\":\"unstructured\"}]");

    // An intercept and a slope, which both vary between the schools without a covariance.
    private static readonly string s_line = Replace(
        Replace(VersionTwo, "\"unstructured\"", "\"diagonal\""), "\"inputs\":[],\"terms\":[],\"columns\":[\"Intercept\"]",
        "\"inputs\":[{\"name\":\"x\",\"kind\":\"continuous\",\"type\":\"float64\",\"center\":0,\"divisor\":1}],\"terms\":[[0]],\"columns\":[\"Intercept\",\"x\"]");

    private static Dictionary<string, (Array Values, int[] Shape)> Arrays() => new()
    {
        ["coefficients"] = (new[] { 4d }, [1]),
        ["covariance"] = (new[] { 2.25 }, [1, 1]),
        ["covarianceFactor"] = (new[] { 1.5 }, [1, 1]),
        ["varying.0.covariance"] = (new[] { 6.25 }, [1, 1]),
        ["varying.0.modes"] = (new[] { 1, -3, -1, 2.5 }, [4, 1]),
        ["satterthwaite.root"] = (new[] { 0.75 }, [1, 1]),
        ["satterthwaite.products"] = (new[] { 1d }, [1, 1, 1]),
        ["satterthwaite.scales"] = (new[] { 2d, 2 }, [2]),
        ["satterthwaite.information"] = (new[] { 1d, 0, 0, 1 }, [2, 2]),
        ["kenwardRoger.covariance"] = (new[] { 4d }, [1, 1]),
        ["kenwardRoger.covarianceFactor"] = (new[] { 2d }, [1, 1]),
        ["kenwardRoger.derivatives"] = (new[] { 1d }, [1, 1, 1]),
        ["kenwardRoger.weights"] = (new[] { 0.25, 0, 0, 0.25 }, [2, 2]),
    };

    private static Dictionary<string, (Array Values, int[] Shape)> CountArrays() => new()
    {
        ["coefficients"] = (new[] { 0.5, 2 }, [2]),
        ["covariance"] = (new[] { 1, 0.5, 0.5, 1 }, [2, 2]),
        ["covarianceFactor"] = (new[] { 1, 0, 0.5, Math.Sqrt(0.75) }, [2, 2]),
        ["varying.0.covariance"] = (new[] { 1d, 0, 0, 4 }, [2, 2]),
        ["varying.0.modes"] = (new[] { 0.1, 0.2, 0.3, 0.4, 0.5, 0.6 }, [3, 2]),
    };

    private static Dictionary<string, (Array Values, int[] Shape)> QuadratureArrays()
    {
        var arrays = CountArrays();
        arrays["varying.0.covariance"] = (new[] { 4d }, [1, 1]);
        arrays["varying.0.modes"] = (new[] { 0.1, 0.2, 0.3 }, [3, 1]);
        return arrays;
    }

    [Fact]
    public void AGaussianFileHasTheDocumentedText()
    {
        // A loaded fit saves as the newest version.
        var fit = Load(Wrap(VersionTwo, Arrays(), "derived"));
        var newest = Wrap(Newest(VersionTwo), Arrays(), "derived");
        Assert.Equal(newest, Save(fit, includeKenwardRoger: true));
        Assert.Equal(newest, Save(Load(newest), includeKenwardRoger: true));
        Assert.Equal((MixedModelMethod.RestrictedMaximumLikelihood, MixedModelFactorization.Sparse, 12, 7, 0d),
            (fit.Method, fit.Factorization, fit.ObservationCount, fit.Iterations, fit.ProjectedGradientNorm));
        Assert.Equal((SavedTrainingData.Derived, 1d, -21.5, false), (fit.TrainingData, fit.Dispersion, fit.LogLikelihood, fit.IsSingular));

        var schools = Assert.Single(fit.Varying);
        Assert.Equal((Covariance.Unstructured, 0), (schools.Structure, schools.Groups.RowCount));
        Assert.Same(fit.Schema, schools.Schema);
        var rows = fit.Schema.Transform(3);
        var mapped = schools.ForRows(rows, Assert.IsType<GroupIndex<int>>(schools.Groups).Map([4, 1, 3]));
        Assert.Equal([6.5, 1, 5], fit.PredictMean(rows, [mapped]));
        Assert.Equal([4d, 4, 4], fit.PredictPopulationMean(rows));

        // The relative variance of the squared error is (1 / 2)² + (1 / 2)², and the degrees of freedom are 2 divided by it.
        var test = fit.GetCoefficientTest(0);
        Assert.Equal((4, 1.5, 4), (test.Estimate, test.StandardError, test.DegreesOfFreedom));
        // The factor turns both derivatives into the covariance, so the second moment is 0.25 + 0.25.
        var adjusted = fit.KenwardRoger.GetCoefficientTest(0);
        Assert.Equal((4, 2, 4), (adjusted.Estimate, adjusted.StandardError, adjusted.DegreesOfFreedom));
    }

    [Fact]
    public void ACountFileHasTheDocumentedText()
    {
        var fit = Load(Wrap(Counts, CountArrays()));
        Assert.Equal(Wrap(Newest(Counts), CountArrays()), Save(fit));
        Assert.Equal((SavedTrainingData.None, true), (fit.TrainingData, fit.IsSingular));
        var rows = fit.Schema.Transform(new ReadOnlyDataFrame([ReadOnlySeries.Create([1d], name: "x")]));
        var mapped = fit.Varying[0].ForRows(rows, Assert.IsType<GroupIndex<int>>(fit.Varying[0].Groups).Map([1]));
        Assert.Equal(3 * Math.Exp(2.5 + 0.7), fit.PredictMean(rows, [mapped], Offset.LogExposure([3d]))[0], 1e-12);
    }

    [Fact]
    public void AQuadratureFileHasTheDocumentedText()
    {
        var fit = Load(Wrap(s_quadrature, QuadratureArrays()));
        Assert.Equal(Wrap(Newest(s_quadrature), QuadratureArrays()), Save(fit));
        Assert.Equal((MixedModelMethod.AdaptiveQuadrature, 9, SavedTrainingData.None), (fit.Method, fit.QuadratureOrder, fit.TrainingData));
        Assert.Equal(1, Load(Wrap(Counts, CountArrays())).QuadratureOrder);
        Assert.Equal(0, Load(Wrap(VersionTwo, Arrays(), "derived")).QuadratureOrder);
    }

    [Fact]
    public void AFileKeepsTheFormulaOfItsCovariance()
    {
        var file = Wrap(Newest(Counts, "curvature"), CountArrays());
        var fit = Load(file);
        Assert.Equal(MixedCovarianceMethod.Curvature, fit.CovarianceMethod);
        Assert.Equal(file, Save(fit));

        // A file from before version 4 has the only formula of its time.
        foreach (var content in new[] { Counts, VersionThree(Counts), Newest(Counts) })
        {
            Assert.Equal(MixedCovarianceMethod.KnownVariances, Load(Wrap(content, CountArrays())).CovarianceMethod);
        }

        const string Field = "\"covarianceMethod\":\"knownVariances\",";
        AssertWord("MissingField", Wrap(Replace(Newest(Counts), Field, ""), CountArrays()));
        AssertWord("UnknownType", Wrap(Newest(Counts, "automatic"), CountArrays()));
        AssertWord("UnknownType", Wrap(Newest(Counts, "sandwich"), CountArrays()));
        AssertWord("InvalidValue", Wrap(Newest(VersionTwo, "curvature"), Arrays(), "derived"));
        foreach (var content in new[] { Counts, VersionThree(Counts) })
        {
            AssertWord("InvalidValue", Wrap(Replace(content, "\"coefficients\":", Field + "\"coefficients\":"), CountArrays()));
        }
    }

    [Fact]
    public void AFileOfVersionThreeKeepsItsStandardErrors()
    {
        // Version 0.25.0 wrote this file from the 25 people of the README. It had only the formula with known variances.
        var old = Load(File.ReadAllBytes(Path.Combine("SavedFits", "counts.v3.fit")));
        Assert.Equal((MixedModelMethod.AdaptiveQuadrature, 25, MixedCovarianceMethod.KnownVariances),
            (old.Method, old.QuadratureOrder, old.CovarianceMethod));
        Assert.Equal(0.1782896411447706, old.Covariance[0, 0]);
        Assert.Equal(MixedCovarianceMethod.KnownVariances, Load(Save(old)).CovarianceMethod);
    }

    [Fact]
    public void AFileKeepsTheErrorsOfTheModes()
    {
        const string Modes = "\"modes\":{\"array\":\"varying.0.modes\"}";
        const string Errors = Modes + ",\"modeErrors\":{\"array\":\"varying.0.modeErrors\"}";
        var content = Replace(Newest(Counts), Modes, Errors);
        var file = Wrap(content, With([0.5, 0, 0.25, 2, 1, 1.5]));
        var fit = Load(file);
        Assert.Equal((0.5, 0, 2, 1.5), (fit.Varying[0].ModeErrors[0, 0], fit.Varying[0].ModeErrors[0, 1],
            fit.Varying[0].ModeErrors[1, 1], fit.Varying[0].ModeErrors[2, 1]));
        Assert.Equal(file, Save(fit));

        // An earlier version has no such field, and an error is a number that is not negative for each mode.
        AssertWord("InvalidValue", Wrap(Replace(VersionFour(Counts), Modes, Errors), With([0.5, 0, 0.25, 2, 1, 1.5])));
        AssertWord("InvalidValue", Wrap(content, With([0.5, 0, -0.25, 2, 1, 1.5])));
        AssertWord("InvalidValue", Wrap(content, With([0.5, 0, double.NaN, 2, 1, 1.5])));
        AssertWord("InvalidValue", Wrap(content, With([0.5, 0, double.PositiveInfinity, 2, 1, 1.5])));
        AssertWord("DimensionMismatch", Wrap(content, With([0.5, 0, 0.25])));

        static Dictionary<string, (Array Values, int[] Shape)> With(double[] errors)
        {
            // The writer puts the errors of a block after its modes, and both are the last arrays of a count fit.
            var arrays = CountArrays();
            arrays["varying.0.modeErrors"] = (errors, [errors.Length / 2, 2]);
            return arrays;
        }
    }

    [Fact]
    public void AFileOfVersionFourHasNoErrorsForTheModes()
    {
        // The last build before version 5 wrote this file from the 25 people of the README.
        var old = Load(File.ReadAllBytes(Path.Combine("SavedFits", "counts.v4.fit")));
        foreach (var fit in new[] { old, Load(Save(old)), Load(File.ReadAllBytes(Path.Combine("SavedFits", "counts.v3.fit"))) })
        {
            Assert.Equal(-1.0655268346096285, fit.Varying[0].Modes[0, 0]);
            Assert.False(fit.Varying[0].HasModeErrors);
            var error = Assert.Throws<InvalidOperationException>(() => fit.Varying[0].ModeErrors[0, 0]);
            Assert.Contains("Fit the model again", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("MissingField", "\"quadratureOrder\":9,", "")]
    [InlineData("InvalidValue", "\"quadratureOrder\":9", "\"quadratureOrder\":0")]
    [InlineData("InvalidValue", "\"quadratureOrder\":9", "\"quadratureOrder\":257")]
    [InlineData("InvalidValue", "\"quadratureOrder\":9", "\"quadratureOrder\":9.5")]
    [InlineData("InvalidValue", "\"adaptiveQuadrature\"", "\"laplace\"")]
    [InlineData("InvalidValue", "\"family\":\"poisson\",\"link\":\"log\",\"offset\":\"logExposure\"", "\"family\":\"gaussian\",\"link\":\"identity\"")]
    public void ABadQuadratureFileFailsWithANamedError(string word, string old, string replacement) =>
        AssertWord(word, Wrap(Replace(s_quadrature, old, replacement), QuadratureArrays()));

    [Fact]
    public void AQuadratureFileNeedsOneEffectPerGroup() => AssertWord("InvalidValue", Wrap(
        Replace(Counts, "\"method\":\"laplace\"", "\"method\":\"adaptiveQuadrature\",\"quadratureOrder\":9"), CountArrays()));

    public static TheoryData<string> Examples => [.. MixedFitExamples.All.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public void AReloadedFitKeepsEveryBit(string example)
    {
        var fit = MixedFitExamples.All[example]();
        var reml = fit.Method == MixedModelMethod.RestrictedMaximumLikelihood;
        var bytes = Save(fit, reml);
        using var forwardOnly = new ForwardOnlyStream(bytes);
        var loaded = GeneralizedLinearMixedModel.Load(forwardOnly);
        Assert.Equal(bytes, Save(loaded, reml));

        var expected = MixedFitExamples.Results(fit);
        Assert.True(expected.Count > 20);
        Assert.Equal(expected, MixedFitExamples.Results(loaded));
    }

    [Fact]
    public void TheExamplesReachEveryBranchOfTheFormat()
    {
        Assert.Contains("\"unavailable\":\"singular\"", Text("singular"), StringComparison.Ordinal);
        Assert.Contains("\"unavailable\":\"unidentified\"", Text("unidentified"), StringComparison.Ordinal);
        Assert.Contains("\"offset\":\"fixed\"", Text("reml"), StringComparison.Ordinal);
        Assert.Contains("\"offset\":\"logExposure\"", Text("poisson"), StringComparison.Ordinal);
        Assert.Contains("\"method\":\"maximumLikelihood\"", Text("ml"), StringComparison.Ordinal);
        Assert.Contains("\"factorization\":\"dense\"", Text("dense"), StringComparison.Ordinal);
        Assert.Contains("varying.2.modes", Text("reml"), StringComparison.Ordinal);
        Assert.DoesNotContain("satterthwaite", Text("binomial"), StringComparison.Ordinal);
        Assert.Contains("\"method\":\"adaptiveQuadrature\",\"quadratureOrder\":9,", Text("quadrature"), StringComparison.Ordinal);
        Assert.DoesNotContain("quadratureOrder", Text("binomial"), StringComparison.Ordinal);
        Assert.InRange(MixedFitExamples.All["small response"]().Dispersion, 1e-303, 1e-298);
        Assert.InRange(MixedFitExamples.All["large response"]().Dispersion, 1e298, 1e303);

        static string Text(string example) => ContentText(Save(MixedFitExamples.All[example]()));
    }

    [Fact]
    public void AReloadedFitMatchesTheExactAnalysisOfVariance()
    {
        // The mean squares are 20 between schools and 1 within them. Three degrees of freedom belong to the schools.
        var fit = Load(Save(MixedFitExamples.Balanced(), includeKenwardRoger: true));
        Assert.Equal(19.0 / 3, fit.Varying[0].Covariance[0, 0], 1e-6);
        Assert.Equal(-2.85, fit.Varying[0].Modes[0, 0], 1e-6);
        var test = fit.GetCoefficientTest(0);
        Assert.Equal(3, test.DegreesOfFreedom, 1e-5);
        Assert.Equal(Math.Sqrt(5.0 / 3), test.StandardError, 1e-6);
        Assert.Equal(3, fit.KenwardRoger.GetCoefficientTest(0).DegreesOfFreedom, 1e-5);
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void WhatNeedsTheTrainingRowsFailsWithANamedError(string example)
    {
        var fit = MixedFitExamples.All[example]();
        var loaded = Load(Save(fit));
        Assert.False(loaded.HasTrainingRows);
        Assert.True(fit.Varying[0].HasModeErrors);
        Assert.True(loaded.Varying[0].HasModeErrors);
        Fails(() => loaded.Specification);
        Fails(() => loaded.FittedValues.Length);
        Fails(() => loaded.Residuals.Length);
        Fails(() => loaded.Varying[0].Block);
        Fails(() => ParametricBootstrapTest.Compare(loaded, fit, 10, seed: 1));
        Fails(() => ParametricBootstrapTest.Compare(fit, loaded, 10, seed: 1));
        Fails(() => ParametricBootstrapTest.Compare(loaded, loaded, 10, seed: 1));
        if (fit.Method == MixedModelMethod.RestrictedMaximumLikelihood)
        {
            // This file was saved without the adjustment.
            Fails(() => loaded.KenwardRoger);
            using var stream = new MemoryStream();
            Fails(() =>
            {
                loaded.Save(stream, includeKenwardRoger: true);
                return stream;
            });
            Assert.Equal(0, stream.Length);
            Assert.Equal(Save(fit), Save(loaded));
        }

        static void Fails(Func<object> use) => Assert.StartsWith("TrainingDataRequired. ",
            Assert.Throws<InvalidOperationException>(use).Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void EveryValueForARowIsThereIfTheFitHasItsRows(string example)
    {
        // A Gaussian file has values that come from the rows. They are not the rows, so both answers are needed.
        var fit = MixedFitExamples.All[example]();
        var loaded = Load(Save(fit));
        var kept = fit.Specification.Response is GaussianResponse ? SavedTrainingData.Derived : SavedTrainingData.None;
        Assert.Equal((kept, true), (fit.TrainingData, fit.HasTrainingRows));
        Assert.Equal((kept, false), (loaded.TrainingData, loaded.HasTrainingRows));
        Assert.False(Load(Save(loaded)).HasTrainingRows);

        var rows = fit.ObservationCount;
        Assert.Equal((rows, rows, rows), (fit.Specification.Design.RowCount, fit.FittedValues.Length, fit.Residuals.Length));
        Assert.All(fit.Varying, effects => Assert.Equal(rows, effects.Block.Design.RowCount));
    }

    [Fact]
    public void WhatCannotBeSavedFailsBeforeTheFirstByte()
    {
        var fit = MixedFitExamples.All["reml"]();
        Rejected<NotSupportedException>(fit, "LimitExceeded. ", new() { MaxColumns = 1 });
        Rejected<NotSupportedException>(fit, "LimitExceeded. ", new() { MaxArrays = 8 });
        Rejected<NotSupportedException>(fit, "LimitExceeded. ", new() { MaxFileBytes = 1000 });
        Rejected<ArgumentException>(MixedFitExamples.All["ml"](), "Only a Gaussian REML fit", null, includeKenwardRoger: true);
        Rejected<ArgumentException>(MixedFitExamples.All["poisson"](), "Only a Gaussian REML fit", null, includeKenwardRoger: true);
        Assert.Throws<ArgumentNullException>(() => fit.Save(null!));

        var keys = CategorySet.Create(new HashSet<string>(["a", "b"], StringComparer.InvariantCulture));
        var design = new DesignMatrixBuilder(6).Intercept().Build();
        var groups = GroupIndex.Create(Series.Create(["a", "a", "a", "b", "b", "b"], name: "g", categories: keys));
        Rejected<NotSupportedException>(GeneralizedLinearMixedModel.Fit(new RegressionSpec(design, Response.Gaussian([1d, 2, 3, 6, 7, 9]), Link.Identity)
            .WithVarying(groups, design)).GetFitOrThrow(), "UnsupportedComparer. ", null);

        // The sum of squares of this predictor overflows, so the matrices for the tests are not finite.
        double[] x = [.. Enumerable.Range(0, 40).Select(i => 1e163 * Math.Cos(1.3 * i))];
        double[] y = [.. Enumerable.Range(0, 40).Select(i => Math.Sin(1.7 * (i / 5)) + (0.5 * Math.Sin(12.9898 * i)))];
        var schools = GroupIndex.Create(Series.Create([.. Enumerable.Range(0, 40).Select(i => i / 5)], name: "school"), [0, 1, 2, 3, 4, 5, 6, 7]);
        Rejected<NotSupportedException>(GeneralizedLinearMixedModel.Fit(new RegressionSpec(
            new DesignMatrixBuilder().Intercept().Continuous("x", x).Build(), Response.Gaussian(y), Link.Identity)
            .WithVarying(schools, new DesignMatrixBuilder(40).Intercept().Build())).GetFitOrThrow(), "InvalidValue. ", null);

        static void Rejected<TException>(MixedModelFit fit, string start, SavedFileLimits? limits, bool includeKenwardRoger = false)
            where TException : Exception
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<TException>(() => fit.Save(stream, limits, includeKenwardRoger));
            Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Theory]
    [InlineData("UnknownVersion", "\"version\":2,", "\"version\":6,\"later\":0,")]
    [InlineData("UnsupportedContent", "\"version\":2,", "\"version\":1,")] // Version 1 has no mixed fits.
    [InlineData("UnsupportedContent", "\"method\":\"restrictedMaximumLikelihood\",", "")]
    [InlineData("UnknownType", "\"method\":\"restrictedMaximumLikelihood\"", "\"method\":\"bayes\"")]
    [InlineData("InvalidValue", "\"method\":\"restrictedMaximumLikelihood\"", "\"method\":\"laplace\"")]
    [InlineData("InvalidValue", "\"method\":\"restrictedMaximumLikelihood\"", "\"method\":\"maximumLikelihood\"")] // It has an adjustment.
    [InlineData("InvalidValue", "\"family\":\"gaussian\",\"link\":\"identity\"", "\"family\":\"poisson\",\"link\":\"log\"")]
    [InlineData("InvalidValue", "\"link\":\"identity\"", "\"link\":\"log\"")]
    [InlineData("InvalidValue", "\"link\":\"identity\"", "\"link\":\"identity\",\"offset\":\"logExposure\"")]
    [InlineData("UnknownField", "\"iterations\":7", "\"iterations\":7,\"later\":0")]
    [InlineData("UnknownField", "\"singular\":false", "\"singular\":false,\"later\":0")]
    [InlineData("UnknownField", "\"root\"", "\"later\":0,\"root\"")]
    [InlineData("UnknownField", "\"kenwardRoger\":{", "\"kenwardRoger\":{\"later\":0,")]
    [InlineData("UnknownField", "\"kenwardRoger\":{", "\"kenwardRoger\":{\"unavailable\":\"unidentified\",")]
    [InlineData("MissingField", "\"dispersion\":1,", "")]
    [InlineData("MissingField", "\"singular\":false,", "")]
    [InlineData("InvalidValue", "\"observations\":12", "\"observations\":0")]
    [InlineData("DimensionMismatch", "\"observations\":12", "\"observations\":1")]
    [InlineData("InvalidValue", "\"iterations\":7", "\"iterations\":-1")]
    [InlineData("InvalidValue", "\"projectedGradientNorm\":0", "\"projectedGradientNorm\":-1")]
    [InlineData("InvalidValue", "\"projectedGradientNorm\":0", "\"projectedGradientNorm\":\"NaN\"")]
    [InlineData("UnknownType", "\"factorization\":\"sparse\"", "\"factorization\":\"automatic\"")]
    [InlineData("InvalidValue", "\"dispersion\":1", "\"dispersion\":0")]
    [InlineData("InvalidValue", "\"dispersion\":1", "\"dispersion\":\"Infinity\"")]
    [InlineData("InvalidValue", "\"logLikelihood\":-21.5", "\"logLikelihood\":\"Infinity\"")]
    [InlineData("InvalidValue", "\"singular\":false", "\"singular\":true")] // It also has tests that need an interior fit.
    [InlineData("InvalidValue", "\"singular\":false", "\"singular\":0")]
    [InlineData("InvalidReference", "\"array\":\"varying.0.modes\"", "\"array\":\"covariance\"")]
    [InlineData("DimensionMismatch", "\"keys\":[3,1,2,4]", "\"keys\":[3,1,2]")]
    [InlineData("DimensionMismatch", "\"varying\":[{\"group\":0,\"covariance\":\"unstructured\"}]", "\"varying\":[{\"group\":0,\"covariance\":\"unstructured\"},{\"group\":1,\"covariance\":\"unstructured\"}]")]
    [InlineData("UnsupportedContent", ",\"varying\":[{\"group\":0,\"covariance\":\"unstructured\"}]", "")]
    public void ABadFileFailsWithANamedError(string word, string old, string replacement) =>
        AssertWord(word, Wrap(Replace(VersionTwo, old, replacement), Arrays(), "derived"));

    [Theory]
    [InlineData("InvalidValue", "\"dispersion\":1", "\"dispersion\":2")]
    [InlineData("InvalidValue", "\"schema\":", "\"satterthwaite\":{\"unavailable\":\"singular\"},\"schema\":")]
    [InlineData("InvalidValue", "\"schema\":", "\"kenwardRoger\":{\"unavailable\":\"singular\"},\"schema\":")]
    [InlineData("DimensionMismatch", "\"observations\":12", "\"observations\":1")]
    [InlineData("InvalidValue", "\"method\":\"laplace\"", "\"method\":\"maximumLikelihood\"")]
    public void ABadCountFileFailsWithANamedError(string word, string old, string replacement) =>
        AssertWord(word, Wrap(Replace(Counts, old, replacement), CountArrays()));

    [Fact]
    public void AReasonForNoTestsMustBeKnownAndMatchTheFit()
    {
        var fit = MixedFitExamples.All["singular"]();
        var effects = fit.Varying[0];
        var arrays = new Dictionary<string, (Array Values, int[] Shape)>
        {
            ["coefficients"] = (fit.Coefficients.AsReadOnlySpan().ToArray(), [1]),
            ["covariance"] = (new[] { fit.Covariance[0, 0] }, [1, 1]),
            ["covarianceFactor"] = (new[] { Math.Sqrt(fit.Covariance[0, 0]) }, [1, 1]),
            ["varying.0.covariance"] = (new[] { effects.Covariance[0, 0] }, [1, 1]),
            ["varying.0.modes"] = (new[] { effects.Modes[0, 0], effects.Modes[1, 0], effects.Modes[2, 0] }, [3, 1]),
            ["varying.0.modeErrors"] = (new[] { effects.ModeErrors[0, 0], effects.ModeErrors[1, 0], effects.ModeErrors[2, 0] }, [3, 1]),
        };
        var content = ContentText(Save(fit));
        Assert.True(Load(Wrap(content, arrays, "derived")).IsSingular);
        AssertWord("InvalidValue", Wrap(Replace(content, "{\"unavailable\":\"singular\"}", "{\"unavailable\":\"unidentified\"}"), arrays, "derived"));
        AssertWord("UnknownType", Wrap(Replace(content, "{\"unavailable\":\"singular\"}", "{\"unavailable\":\"other\"}"), arrays, "derived"));
        AssertWord("UnknownField", Wrap(Replace(content, "{\"unavailable\":\"singular\"}", "{\"unavailable\":\"singular\",\"root\":1}"), arrays, "derived"));
        AssertWord("InvalidValue", Wrap(content, arrays, "none"));
    }

    [Fact]
    public void FilesOfVersionTwoStillLoad()
    {
        // Version 0.24.0 wrote both files. The first holds the balanced design of the README.
        var fit = Load(File.ReadAllBytes(Path.Combine("SavedFits", "mixed.v2.fit")));
        var test = fit.KenwardRoger.GetCoefficientTest(0);
        Assert.Equal((4, 3, false), (test.Estimate, Math.Round(test.DegreesOfFreedom, 8), test.IsFitSingular));
        Assert.Equal(Math.Sqrt(5.0 / 3), test.StandardError, 1e-7);
        Assert.Equal(3, fit.GetCoefficientTest(0).DegreesOfFreedom, 1e-6);

        // That version had no adjustment for a singular fit, so the file cannot give one, and neither can a copy of it.
        var singular = Load(File.ReadAllBytes(Path.Combine("SavedFits", "singular.v2.fit")));
        Assert.Equal((true, 2d), (singular.IsSingular, singular.Coefficients[0]));
        foreach (var old in new[] { singular, Load(Save(singular, includeKenwardRoger: true)) })
        {
            var error = Assert.Throws<InvalidOperationException>(() => old.KenwardRoger);
            Assert.Contains("Fit the model again", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OnlyVersionThreeAndLaterHaveAnAdjustmentForASingularFit()
    {
        var unavailable = VersionTwo.IndexOf("{\"root\"", StringComparison.Ordinal);
        var end = VersionTwo.IndexOf(",\"kenwardRoger\"", StringComparison.Ordinal);
        var content = Replace($"{VersionTwo[..unavailable]}{{\"unavailable\":\"singular\"}}{VersionTwo[end..]}",
            "\"singular\":false", "\"singular\":true");
        var arrays = Arrays().Where(item => !item.Key.StartsWith("satterthwaite", StringComparison.Ordinal)).ToDictionary();
        AssertWord("InvalidValue", Wrap(content, arrays, "derived"));
        foreach (var later in new[] { VersionThree(content), Newest(content) })
        {
            var test = Load(Wrap(later, arrays, "derived")).KenwardRoger.GetCoefficientTest(0);
            Assert.Equal((4, 2, 4, true), (test.Estimate, test.StandardError, test.DegreesOfFreedom, test.IsFitSingular));
        }

        // A fit that is not singular needs another reason for having no adjustment.
        var start = VersionTwo.IndexOf("{\"covariance\":{\"array\":\"kenwardRoger", StringComparison.Ordinal);
        end = VersionTwo.IndexOf(",\"schema\"", StringComparison.Ordinal);
        arrays = Arrays().Where(item => !item.Key.StartsWith("kenwardRoger", StringComparison.Ordinal)).ToDictionary();
        AssertWord("InvalidValue", Wrap(Newest($"{VersionTwo[..start]}{{\"unavailable\":\"singular\"}}{VersionTwo[end..]}"), arrays, "derived"));
        Assert.NotNull(Load(Wrap(Newest($"{VersionTwo[..start]}{{\"unavailable\":\"unidentified\"}}{VersionTwo[end..]}"), arrays, "derived")));
    }

    [Theory]
    [InlineData("notInterior", "close enough to an interior maximum")]
    [InlineData("indefinite", "not positive definite")]
    [InlineData("outOfRange", "Could not evaluate")]
    [InlineData("unidentified", "not locally identifiable")]
    [InlineData("lostDigits", "Subtract an origin")]
    public void AReloadedFitGivesTheReasonForNoTests(string word, string reason)
    {
        var arrays = Arrays();
        foreach (var name in arrays.Keys.Where(name => name.StartsWith("satterthwaite", StringComparison.Ordinal)).ToArray())
        {
            arrays.Remove(name);
        }

        var start = VersionTwo.IndexOf("{\"root\"", StringComparison.Ordinal);
        var end = VersionTwo.IndexOf(",\"kenwardRoger\"", StringComparison.Ordinal);
        var fit = Load(Wrap($"{VersionTwo[..start]}{{\"unavailable\":\"{word}\"}}{VersionTwo[end..]}", arrays, "derived"));
        var error = Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(0));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        Assert.Equal(4, fit.KenwardRoger.GetCoefficientTest(0).DegreesOfFreedom);
    }

    [Fact]
    public void ABadArrayFailsWithANamedError()
    {
        const double NaN = double.NaN;
        foreach (var name in Arrays().Keys)
        {
            // Every number must be finite, and every shape must match the schema.
            var (values, shape) = Arrays()[name];
            var changed = ((double[])values).ToArray();
            changed[^1] = NaN;
            Gaussian("InvalidValue", name, changed, shape);
            changed[^1] = double.PositiveInfinity;
            Gaussian("InvalidValue", name, changed, shape);
            Gaussian("DimensionMismatch", name, [.. (double[])values, 1], values.Length + 1);
            Gaussian("DimensionMismatch", name, (double[])values, [.. shape, 1]);
        }

        Gaussian("InvalidValue", "covariance", [-1], 1, 1);
        Gaussian("InvalidValue", "covarianceFactor", [1.500001], 1, 1);
        Gaussian("InvalidValue", "varying.0.covariance", [-1], 1, 1);
        Gaussian("InvalidValue", "satterthwaite.root", [0], 1, 1);
        Gaussian("InvalidValue", "satterthwaite.scales", [2, 0], 2);
        Gaussian("InvalidValue", "satterthwaite.information", [1, 0.5, 0.25, 1], 2, 2);
        Gaussian("InvalidValue", "satterthwaite.information", [1, 2, 2, 1], 2, 2); // Not positive definite.
        Gaussian("InvalidValue", "kenwardRoger.covariance", [-1], 1, 1);
        Gaussian("InvalidValue", "kenwardRoger.covarianceFactor", [2.000001], 1, 1);
        Gaussian("InvalidValue", "kenwardRoger.weights", [1, 0.5, 0.25, 1], 2, 2);
        Gaussian("InvalidValue", "kenwardRoger.weights", [-0.125, 0, 0, 0.25], 2, 2);
        Gaussian("InvalidValue", "kenwardRoger.weights", [0, 0, 0, 0.25], 2, 2);
        Gaussian("InvalidValue", "kenwardRoger.weights", [1e-200, 2, 2, 1e200], 2, 2); // Not positive definite in any units.
        Count("InvalidValue", "covariance", [1, 0.5, 0.5000000000000001, 1], 2, 2);
        Count("InvalidValue", "covariance", [1, 0.500001, 0.500001, 1], 2, 2); // The factor gives a half.
        Count("InvalidValue", "varying.0.covariance", [1, 0.5, 0.5, 4], 2, 2); // The block is diagonal.
        Unstructured([1, 1.00001, 1.00001, 1]); // A correlation above one.
        Unstructured([1e300, 1.1e300, 1.1e300, 1e300]);
        Assert.Equal(0, Load(Block([0, 1e-160, 1e-160, 1])).Varying[0].Covariance[0, 0]);

        static void Unstructured(double[] covariance) => AssertWord("InvalidValue", Block(covariance));

        static byte[] Block(double[] covariance) => Wrap(Replace(Counts, "\"diagonal\"", "\"unstructured\""),
            With(CountArrays(), "varying.0.covariance", covariance, 2, 2));

        static void Gaussian(string word, string name, double[] values, params int[] shape) =>
            AssertWord(word, Wrap(VersionTwo, With(Arrays(), name, values, shape), "derived"));

        static void Count(string word, string name, double[] values, params int[] shape) =>
            AssertWord(word, Wrap(Counts, With(CountArrays(), name, values, shape)));

        static Dictionary<string, (Array Values, int[] Shape)> With(Dictionary<string, (Array Values, int[] Shape)> arrays,
            string name, double[] values, params int[] shape)
        {
            arrays[name] = (values, shape);
            return arrays;
        }
    }

    [Fact]
    public void ANegativeVarianceOfACoefficientFails()
    {
        // The rounding that the reader allows is larger than the smallest double.
        foreach (var method in (string[])["", "kenwardRoger."])
        {
            var arrays = Arrays();
            arrays[method + "covarianceFactor"] = (new[] { 0d }, [1, 1]);
            arrays[method + "covariance"] = (new[] { -double.Epsilon }, [1, 1]);
            AssertWord("InvalidValue", Wrap(VersionTwo, arrays, "derived"));
            arrays[method + "covariance"] = (new[] { 0d }, [1, 1]);
            Assert.NotNull(Load(Wrap(VersionTwo, arrays, "derived")));
        }
    }

    [Fact]
    public void AnAdjustedTestNeedsAnEstimableVarianceBeforeTheAdjustment()
    {
        // The reader does not compare the adjustment with the fit, so a file can have an adjusted variance without a
        // usual one. The degrees of freedom come from the usual one.
        var arrays = Arrays();
        arrays["covariance"] = arrays["covarianceFactor"] = (new[] { 0d }, [1, 1]);
        var fit = Load(Wrap(VersionTwo, arrays, "derived"));
        var error = Assert.Throws<InvalidOperationException>(() => fit.KenwardRoger.GetCoefficientTest(0));
        Assert.Equal("The contrast variance is not estimable.", error.Message);

        // Here both coefficients have a variance, but their usual errors are the same.
        double[] identity = [1, 0, 0, 1];
        double[] larger = [1, 0, 0, 0, 1, 0, 0, 0, 1];
        arrays["coefficients"] = (new[] { 4d, 1 }, [2]);
        arrays["covariance"] = (new[] { 1d, 1, 1, 1 }, [2, 2]);
        arrays["covarianceFactor"] = (new[] { 1d, 0, 1, 0 }, [2, 2]);
        arrays["satterthwaite.root"] = arrays["kenwardRoger.covariance"] = arrays["kenwardRoger.covarianceFactor"] = (identity, [2, 2]);
        arrays["satterthwaite.products"] = arrays["kenwardRoger.derivatives"] = (new[] { 1d, 0, 0, 0, 0, 0, 0, 1 }, [2, 2, 2]);
        arrays["satterthwaite.information"] = arrays["kenwardRoger.weights"] = (larger, [3, 3]);
        arrays["satterthwaite.scales"] = (new[] { 1d, 1, 1 }, [3]);
        arrays["varying.0.covariance"] = (identity, [2, 2]);
        arrays["varying.0.modes"] = (new double[8], [4, 2]);
        fit = Load(Wrap(s_line, arrays, "derived"));
        Assert.Equal(4, fit.KenwardRoger.GetCoefficientTest(0).Statistic);
        var both = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]), Contrast.ForColumn(fit.Schema.Columns[1])).EqualTo();
        Assert.Throws<ArgumentException>("hypothesis", () => fit.KenwardRoger.WaldTest(both));
    }

    [Theory]
    [InlineData(0.1, false)]
    [InlineData(1, true)]
    [InlineData(1e7, true)]
    [InlineData(1e8, false)]
    public void ATestNeedsDegreesOfFreedomInTheRangeOfItsDistribution(double scale, bool answers)
    {
        // Every derivative is the covariance itself, and the information of each of the three variances is the square of the scale.
        // So the relative variance of any squared error is 3 / scale², and the degrees of freedom are 2 divided by it, for one
        // coefficient or both. The distributions take 0.01 to 1e15.
        var expected = 2 * scale * scale / 3;
        double[] identity = [1, 0, 0, 1];
        double[] derivatives = [.. identity, .. identity];
        var weight = 1 / (scale * scale);
        var arrays = Arrays();
        arrays["coefficients"] = (new[] { 4d, 1 }, [2]);
        foreach (var name in (string[])["covariance", "covarianceFactor", "satterthwaite.root", "kenwardRoger.covariance",
            "kenwardRoger.covarianceFactor", "varying.0.covariance"])
        {
            arrays[name] = (identity, [2, 2]);
        }

        arrays["satterthwaite.products"] = arrays["kenwardRoger.derivatives"] = (derivatives, [2, 2, 2]);
        arrays["satterthwaite.information"] = (new[] { 1d, 0, 0, 0, 1, 0, 0, 0, 1 }, [3, 3]);
        arrays["satterthwaite.scales"] = (new[] { scale, scale, scale }, [3]);
        arrays["kenwardRoger.weights"] = (new[] { weight, 0, 0, 0, weight, 0, 0, 0, weight }, [3, 3]);
        arrays["varying.0.modes"] = (new double[8], [4, 2]);
        var fit = Load(Wrap(s_line, arrays, "derived"));
        var both = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]), Contrast.ForColumn(fit.Schema.Columns[1])).EqualTo();
        Func<double>[] tests =
        [
            () => fit.GetCoefficientTest(0).DegreesOfFreedom,
            () => fit.WaldTest(both).DenominatorDegreesOfFreedom,
            () => fit.KenwardRoger.GetCoefficientTest(0).DegreesOfFreedom,
            () => fit.KenwardRoger.WaldTest(both).DenominatorDegreesOfFreedom,
        ];
        foreach (var test in tests)
        {
            if (answers)
            {
                Assert.Equal(1, test() / expected, 1e-12);
            }
            else
            {
                Assert.Contains("degrees of freedom", Assert.Throws<InvalidOperationException>(() => test()).Message, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(double.Epsilon, 0)] // The derivative of the variance divided by its scale overflows.
    [InlineData(1e-300, 1 - 1e-12)] // Only its product with the inverse of the information overflows.
    public void ATestWithAnUncertaintyOutsideTheRangeOfADoubleIsRefused(double scale, double correlation)
    {
        var arrays = Arrays();
        arrays["satterthwaite.scales"] = (new[] { scale, 2 }, [2]);
        arrays["satterthwaite.information"] = (new[] { 1, correlation, correlation, 1 }, [2, 2]);
        var fit = Load(Wrap(VersionTwo, arrays, "derived"));
        var mean = Contrast.ForColumn(fit.Schema.Columns[0]);
        Func<object>[] tests =
        [
            () => fit.GetCoefficientTest(0),
            () => fit.WaldTest(mean.EqualTo()),
            () => fit.Estimate(mean)[0],
        ];
        foreach (var test in tests)
        {
            var error = Assert.Throws<InvalidOperationException>(test);
            Assert.Equal("The contrast variance uncertainty is not estimable.", error.Message);
        }
    }

    [Fact]
    public void WeightsInVeryDifferentUnitsLoad()
    {
        var arrays = Arrays();
        arrays["kenwardRoger.weights"] = (new[] { 1e-200, 0.5, 0.5, 1e200 }, [2, 2]);
        Assert.NotNull(Load(Wrap(VersionTwo, arrays, "derived")).KenwardRoger);
    }

    [Fact]
    public void WeightsWhoseCorrelationIsAboveTheRangeFail()
    {
        // The entries are finite, but the covariance divided by both standard errors is not.
        var arrays = Arrays();
        arrays["kenwardRoger.weights"] = (new[] { 1e-300, 1e200, 1e200, 1e-300 }, [2, 2]);
        AssertWord("InvalidValue", Wrap(VersionTwo, arrays, "derived"));
    }

    [Fact]
    public void ThreeCorrelationsMustBePossibleTogether()
    {
        // Each pair alone is possible. All three are not, and the variance of a sum of the three would be negative.
        double[] independent = [1, 0, 0, 0, 1, 0, 0, 0, 1];
        double[] singular = [1, 1, 1, 1, 1, 1, 1, 1, 1];
        double[] coefficients = [0.5, 2, 1];
        double[] impossible = [1, -0.9, -0.9, -0.9, 1, -0.9, -0.9, -0.9, 1];
        var content = Replace(Counts, "\"divisor\":1}]", "\"divisor\":1},{\"name\":\"z\",\"kind\":\"continuous\",\"type\":\"float64\",\"center\":0,\"divisor\":1}]");
        content = Replace(content, "\"terms\":[[0]],\"columns\":[\"Intercept\",\"x\"]", "\"terms\":[[0],[1]],\"columns\":[\"Intercept\",\"x\",\"z\"]");
        content = Replace(content, "\"diagonal\"", "\"unstructured\"");
        var arrays = new Dictionary<string, (Array Values, int[] Shape)>
        {
            ["coefficients"] = (coefficients, [3]),
            ["covariance"] = (independent, [3, 3]),
            ["covarianceFactor"] = (independent, [3, 3]),
            ["varying.0.covariance"] = (singular, [3, 3]),
            ["varying.0.modes"] = (new double[9], [3, 3]),
        };
        Assert.Equal(3, Load(Wrap(content, arrays)).Rank);
        arrays["varying.0.covariance"] = (impossible, [3, 3]);
        AssertWord("InvalidValue", Wrap(content, arrays));
    }

    [Theory]
    [InlineData("[3]", 1, 12)]
    [InlineData("[3,1,2,4]", 4, 1)]
    public void ABlockNeedsTwoGroupsAndTwoRows(string keys, int groups, int observations)
    {
        var content = Replace(Counts, "\"keys\":[3,1,2]", $"\"keys\":{keys}");
        content = Replace(Replace(content, "\"observations\":12,\"iterations\":7", $"\"observations\":{observations},\"iterations\":8"),
            "\"inputs\":[{\"name\":\"x\",\"kind\":\"continuous\",\"type\":\"float64\",\"center\":0,\"divisor\":1}],\"terms\":[[0]],\"columns\":[\"Intercept\",\"x\"]",
            "\"inputs\":[],\"terms\":[],\"columns\":[\"Intercept\"]");
        double[] one = [1];
        AssertWord("DimensionMismatch", Wrap(content, new()
        {
            ["coefficients"] = (one, [1]),
            ["covariance"] = (one, [1, 1]),
            ["covarianceFactor"] = (one, [1, 1]),
            ["varying.0.covariance"] = (one, [1, 1]),
            ["varying.0.modes"] = (new double[groups], [groups, 1]),
        }));
    }

    [Fact]
    public void MoreLevelsThanRowsLoad()
    {
        // Two of the four schools can have no rows, but one of the others needs a second row.
        var fit = Load(Wrap(Replace(VersionTwo, "\"observations\":12", "\"observations\":3"), Arrays(), "derived"));
        AssertWord("DimensionMismatch", Wrap(Replace(VersionTwo, "\"observations\":12", "\"observations\":2"), Arrays(), "derived"));
        Assert.Equal(4, fit.Varying[0].Groups.Count);
    }

    [Fact]
    public void AGroupThatIsAlsoAPredictorNeedsTheSameType()
    {
        var shared = Replace(Counts, "\"name\":\"school\"", "\"name\":\"x\"");
        AssertWord("InvalidValue", Wrap(shared, CountArrays()));

        // With one type, every key that the fit knows can give a prediction.
        var fit = Load(Wrap(Replace(shared, "\"type\":\"float64\"", "\"type\":\"int32\""), CountArrays()));
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1, 2, 3], name: "x")];
        var rows = fit.Schema.Transform(frame);
        var effects = fit.Varying[0];
        Assert.Equal(3, fit.PredictMean(rows, [effects.ForRows(rows, ((GroupIndex<int>)effects.Groups).Map([1, 2, 3]))],
            Offset.LogExposure([1d, 1, 1])).Length);
    }

    [Fact]
    public void ACategoricalPredictorCanAlsoBeTheGroup()
    {
        // The factor lists the schools in another order and has a coding of its own.
        int[] schools = [1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4];
        double[] x = [.. Enumerable.Range(0, 16).Select(i => i % 4 - 1.5)];
        double[] y = [.. Enumerable.Range(0, 16).Select(i => schools[i] + (x[i] * Math.Sin(schools[i] * 2.1)) + (0.2 * Math.Sin(7.7 * i)))];
        var series = Series.Create(schools, name: "school");
        var spec = new RegressionSpec(new DesignMatrixBuilder().Intercept().Categorical(series, Coding.Sum(), [4, 2, 1, 3]).Build(),
            Response.Gaussian(y), Link.Identity).WithVarying(GroupIndex.Create(series, [3, 1, 2, 4]), new DesignMatrixBuilder().Continuous("x", x).Build());
        var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
        var bytes = Save(fit);
        var loaded = Load(bytes);
        Assert.Equal(Predict(fit), Predict(loaded));

        // No key of the group is a level of the factor, so no row could have both.
        var position = bytes.AsSpan().IndexOf("\"keys\":[3,1,2,4]"u8);
        "\"keys\":[7,5,6,8]"u8.CopyTo(bytes.AsSpan(position));
        SHA256.HashData(bytes.AsSpan(..^32)).CopyTo(bytes, bytes.Length - 32);
        AssertWord("InvalidValue", bytes);

        static double[] Predict(MixedModelFit fit)
        {
            ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1, 4], name: "school"), ReadOnlySeries.Create([0.5, -1], name: "x")];
            var effects = fit.Varying[0];
            return fit.PredictMean(fit.Schema.Transform(frame), [effects.ForRows(effects.Schema.Transform(frame), ((GroupIndex<int>)effects.Groups).Map([1, 4]))]);
        }
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void NoListOfAFitCanBeChanged(string example)
    {
        // A caller could otherwise swap two blocks, and a save would write them against the wrong schemas.
        var fit = MixedFitExamples.All[example]();
        Check(fit, []);
        Check(Load(Save(fit)), []);

        static void Check(object item, HashSet<object> seen)
        {
            if (!seen.Add(item))
            {
                return;
            }

            foreach (var property in item.GetType().GetProperties().Where(property => property.GetIndexParameters().Length == 0 &&
                !property.PropertyType.IsByRefLike && property.PropertyType.Namespace != nameof(System)))
            {
                object? value;
                try
                {
                    value = property.GetValue(item);
                }
                catch (System.Reflection.TargetInvocationException error) when (error.InnerException is InvalidOperationException)
                {
                    continue; // A loaded fit has no training rows, and some fits have no small-sample tests.
                }

                if (value is System.Collections.IEnumerable list)
                {
                    Assert.False(list is Array { Length: > 0 } || list is System.Collections.IList { IsReadOnly: false } and not Array, $"{item.GetType().Name}.{property.Name} can be changed.");
                    // A read-only wrapper can expose its backing list through the non-generic collection interface.
                    if (list is System.Collections.ICollection { Count: > 0 } collection)
                    {
                        try
                        {
                            Assert.False(collection.SyncRoot is System.Collections.IList { IsReadOnly: false },
                                $"{item.GetType().Name}.{property.Name} can be changed through SyncRoot.");
                        }
                        catch (NotSupportedException)
                        {
                            // Immutable arrays have no synchronization object.
                        }
                    }

                    foreach (var element in list.Cast<object>().Where(element =>
                        element.GetType().Namespace is "Axiotypic.Statistics.Modeling" or "Axiotypic.Statistics.Regression"))
                    {
                        Check(element, seen);
                    }
                }
                else if (value?.GetType().Namespace is "Axiotypic.Statistics.Modeling" or "Axiotypic.Statistics.Regression")
                {
                    Check(value, seen);
                }
            }
        }
    }

    [Fact]
    public void AnAdjustmentThatNeedsTooLargeAMatrixFailsBeforeTheFirstByte()
    {
        // The square of this number is the first one that does not fit in an int.
        const int Groups = 46_341;
        int[] keys = [.. Enumerable.Range(0, 2 * Groups).Select(i => i / 2)];
        double[] y = [.. keys.Select((key, i) => (2d * (key % 3)) + (i % 2))];
        var design = new DesignMatrixBuilder(y.Length).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(GroupIndex.Create(Series.Create(keys, name: "group"), [.. Enumerable.Range(0, Groups)]), design);
        var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
        using var stream = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() => fit.Save(stream, includeKenwardRoger: true));
        Assert.StartsWith("LimitExceeded. ", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
        fit.Save(stream);
        Assert.NotEqual(0, stream.Length);
        var refused = Assert.Throws<InvalidOperationException>(() => fit.KenwardRoger);
        Assert.Contains("46,340", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAliasedDesignHasNoMixedFitToSave()
    {
        // The rules for contrasts of an aliased design therefore need nothing in the file.
        double[] x = [.. Enumerable.Range(0, 12).Select(i => i % 5 + 0.5)];
        var aliased = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("twice", [.. x.Select(v => 2 * v)]).Build();
        var groups = GroupIndex.Create(Series.Create([.. Enumerable.Range(0, 12).Select(i => i / 3)], name: "group"), [0, 1, 2, 3]);
        var spec = new RegressionSpec(aliased, Response.Gaussian([.. x.Select((v, i) => v + Math.Sin(3 * i))]), Link.Identity)
            .WithVarying(groups, new DesignMatrixBuilder(12).Intercept().Build());
        Assert.True(GeneralizedLinearMixedModel.Fit(spec).Value is RankDeficient);
        Assert.Throws<ArgumentException>("spec", () => GeneralizedLinearModel.FitEstimable(spec));

        // A contrast of a loaded fit is accepted or refused by the rank of new rows, as for the original.
        foreach (var fit in new[] { MixedFitExamples.All["reml"](), Load(Save(MixedFitExamples.All["reml"]())) })
        {
            ReadOnlyDataFrame frame = [ReadOnlySeries.Create([3d, 3, 3], name: "x")];
            var rows = fit.Schema.Transform(frame);
            var rank = DesignRank.Find(rows);
            Assert.Equal(1, rank.Rank);
            Assert.False(rank.IsEstimable(Contrast.ForColumn(fit.Schema.Columns[1])));
            Assert.True(rank.IsEstimable(Contrast.Linear(fit.Schema, rows.RowSpan(0))));
        }
    }

    [Fact]
    public void AnAdjustedCovarianceMustMatchItsFactor()
    {
        var fit = MixedFitExamples.All["dense"]();
        var bytes = Save(fit, includeKenwardRoger: true);
        var adjusted = fit.KenwardRoger.Covariance;
        var (first, second) = (Math.Sqrt(adjusted[0, 0]), Math.Sqrt(adjusted[1, 1]));
        AssertWord("InvalidValue", WithPair(5 * first * second));

        // The reader allows this much for rounding. The tests use the factor, so they do not change.
        var loaded = Load(WithPair(adjusted[0, 1] + (5e-10 * first * second)));
        double[] weights = [1 / first, -1 / second];
        Assert.Equal(fit.KenwardRoger.TTest(Contrast.Linear(fit.Schema, weights).EqualTo()),
            loaded.KenwardRoger.TTest(Contrast.Linear(loaded.Schema, weights).EqualTo()));

        byte[] WithPair(double value)
        {
            var changed = bytes.ToArray();
            var old = BitConverter.GetBytes(fit.KenwardRoger.Covariance[0, 1]);
            for (var copies = 0; copies < 2; copies++)
            {
                var position = changed.AsSpan().IndexOf(old);
                Assert.True(position > 0);
                BitConverter.GetBytes(value).CopyTo(changed, position);
            }

            SHA256.HashData(changed.AsSpan(..^32)).CopyTo(changed, changed.Length - 32);
            return changed;
        }
    }

    [Fact]
    public void AModeOfAGroupWithOneRowGivesItsCountBack()
    {
        // The documentation warns of this. The slope of the log likelihood is zero at the mode, so y = mean + mode / variance.
        int[] counts = [3, 0, 7, 1, 12, 2, 5, 0, 4, 9, 1, 30];
        int[] people = [.. Enumerable.Range(1, counts.Length)];
        var design = new DesignMatrixBuilder(counts.Length).Intercept().Build();
        var fit = Load(Save(GeneralizedLinearMixedModel.Fit(new RegressionSpec(design, Response.Poisson(counts), Link.Log)
            .WithVarying(GroupIndex.Create(Series.Create(people, name: "person"), people), design)).GetFitOrThrow()));
        Assert.Equal(SavedTrainingData.None, fit.TrainingData);
        var effects = fit.Varying[0];
        for (var i = 0; i < counts.Length; i++)
        {
            var mode = effects.Modes[i, 0];
            Assert.Equal(counts[i], Math.Exp(fit.Coefficients.AsReadOnlySpan()[0] + mode) + (mode / effects.Covariance[0, 0]), 1e-3);
        }
    }

    [Fact]
    public void ACutOrChangedFileFailsWithANamedError()
    {
        var bytes = Wrap(VersionTwo, Arrays(), "derived");
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", bytes[..length]);
        }

        AssertWord("TrailingData", [.. bytes, 0]);
        AssertWord("InvalidValue", Wrap(VersionTwo, Arrays(), "rows"));
        AssertWord("InvalidValue", Wrap(Counts, CountArrays(), "derived"));
        bytes[^40] ^= 1;
        AssertWord("Damaged", bytes);
    }

    [Fact]
    public void ASmallFileCannotDescribeAHugeFit()
    {
        // Forty thousand columns that vary together have 800 million variance parameters.
        const int Columns = 40_000;
        var inputs = string.Join(',', Enumerable.Range(0, Columns).Select(i => $$"""{"name":"x{{i}}","kind":"continuous","type":"float64","center":0,"divisor":1}"""));
        var terms = string.Join(',', Enumerable.Range(0, Columns).Select(i => $"[{i}]"));
        var names = string.Join(',', Enumerable.Range(0, Columns).Select(i => $"\"x{i}\""));
        var content = Replace(Counts, """{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}""", inputs);
        content = Replace(content, "\"terms\":[[0]],\"columns\":[\"Intercept\",\"x\"]", $"\"terms\":[{terms}],\"columns\":[\"Intercept\",{names}]");
        var bytes = Wrap(Replace(content, "\"diagonal\"", "\"unstructured\""), CountArrays());
        AssertWord("DimensionMismatch", bytes); // The file has 12 observations.
        AssertWord("DimensionMismatch", Wrap(Replace(Replace(content, "\"diagonal\"", "\"unstructured\""), "\"observations\":12", "\"observations\":50000"), CountArrays()));

        var small = Wrap(Counts, CountArrays());
        AssertWord("LimitExceeded", small, new() { MaxColumns = 1 });
        AssertWord("LimitExceeded", small, new() { MaxFileBytes = small.Length - 1 });
        AssertWord("LimitExceeded", small, new() { MaxArrays = 5 });
    }

    [Fact]
    public void AFileOfAnotherKindFails()
    {
        using var stream = new MemoryStream();
        FitExamples.All["gaussian"]().Save(stream);
        AssertWord("UnsupportedContent", stream.ToArray());
        AssertWord("UnsupportedContent", File.ReadAllBytes(Path.Combine("SavedFits", "poisson.v1.fit")));
        AssertWord("Truncated", []);
        AssertWord("LimitExceeded", Encoding.UTF8.GetBytes("""{"coefficients":[1,2,3],"family":"gaussian"}"""));
        using var mixed = new MemoryStream(Wrap(Counts, CountArrays()));
        var error = Assert.Throws<FormatException>(() => GeneralizedLinearModel.Load<RegressionFit>(mixed));
        Assert.StartsWith("UnsupportedContent. ", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => GeneralizedLinearMixedModel.Load(null!));
    }

    [Fact]
    public void AReloadedFitHasItsOwnSchemasAndGroups()
    {
        var fit = MixedFitExamples.All["reml"]();
        var loaded = Load(Save(fit));
        Assert.Same(loaded.Varying[0].Groups, loaded.Varying[1].Groups);
        Assert.False(loaded.Varying[0].Groups.SharesLevels(fit.Varying[0].Groups));
        var original = MixedFitExamples.Map(fit, ["S1", "S2", "S3", "S4"]);
        Assert.Throws<ArgumentException>(() => loaded.Varying[0].ForRows(original[0].Design, original[0].Groups));
        Assert.Throws<ArgumentException>(() => loaded.Estimate(Contrast.ForColumn(fit.Schema.Columns[0])));

        // The training data had a fixed offset, so a prediction needs one too.
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1d], name: "x")];
        var rows = loaded.Schema.Transform(frame);
        Assert.Throws<ArgumentException>(() => loaded.PredictPopulationMean(rows));
        Assert.Throws<ArgumentException>(() => loaded.PredictPopulationMean(rows, Offset.LogExposure([1d])));
        Assert.Single(loaded.PredictPopulationMean(rows, Offset.Fixed([1d])));
    }

    private static void AssertWord(string word, byte[] bytes, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream(bytes);
        var error = Assert.Throws<FormatException>(() => GeneralizedLinearMixedModel.Load(stream, limits));
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
    }

    private static MixedModelFit Load(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return GeneralizedLinearMixedModel.Load(stream);
    }

    private static byte[] Save(MixedModelFit fit, bool includeKenwardRoger = false)
    {
        using var stream = new MemoryStream();
        fit.Save(stream, includeKenwardRoger: includeKenwardRoger);
        return stream.ToArray();
    }
}
