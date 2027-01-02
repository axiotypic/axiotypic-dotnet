// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;
using Axiotypic.Statistics.Bayesian.Sampling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class KeptWarmupTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void AnOrdinaryFitHasTheWarmupOfARecordedOne(int workers)
    {
        var compiled = Mixed().Compile();
        var options = new NutsOptions(2141) { Chains = 3, Warmup = 60, Draws = 10, MaxDegreeOfParallelism = workers };
        var fit = compiled.Sample(options, cancellationToken: Token);
        var run = NutsSampler.SampleRecorded(compiled, options, cancellationToken: Token);
        var recorded = run.Sample!.ToPosterior(Token);
        Assert.Null(fit.Record);
        for (var chain = 0; chain < options.Chains; chain++)
        {
            var expected = run.Record.Chains[chain].Warmup;
            Assert.NotNull(expected);
            Assert.True(expected.IsValid(options, compiled.CoordinateCount));
            AssertSameWarmup(expected, fit.Warmup(chain));
            Assert.Same(expected, recorded.Warmup(chain));
            AssertSameWarmup(expected, fit.Sampler!.Warmup(chain));
            AssertSameWarmup(expected, Reload(fit.Keep("rate")).Warmup(chain));
        }
    }

    // One prior is a hundred times as wide as the other. The offsets of the model say which scale belongs to which.
    [Fact]
    public void TheScalesFollowTheParametersOfTheModel()
    {
        var model = new Model();
        model.Parameter("narrow", new Normal(0, 1));
        model.Parameter("wide", new Normal(0, 100), new Dimension("item", 2));
        var compiled = model.Compile();
        var fit = Reload(compiled.Sample(new NutsOptions(5) { Chains = 2, Draws = 10 }, cancellationToken: Token));
        for (var chain = 0; chain < 2; chain++)
        {
            foreach (var parameter in compiled.Parameters)
            {
                for (var i = 0; i < parameter.Length; i++)
                {
                    var scale = Math.Sqrt(fit.Warmup(chain)!.InverseMass[parameter.Offset + i]);
                    Assert.InRange(scale / (parameter.Name == "wide" ? 100 : 1), 0.7, 1.4);
                }
            }
        }
    }

    [Theory]
    [InlineData("weighted", 3)]
    [InlineData("expanded", 3)]
    [InlineData("resampled", 3)]
    [InlineData("tuned", 3)]
    public void AnUpdateKeepsTheWarmupOfTheFirstFit(string name, int parameters)
    {
        var fit = Fit(Mixed());
        var updated = ExampleDraws[name]();
        for (var chain = 0; chain < 2; chain++)
        {
            AssertSameWarmup(fit.Warmup(chain), updated.Sampler!.Warmup(chain));
            AssertSameWarmup(fit.Warmup(chain), Reload(updated).Sampler!.Warmup(chain));
        }

        // The update can add parameters, which warm-up did not tune.
        var (manifest, arrays) = Parts(Save(updated));
        Assert.Equal(parameters, (int)manifest["content"]!["sampler"]!["tuning"]!["parameters"]!);
        Assert.Equal([2, 4], arrays["sampler.inverseMass"].Shape);
    }

    [Theory]
    [InlineData(19, true)]
    [InlineData(60, false)]
    public void UnitScalesSurviveIfWarmupDidNotAdaptThem(int warmup, bool adapt)
    {
        var fit = Mixed().Sample(new NutsOptions(3) { Chains = 1, Warmup = warmup, Draws = 5, AdaptMass = adapt }, cancellationToken: Token);
        var kept = Reload(fit).Warmup(0)!;
        Assert.Equal([1, 1, 1, 1], kept.InverseMass);
        Assert.Equal(0, kept.MassUpdates);
    }

    [Fact]
    public void WarmupDivergencesSurvive()
    {
        // A step this large diverges at once.
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(8) { Chains = 1, Warmup = 1, Draws = 4, InitialStepSize = 1e200, AdaptMass = false },
            [[1.0]], Token);
        var kept = Reload(fit).Warmup(0)!;
        Assert.Equal((1e200, 1, 0.0), (kept.InitialStepSize, kept.Divergences, kept.MeanAcceptance));

        AssertWord("InvalidValue", Change(Save(fit), (manifest, _) => Chain(manifest)["initialStepSize"] = 1));
    }

    // The library wrote these files before it kept the results of warm-up. Null says so, and zero divergences would not.
    [Theory]
    [InlineData("posterior-v1.axiotypic")]
    [InlineData("posterior-v2.axiotypic")]
    [InlineData("posterior-v2-curve.axiotypic")]
    [InlineData("posterior-v3.axiotypic")]
    [InlineData("posterior-v4.axiotypic")]
    public void AnOlderFileHasNoWarmup(string name)
    {
        var loaded = Load<Posterior>(File.ReadAllBytes(Path.Combine("Fixtures", name)));
        Assert.Null(loaded.Warmup(0));
        Assert.Null(Reload(loaded).Warmup(0));
    }

    // Null means that a chain has no saved results, so a chain that does not exist must not give null.
    [Fact]
    public void AChainMustExist()
    {
        var fit = Fit(Mixed());
        var old = Load<Posterior>(File.ReadAllBytes(Path.Combine("Fixtures", "posterior-v3.axiotypic")));
        foreach (var draws in new[] { fit, Reload(fit), old })
        {
            foreach (var chain in new[] { -1, draws.Chains })
            {
                Assert.Throws<ArgumentOutOfRangeException>("chain", () => draws.Warmup(chain));
                Assert.Throws<ArgumentOutOfRangeException>("chain", () => draws.Statistics(chain).Length);
                Assert.Throws<ArgumentOutOfRangeException>("chain", () => draws.Ebfmi(chain));
                Assert.Throws<ArgumentOutOfRangeException>("chain", () => draws.Sampler!.Warmup(chain));
                Assert.Throws<ArgumentOutOfRangeException>("chain", () => draws.Sampler!.Statistics(chain).Length);
                Assert.Throws<ArgumentOutOfRangeException>("chain", () => draws.Sampler!.Ebfmi(chain));
            }
        }
    }

    [Fact]
    public void AnImportedChainMustExist()
    {
        var draws = NetMCImportTests.Import("original");
        var run = draws.Import!;
        Assert.Equal(run.Draws, run.Statistics(draws.Chains - 1).Length);
        foreach (var chain in new[] { -1, draws.Chains })
        {
            Assert.Throws<ArgumentOutOfRangeException>("chain", () => run.Statistics(chain).Length);
        }
    }

    // The last three of the six parameters are new, so warm-up cannot have tuned the first four.
    [Fact]
    public void WarmupCannotHaveTunedANewParameter() =>
        AssertWord("InvalidValue", Change(Save(Tuned()), (manifest, arrays) =>
        {
            manifest["content"]!["sampler"]!["tuning"]!["parameters"] = 4;
            byte[] ones = [.. Enumerable.Repeat(BitConverter.GetBytes(1.0), 10).SelectMany(bytes => bytes)];
            arrays["sampler.inverseMass"] = new FileArray("F64", [2, 5], ones);
        }));

    [Fact]
    public void AnEarlierUpdateCanAddParametersToo()
    {
        var step = Expand(Tuned(), "third");
        var bytes = Save(step.Batch.ResampleAndMove(step.Updated, 2, cancellationToken: Token));
        var content = Parts(bytes).Manifest["content"]!;
        Assert.Equal((9, 3, 3), (content["parameters"]!.AsArray().Count, (int)content["sampler"]!["tuning"]!["parameters"]!,
            (int)content["moves"]!["tuning"]!["newParameters"]!));
        Assert.Equal(bytes, Save(Load<ResampledPosterior>(bytes)));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnInverseMassMustBePositive(double value) =>
        AssertWord("InvalidValue", Change(Save(Fit(Mixed())), (_, arrays) =>
            System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(arrays["sampler.inverseMass"].Bytes, value)));

    [Fact]
    public void EveryChainNeedsAnItem() =>
        AssertWord("DimensionMismatch", Change(Save(Fit(Mixed())), (manifest, _) =>
            manifest["content"]!["sampler"]!["tuning"]!["chains"]!.AsArray().RemoveAt(1)));

    private static JsonObject Chain(JsonObject manifest) =>
        manifest["content"]!["sampler"]!["tuning"]!["chains"]![0]!.AsObject();
}
