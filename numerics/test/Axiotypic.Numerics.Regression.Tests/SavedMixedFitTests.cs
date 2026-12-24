// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using System.Text;
using Axiotypic.Modeling;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.Numerics.Regression.SavedFitFile;

namespace Axiotypic.Numerics.Regression;

public sealed class SavedMixedFitTests
{
    // Version 2 of the format, written out by hand. Every later version of the library must still read it.
    private const string VersionTwo =
        """{"format":"axiotypic.regression-fit","version":2,"method":"restrictedMaximumLikelihood","family":"gaussian","link":"identity","observations":12""" +
        ""","iterations":7,"projectedGradientNorm":0,"factorization":"sparse","dispersion":1,"logLikelihood":-21.5,"coefficients":{"array":"coefficients"}""" +
        ""","covariance":{"array":"covariance"},"varying":[{"singular":false,"covariance":{"array":"varying.0.covariance"},"modes":{"array":"varying.0.modes"}}]""" +
        ""","satterthwaite":{"root":{"array":"satterthwaite.root"},"products":{"array":"satterthwaite.products"},"scales":{"array":"satterthwaite.scales"}""" +
        ""","information":{"array":"satterthwaite.information"}},"kenwardRoger":{"covariance":{"array":"kenwardRoger.covariance"}""" +
        ""","derivatives":{"array":"kenwardRoger.derivatives"},"weights":{"array":"kenwardRoger.weights"}},"schema":""" +
        """{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[],"terms":[],"columns":["Intercept"]""" +
        ""","groups":[{"name":"school","type":"int32","comparer":"default","keys":[3,1,2,4]}],"varying":[{"group":0,"covariance":"unstructured"}]}}""";

    private const string Counts =
        """{"format":"axiotypic.regression-fit","version":2,"method":"laplace","family":"poisson","link":"log","offset":"logExposure","observations":12""" +
        ""","iterations":7,"projectedGradientNorm":1E-07,"factorization":"dense","dispersion":1,"logLikelihood":-21.5,"coefficients":{"array":"coefficients"}""" +
        ""","covariance":{"array":"covariance"},"varying":[{"singular":true,"covariance":{"array":"varying.0.covariance"},"modes":{"array":"varying.0.modes"}}],"schema":""" +
        """{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}]""" +
        ""","terms":[[0]],"columns":["Intercept","x"],"groups":[{"name":"school","type":"int32","comparer":"default","keys":[3,1,2]}],"varying":[{"group":0,"covariance":"diagonal"}]}}""";

    private static Dictionary<string, (Array Values, int[] Shape)> Arrays() => new()
    {
        ["coefficients"] = (new[] { 4d }, [1]),
        ["covariance"] = (new[] { 2.25 }, [1, 1]),
        ["varying.0.covariance"] = (new[] { 6.25 }, [1, 1]),
        ["varying.0.modes"] = (new[] { 1, -3, -1, 2.5 }, [4, 1]),
        ["satterthwaite.root"] = (new[] { 0.75 }, [1, 1]),
        ["satterthwaite.products"] = (new[] { 1d }, [1, 1, 1]),
        ["satterthwaite.scales"] = (new[] { 2d, 2 }, [2]),
        ["satterthwaite.information"] = (new[] { 1d, 0, 0, 1 }, [2, 2]),
        ["kenwardRoger.covariance"] = (new[] { 4d }, [1, 1]),
        ["kenwardRoger.derivatives"] = (new[] { 2.25 }, [1, 1, 1]),
        ["kenwardRoger.weights"] = (new[] { 0.25, 0, 0, 0.25 }, [2, 2]),
    };

    private static Dictionary<string, (Array Values, int[] Shape)> CountArrays() => new()
    {
        ["coefficients"] = (new[] { 0.5, 2 }, [2]),
        ["covariance"] = (new[] { 1, 0.5, 0.5, 1 }, [2, 2]),
        ["varying.0.covariance"] = (new[] { 1d, 0, 0, 4 }, [2, 2]),
        ["varying.0.modes"] = (new[] { 0.1, 0.2, 0.3, 0.4, 0.5, 0.6 }, [3, 2]),
    };

    [Fact]
    public void AGaussianFileHasTheDocumentedText()
    {
        var bytes = Wrap(VersionTwo, Arrays(), "derived");
        var fit = Load(bytes);
        Assert.Equal(bytes, Save(fit, includeKenwardRoger: true));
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
        // Both derivatives equal the covariance, so the second moment is 0.25 + 0.25.
        var adjusted = fit.KenwardRoger.GetCoefficientTest(0);
        Assert.Equal((4, 2, 4), (adjusted.Estimate, adjusted.StandardError, adjusted.DegreesOfFreedom));
    }

