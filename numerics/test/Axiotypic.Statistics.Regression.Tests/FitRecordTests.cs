// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class FitRecordTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("derived")]
    [InlineData("rows")]
    public void ARecordCannotDeclareTrainingData(string trainingData)
    {
        var spec = FitExamples.All["poisson"]().Specification;
        var record = GeneralizedLinearModel.FitPoisson(spec, new CountFitOptions(), Token).Record;
        using var original = new MemoryStream();
        record.Save(original);
        var content = SavedFitFile.ContentText(original.ToArray());
        using var changed = new MemoryStream(SavedFitFile.Wrap(content, [], trainingData));

        Assert.Throws<FormatException>(() => FitRecord.Load(changed));
    }

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        var spec = FitExamples.All["poisson"]().Specification;
        using var stream = new MemoryStream();
        GeneralizedLinearModel.FitPoisson(spec, new CountFitOptions(), Token).Record.Save(stream);
        stream.Position = 0;
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.fit-record", 2, SavedTrainingData.None, stream.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Fact]
    public void APreliminaryFitSharesTheRefitPolicyOfTheMixedFit()
    {
        var spec = MixedFitExamples.Balanced().Specification;
        var record = GeneralizedLinearMixedModel.Fit(spec, new MixedFitOptions(), Token).Record;
        record.Preliminary!.Policy = RefitPolicy.LibraryDefaults;
        Assert.Throws<FormatException>(() => RoundTrip(record));
    }

    [Fact]
    public void ACountFitCannotSucceedWithoutAnIteration()
    {
        var spec = FitExamples.All["poisson"]().Specification;
        var record = GeneralizedLinearModel.FitPoisson(spec, new CountFitOptions(), Token).Record;
        Assert.Equal(FitStatus.Success, record.Status);
        record.Iterations = 0;
        Assert.Throws<FormatException>(() => RoundTrip(record));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyACountSolverCanHalveAScoringStep(bool preliminary)
    {
        var spec = MixedFitExamples.Balanced().Specification;
        var record = GeneralizedLinearMixedModel.Fit(spec, new MixedFitOptions(), Token).Record;
        var solve = preliminary ? record.Preliminary! : record;
        Assert.Equal(FitStatus.Success, solve.Status);
        solve.StepHalvings = 1;
        Assert.Throws<FormatException>(() => RoundTrip(record));
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ASuccessfulMixedFitNeedsAGradientNormWithinTolerance(double norm)
    {
        var spec = MixedFitExamples.Balanced().Specification;
        var record = GeneralizedLinearMixedModel.Fit(spec, new MixedFitOptions(), Token).Record;
        Assert.Equal(FitStatus.Success, record.Status);
        record.ProjectedGradientNorm = norm;
        Assert.Throws<FormatException>(() => RoundTrip(record));
    }

    [Fact]
    public void ARecordOfVersionOneHasTheOnlyFormulaOfItsTime()
    {
        // Version 0.25.0 wrote this record. Its options had no choice of formula. That default and the limit have changed since.
        var bytes = File.ReadAllBytes(Path.Combine("SavedFits", "mixed-record.v1.fit"));
        var record = Load(bytes);
        var expected = new MixedFitOptions
        {
            Method = MixedModelMethod.AdaptiveQuadrature,
            MaxIterations = 300,
            CovarianceMethod = MixedCovarianceMethod.KnownVariances,
        };
        Assert.Equal(expected, record.Mixed);
        Assert.Equal(expected, RoundTrip(record).Mixed);

        // The version and the field must agree.
        using var stream = new MemoryStream();
        record.Save(stream);
        var (first, second) = (SavedFitFile.ContentText(bytes), SavedFitFile.ContentText(stream.ToArray()));
        Assert.Equal(record.Mixed, Load(SavedFitFile.Wrap(second, [], "none")).Mixed);
        Assert.Throws<FormatException>(() => Load(SavedFitFile.Wrap(SavedFitFile.Replace(first, "\"version\":1", "\"version\":2"), [], "none")));
        Assert.Throws<FormatException>(() => Load(SavedFitFile.Wrap(SavedFitFile.Replace(second, "\"version\":2", "\"version\":1"), [], "none")));

        static FitRecord Load(byte[] file)
        {
            using var source = new MemoryStream(file);
            return FitRecord.Load(source);
        }
    }

    [Theory]
    [InlineData("binomial", MixedCovarianceMethod.Automatic)]
    [InlineData("binomial", MixedCovarianceMethod.KnownVariances)]
    [InlineData("binomial", MixedCovarianceMethod.Curvature)]
    [InlineData("reml", MixedCovarianceMethod.Automatic)]
    [InlineData("reml", MixedCovarianceMethod.KnownVariances)]
    public void ARecordKeepsTheRequestedFormula(string example, MixedCovarianceMethod method)
    {
        var options = new MixedFitOptions { CovarianceMethod = method };
        var run = GeneralizedLinearMixedModel.Fit(MixedFitExamples.All[example]().Specification, options, Token);
        Assert.Equal(options, RoundTrip(run.Record).Mixed);
        var usual = example == "reml" || method == MixedCovarianceMethod.KnownVariances;
        Assert.Equal(usual ? MixedCovarianceMethod.KnownVariances : MixedCovarianceMethod.Curvature, run.GetFitOrThrow().CovarianceMethod);
    }

    [Fact]
    public void ARecordDoesNotStoreTheChoiceOfSeveralStarts()
    {
        var spec = MixedFitExamples.All["binomial"]().Specification;
        var usual = GeneralizedLinearMixedModel.Fit(spec, new MixedFitOptions(), Token).Record;
        var several = GeneralizedLinearMixedModel.Fit(spec, new MixedFitOptions { UseSeveralStarts = true }, Token).Record;
        Assert.True(several.Mixed!.UseSeveralStarts);
        Assert.False(RoundTrip(several).Mixed!.UseSeveralStarts);
        using var first = new MemoryStream();
        using var second = new MemoryStream();
        usual.Save(first);
        several.Save(second);
        Assert.Equal(first.ToArray(), second.ToArray());
    }

    [Theory]
    [InlineData("version 1")]
    [InlineData("mixed")]
    [InlineData("count")]
    public void ARecordThatNamesAPropertyThatIsNotSavedIsRejected(string example)
    {
        var content = SavedFitFile.ContentText(example switch
        {
            "version 1" => File.ReadAllBytes(Path.Combine("SavedFits", "mixed-record.v1.fit")),
            "mixed" => Save(GeneralizedLinearMixedModel.Fit(MixedFitExamples.All["binomial"]().Specification, new MixedFitOptions(), Token).Record),
            _ => Save(GeneralizedLinearModel.FitPoisson(FitExamples.All["poisson"]().Specification, new CountFitOptions(), Token).Record),
        });
        Assert.NotNull(Load(content));

        // Add each name to every object of the record that could have it.
        var tested = new List<string>();
        foreach (var (type, path) in new (Type, string[])[] { (typeof(FitRecord), []), (typeof(FitRecord), ["Preliminary"]),
            (typeof(CountFitOptions), ["Count"]), (typeof(CountFitOptions), ["Preliminary", "Count"]), (typeof(MixedFitOptions), ["Mixed"]) })
        {
            foreach (var property in type.GetProperties().Where(item => item.IsDefined(typeof(JsonIgnoreAttribute), inherit: false)))
            {
                foreach (var value in new[] { "null", "false", "true", "1", "{}" })
                {
                    var root = JsonNode.Parse(content)!;
                    if (path.Aggregate(root["fit"], (node, name) => node?[name]) is JsonObject target)
                    {
                        target.Add(property.Name, JsonNode.Parse(value));
                        var error = Record.Exception(() => Load(root.ToJsonString()));
                        Assert.True(error is FormatException, $"{string.Join('.', [.. path, property.Name])} with the value {value} gives {error?.GetType().Name ?? "no error"}.");
                        tested.Add(string.Join('.', [.. path, property.Name]));
                    }
                }
            }
        }

        string[] names = ["StoppingCriterion", "EffectiveQuadratureOrder"];
        string[] expected = example == "count" ? names : [.. names, .. names.Select(name => "Preliminary." + name), "Mixed.UseSeveralStarts"];
        Assert.Equal(expected.ToHashSet(), tested.ToHashSet());

        static byte[] Save(FitRecord record)
        {
            using var stream = new MemoryStream();
            record.Save(stream);
            return stream.ToArray();
        }

        static FitRecord Load(string text)
        {
            using var source = new MemoryStream(SavedFitFile.Wrap(text, [], "none"));
            return FitRecord.Load(source);
        }
    }

    [Fact]
    public void ABootstrapRefitInheritsTheChoiceOfSeveralStarts()
    {
        var spec = MixedFitExamples.All["binomial"]().Specification;
        var fit = GeneralizedLinearMixedModel.Fit(spec, new MixedFitOptions { UseSeveralStarts = true }, Token).GetFitOrThrow();
        Assert.True(BootstrapRefits.Resolve(fit, RefitPolicy.InheritObserved, options: null, replicates: 1).Mixed!.UseSeveralStarts);
        Assert.NotEqual(true, BootstrapRefits.Resolve(fit, RefitPolicy.LibraryDefaults, options: null, replicates: 1).Mixed?.UseSeveralStarts);
    }

    [Fact]
    public void CaptureLeavesTheFitFileUnchangedAndItsControlsUnknownAfterReload()
    {
        var original = FitExamples.All["binomial"]();
        var recorded = GeneralizedLinearModel.FitBinomial(original.Specification, new CountFitOptions(), Token);
        var fit = recorded.GetFitOrThrow();
        Assert.Same(recorded.Record, fit.Record);
        Assert.Null(original.Record);
        Assert.Equal(50, recorded.Record.Count!.MaxIterations);
        Assert.Equal(1e-9, recorded.Record.EffectiveTolerance);
        Assert.Null(recorded.Record.Count.RankTolerance);
        Assert.Equal(original.Iterations, recorded.Record.Iterations);
        using var before = new MemoryStream();
        using var after = new MemoryStream();
        original.Save(before);
        fit.Save(after);
        Assert.Equal(before.ToArray(), after.ToArray());
        after.Position = 0;
        var loaded = GeneralizedLinearModel.Load<BinomialFit>(after);
        Assert.Null(loaded.Record);
        Assert.Throws<InvalidOperationException>(() => PairsBootstrap.ConfidenceIntervalsRecorded(loaded, 10, 1,
            RefitPolicy.InheritObserved, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ScoringRetainsTheBudgetRankPolicyAndFailureWithoutAFit()
    {
        var spec = FitExamples.All["poisson"]().Specification;
        var options = new CountFitOptions { MaxIterations = 1, Tolerance = 1e-12, RankTolerance = 1e-10 };
        var rejected = GeneralizedLinearModel.FitPoisson(spec, options, Token);
        Assert.IsType<NotConverged>(rejected.Result.Value);
        var saved = RoundTrip(rejected.Record);
        Assert.Equal(FitStatus.NotConverged, saved.Status);
        Assert.Equal(1, saved.Iterations);
        Assert.Equal(options, saved.Count);
        Assert.Equal(options.Tolerance, saved.EffectiveTolerance);
        Assert.Equal(saved.Status, GeneralizedLinearModel.FitPoisson(spec, saved.Count!, Token).Record.Status);

        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 1, 1, 1]).Build();
        var aliased = new RegressionSpec(design, Response.Binomial([1, 2, 3, 4], 5), Link.Logit);
        var failed = GeneralizedLinearModel.FitBinomial(aliased, new CountFitOptions(), Token);
        Assert.IsType<RankDeficient>(failed.Result.Value);
        Assert.Equal(FitStatus.RankDeficient, RoundTrip(failed.Record).Status);
    }

    [Fact]
    public void TheRecordCountsShortenedStepsAndDistinguishesTheAdditionalRankCheck()
    {
        // The constant-rate starting mean is about 51. A full scoring step at the last row adds
        // more than 18 to the log mean, overshooting 1,000 by orders of magnitude.
        var indicator = new double[20];
        indicator[^1] = 1;
        var counts = Enumerable.Repeat(1, 20).ToArray();
        counts[^1] = 1000;
        var design = new DesignMatrixBuilder().Intercept().Continuous("last", indicator).Build();
        var spec = new RegressionSpec(design, Response.Poisson(counts), Link.Log);
        var scored = GeneralizedLinearModel.FitPoisson(spec, new CountFitOptions(), Token);
        Assert.Equal(FitStatus.Success, scored.Record.Status);
        Assert.Equal(FitStoppingCriterion.PredictorChange, scored.Record.StoppingCriterion);
        Assert.True(RoundTrip(scored.Record).StepHalvings > 0);

        var line = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 1.001, 1.002, 1.003]).Build();
        var close = new RegressionSpec(line, Response.Binomial([1, 2, 2, 3], 4), Link.Logit);
        _ = GeneralizedLinearModel.FitBinomial(close).GetFitOrThrow();
        var strict = new CountFitOptions { RankTolerance = 0.01 };
        Assert.Equal(FitStatus.RankDeficient, GeneralizedLinearModel.FitBinomial(close, strict, Token).Record.Status);
    }

    [Fact]
    public void MixedFitsReportActualChoicesAndThePreliminaryFailureSeparately()
    {
        var original = MixedFitExamples.Balanced();
        var options = new MixedFitOptions { Tolerance = 0.8, MaxIterations = 125 };
        var run = GeneralizedLinearMixedModel.Fit(original.Specification, options, Token);
        var fit = run.GetFitOrThrow();
        var record = RoundTrip(run.Record);
        Assert.Same(run.Record, fit.Record);
        Assert.Equal(options, record.Mixed);
        Assert.Equal(0.2, record.EffectiveTolerance);
        Assert.Equal(MixedModelMethod.RestrictedMaximumLikelihood, record.Method);
        Assert.Equal(0, record.EffectiveQuadratureOrder);
        Assert.Equal(MixedModelFactorization.Sparse, record.Factorization);
        Assert.Equal(fit.IsSingular, record.IsSingular);
        Assert.Equal(FitStatus.Success, record.Preliminary!.Status);
        Assert.Null(record.Preliminary.Count);

        var counts = MixedFitExamples.All["binomial"]().Specification;
        var failed = GeneralizedLinearMixedModel.Fit(counts, new MixedFitOptions
        {
            Preliminary = new CountFitOptions { MaxIterations = 1 },
        }, Token);
        var rejected = RoundTrip(failed.Record);
        Assert.Equal(MixedModelMethod.Laplace, rejected.Method);
        Assert.Equal(1, rejected.EffectiveQuadratureOrder);
        Assert.Null(rejected.Factorization);
        Assert.Equal(FitStatus.NotConverged, rejected.Status);
        Assert.Equal(0, rejected.Iterations);
        Assert.Equal(1, rejected.Preliminary!.Iterations);
        Assert.Equal(FitStatus.NotConverged, rejected.Preliminary.Status);
    }

    [Fact]
    public void EachBootstrapModelUsesItsOwnSettingsAndPreservesFailedReplicateIndices()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("group", [0d, 0, 0, 1, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Bernoulli([0, 1, 0, 1, 0, 1]), Link.Logit);
        var smallOptions = new CountFitOptions { MaxIterations = 60 };
        var largeOptions = new CountFitOptions { Tolerance = 1e-8 };
        var small = GeneralizedLinearModel.FitBinomial(spec.Without(design.Schema.Term("group")),
            smallOptions, token).GetFitOrThrow();
        var full = GeneralizedLinearModel.FitBinomial(spec, largeOptions, token).GetFitOrThrow();
        var recorded = ParametricBootstrapTest.CompareRecorded(small, full, 32, 14, RefitPolicy.InheritObserved,
            maxDegreeOfParallelism: 1, cancellationToken: token);
        var parallel = ParametricBootstrapTest.CompareRecorded(small, full, 32, 14, RefitPolicy.InheritObserved,
            maxDegreeOfParallelism: 4, cancellationToken: token);
        Assert.Equal(recorded.Replicates.ToArray(), parallel.Replicates.ToArray());
        Assert.Equal(recorded.Failed, parallel.Failed);
        Assert.Equal(recorded.Extreme, parallel.Extreme);
        Assert.Equal(recorded.LowerBound, parallel.LowerBound);
        Assert.Equal(recorded.UpperBound, parallel.UpperBound);
        Assert.Equal(smallOptions, parallel.ReducedRefits!.Count);
        Assert.Equal(largeOptions, parallel.FullRefits!.Count);
        Assert.Equal(RandomStreamOperation.RegressionParametricBootstrap, recorded.Streams.Operation);
        Assert.Equal([0], recorded.ReducedRefits!.Columns.ToArray());
        Assert.Equal([0, 1], recorded.FullRefits!.Columns.ToArray());
        Assert.All(recorded.ReducedRefits.Replicates, r => Assert.Equal(smallOptions, r!.Count));
        Assert.All(recorded.FullRefits.Replicates, r => Assert.Equal(largeOptions, r!.Count));
        Assert.Equal(recorded.Replicates.Select(r => r.FullStatus), recorded.FullRefits.Replicates.Select(r => r?.Status));
        Assert.True(recorded.Failed > 0);
        Assert.True(double.IsNaN(recorded.PValue));

        var defaults = ParametricBootstrapTest.CompareRecorded(small, full, 32, 14, RefitPolicy.LibraryDefaults,
            cancellationToken: token);
        Assert.Equal(new CountFitOptions(), defaults.FullRefits!.Count);
        Assert.Equal(ParametricBootstrapTest.Compare(small, full, 32, 14, cancellationToken: token).Replicates.ToArray(),
            defaults.Replicates.ToArray());
        var stopped = new CountFitOptions { MaxIterations = 1 };
        var replacement = ParametricBootstrapTest.CompareRecorded(small, full, 32, 14, RefitPolicy.Explicit,
            smallOptions, stopped, cancellationToken: token);
        Assert.Contains(replacement.Replicates, r => r.FullStatus == FitStatus.NotConverged);
        Assert.Equal(stopped, replacement.FullRefits!.Count);
        Assert.Equal(RefitPolicy.Explicit, RoundTrip(replacement.FullRefits.Replicates[0]!).Policy);
        Assert.Equal(largeOptions, full.Record!.Count);
    }

    [Fact]
    public void DeleteOneRefitsUseTheSamePolicyAsResampling()
    {
        var token = TestContext.Current.CancellationToken;
        var original = FitExamples.All["binomial offset"]();
        var options = new CountFitOptions { MaxIterations = 75, Tolerance = 1e-11 };
        var fit = GeneralizedLinearModel.FitBinomial(original.Specification, options, token).GetFitOrThrow();
        var test = PairsBootstrap.ConfidenceIntervalsRecorded(fit, 20, 55, RefitPolicy.InheritObserved,
            method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated, maxDegreeOfParallelism: 1, cancellationToken: token);
        var parallel = PairsBootstrap.ConfidenceIntervalsRecorded(fit, 20, 55, RefitPolicy.InheritObserved,
            method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated, maxDegreeOfParallelism: 4, cancellationToken: token);
        Assert.Equal(test.Intervals.ToArray(), parallel.Intervals.ToArray());
        Assert.Equal(test.Failed, parallel.Failed);
        Assert.Equal(test.FailedJackknife, parallel.FailedJackknife);
        Assert.Equal(test.Jackknife.Select(r => r.Estimates[0]), parallel.Jackknife.Select(r => r.Estimates[0]));
        Assert.Equal(test.Replicates.Select(r => r.Estimates[0]), parallel.Replicates.Select(r => r.Estimates[0]));
        Assert.Equal(RandomStreamOperation.RegressionPairsBootstrap, test.Streams.Operation);
        Assert.Equal(20, test.Streams.Count);
        Assert.Equal(fit.ObservationCount, test.Refits!.Jackknife.Count);
        Assert.All(test.Refits.Replicates.Concat(test.Refits.Jackknife), r => Assert.Equal(options, r!.Count));
        foreach (var records in new[] { test.Refits.Replicates, test.Refits.Jackknife })
        {
            // A read-only collection can still expose the writable array through SyncRoot.
            if (records is System.Collections.ICollection collection)
            {
                Assert.Throws<NotSupportedException>(() => collection.SyncRoot);
            }
        }

        Assert.Throws<InvalidOperationException>(() => PairsBootstrap.ConfidenceIntervalsRecorded(original, 20, 55,
            RefitPolicy.InheritObserved, cancellationToken: token));
        Assert.Throws<ArgumentException>(() => PairsBootstrap.ConfidenceIntervalsRecorded(fit, 20, 55,
            RefitPolicy.Explicit, cancellationToken: token));
    }

    private static FitRecord RoundTrip(FitRecord record)
    {
        using var stream = new MemoryStream();
        record.Save(stream);
        stream.Position = 0;
        return FitRecord.Load(stream);
    }
}
