// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks that a predictor gives the same bits as the fit that it came from.</summary>
public sealed class PredictorExportTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    public static TheoryData<string> FixedFits => [.. FitExamples.All.Keys];

    public static TheoryData<string> MixedFits => [.. MixedFitExamples.All.Keys];

    [Theory]
    [MemberData(nameof(FixedFits))]
    public void AFixedFitAndItsPredictorGiveTheSameBits(string example)
    {
        var fit = FitExamples.All[example]();
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([1 / 3d, double.NaN, 5, -0.7, 1.1], name: "x"),
            ReadOnlySeries.Create(["c", "B", "a", null!, "A"], name: "k"),
            ReadOnlySeries.Create([0.1f, 4, 7, -3, 2], name: "z"),
            ReadOnlySeries.Create([0.5, 1, -2, 0, double.NaN], name: "offset"),
            ReadOnlySeries.Create([1d, 2, 3, 0.5, 1 / 7d], name: "exposure"),
        ];
        var offset = fit.Specification.Offset is not { } given ? null
            : given.IsLogExposure ? Offset.LogExposure(frame.Column<double>("exposure")) : Offset.Fixed(frame.Column<double>("offset"));
        var rows = fit.Schema.Inputs.Count == 0 ? fit.Schema.Transform(5) : fit.Schema.Transform(frame);
        var expected = fit.PredictMean(rows, offset);
        Assert.True(double.IsFinite(expected[0]) && double.IsFinite(expected[2]));

        using var saved = new MemoryStream();
        fit.Save(saved);
        saved.Position = 0;
        var loaded = GeneralizedLinearModel.Load<RegressionFit>(saved);
        var predictor = fit.ToPredictor();
        var fromFile = loaded.ToPredictor(new PredictorOptions
        {
            ResponseName = fit.Specification.Response.Name,
            OffsetColumn = offset is null ? null : Col.Named<double>(offset.Name),
        });
        CheckBits(expected, frame, predictor, fromFile, fit.ToPredictor(new PredictorOptions { IncludeCovariance = false }));
        Assert.Equal(Save(predictor), Save(fromFile));

        Assert.Equal(fit is GaussianFit { DegreesOfFreedom: > 0 } or CountFit, predictor.HasCovariance);
        Assert.Equal((fit.Specification.Response.Family, fit.Specification.Link, fit.Specification.Response.Name),
            (predictor.Family, predictor.Link, predictor.ResponseName));
        Assert.Equal(RunVersion, predictor.LibraryVersion);
    }

    [Theory]
    [MemberData(nameof(MixedFits))]
    public void AMixedFitAndItsPredictorGiveTheSameBits(string example)
    {
        // Known keys in other rows, a declared key without training rows and a missing predictor.
        string[] schools = ["s11", "unused", "S3", "s0"];
        var fit = MixedFitExamples.All[example]();
        var frame = MixedFitExamples.Frame(schools);
        var offset = fit.Specification.Offset is not { } given ? null
            : given.IsLogExposure ? Offset.LogExposure(frame.Column<double>("exposure")) : Offset.Fixed(frame.Column<double>("offset"));
        var expected = fit.PredictMean(MixedFitExamples.NewRows(fit.Schema, 4), MixedFitExamples.Map(fit, schools), offset);
        Assert.True(double.IsFinite(expected[0]) && double.IsFinite(expected[3]));

        using var saved = new MemoryStream();
        fit.Save(saved);
        saved.Position = 0;
        var predictor = fit.ToPredictor();
        var fromFile = GeneralizedLinearMixedModel.Load(saved).ToPredictor(new PredictorOptions
        {
            ResponseName = fit.Specification.Response.Name,
            OffsetColumn = offset is null ? null : Col.Named<double>(offset.Name),
        });
        CheckBits(expected, frame, predictor, fromFile);
        Assert.Equal(Save(predictor), Save(fromFile));
        Assert.Equal((false, fit.IsSingular), (predictor.HasCovariance, predictor.IsSingular));

        frame = MixedFitExamples.Frame(["s11", "s12", "S3", "s0"]);
        if (predictor.Inputs.Any(input => input.Name == "school"))
        {
            var error = Assert.Throws<ArgumentException>(() => predictor.Predict(frame));
            Assert.StartsWith("Missing or unknown group 'school' at row 1.", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheFilesReachEveryBranchOfTheFormat()
    {
        Assert.Contains("smallWeights", Text("split response"), StringComparison.Ordinal);
        Assert.DoesNotContain("solver", Text("intercept"), StringComparison.Ordinal);
        Assert.Contains("degreesOfFreedom", Text("intercept"), StringComparison.Ordinal);
        Assert.DoesNotContain("residualScale", Text("saturated"), StringComparison.Ordinal);
        Assert.Contains("\"residualScale\":0,", Text("perfect"), StringComparison.Ordinal);
        Assert.Contains("""{"kind":"logExposure","name":"exposure","type":"float64"}""", Text("poisson"), StringComparison.Ordinal);
        Assert.Contains("""{"kind":"fixed","name":"offset","type":"float64"}""", Text("binomial offset"), StringComparison.Ordinal);
        var small = FitExamples.All["gaussian"]().ToPredictor(new PredictorOptions { IncludeCovariance = false });
        var text = ContentText(Save(small));
        Assert.DoesNotContain("covarianceFactor", text, StringComparison.Ordinal);
        Assert.DoesNotContain("residualNorm", text, StringComparison.Ordinal);
        Assert.Contains("residualScale", text, StringComparison.Ordinal);

        static string Text(string example) => ContentText(Save(FitExamples.All[example]().ToPredictor()));
    }

    [Fact]
    public void TheTrainingFrameWorksForAPrediction()
    {
        // The exposure and the trials are integers, and one column is both a predictor and a group.
        var frame = Visits();
        var x = Formula.Continuous<double>("x");
        var site = Formula.Categorical<string>("site");
        var poisson = GeneralizedLinearModel.FitPoisson(Formula.Poisson("events").On(Formula.Intercept + x + site,
            offset: Formula.LogExposure<int>("days")).Bind(frame)).GetFitOrThrow();
        var predictor = poisson.ToPredictor();
        Assert.Equal("events", predictor.ResponseName);
        Assert.Equal([("x", typeof(double), PredictorInputRoles.Predictor), ("site", typeof(string), PredictorInputRoles.Predictor),
            ("days", typeof(int), PredictorInputRoles.Exposure)], predictor.Inputs.Select(input => (input.Name, input.ItemType, input.Roles)));
        CheckBits([.. poisson.FittedValues], frame, predictor);

        var binomial = GeneralizedLinearModel.FitBinomial(Formula.Binomial<int, short>("passed", "sat").On(Formula.Intercept + x)
            .Bind(frame)).GetFitOrThrow().ToPredictor();
        Assert.Equal(("sat", typeof(short), PredictorInputRoles.Trials),
            (binomial.Inputs[^1].Name, binomial.Inputs[^1].ItemType, binomial.Inputs[^1].Roles));
        var probabilities = binomial.Predict(frame);
        var trials = frame.Column<short>("sat");
        Assert.Equal(probabilities.Select((p, i) => p * trials[i]), binomial.Predict(frame, PredictionScale.ExpectedSuccesses));
    }

    [Fact]
    public void AGroupThatIsAlsoAPredictorIsOneColumn()
    {
        var frame = Visits();
        var x = Formula.Continuous<double>("x");
        var site = Formula.Categorical<string>("site");
        var spec = Formula.Gaussian("score").On(Formula.Intercept + x + site + Formula.Varying(x, Formula.Group<string>("site"))).Bind(frame);
        var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
        var predictor = fit.ToPredictor();
        Assert.Equal([("x", PredictorInputRoles.Predictor), ("site", PredictorInputRoles.Predictor | PredictorInputRoles.Group)],
            predictor.Inputs.Select(input => (input.Name, input.Roles)));
        CheckBits([.. fit.FittedValues], frame, predictor);
    }

    [Fact]
    public void SelectedRowsKeepTheTypesOfTheirColumns()
    {
        var spec = Formula.Binomial<int, short>("passed", "sat").On(Formula.Intercept + Formula.Continuous<double>("x"),
            offset: Formula.FixedOffset<float>("shift")).Bind(Visits()).SelectRows([0, 1, 2, 4, 5, 7, 8, 9]);
        var inputs = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow().ToPredictor().Inputs;
        Assert.Equal([typeof(double), typeof(float), typeof(short)], inputs.Select(input => input.ItemType));
    }

    [Fact]
    public void AFitFromAFileAsksForTheNameOfItsOffset()
    {
        var poisson = Reload(FitExamples.All["poisson"]());
        var error = Assert.Throws<ArgumentException>("options", () => poisson.ToPredictor());
        Assert.Contains("an exposure", error.Message, StringComparison.Ordinal);
        Assert.Contains("PredictorOptions.OffsetColumn", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("options", () => poisson.ToPredictor(new PredictorOptions { TrialsColumn = Col.Named<int>("n") }));

        var predictor = poisson.ToPredictor(new PredictorOptions { OffsetColumn = Col.Named<float>("days") });
        Assert.Null(predictor.ResponseName);
        Assert.Equal(("days", typeof(float), PredictorInputRoles.Exposure),
            (predictor.Inputs[^1].Name, predictor.Inputs[^1].ItemType, predictor.Inputs[^1].Roles));

        using var saved = new MemoryStream();
        MixedFitExamples.All["reml"]().Save(saved);
        saved.Position = 0;
        var mixed = GeneralizedLinearMixedModel.Load(saved);
        Assert.Contains("an offset", Assert.Throws<ArgumentException>("options", () => mixed.ToPredictor()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OptionsHaveToSuitTheModel()
    {
        var gaussian = FitExamples.All["no intercept"]();
        Fails(gaussian, new PredictorOptions { OffsetColumn = Col.Named<double>("offset") }, "no offset");
        Fails(gaussian, new PredictorOptions { TrialsColumn = Col.Named<int>("n") }, "binomial");
        Fails(gaussian, new PredictorOptions { ResponseName = "x" }, "Duplicate input 'x'");
        Fails(gaussian, new PredictorOptions { ResponseName = " " }, "");

        // This fit has one common number of trials, so it knows no column for new rows.
        var binomial = FitExamples.All["binomial offset"]();
        Assert.Equal(["offset"], binomial.ToPredictor().Inputs.Select(input => input.Name));
        var named = binomial.ToPredictor(new PredictorOptions { TrialsColumn = Col.Named<long>("n"), OffsetColumn = Col.Named<int>("shift") });
        Assert.Equal([("shift", typeof(int)), ("n", typeof(long))], named.Inputs.Select(input => (input.Name, input.ItemType)));
        Fails(binomial, new PredictorOptions { TrialsColumn = Col.Named<string>("n") }, "TrialsColumn");
        Fails(binomial, new PredictorOptions { OffsetColumn = Col.Named<bool>("shift") }, "OffsetColumn");
        Fails(binomial, new PredictorOptions { TrialsColumn = Col.Named<int>("offset") }, "Duplicate input 'offset'");

        static void Fails(RegressionFit fit, PredictorOptions options, string text) => Assert.Contains(text,
            Assert.Throws<ArgumentException>(nameof(options), () => fit.ToPredictor(options)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOffsetOfATypeThatNoFileCanNameNeedsAnotherColumn()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 2, 3]).Build();
        var fit = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Gaussian([1d, 2, 4]), Link.Identity,
            Offset.Fixed<Int128>([0, 1, 0])), TestContext.Current.CancellationToken).GetFitOrThrow();
        var error = Assert.Throws<NotSupportedException>(() => fit.ToPredictor());
        Assert.Contains("Int128", error.Message, StringComparison.Ordinal);
        Assert.Equal(typeof(long), fit.ToPredictor(new PredictorOptions { OffsetColumn = Col.Named<long>("offset") }).Inputs[^1].ItemType);
    }

    [Fact]
    public void ALabelIsStoredAndNothingElseReadsTheClock()
    {
        var fit = FitExamples.All["binomial"]();
        Assert.Equal(Save(fit.ToPredictor()), Save(fit.ToPredictor()));
        Assert.Null(fit.ToPredictor(new PredictorOptions { Label = new PredictorLabel() }).Label);

        var created = new DateTimeOffset(2026, 5, 1, 9, 30, 0, TimeSpan.Zero);
        var label = new PredictorLabel { Name = "Pass rate \"A\"", Created = created, SourceSha256 = Hash };
        var loaded = Load(Save(fit.ToPredictor(new PredictorOptions { Label = label })));
        Assert.Equal((label.Name, label.Created, label.SourceSha256), (loaded.Label!.Name, loaded.Label.Created, loaded.Label.SourceSha256));
    }

    [Fact]
    public void WhatCannotBeSavedWritesNothing()
    {
        // The comparer depends on a culture. A predictor in memory can use it, but no file can name it.
        var k = Series.Create(["a", "b", "a", "b"], name: "k",
            categories: CategorySet.Create(new HashSet<string>(["b", "a"], StringComparer.InvariantCulture)));
        var predictor = GeneralizedLinearModel.Fit(new RegressionSpec(
            new DesignMatrixBuilder().Intercept().Categorical(k, Coding.Treatment("a")).Build(),
                Response.Gaussian([1d, 2, 4, 3]), Link.Identity), TestContext.Current.CancellationToken).GetFitOrThrow().ToPredictor();
        ReadOnlyDataFrame frame = [k];
        Assert.Equal(4, predictor.Predict(frame).Length);
        using var stream = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() => predictor.Save(stream));
        Assert.StartsWith("UnsupportedComparer. ", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
    }

    private static string RunVersion => Axiotypic.Statistics.Modeling.Plans.RunEnvironment.Current.LibraryVersion;

    private static ReadOnlyDataFrame Visits() =>
    [
        ReadOnlySeries.Create([0.3, 1.1, 2.7, 0.9, 1.6, 3.1, 0.2, 2.2, 2.9, 1.4], name: "x"),
        ReadOnlySeries.Create(["n", "s", "e", "n", "s", "e", "n", "s", "e", "n"], name: "site",
            categories: ReadOnlyCategorySet.Create<string>(["n", "s", "e"])),
        ReadOnlySeries.Create([3, 1, 2, 5, 2, 1, 4, 2, 3, 1], name: "days"),
        ReadOnlySeries.Create([1, 2, 6, 3, 5, 4, 1, 7, 9, 2], name: "events"),
        ReadOnlySeries.Create([2, 5, 8, 4, 6, 9, 2, 6, 7, 5], name: "passed"),
        ReadOnlySeries.Create(new short[] { 10, 10, 12, 9, 10, 10, 8, 10, 11, 10 }, name: "sat"),
        ReadOnlySeries.Create([0.1f, 0, 0.2f, 0, 0, 0.3f, 0, 0, 0.1f, 0], name: "shift"),
        ReadOnlySeries.Create([1.2, 2.9, 5.1, 2.2, 3.3, 6.4, 0.9, 4.8, 5.3, 2.5], name: "score"),
    ];

    /// <summary>Checks each predictor in memory, and again after a save.</summary>
    private static void CheckBits(double[] expected, IReadOnlyDataFrame frame, params RegressionPredictor[] predictors)
    {
        foreach (var predictor in predictors)
        {
            var bytes = Save(predictor);
            var loaded = Load(bytes);
            Assert.Equal(bytes, Save(loaded));
            Assert.Equal((SavedTrainingData.None, predictor.HasCovariance, predictor.IsSingular),
                (loaded.TrainingData, loaded.HasCovariance, loaded.IsSingular));
            Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), predictor.Predict(frame).Select(BitConverter.DoubleToInt64Bits));
            Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), loaded.Predict(frame).Select(BitConverter.DoubleToInt64Bits));
        }
    }

    private static RegressionFit Reload(RegressionFit fit)
    {
        using var saved = new MemoryStream();
        fit.Save(saved);
        saved.Position = 0;
        return GeneralizedLinearModel.Load<RegressionFit>(saved);
    }

    private static byte[] Save(RegressionPredictor predictor)
    {
        using var stream = new MemoryStream();
        predictor.Save(stream);
        return stream.ToArray();
    }

    private static RegressionPredictor Load(byte[] bytes)
    {
        using var stream = new ForwardOnlyStream(bytes);
        return RegressionPredictor.Load(stream);
    }
}