    [Fact]
    public void ACountFileHasTheDocumentedText()
    {
        var bytes = Wrap(Counts, CountArrays());
        var fit = Load(bytes);
        Assert.Equal(bytes, Save(fit));
        Assert.Equal((SavedTrainingData.None, true), (fit.TrainingData, fit.IsSingular));
        var rows = fit.Schema.Transform(new ReadOnlyDataFrame([ReadOnlySeries.Create([1d], name: "x")]));
        var mapped = fit.Varying[0].ForRows(rows, Assert.IsType<GroupIndex<int>>(fit.Varying[0].Groups).Map([1]));
        Assert.Equal(3 * Math.Exp(2.5 + 0.7), fit.PredictMean(rows, [mapped], Offset.LogExposure([3d]))[0], 1e-12);
    }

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
        Assert.InRange(MixedFitExamples.All["small response"]().Dispersion, 1e-303, 1e-298);
        Assert.InRange(MixedFitExamples.All["large response"]().Dispersion, 1e298, 1e303);

        static string Text(string example) => Content(Save(MixedFitExamples.All[example]()));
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
    [InlineData("UnknownVersion", "\"version\":2,", "\"version\":3,\"later\":0,")]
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
            ["varying.0.covariance"] = (new[] { effects.Covariance[0, 0] }, [1, 1]),
            ["varying.0.modes"] = (new[] { effects.Modes[0, 0], effects.Modes[1, 0], effects.Modes[2, 0] }, [3, 1]),
        };
        var content = Content(Save(fit));
        Assert.True(Load(Wrap(content, arrays, "derived")).IsSingular);
        AssertWord("InvalidValue", Wrap(Replace(content, "{\"unavailable\":\"singular\"}", "{\"unavailable\":\"unidentified\"}"), arrays, "derived"));
        AssertWord("UnknownType", Wrap(Replace(content, "{\"unavailable\":\"singular\"}", "{\"unavailable\":\"other\"}"), arrays, "derived"));
        AssertWord("UnknownField", Wrap(Replace(content, "{\"unavailable\":\"singular\"}", "{\"unavailable\":\"singular\",\"root\":1}"), arrays, "derived"));
        AssertWord("InvalidValue", Wrap(content, arrays, "none"));
    }

    [Theory]
    [InlineData("notInterior", "close enough to an interior maximum")]
    [InlineData("indefinite", "not positive definite")]
    [InlineData("outOfRange", "Could not evaluate")]
    [InlineData("unidentified", "not locally identifiable")]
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
        Gaussian("InvalidValue", "varying.0.covariance", [-1], 1, 1);
        Gaussian("InvalidValue", "satterthwaite.root", [0], 1, 1);
        Gaussian("InvalidValue", "satterthwaite.scales", [2, 0], 2);
        Gaussian("InvalidValue", "satterthwaite.information", [1, 0.5, 0.25, 1], 2, 2);
        Gaussian("InvalidValue", "satterthwaite.information", [1, 2, 2, 1], 2, 2); // Not positive definite.
        Gaussian("InvalidValue", "kenwardRoger.covariance", [-1], 1, 1);
        Gaussian("InvalidValue", "kenwardRoger.weights", [1, 0.5, 0.25, 1], 2, 2);
        Count("InvalidValue", "covariance", [1, 0.5, 0.5000000000000001, 1], 2, 2);
        Count("InvalidValue", "covariance", [1, 1.00001, 1.00001, 1], 2, 2); // A correlation above one.
        Count("InvalidValue", "covariance", [1e300, 1.1e300, 1.1e300, 1e300], 2, 2);
        Count("InvalidValue", "varying.0.covariance", [1, 0.5, 0.5, 4], 2, 2); // The block is diagonal.
        Assert.Equal(0, Load(Wrap(Counts, With(CountArrays(), "covariance", [0, 1e-160, 1e-160, 1], 2, 2))).Covariance[0, 0]);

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
    public void AnImpossibleAdjustedCovarianceGivesAnErrorAndNeverNaN()
    {
        var fit = MixedFitExamples.All["dense"]();
        var bytes = Save(fit, includeKenwardRoger: true);
        var adjusted = fit.KenwardRoger.Covariance;
        var (first, second) = (Math.Sqrt(adjusted[0, 0]), Math.Sqrt(adjusted[1, 1]));
        AssertWord("InvalidValue", WithPair(5 * first * second));

        // The reader allows this much for rounding, and the variance of this difference is then below zero.
        var loaded = Load(WithPair(first * second * (1 + 5e-10)));
        var difference = Contrast.Linear(loaded.Schema, [1 / first, -1 / second]).EqualTo();
        Assert.Contains("not estimable", Assert.Throws<InvalidOperationException>(() => loaded.KenwardRoger.TTest(difference)).Message,
            StringComparison.Ordinal);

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
