// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Text.Json.Nodes;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SavedPosteriorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Examples => [.. ExampleDraws.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public void SummariesPredictionsAndUpdatesKeepTheirBits(string name)
    {
        var draws = ExampleDraws[name]();
        var loaded = Reload(draws);
        AssertSame(draws, loaded);

        // Each step uses the seed, the update count, the raw weights and the sources of the draws.
        var (batch, expected) = Expand(draws, "next");
        var (loadedBatch, actual) = Expand(loaded, "next");
        AssertSame(expected, actual);
        AssertSame(expected.Resample(cancellationToken: Token), actual.Resample(cancellationToken: Token));
        if (name == "emptyChain")
        {
            // Moves need a start in every chain, before a reload and after it.
            Assert.Equal(Assert.Throws<InvalidOperationException>(() => Move((batch, expected))).Message,
                Assert.Throws<InvalidOperationException>(() => Move((loadedBatch, actual))).Message);
        }
        else
        {
            AssertSame(Move((batch, expected)), Move((loadedBatch, actual)));
        }

        AssertSameValues(batch.PredictExpectedResponse(expected, Token), loadedBatch.PredictExpectedResponse(actual, Token));
        AssertSameValues(batch.Simulate(expected, 71, Token), loadedBatch.Simulate(actual, 71, Token));

        // A prediction from the draws alone needs no new evidence.
        AssertSameValues(PredictFrom(draws), PredictFrom(loaded));
    }

    [Fact]
    public void AReloadedScaledLogitNeedsTheSameBounds()
    {
        var fit = ExampleDraws["bounded"]();
        var saved = Reload(fit);
        var means = Bounded(-3, 4).PredictExpectedResponse(saved, Token);
        Assert.Equal(fit["x"].Draws(), means["y"].Draws());
        Assert.Throws<ArgumentException>(() => Bounded(-4, 4).PredictExpectedResponse(saved, Token));
        Assert.Throws<ArgumentException>(() => Bounded(-3, 5).Simulate(saved, 12, Token));
    }

    [Fact]
    public void AFileHasTheDocumentedText()
    {
        var groups = GroupIndex.Create(Series.Create(["B", "A"], name: "school"), ["A", "B"]);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 1]).Build();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var scale = model.Parameter("scale", new HalfNormal(1));
        var effect = model.Parameter("effect", new Normal(0, scale), Dimension.ForGroups(groups));
        model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.5, 1.5]), Link.Identity), beta, 1);
        model.Deterministic("shifted", effect + 1);
        model.Parameter("site", new Normal(0, 1), new Dimension("place", ["Leeds", "Köln"]));
        var fit = model.Sample(new NutsOptions(18446744073709551615) { Chains = 2, Warmup = 5, Draws = 3 },
            cancellationToken: Token);
        var (manifest, arrays) = Parts(Save(fit));
        var expected = """
            {
              "trainingData": "none",
              "content": {
                "format": "axiotypic.posterior",
                "version": 5,
                "kind": "posterior",
                "chains": 2,
                "draws": 3,
                "seed": 18446744073709551615,
                "randomStreams": "philox4x64-10-v1",
                "moveCount": 0,
                "schemas": [
                  {
                    "format": "axiotypic.design-schema",
                    "version": 1,
                    "intercept": true,
                    "inputs": [{ "name": "x", "kind": "continuous", "type": "float64", "center": 0, "divisor": 1 }],
                    "terms": [[0]],
                    "columns": ["Intercept", "x"]
                  },
                  {
                    "format": "axiotypic.design-schema",
                    "version": 1,
                    "intercept": false,
                    "inputs": [],
                    "terms": [],
                    "columns": [],
                    "groups": [{ "name": "school", "type": "string", "comparer": "ordinal", "keys": ["A", "B"] }]
                  }
                ],
                "dimensions": [
                  { "name": "coefficient", "length": 2 },
                  { "name": "school", "length": 2, "schema": 1 },
                  { "name": "place", "length": 2, "elementNames": ["Leeds", "Köln"] }
                ],
                "parameters": [
                  { "name": "beta", "length": 2, "dimension": 0, "schema": 0, "transform": "identity" },
                  { "name": "scale", "length": 1, "transform": "log" },
                  { "name": "effect", "length": 2, "dimension": 1, "transform": "identity" },
                  { "name": "site", "length": 2, "dimension": 2, "transform": "identity" }
                ],
                "variables": [
                  { "parameter": 0, "values": { "array": "values.0" } },
                  { "parameter": 1, "values": { "array": "values.1" }, "coordinates": { "array": "coordinates.1" } },
                  { "parameter": 2, "values": { "array": "values.2" } },
                  { "parameter": 3, "values": { "array": "values.3" } },
                  { "name": "shifted", "length": 2, "dimension": 1, "values": { "array": "values.4" } }
                ],
                "responses": [{ "name": "y", "distribution": "Normal", "link": "identity" }],
                "sampler": {
                  "method": "nuts",
                  "warmup": 5,
                  "adaptMass": true,
                  "targetAcceptance": 0.9,
                  "maxDepth": 10,
                  "maxEnergyIncrease": 1000,
                  "logDensity": { "array": "sampler.logDensity" },
                  "energy": { "array": "sampler.energy" },
                  "meanAcceptance": { "array": "sampler.meanAcceptance" },
                  "maximumEnergyIncrease": { "array": "sampler.maximumEnergyIncrease" },
                  "depth": { "array": "sampler.depth" },
                  "leapfrogSteps": { "array": "sampler.leapfrogSteps" },
                  "termination": { "array": "sampler.termination" },
                  "terminations": ["turning", "divergence", "maximumDepth"],
                  "tuning": { "parameters": 4, "chains": "two", "inverseMass": { "array": "sampler.inverseMass" } }
                }
              }
            }
            """;

        // Rounding on another processor can change these numbers, so check only their names.
        var tuning = manifest["content"]!["sampler"]!["tuning"]!;
        Assert.Equal(2, tuning["chains"]!.AsArray().Count);
        Assert.All(tuning["chains"]!.AsArray(), chain => Assert.Equal(["initialStepSize", "stepSize", "massUpdates",
            "meanAcceptance", "divergences", "maximumDepthHits", "leapfrogSteps"], chain!.AsObject().Select(field => field.Key)));
        tuning["chains"] = "two";
        Assert.Equal(JsonNode.Parse(expected)!.ToJsonString(), manifest.ToJsonString());
        Assert.Equal([2, 3, 2], arrays["values.0"].Shape);
        Assert.Equal("F64", arrays["values.0"].Type);
        Assert.Equal([2, 3], arrays["sampler.termination"].Shape);
        Assert.Equal("U8", arrays["sampler.termination"].Type);
        Assert.Equal([2, 7], arrays["sampler.inverseMass"].Shape);
        // The last index changes fastest.
        Assert.Equal(fit["beta"].ChainValues(1)[0, 1],
            BinaryPrimitives.ReadDoubleLittleEndian(arrays["values.0"].Bytes.AsSpan(((1 * 3 + 0) * 2 + 1) * 8)));
    }

    // Version 5 adds the results of warm-up, and version 3 the likelihood of each response. Version 2 only adds bounds,
    // blocks with several transforms and curves, so any other file has the same fields in versions 1 and 2.
    [Theory]
    [MemberData(nameof(Examples))]
    public void AnOlderFileLoadsAndIsSavedAsTheNewestVersion(string name)
    {
        var newest = Save(ExampleDraws[name]());
        if (name is "table" or "categories" or "standardized")
        {
            // Only version 5 can keep the groups of the rows and the columns, those of the categories, or the design of
            // calculated coefficients.
            Assert.All([1, 2, 3, 4], version => Assert.Throws<FormatException>(AsVersion(version, newest)));
            return;
        }

        var expected = Save(AsVersion(3, newest)());
        var (first, second) = (Parts(newest), Parts(expected));
        first.Manifest["content"]!.AsObject().Remove("responses");
        RemoveTuning(first.Manifest["content"]!.AsObject(), first.Arrays);
        Assert.Equal(first.Arrays.Keys, second.Arrays.Keys);
        Assert.True(JsonNode.DeepEquals(first.Manifest, second.Manifest));
        Assert.Equal(expected, Save(AsVersion(2, newest)()));
        if (name is "bounded" or "columns" or "curve")
        {
            Assert.Throws<FormatException>(AsVersion(1, newest));
            return;
        }

        Assert.Equal(expected, Save(AsVersion(1, newest)()));
    }

    [Fact]
    public void AFileRecordsTheLikelihoodOfTheFirstFit()
    {
        var fit = Fit(Counts());
        AssertResponses("""
            [
              { "name": "visits", "distribution": "Poisson", "link": "log", "offset": "logExposure" },
              { "name": "returns", "distribution": "Binomial" },
              { "name": "first" }
            ]
            """, fit);

        // The update observes a response of its own, which the record leaves out.
        var step = Expand(Weighted(fit.Keep("beta")));
        Assert.All((ParameterDraws[])[fit.Keep("share"), step.Updated, step.Updated.Keep("beta"), step.Updated.Resample(5, Token),
            step.Updated.Resample(5, Token).Keep("beta"), Move(step)], draws =>
        {
            Assert.Equal(Responses(fit), Responses(draws));
            Assert.Equal(Responses(fit), Responses(Reload(draws)));
        });
        AssertResponses("""[{ "name": "y", "distribution": "Normal" }]""", ExampleDraws["scored"]());

        // Neither draws from the prior nor draws from another program come from the likelihood of a model here.
        Assert.All(["prior", "weightedPrior", "imported", "importedAndExpanded"], name => Assert.Null(Responses(ExampleDraws[name]())));

        static string? Responses(ParameterDraws draws) => Parts(Save(draws)).Manifest["content"]!["responses"]?.ToJsonString();

        static void AssertResponses(string expected, ParameterDraws draws) =>
            Assert.Equal(JsonNode.Parse(expected)!.ToJsonString(), Responses(draws));
    }

    [Fact]
    public void AResponseNeedsNamesThatAFileCanHold()
    {
        AssertRefused("y\uD800", new Normal(0, 1));
        AssertRefused("y", new CustomDistribution("half\uD800", DistributionSupport.Real, [], (y, _) => -0.5 * y * y));

        static void AssertRefused(string name, RealDistribution distribution)
        {
            var model = new Model();
            model.Parameter("x", new Normal(0, 1));
            model.Observe(name, distribution, [0.4]);
            var fit = Fit(model);
            var error = Assert.Throws<NotSupportedException>(() => Save(fit));
            Assert.StartsWith("InvalidText. ", error.Message, StringComparison.Ordinal);
        }
    }

    // With no bounds, the name alone must fail. Version 1 did not have it.
    [Fact]
    public void VersionOneHasNoScaledLogit() =>
        AssertWord("UnknownType", Change(Save(ExampleDraws["bounded"]()), (manifest, _) =>
        {
            var content = manifest["content"]!;
            content["version"] = 1;
            content.AsObject().Remove("responses");
            var parameter = content["parameters"]![0]!.AsObject();
            Assert.True(parameter.Remove("lower") && parameter.Remove("upper"));
        }));

    [Theory]
    [InlineData(1, "posterior-v1.axiotypic", SavedTrainingData.None)]
    [InlineData(2, "posterior-v2.axiotypic", SavedTrainingData.None)]
    [InlineData(3, "posterior-v3.axiotypic", SavedTrainingData.None)]
    [InlineData(4, "posterior-v4.axiotypic", SavedTrainingData.None)]
    [InlineData(5, "posterior-v5.axiotypic", SavedTrainingData.Derived)]
    public void TheStartOfAFileSaysWhatItHolds(int version, string name, SavedTrainingData trainingData)
    {
        using var file = File.OpenRead(Path.Combine("Fixtures", name));
        var info = SavedFileInfo.Read(file);
        Assert.Equal(("axiotypic.posterior", version, trainingData, file.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    // The library wrote each file while its version was the newest. Every later version of the library must read them.
    [Theory]
    [InlineData(1, "posterior-v1.axiotypic", "beta", "school.slope2.effect")]
    [InlineData(2, "posterior-v2.axiotypic", "beta", "noise")]
    [InlineData(2, "posterior-v2-curve.axiotypic", "length", "grid")]
    [InlineData(3, "posterior-v3.axiotypic", "beta", "share")]
    [InlineData(4, "posterior-v4.axiotypic", "p", "p")]
    [InlineData(5, "posterior-v5.axiotypic", "location", "noise")]
    public void AFileOfEachVersionStillLoads(int version, string name, string first, string last)
    {
        var bytes = File.ReadAllBytes(Path.Combine("Fixtures", name));
        var (manifest, arrays) = Parts(bytes);
        Assert.Equal(version, (int)manifest["content"]!["version"]!);
        var loaded = Load<Posterior>(bytes);
        Assert.Equal((first, last), (loaded.Variables[0].Name, loaded.Variables[^1].Name));

        // So does a load that names no kind. Equal files mean equal state.
        var any = Assert.IsType<Posterior>(ParameterDraws.Load(new MemoryStream(bytes)));
        Assert.Equal(Save(loaded), Save(any));

        // Saving again changes nothing else.
        var (newManifest, newArrays) = Parts(Save(loaded));
        manifest["content"]!["version"] = 5;
        Assert.True(JsonNode.DeepEquals(manifest, newManifest));
        Assert.Equal(arrays.Keys, newArrays.Keys);
        Assert.All(arrays, array => Assert.Equal(array.Value.Bytes, newArrays[array.Key].Bytes));
    }

    [Fact]
    public void AnUpdatedFileHasTheDocumentedParts()
    {
        var moved = Move(Expand(Weighted(Fit(Mixed()))));
        var content = Parts(Save(moved)).Manifest["content"]!.AsObject();
        Assert.Equal(["number", "originalDraws", "inputDraws", "outputDraws", "seed", "earlierWeightFailure"],
            Names("update"));
        Assert.Equal(["effectiveSampleSize", "maximumWeight", "paretoK", "threshold", "smoothed", "tiedMaximum"],
            Names("weightCheck"));
        Assert.Equal(["seed", "distinctAncestors", "ancestors"], Names("resampling"));
        Assert.Equal(["movesPerParticle", "stepSize", "maxDepth", "transitions", "divergences", "maximumDepthHits",
            "meanAcceptance", "parentAcceptanceRate", "distinctParents", "rejectedStarts", "rejectedMass"], Names("moves"));
        Assert.False(content.ContainsKey("weights"));
        Assert.False(content.ContainsKey("rowIds"));
        Assert.Equal(2, (int)content["moveCount"]!);
        content = Parts(Save(Expand(Weighted(Fit(Mixed()))).Updated)).Manifest["content"]!.AsObject();
        Assert.Equal(["rawLogWeights", "normalized"], Names("weights"));

        string[] Names(string part) => [.. content[part]!.AsObject().Select(field => field.Key)];
    }

    [Fact]
    public void ATunedFileHasOneArrayOfScalesForTheLastParameters()
    {
        var moved = Tuned();
        var (manifest, arrays) = Parts(Save(moved));
        var tuning = manifest["content"]!["moves"]!["tuning"]!.AsObject();
        Assert.Equal(["succeeded", "transitions", "divergences", "meanAcceptance", "distinctStarts", "newParameters", "scales"],
            tuning.Select(field => field.Key));
        var names = manifest["content"]!["parameters"]!.AsArray().Select(item => (string)item!["name"]!).ToArray();
        Assert.Equal(["added.width", "added.share", "added"], names[^(int)tuning["newParameters"]!..]);

        // A file has a limit on arrays, so the scales take one, whatever the number of parameters.
        var name = Assert.Single(arrays.Keys, key => key.StartsWith("moves.", StringComparison.Ordinal));
        Assert.Equal(name, (string)tuning["scales"]!["array"]!);
        var scales = moved.MoveDiagnostics!.Tuning!.Scales;
        Assert.Equal([scales.Count], arrays[name].Shape);
        for (var i = 0; i < scales.Count; i++)
        {
            Assert.Equal(scales[i].Value, BinaryPrimitives.ReadDoubleLittleEndian(arrays[name].Bytes.AsSpan(8 * i)));
        }
    }

    [Fact]
    public void TunedMovesSurviveAReload()
    {
        var moved = Tuned();
        AssertSame(moved, Reload(moved));
        var kept = moved.Keep("added");
        AssertSame(kept, Reload(kept));

        // The scales follow the elements of a parameter that has several.
        var batch = Fit(Mixed()).BeginUpdate();
        batch.Parameter("vector", new Normal(0, 1), new Dimension("part", 3));
        batch.Parameter("scalar", new HalfNormal(1));
        var wide = batch.ResampleAndMove(batch.Update(cancellationToken: Token), 1, cancellationToken: Token);
        Assert.Equal([("vector", 0), ("vector", 1), ("vector", 2), ("scalar", 0)],
            Reload(wide).MoveDiagnostics!.Tuning!.Scales.Select(scale => (scale.Parameter, scale.Element)));
        AssertSame(wide, Reload(wide));
    }

    [Fact]
    public void SeparateChainsStaySeparateAfterAReload()
    {
        var moved = Tuned();
        Assert.True(moved.HasSeparateChains);
        var loaded = Reload(moved);
        Assert.True(loaded.HasSeparateChains);
        Assert.Equal(moved["added"].Summary(0, 0.9, Token), loaded["added"].Summary(0, 0.9, Token));
        Assert.True(double.IsFinite(loaded["added"].Summary(0, 0.9, Token).RHat));

        // The next update moves the chains apart again, so it needs the same fact from the file.
        var (first, second) = (Again(moved), Again(loaded));
        Assert.True(second.HasSeparateChains);
        AssertSame(first, second);
        AssertSame(Weighted(moved), Reload(Weighted(moved)));
        Assert.True(Reload(Move(Expand(Fit(Mixed())))).HasSeparateChains);
        var pooled = Reload(Weighted(Fit(Mixed())).Resample(5, Token));
        Assert.False(pooled.HasSeparateChains);
        Assert.Contains("Resample", pooled.RHatUnavailableReason, StringComparison.Ordinal);

        // Earlier builds selected across all chains and wrote no such field.
        var earlier = Assert.IsType<ResampledPosterior>(Change(Save(moved), (manifest, _) =>
            manifest["content"]!.AsObject().Remove("separateChains"))());
        Assert.False(earlier.HasSeparateChains);
        Assert.True(double.IsNaN(earlier["added"].Summary(0, 0.9, Token).RHat));

        static ResampledPosterior Again(ParameterDraws draws)
        {
            var (batch, updated) = Expand(draws, "again");
            return batch.ResampleAndMove(updated, 1, cancellationToken: Token);
        }
    }

    // The sources give the fitted rows after the last swap, so only the ancestors show where a draw started.
    [Fact]
    public void AStartInAnotherChainContradictsSeparateChains()
    {
        var moved = Tuned();
        Assert.Equal((20, 80), (moved.Draws, moved.UpdateDiagnostics.OutputDraws));
        AssertNotSeparate(Save(moved), SwapStarts);

        // Earlier builds selected across all chains and wrote no such field.
        var earlier = Assert.IsType<ResampledPosterior>(Change(Save(moved), (manifest, arrays) =>
        {
            SwapStarts(manifest, arrays);
            manifest["content"]!.AsObject().Remove("separateChains");
        })());
        Assert.False(earlier.HasSeparateChains);
        Assert.Equal((moved.Ancestors[20], moved.Ancestors[0]), (earlier.Ancestors[0], earlier.Ancestors[20]));

        static void SwapStarts(JsonObject manifest, Dictionary<string, FileArray> arrays)
        {
            var ancestors = arrays["resampling.ancestors"].Bytes;
            var (first, second) = (ancestors[..4], ancestors[80..84]);
            second.CopyTo(ancestors, 0);
            first.CopyTo(ancestors, 80);
        }
    }

    // With equal weights, a selection from one pool copies no draw. The sources of the chains then stay apart, and only
    // the row numbers or the count of moves show that selection.
    [Fact]
    public void ASelectionFromOnePoolContradictsSeparateChains()
    {
        var imported = NetMCImportTests.Import("moved");
        ParameterDraws[] histories =
        [
            Equal(Pool(Fit(Mixed()))),
            Expand(Pool(Fit(Mixed()))).Updated,
            Equal(Pool(Tuned())),
            Equal(Pool(imported)),
            Expand(Pool(imported)).Updated,
        ];
        Assert.All(histories, draws =>
        {
            AssertSame(draws, Reload(draws));
            AssertNotSeparate(Save(draws), (manifest, _) => manifest["content"]!["separateChains"] = true);
        });

        // Moves after the import keep its chains apart.
        var moved = Equal(Move(Expand(imported)));
        Assert.True((bool)Parts(Save(moved)).Manifest["content"]!["separateChains"]!);
        AssertSame(moved, Reload(moved));

        static UpdatedPosterior Equal(ParameterDraws draws) => draws.Reweight(_ => 0, cancellationToken: Token);
        static ResampledPosterior Pool(ParameterDraws draws) => Equal(draws).Resample(5, Token);
    }

    private static void AssertNotSeparate(byte[] bytes, Action<JsonObject, Dictionary<string, FileArray>> change)
    {
        var error = Assert.Throws<FormatException>(Change(bytes, change));
        Assert.StartsWith("InvalidValue. ", error.Message, StringComparison.Ordinal);
        Assert.Contains("separateChains", error.Message, StringComparison.Ordinal);
    }

    // NetMC selects inside each chain, so the chains of an import share no draws.
    [Theory]
    [InlineData("imported")]
    [InlineData("importedWeights")]
    public void ImportedChainsStaySeparateInTunedMoves(string name)
    {
        var (batch, updated) = Expand(ExampleDraws[name](), "next");
        var moved = batch.ResampleAndMove(updated, 1, cancellationToken: Token);
        Assert.True(moved.HasSeparateChains);
        Assert.Equal(["next.width", "next.share", "next"], moved.MoveDiagnostics!.Tuning!.Scales.Select(scale => scale.Parameter));
        AssertSame(moved, Reload(moved));
    }

    [Fact]
    public void AFailedTuningKeepsTheFailedWeightCheckAfterAReload()
    {
        var batch = FailedCheck().BeginUpdate();
        batch.Parameter("added", new Normal(0, 1));
        var moved = batch.ResampleAndMove(batch.Update(cancellationToken: Token), 1, cancellationToken: Token);
        Assert.True(moved.UpdateDiagnostics.RefitRecommended);
        foreach (var succeeded in (bool[])[true, false])
        {
            var loaded = Assert.IsType<ResampledPosterior>(Change(Save(moved), (manifest, _) =>
                manifest["content"]!["moves"]!["tuning"]!["succeeded"] = succeeded)());
            Assert.Equal(succeeded, loaded.MoveDiagnostics!.Tuning!.Succeeded);
            Assert.Equal(!succeeded, loaded.Reweight(_ => 0, cancellationToken: Token).UpdateDiagnostics.EarlierWeightFailure);
        }
    }

    [Fact]
    public void TheOriginalTransitionsStayApartFromNewRows()
    {
        var fit = Fit(Mixed());
        var updated = Expand(fit).Updated;
        Assert.Same(fit.Sampler, updated.Sampler);
        Assert.Null(Mixed().SamplePrior(3, 1, Token).Sampler);

        var loaded = Reload(updated);
        Assert.Null(loaded.OriginalFit);
        Assert.Equal(4 * fit.Draws, loaded.Draws);
        Assert.Equal(fit.Draws, loaded.Sampler!.Options.Draws);
        Assert.Equal(fit.Options, loaded.Sampler.Options);
        Assert.Equal(fit.Statistics(1).ToArray(), loaded.Sampler.Statistics(1).ToArray());
        Assert.Equal(fit.Divergences, loaded.Sampler.Divergences);
        Assert.Equal(fit.MaximumDepthHits, loaded.Sampler.MaximumDepthHits);
    }

    [Fact]
    public void EnergiesDescribeTheOriginalRunAfterEveryStep()
    {
        var fit = Fit(Mixed());
        double[][] energies = [Energies(fit, 0), Energies(fit, 1)];
        double[] fractions = [fit.Ebfmi(0), fit.Ebfmi(1)];
        Assert.All(fractions, value => Assert.True(value > 0));
        Assert.NotEqual(fractions[0], fractions[1]);

        // An update adds rows, a selection puts them in another order, and a move changes them.
        var updated = Expand(fit).Updated;
        ParameterDraws[] steps = [fit, fit.Keep("beta"), Weighted(fit), updated, updated.Resample(5, Token), Move(Expand(fit))];
        foreach (var draws in steps)
        {
            foreach (var sampler in new[] { draws.Sampler!, Reload(draws).Sampler! })
            {
                for (var chain = 0; chain < 2; chain++)
                {
                    Assert.Equal(Bits(energies[chain]),
                        Bits(Array.ConvertAll(sampler.Statistics(chain).ToArray(), record => record.Energy)));
                    Assert.Equal(fractions[chain], sampler.Ebfmi(chain));
                }
            }
        }

        static double[] Energies(Posterior fit, int chain) =>
            Array.ConvertAll(fit.Statistics(chain).ToArray(), record => record.Energy);
    }

    [Fact]
    public void LoadingDiagnosticsDoesNotCopyEveryColumn()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var options = new NutsOptions(7) { Chains = 1, Warmup = 5, Draws = 8192, MaxDepth = 1 };
        var bytes = Save(model.Sample(options, cancellationToken: Token));

        // Each draw takes 49 bytes in the file and 56 in the result. Allow space for the header and manifest,
        // but not another 41 bytes per draw for a second copy of the diagnostic columns.
        var allocated = AllocationCounter.Allocated(() => Load<Posterior>(bytes));
        Assert.InRange(allocated, 0, 5L * bytes.Length / 2);
    }

    [Fact]
    public void AnEnergyForEachOriginalDrawIsRequired()
    {
        // The file has 20 original draws for each chain and 80 later ones.
        AssertWord("DimensionMismatch", Change(Save(Expand(Fit(Mixed())).Updated), (_, arrays) =>
            arrays["sampler.energy"] = new FileArray("F64", [2, 80], new byte[2 * 80 * sizeof(double)])));

        // The kinetic energy cannot be negative, so the energy has a lower limit.
        var bytes = Save(Fit(Mixed()));
        var least = -BinaryPrimitives.ReadDoubleLittleEndian(Parts(bytes).Arrays["sampler.logDensity"].Bytes);
        _ = Change(bytes, Set(least))();
        AssertWord("InvalidValue", Change(bytes, Set(Math.BitDecrement(least))));

        static Action<JsonObject, Dictionary<string, FileArray>> Set(double value) => (_, arrays) =>
            BinaryPrimitives.WriteDoubleLittleEndian(arrays["sampler.energy"].Bytes, value);
    }

    [Fact]
    public void SavedTargetAcceptanceOverridesTheNewDefault()
    {
        var options = new NutsOptions(7) { Chains = 1, Warmup = 30, Draws = 20, TargetAcceptance = 0.8 };
        var fit = Mixed().Sample(options, cancellationToken: Token);
        Assert.Equal(0.8, Reload(fit).Options.TargetAcceptance);
    }

    [Fact]
    public void TheNumberOfWorkersIsNotSaved()
    {
        // It describes the machine that ran the sampler, and the draws do not depend on it.
        var options = new NutsOptions(7) { Chains = 2, Warmup = 30, Draws = 20 };
        var fit = Mixed().Sample(options with { MaxDegreeOfParallelism = 1 }, cancellationToken: Token);
        Assert.Equal(Save(Fit(Mixed())), Save(fit));
        Assert.Equal(options, Reload(fit).Options);
    }

    [Fact]
    public void ADivergentTransitionSurvives()
    {
        // A step this large makes the squared momentum larger than a double can hold.
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(8) { Chains = 1, Warmup = 1, Draws = 40, InitialStepSize = 1e200, AdaptMass = false },
            [[1.0]], Token);
        Assert.Contains(fit.Statistics(0).ToArray(), record => double.IsPositiveInfinity(record.MaximumEnergyIncrease));
        AssertSame(fit, Reload(fit));
        Assert.True(Reload(fit).Divergences > 0);

        // Another reason to stop would hide the divergence, and a small increase cannot cause one.
        AssertWord("InvalidValue", Change(Save(fit), (manifest, _) =>
            manifest["content"]!["sampler"]!["terminations"] = new JsonArray("turning")));
        AssertWord("InvalidValue", Change(Save(fit), (_, arrays) =>
            BinaryPrimitives.WriteDoubleLittleEndian(arrays["sampler.maximumEnergyIncrease"].Bytes, 0)));
    }

    [Fact]
    public void AnEarlierFailedCheckStillAsksForARefit()
    {
        var failed = FailedCheck();
        Assert.True(failed.UpdateDiagnostics.RefitRecommended);
        var selected = Reload(Reload(failed).Resample(3, Token));
        var next = Reload(selected.Reweight(_ => 0, cancellationToken: Token));
        Assert.True(next.UpdateDiagnostics.EarlierWeightFailure);
        Assert.True(next.UpdateDiagnostics.RefitRecommended);
    }

    [Fact]
    public void ReorderedGroupsMapToTheirEffectsAndOtherKeysAreRejected()
    {
        var (model, groups, slopes) = Hierarchical();
        var fit = Fit(model);
        var loaded = Reload(fit);
        var intercepts = loaded["school.intercept.effect"];
        var saved = Assert.IsType<GroupIndex<string>>(intercepts.Dimension!.Groups);
        Assert.Equal(["C", "A", "B"], saved.Keys);
        Assert.True(saved.SharesLevels(loaded["school.slope.effect"].Dimension!.Groups!));
        Assert.Equal(0, saved.RowCount);

        // Rows in another order, for some of the schools, with the training schema for the columns.
        string[] keys = ["B", "C", "B"];
        double[] ages = [2, -1, 0.5];
        var expected = Predict(fit, groups.Map(keys));
        AssertSameValues(expected, Predict(loaded, saved.Map(keys)));
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            var row = fit.GetDraw(1, draw);
            var value = row["beta", 0] + row["school.intercept.effect", 2] + (2 * (row["beta", 1] + row["school.slope.effect", 2]));
            Assert.Equal(value, expected["eta"].ChainValues(1)[draw, 0], 12);
        }

        Assert.Contains("unknown group 'school' at row 1",
            Assert.Throws<ArgumentException>(() => saved.Map(["A", "D"])).Message, StringComparison.Ordinal);
        Assert.Contains("Missing or unknown group 'school' at row 0",
            Assert.Throws<ArgumentException>(() => saved.Map([null!, "A"])).Message, StringComparison.Ordinal);

        // The file has no training rows, and the groups of another fit are not the saved ones.
        var batch = loaded.BeginUpdate();
        var error = Assert.Throws<InvalidOperationException>(() => Functions.ByRow(saved, batch.Fitted("school.slope.effect")));
        Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Functions.ByRow(groups.Map(keys), batch.Fitted("school.slope.effect")));

        Predictions Predict(Posterior draws, GroupIndex<string> rows)
        {
            ReadOnlyDataFrame frame = [ReadOnlySeries.Create(ages, name: "age")];
            var schema = draws["beta"].Schema!;
            Assert.Equal(slopes.Columns.Select(column => column.DisplayName), schema.Columns.Select(column => column.DisplayName));
            var design = schema.Transform(frame);
            var next = draws.BeginUpdate();
            var eta = Functions.Dot(design, next.FittedCoefficients("beta"))
                + Functions.ByRow(rows, next.Fitted("school.intercept.effect"))
                + (Functions.ByRow(rows, next.Fitted("school.slope.effect")) * Functions.DesignColumn(design, schema.Columns[1]));
            next.Deterministic("eta", eta);
            next.Outcome("next", new Normal(eta, 1), rows.RowCount);
            return next.PredictExpectedResponse(draws, Token);
        }
    }

    [Theory]
    [InlineData(0, 2, 4)]
    [InlineData(10, 12, 14)]
    public void APredictorThatOnlyVariesKeepsItsTransform(double first, double second, double third)
    {
        // The population has only an intercept, so the center and the scale of age are in the varying block alone.
        var age = Series.Create([first, second, third, first, second, third], name: "age");
        var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
            categories: new CategorySet<string>(["C", "A", "B"], ordered: true));
        var slope = Continuous(age, Center.Mean, Scale.SampleStandardDeviation);
        var spec = Gaussian(Series.Create([0.3, -0.4, 0.5, 0.7, -0.8, 0.1], name: "y"))
            .On(Intercept + ((Intercept + slope) | school));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = model.GroupEffects("school", spec.Varying[0],
            GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2)));
        model.Observe("y", spec, beta, varying: [effects], standardDeviation: model.Parameter("sd", new HalfNormal(1)));
        var fit = Fit(model);
        var expected = Predict(fit);

        // The new age is 2, and the six ages have a sum of squares of 16 around their mean.
        var encoded = (2 - second) / Math.Sqrt(16.0 / 5);
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            var row = fit.GetDraw(0, draw);
            Assert.Equal(row["beta"] + row["school.intercept.effect", 2] + (encoded * row["school.slope.effect", 2]),
                expected["eta"].ChainValues(0)[draw, 0], 12);
        }

        // The column stays with the effect through updates, selections and a second reload.
        AssertSameValues(expected, Predict(Reload(fit)));
        var updated = Expand(fit).Updated;
        AssertSameValues(Predict(updated), Predict(Reload(updated)));
        var kept = updated.Resample(cancellationToken: Token).Keep("beta", "school.intercept.effect", "school.slope.effect");
        AssertSameValues(Predict(kept), Predict(Reload(kept)));

        // A calculation from the effect has the groups of the effect but not its column.
        var batch = Reload(fit).BeginUpdate();
        batch.Retain("school.slope.effect");
        batch.Deterministic("double", 2 * batch.Fitted("school.slope.effect"));
        var next = batch.Update(cancellationToken: Token);
        Assert.NotNull(next["school.slope.effect"].EffectColumn);
        Assert.NotNull(next["double"].Dimension!.Groups);
        Assert.Null(next["double"].EffectColumn);
        Assert.Null(next["double"].EffectSchema);

        static Predictions Predict(ParameterDraws draws)
        {
            ReadOnlyDataFrame rows = [ReadOnlySeries.Create([2.0, 11], name: "age")];
            var intercept = draws["school.intercept.effect"];
            var slope = draws["school.slope.effect"];
            Assert.Same(intercept.EffectSchema, slope.EffectSchema);
            Assert.Equal((0, 1), (intercept.EffectColumn!.Index, slope.EffectColumn!.Index));
            var design = slope.EffectSchema!.Transform(rows);
            var schools = ((GroupIndex<string>)slope.Dimension!.Groups!).Map(["B", "A"]);
            var batch = draws.BeginUpdate();
            batch.Deterministic("eta", batch.Fitted("beta") + Functions.ByRow(schools, batch.Fitted("school.intercept.effect")) +
                (Functions.ByRow(schools, batch.Fitted("school.slope.effect")) * Functions.DesignColumn(design, slope.EffectColumn!)));
            return batch.PredictExpectedResponse(draws, Token);
        }
    }

    [Fact]
    public void AHistoryThatContradictsItselfFails()
    {
        // Without its sources, a selection would look like ordered chains.
        var moved = Move(Expand(Fit(Mixed()))).Reweight(_ => 0, cancellationToken: Token);
        AssertWord("MissingField", Change(Save(moved), Without("sources")));
        var failed = FailedCheck().Resample(3, Token).Reweight(_ => 0, cancellationToken: Token);
        AssertWord("MissingField", Change(Save(failed), (manifest, arrays) =>
        {
            Without("sources")(manifest, arrays);
            Without("rowIds")(manifest, arrays);
        }));

        // Without its sampler, a fit would look like independent draws from the prior.
        AssertWord("MissingField", Change(Save(Weighted(Fit(Mixed()))), Without("sampler")));
        AssertWord("MissingField", Change(Save(moved), Without("sampler")));
        var prior = Weighted(Mixed().SamplePrior(60, 11, Token));
        AssertSame(prior, Reload(prior));
        AssertSame(prior.Resample(5, Token), Reload(prior.Resample(5, Token)));

        // A tied maximum passes the check, so the flag could hide a failure.
        AssertWord("InvalidValue", Change(Save(FailedCheck()), (manifest, _) =>
            manifest["content"]!["weightCheck"]!["tiedMaximum"] = true));

        static Action<JsonObject, Dictionary<string, FileArray>> Without(string part) => (manifest, arrays) =>
        {
            var content = manifest["content"]!.AsObject();
            RemoveArrays(content[part], arrays);
            content.Remove(part);
        };
    }

    [Fact]
    public void CopiesOfOneRowKeepOneHistory()
    {
        // Every particle is a copy of draw 0, so the next check has one source and a threshold of minus infinity.
        var one = Mixed().SamplePrior(40, 11, Token)
            .Reweight(draw => draw.Draw == 0 ? 0 : double.NegativeInfinity, cancellationToken: Token).Resample(5, Token);
        AssertSame(one, Reload(one));
        AssertWord("InvalidValue", Change(Save(one), Count("sources")));
        AssertWord("InvalidValue", Change(Save(one), Count("rowIds")));
        AssertWord("InvalidValue", Change(Save(one), (manifest, _) =>
            manifest["content"]!["resampling"]!["distinctAncestors"] = 2));
        var next = one.Reweight(_ => 0, cancellationToken: Token);
        Assert.Equal(double.NegativeInfinity, next.UpdateDiagnostics.WeightCheck.Threshold);
        AssertSame(next, Reload(next));
        AssertWord("InvalidValue", Change(Save(next), Count("sources")));

        // A later selection uses fewer sources than the check before it.
        var later = next.Resample(6, Token);
        AssertSame(later, Reload(later));
        var some = Weighted(Weighted(Fit(Mixed())).Resample(5, Token)).Resample(6, Token);
        AssertSame(some, Reload(some));

        static Action<JsonObject, Dictionary<string, FileArray>> Count(string name) => (_, arrays) =>
        {
            for (var i = 0; i < 40; i++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(arrays[name].Bytes.AsSpan(4 * i), i);
            }
        };
    }

    [Fact]
    public void TheThresholdFitsTheNumberOfSources()
    {
        var updated = Mixed().SamplePrior(40, 11, Token).Reweight(draw => 0.4 * draw.Draw, cancellationToken: Token);
        var threshold = updated.UpdateDiagnostics.WeightCheck.Threshold;
        foreach (var draws in new ParameterDraws[] { updated, updated.Resample(5, Token) })
        {
            AssertWord("InvalidValue", Change(Save(draws), Set(0.7)));
            AssertWord("InvalidValue", Change(Save(draws), Set(0.1)));

            // Another platform can round the last digit differently.
            _ = Change(Save(draws), Set(Math.BitIncrement(threshold)))();
            _ = Change(Save(draws), Set(Math.BitDecrement(threshold)))();
        }

        static Action<JsonObject, Dictionary<string, FileArray>> Set(double value) => (manifest, _) =>
            manifest["content"]!["weightCheck"]!["threshold"] = value;
    }

    [Fact]
    public void AFirstUpdateHasNoEarlierStep()
    {
        // The first update reads the 20 original draws of each chain, and here it makes 80.
        var first = Save(Expand(Fit(Mixed())).Updated);
        AssertWord("DimensionMismatch", Change(first, Set("inputDraws", 40)));

        // Only a selection gives sources or carries a failed check forward, and a selection follows an update.
        var selected = Expand(Fit(Mixed())).Updated.Resample(5, Token);
        AssertWord("InvalidValue", Change(Save(selected), Set("earlierWeightFailure", true)));
        AssertWord("InvalidValue", Change(Save(Weighted(selected)), Set("number", 1)));

        // The count holds only the moves that followed this update.
        var moved = Move(Expand(Fit(Mixed())));
        AssertSame(moved, Reload(moved));
        AssertWord("InvalidValue", Change(Save(moved), (manifest, _) =>
            manifest["content"]!["moveCount"] = moved.MoveCount + 1));

        // A later update can start from more draws than the original run made.
        var second = Expand(Expand(Fit(Mixed())).Updated, "second").Updated;
        Assert.Equal((20, 80, 320), (second.UpdateDiagnostics.OriginalDraws, second.UpdateDiagnostics.InputDraws, second.Draws));
        AssertSame(second, Reload(second));

        static Action<JsonObject, Dictionary<string, FileArray>> Set(string field, JsonNode value) => (manifest, _) =>
            manifest["content"]!["update"]![field] = value;
    }

    [Fact]
    public void ATiedMaximumSurvives()
    {
        // Half of the draws share the largest weight.
        var tied = Fit(Mixed()).Reweight(draw => draw.Draw % 2, cancellationToken: Token);
        Assert.True(tied.UpdateDiagnostics.WeightCheck.HasTiedMaximum);
        AssertSame(tied, Reload(tied));
        AssertWord("InvalidValue", Change(Save(tied), (manifest, _) =>
            manifest["content"]!["weightCheck"]!["tiedMaximum"] = false));
        AssertWord("InvalidValue", Change(Save(tied), (manifest, _) =>
            manifest["content"]!["weightCheck"]!["smoothed"] = true));
    }

    [Fact]
    public void DimensionsWithEqualNamesKeepTheirOwnGroups()
    {
        var model = new Model();
        var (first, second) = (Groups(), Groups());
        model.Parameter("a", new Normal(0, 1), Dimension.ForGroups(first));
        model.Parameter("b", new Normal(0, 1), Dimension.ForGroups(second));
        model.Parameter("c", new Normal(0, 1), Dimension.ForGroups(first));
        var loaded = Reload(model.SamplePrior(4, 2, Token));
        var groups = loaded["a"].Dimension!.Groups!;
        Assert.True(groups.SharesLevels(loaded["c"].Dimension!.Groups!));
        Assert.False(groups.SharesLevels(loaded["b"].Dimension!.Groups!));

        static GroupIndex<int> Groups() => GroupIndex.Create(Series.Create([3, 1], name: "g"), [1, 2, 3]);
    }

    [Theory]
    [InlineData("rows")]
    [InlineData("groups")]
    [InlineData("counts")]
    [InlineData("process")]
    public void ASavedLogLikelihoodGivesTheSameScores(string kind)
    {
        var model = kind switch
        {
            "counts" => Hierarchical().Model,
            "process" => MarginalProcess(),
            _ => RegressionModel(),
        };
        var name = kind == "counts" ? "successes" : "y";
        var fit = Fit(model);
        var rows = model.LogLikelihood(fit, name, Token);
        var expected = kind == "groups" ? rows.ByGroup([7, 3, 7, 3]) : rows;
        var actual = Reload(fit.WithLogLikelihoods(expected)).LogLikelihood(name);
        Assert.Equal((expected.Name, expected.Distribution, expected.Kind), (actual.Name, actual.Distribution, actual.Kind));
        Assert.Equal(expected.Units, actual.Units);
        Assert.Equal(Bits(Flat(expected.AsTensorSpan())), Bits(Flat(actual.AsTensorSpan())));
        AssertSameScore(expected.Loo(Token), actual.Loo(Token));
        AssertSameScore(expected.Waic(Token), actual.Waic(Token));

        // Rows can still be grouped after a reload, and groups cannot be grouped again.
        if (kind is "rows" or "counts")
        {
            int[] groups = [.. Enumerable.Range(0, rows.Units.Count).Select(row => row % 3)];
            AssertSameScore(expected.ByGroup(groups).Loo(Token), actual.ByGroup(groups).Loo(Token));
        }
        else
        {
            Assert.Throws<ArgumentException>(() => actual.ByGroup(new int[actual.Units.Count]));
        }

        static void AssertSameScore(PredictiveScore expected, PredictiveScore actual)
        {
            Assert.Equal(expected.Pointwise, actual.Pointwise);
            Assert.Equal((expected.Criterion, expected.Elpd, expected.StandardError, expected.EffectiveParameters, expected.WarningCount),
                (actual.Criterion, actual.Elpd, actual.StandardError, actual.EffectiveParameters, actual.WarningCount));
        }
    }

    [Fact]
    public void AReloadedScoreCannotShowThatTheResponsesAreTheSame()
    {
        var scored = Scored(Mixed());
        var original = scored.LogLikelihood("y").Loo(Token);
        Assert.Equal(0, ModelComparison.Compare(original, original).ElpdDifference);
        var reloaded = Reload(scored).LogLikelihood("y").Loo(Token);
        foreach (var (reference, candidate) in new[] { (original, reloaded), (reloaded, original), (reloaded, reloaded) })
        {
            var error = Assert.Throws<InvalidOperationException>(() => ModelComparison.Compare(reference, candidate));
            Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ALogLikelihoodStaysWithItsOwnDraws()
    {
        var model = Mixed();
        var fit = Fit(model);
        var score = model.LogLikelihood(fit, "y", Token);
        var kept = fit.Keep("beta").WithLogLikelihoods(score);
        Assert.Same(kept, kept.LogLikelihood("y").Source);
        Assert.Equal(["beta"], Reload(kept).Variables.Select(variable => variable.Name));
        Assert.Throws<ArgumentException>(() => Fit(model).WithLogLikelihoods(score));
        Assert.Throws<ArgumentException>(() => Reload(fit).WithLogLikelihoods(score));
        Assert.Throws<ArgumentException>(() => kept.WithLogLikelihoods(score));
        Assert.Throws<ArgumentException>(() => fit.WithLogLikelihoods(score, score));

        // A new selection leaves the values out, and the file then says that it has none.
        Assert.Equal((SavedTrainingData.None, SavedTrainingData.Derived), (fit.TrainingData, kept.TrainingData));
        Assert.Equal(SavedTrainingData.None, kept.Keep("beta").TrainingData);
        Assert.StartsWith("These draws have no log likelihood named 'y'.",
            Assert.Throws<InvalidOperationException>(() => fit.LogLikelihood("y")).Message, StringComparison.Ordinal);
        Assert.StartsWith("TrainingDataRequired. ",
            Assert.Throws<InvalidOperationException>(() => Reload(fit).LogLikelihood("y")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALogLikelihoodHasTheDocumentedFields()
    {
        var model = RegressionModel();
        var fit = Fit(model);
        var rows = model.LogLikelihood(fit, "y", Token);
        var (manifest, arrays) = Parts(Save(fit.WithLogLikelihoods(rows.ByGroup([7, 3, 7, 3]))));
        Assert.Equal("derived", (string)manifest["trainingData"]!);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(
            """
            [{
              "name": "y", "distribution": "Normal", "kind": "density", "length": 2,
              "groups": { "array": "logLikelihoods.groups.0" }, "values": { "array": "logLikelihoods.values.0" }
            }]
            """), manifest["content"]!["logLikelihoods"]));
        Assert.Equal([2], arrays["logLikelihoods.groups.0"].Shape);
        Assert.Equal([2, 20, 2], arrays["logLikelihoods.values.0"].Shape);
        var (plain, _) = Parts(Save(fit.WithLogLikelihoods(rows)));
        Assert.Null(plain["content"]!["logLikelihoods"]![0]!["groups"]);
        Assert.Null(Parts(Save(fit)).Manifest["content"]!["logLikelihoods"]);

        var bytes = Save(fit.WithLogLikelihoods(rows.ByGroup([7, 3, 7, 3])));
        AssertWord("InvalidValue", Change(bytes, (_, changed) =>
            BinaryPrimitives.WriteInt32LittleEndian(changed["logLikelihoods.groups.0"].Bytes, 3)));
        AssertWord("InvalidValue", Change(bytes, (content, _) => content["trainingData"] = "none"));
        AssertWord("InvalidValue", Change(Save(Weighted(fit)), (content, _) =>
            content["content"]!["logLikelihoods"] = new JsonArray()));
    }

    [Fact]
    public void ALogLikelihoodIsFoundByItsName()
    {
        var model = Mixed();
        model.Observe("z", new BetaBinomial(1 + model.Parameter("shape", new HalfNormal(1)), 2),
            Response.Binomial([4, 0, 3], [10, 5, 10]));
        var fit = Fit(model);
        var (y, z) = (model.LogLikelihood(fit, "y", Token), model.LogLikelihood(fit, "z", Token));
        var bytes = Save(fit.WithLogLikelihoods(y).WithLogLikelihoods(z));
        var loaded = Load<Posterior>(bytes);
        Assert.Equal(Bits(Flat(y.AsTensorSpan())), Bits(Flat(loaded.LogLikelihood("y").AsTensorSpan())));
        Assert.Equal(Bits(Flat(z.AsTensorSpan())), Bits(Flat(loaded.LogLikelihood("z").AsTensorSpan())));
        Assert.Equal((LikelihoodKind.Density, LikelihoodKind.Probability),
            (loaded.LogLikelihood("y").Kind, loaded.LogLikelihood("z").Kind));
        AssertWord("InvalidValue", Change(bytes, (manifest, _) =>
            manifest["content"]!["logLikelihoods"]![1]!["name"] = "y"));
    }

    [Fact]
    public void AnOperationThatNeedsTheDataSaysSo()
    {
        var model = Mixed();
        var fit = Fit(model);
        _ = model.LogLikelihood(fit, "y", Token);
        foreach (var draws in new[] { Reload(fit), Reload(fit).Keep("beta", "scale", "rate") })
        {
            var error = Assert.Throws<InvalidOperationException>(() => model.LogLikelihood(draws, "y", Token));
            Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AFileSaysWhetherItHasAValueForEachRow()
    {
        var latent = Fit(LatentProcess());
        Assert.Equal(SavedTrainingData.Derived, latent.TrainingData);
        Assert.Equal(SavedTrainingData.Derived, Reload(latent).TrainingData);
        Assert.Equal("derived", (string)Parts(Save(latent)).Manifest["trainingData"]!);
        Assert.Equal(SavedTrainingData.None, latent.Keep("length", "curve.z").TrainingData);
        Assert.Equal(SavedTrainingData.None, Fit(MarginalProcess()).TrainingData);
        AssertWord("InvalidValue", Change(Save(latent), (manifest, _) => manifest["trainingData"] = "none"));
        AssertWord("InvalidValue", Change(Save(Fit(Mixed())), (manifest, _) => manifest["trainingData"] = "derived"));
    }

    [Fact]
    public void LoadChecksTheKindOfDraws()
    {
        var fit = Fit(Mixed());
        var bytes = Save(fit);
        Assert.IsType<Posterior>(Load<ParameterDraws>(bytes));
        AssertWord("UnsupportedContent", () => Load<UpdatedPosterior>(bytes));
        AssertWord("UnsupportedContent", () => Load<Posterior>(Save(fit.Reweight(_ => 0, cancellationToken: Token))));
    }

    [Theory]
    [InlineData("prior", nameof(PriorDraws))]
    [InlineData("posterior", nameof(Posterior))]
    [InlineData("weighted", nameof(UpdatedPosterior))]
    [InlineData("resampled", nameof(ResampledPosterior))]
    [InlineData("imported", nameof(ImportedPosterior))]
    public void LoadNeedsNoTypeArgumentToAcceptAnyKind(string name, string kind)
    {
        var draws = ExampleDraws[name]();
        var bytes = Save(draws);
        var loaded = ParameterDraws.Load(new MemoryStream(bytes));
        Assert.Equal(kind, loaded.GetType().Name);
        AssertSame(draws, loaded);

        // A type argument still accepts only its own kind.
        foreach (var (requested, load) in new (string, Func<byte[], ParameterDraws>)[]
        {
            (nameof(PriorDraws), Load<PriorDraws>),
            (nameof(Posterior), Load<Posterior>),
            (nameof(UpdatedPosterior), Load<UpdatedPosterior>),
            (nameof(ResampledPosterior), Load<ResampledPosterior>),
            (nameof(ImportedPosterior), Load<ImportedPosterior>),
        })
        {
            if (requested == kind)
            {
                AssertSame(draws, load(bytes));
            }
            else
            {
                var error = Assert.Throws<FormatException>(() => load(bytes));
                Assert.Equal($"UnsupportedContent. The file holds a '{kind}', not a '{requested}'.", error.Message);
            }
        }
    }

    // A derived type inherits both overloads, and its name does not choose the kind.
    [Fact]
    public void LoadThroughADerivedTypeAcceptsAnyKind()
    {
        var bytes = Save(Mixed().SamplePrior(2, 1, Token));
        var loaded = Posterior.Load(new MemoryStream(bytes));
        Assert.Equal(typeof(ParameterDraws), DeclaredType(loaded));
        Assert.IsType<PriorDraws>(loaded);
        Assert.Equal(typeof(PriorDraws), DeclaredType(Posterior.Load<PriorDraws>(new MemoryStream(bytes))));
        AssertWord("UnsupportedContent", () => PriorDraws.Load<Posterior>(new MemoryStream(bytes)));

        static Type DeclaredType<T>(T value) => typeof(T);
    }

    [Fact]
    public void WhatHasNoSavedFormFailsBeforeTheFirstByte()
    {
        var ignoreCase = Series.Create(["a", "b"], name: "g",
            categories: new CategorySet<string>(new HashSet<string>(StringComparer.InvariantCultureIgnoreCase) { "a", "b" }));
        AssertNotSaved("UnsupportedComparer", GroupPrior(GroupIndex.Create(ignoreCase)));
        AssertNotSaved("UnknownType", GroupPrior(GroupIndex.Create(Series.Create([1.5], name: "g"), [1.5])));
        var model = new Model();
        model.Parameter("a\ud800", new Normal(0, 1));
        AssertNotSaved("InvalidText", model.SamplePrior(2, 1, Token));
        var named = new Model();
        named.Parameter("a", new Normal(0, 1), new Dimension("site", ["a\ud800"]));
        AssertNotSaved("InvalidText", named.SamplePrior(2, 1, Token));
        var prior = Mixed().SamplePrior(2, 1, Token);
        AssertNotSaved("LimitExceeded", prior, new SavedFileLimits { MaxFileBytes = 100 });
        AssertNotSaved("LimitExceeded", prior, new SavedFileLimits { MaxArrays = 4 });
        AssertNotSaved("LimitExceeded", TwoDesigns(), new SavedFileLimits { MaxColumns = 4 });
        Assert.Throws<ArgumentNullException>(() => prior.Save(null!));

        static PriorDraws GroupPrior(GroupIndex groups)
        {
            var model = new Model();
            model.Parameter("a", new Normal(0, 1), Dimension.ForGroups(groups));
            return model.SamplePrior(2, 1, Token);
        }

        static void AssertNotSaved(string word, ParameterDraws draws, SavedFileLimits? limits = null)
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => draws.Save(stream, limits));
            Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void OneLimitCoversTheColumnsOfAllDesigns()
    {
        // The designs have two columns and three.
        using var stream = new MemoryStream();
        TwoDesigns().Save(stream, new SavedFileLimits { MaxColumns = 5 });
        var draws = Read(5);
        Assert.Equal([2, 3], draws.Parameters.Select(block => block.Schema!.ColumnCount));
        AssertWord("LimitExceeded", () => Read(4));

        ParameterDraws Read(int columns) =>
            ParameterDraws.Load<ParameterDraws>(new MemoryStream(stream.ToArray()), new SavedFileLimits { MaxColumns = columns });
    }
}
