// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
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
        foreach (var level in new[] { 0.9, 0.3, 1e-12 })
        {
            CheckIntervals(fit, rows, offset, level, frame, predictor, Load(Save(predictor)), fromFile);
        }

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
        Assert.Contains("uncertainty of the group effects",
            Assert.Throws<InvalidOperationException>(() => predictor.PredictIntervals(frame, 0.9)).Message, StringComparison.Ordinal);

        frame = MixedFitExamples.Frame(["s11", "s12", "S3", "s0"]);
        if (predictor.Inputs.Any(input => input.Name == "school"))
        {
            var error = Assert.Throws<ArgumentException>(() => predictor.Predict(frame));
            Assert.StartsWith("Missing or unknown group 'school' at row 1.", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOffsetThatCancelsTheRestGivesTheSameBits(bool intercept)
    {
        // The slope of 1.1 comes from the numbers 1, 2, 4 and 4, and the line has the value 1.1 at zero. If the
        // prediction were rounded before the offset is added, the first two means would be 0.
        double[] y = [1, 2, 4, 4];
        double[] x = [0, 1, 2, 3];
        var design = intercept ? new DesignMatrixBuilder().Intercept().Continuous("x", x).Build()
            : new DesignMatrixBuilder().Continuous("one", [1d, 1, 1, 1]).Continuous("x", x).Build();
        var fit = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity,
            Offset.Fixed(ReadOnlySeries.Create([1e18, 1e18, 1e18, 1e18], name: "shift"))), TestContext.Current.CancellationToken).GetFitOrThrow();
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([1d, 1, 1, 1, 1], name: "one"),
            ReadOnlySeries.Create([1.5, 5, 1.5, double.NaN, 1.5], name: "x"),
            ReadOnlySeries.Create([1e18, 1e18, 0, 1e18, double.NaN], name: "shift"),
        ];
        var means = fit.PredictMean(fit.Schema.Transform(frame), Offset.Fixed(frame.Column<double>("shift")));
        Assert.Equal(2.75, means[0], 1e-12);
        Assert.Equal(6.6, means[1], 1e-12);
        CheckBits(means, frame, fit.ToPredictor());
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
        // Both prediction methods use the rounded coefficients. Fitted values keep the solver's linear predictors.
        var means = poisson.PredictMean(poisson.Specification.Design, poisson.Specification.Offset);
        CheckBits(means, frame, predictor);
        for (var i = 0; i < means.Length; i++)
        {
            Assert.Equal(poisson.FittedValues[i], means[i], 1e-12);
        }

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

    [Theory]
    [InlineData("own")]
    [InlineData("later")]
    [InlineData("earlier")]
    public void AGroupAgreesWithEveryDesignThatUsesItsColumn(string place)
    {
        // The keys of the group compare without their sign, and the slope uses the sign. PredictMean refuses such a row.
        var g = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "g",
            categories: CategorySet.Create(new HashSet<int>([1, 2, 3, 4], new Magnitude())));
        var numbers = Series.Create(g.AsReadOnlySpan().ToArray(), name: "g");
        var h = Series.Create(["a", "b", "c", "a", "b", "c", "a", "b", "c", "a", "b", "c"], name: "h");
        var slope = new DesignMatrixBuilder().Continuous(numbers).Build();
        var intercept = new DesignMatrixBuilder(12).Intercept().Build();
        var spec = new RegressionSpec(intercept, Response.Gaussian([1d, 2, 1.5, 4, 3, 5, 2, 2.5, 3, 7, 6, 8]), Link.Identity);
        var signs = GroupIndex.Create(g);
        var letters = GroupIndex.Create(h, ["a", "b", "c"]);
        spec = place switch
        {
            "own" => spec.WithVarying(signs, slope),
            "later" => spec.WithVarying(signs, intercept).WithVarying(letters, slope),
            _ => spec.WithVarying(letters, slope).WithVarying(signs, intercept),
        };
        var fit = GeneralizedLinearMixedModel.Fit(spec, cancellationToken: TestContext.Current.CancellationToken).GetFitOrThrow();
        var predictor = fit.ToPredictor();
        CheckSame([.. fit.FittedValues], predictor.Predict(new ReadOnlyDataFrame([numbers, h])));

        ReadOnlyDataFrame changed = [ReadOnlySeries.Create([1, -1], name: "g"), ReadOnlySeries.Create(["a", "b"], name: "h")];
        const string Conflict = "Conflicting values of 'g' at row 1.";
        Assert.Contains(Conflict, Assert.Throws<ArgumentException>(() => PredictMean(changed)).Message, StringComparison.Ordinal);
        Assert.Contains(Conflict, Assert.Throws<ArgumentException>("data", () => predictor.Predict(changed)).Message, StringComparison.Ordinal);

        double[] PredictMean(ReadOnlyDataFrame frame)
        {
            var rows = fit.Schema.Transform(2);
            GroupPredictionRows[] mapped = [.. fit.Varying.Select(effects => effects.ForRows(
                effects.Schema.Inputs.Count == 0 ? effects.Schema.Transform(2) : effects.Schema.Transform(frame),
                effects.Groups is GroupIndex<int> keys ? keys.Map(frame.Column<int>("g").AsReadOnlySpan())
                    : ((GroupIndex<string>)effects.Groups).Map(frame.Column<string>("h").AsReadOnlySpan())))];
            return fit.PredictMean(rows, mapped);
        }
    }

    [Fact]
    public void ABlankNameIsTheSameAsNone()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 2, 3, 4]).Build();
        var response = Response.Gaussian(ReadOnlySeries.Create([0d, 1, 3, 4], name: " "));
        var fit = GeneralizedLinearModel.Fit(new RegressionSpec(design, response, Link.Identity), token).GetFitOrThrow();
        Assert.Null(fit.ToPredictor().ResponseName);
        Assert.Null(Load(Save(fit.ToPredictor())).ResponseName);
        Assert.Equal("y", Load(Save(fit.ToPredictor(new PredictorOptions { ResponseName = "y" }))).ResponseName);

        // A predictor has to find the column of an offset, so that one needs a name.
        var shifted = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Gaussian([0d, 1, 3, 4]), Link.Identity,
            Offset.Fixed(ReadOnlySeries.Create([0d, 1, 0, 1], name: " "))), token).GetFitOrThrow();
        Assert.Contains("PredictorOptions.OffsetColumn",
            Assert.Throws<ArgumentException>("options", () => shifted.ToPredictor()).Message, StringComparison.Ordinal);
        var named = shifted.ToPredictor(new PredictorOptions { OffsetColumn = Col.Named<double>("shift") });
        Assert.Equal("shift", Load(Save(named)).Inputs[^1].Name);
    }

    [Fact]
    public void AColumnOfATypeThatNoFrameCanHoldIsAnError()
    {
        var token = TestContext.Current.CancellationToken;
        double[] y = [0, 1, 3, 4, 2, 5];
        var design = new DesignMatrixBuilder().Intercept().Continuous<BigInteger>("big", [1, 2, 3, 4, 5, 6]).Build();
        var fixedFit = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity), token).GetFitOrThrow();
        Refuses("big", "BigInteger", () => fixedFit.ToPredictor());

        var intercept = new DesignMatrixBuilder(6).Intercept().Build();
        var spec = new RegressionSpec(intercept, Response.Gaussian(y), Link.Identity);
        var slope = new DesignMatrixBuilder().Continuous<BigInteger>("big", [1, 2, 3, 4, 5, 6]).Build();
        var letters = GroupIndex.Create(Series.Create(["a", "a", "b", "b", "c", "c"], name: "h"), ["a", "b", "c"]);
        var local = GeneralizedLinearMixedModel.Fit(spec.WithVarying(letters, slope), cancellationToken: token).GetFitOrThrow();
        Refuses("big", "BigInteger", () => local.ToPredictor());

        static void Refuses(string name, string type, Action export)
        {
            var error = Assert.Throws<NotSupportedException>(export);
            Assert.Contains($"'{name}'", error.Message, StringComparison.Ordinal);
            Assert.Contains(type, error.Message, StringComparison.Ordinal);
        }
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

    private static void CheckSame(double[] expected, double[] actual) =>
        Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual.Select(BitConverter.DoubleToInt64Bits));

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
            CheckSame(expected, predictor.Predict(frame));
            CheckSame(expected, loaded.Predict(frame));
        }
    }

    /// <summary>Checks that each predictor gives the intervals of the fit, or refuses them for the same reason.</summary>
    private static void CheckIntervals(RegressionFit fit, DesignMatrix rows, Offset? offset, double level, IReadOnlyDataFrame frame,
        params RegressionPredictor[] predictors)
    {
        FittedInterval[]? expected = null;
        Exception? problem = null;
        try
        {
            expected = fit is GaussianFit gaussian ? gaussian.GetConfidenceIntervals(rows, offset, level)
                : ((CountFit)fit).GetConfidenceIntervals(rows, offset, level);
        }
        catch (Exception error) when (error is InvalidOperationException or OverflowException)
        {
            problem = error;
        }

        foreach (var predictor in predictors)
        {
            if (expected is null)
            {
                // A fit without residual degrees of freedom has nothing to save, so the predictor explains that in its own words.
                var error = Assert.Throws(problem!.GetType(), () => predictor.PredictIntervals(frame, level));
                Assert.StartsWith(fit.DegreesOfFreedom == 0 ? "The fit had no residual degrees of freedom" : problem.Message,
                    error.Message, StringComparison.Ordinal);
                continue;
            }

            var intervals = predictor.PredictIntervals(frame, level);
            Assert.Equal((level, predictor.DefaultScale, IntervalKind.Confidence), (intervals.Level, intervals.Scale, intervals.Kind));
            CheckSame([.. expected.Select(interval => interval.Mean)], intervals.Means.ToArray());
            CheckSame([.. expected.Select(interval => interval.Lower)], intervals.Lower.ToArray());
            CheckSame([.. expected.Select(interval => interval.Upper)], intervals.Upper.ToArray());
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

    private sealed class Magnitude : IEqualityComparer<int>
    {
        public bool Equals(int x, int y) => Math.Abs(x) == Math.Abs(y);

        public int GetHashCode(int obj) => Math.Abs(obj);
    }
}
