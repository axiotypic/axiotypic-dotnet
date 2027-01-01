// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

// Example draws of every kind, and the parts of their files, for the tests of saved files and of reloaded draws.
internal static class SavedPosteriorFiles
{
    // One entry for each kind of draws and each part that a file can hold.
    internal static readonly Dictionary<string, Func<ParameterDraws>> ExampleDraws = new()
    {
        ["prior"] = () => Mixed().SamplePrior(60, 11, Token),
        ["bounded"] = () => Fit(Bounded(-3, 4)),
        ["posterior"] = () => Fit(Mixed()),
        ["kept"] = () => Fit(Mixed()).Keep("double", "rate", "beta"),
        ["named"] = () => Fit(Named()),
        ["categories"] = () => Fit(Categories()),
        ["table"] = () => Fit(Table()),
        ["scored"] = () => Scored(Mixed()),
        ["regression"] = () => Fit(RegressionModel()),
        ["standardized"] = () => Fit(Standardized()),
        ["counts"] = () => Fit(Counts()),
        ["columns"] = () => Fit(Columns()),
        ["hierarchical"] = () => Fit(Hierarchical().Model),
        ["marginalProcess"] = () => Fit(MarginalProcess()),
        ["latentProcess"] = () => Fit(LatentProcess()),
        ["curve"] = () => Fit(ApproximateCurve()),
        ["tuned"] = Tuned,
        ["weighted"] = () => Weighted(Fit(Mixed())),
        ["weightedPrior"] = () => Weighted(Mixed().SamplePrior(60, 11, Token)),
        ["emptyChain"] = () => Expand(Fit(Mixed()).Reweight(draw => draw.Chain == 0 ? double.NegativeInfinity : 0,
            cancellationToken: Token)).Updated,
        ["expanded"] = () => Expand(Weighted(Fit(Mixed()))).Updated,
        ["resampled"] = () => Expand(Weighted(Fit(Mixed()))).Updated.Resample(5, Token),
        ["moved"] = () => Move(Expand(Weighted(Fit(Mixed())))),
        ["weightedParticles"] = () => Weighted(Weighted(Fit(Mixed())).Resample(5, Token)),
        ["expandedParticles"] = () => Expand(Move(Expand(Fit(Mixed()))), "third").Updated,
        ["failedCheck"] = () => FailedCheck().Resample(3, Token).Reweight(_ => 0, cancellationToken: Token),
        ["imported"] = () => NetMCImportTests.Import("original"),
        ["importedCurve"] = () => NetMCImportTests.Import("curve"),
        ["importedWeights"] = () => NetMCImportTests.Import("weighted"),
        ["importedAndExpanded"] = () => Expand(NetMCImportTests.Import("trimmed")).Updated,
        ["importedMoves"] = () => NetMCImportTests.Import("moved"),
        ["importedMovesAndExpanded"] = () => Expand(NetMCImportTests.Import("moved")).Updated,
        ["importedMovesAndMoved"] = () => Move(Expand(NetMCImportTests.Import("moved"))),
        ["importedAndMoved"] = () => Move(Expand(NetMCImportTests.Import("weighted"))),
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static PriorDraws TwoDesigns()
    {
        var model = new Model();
        var x = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 2]);
        model.Coefficients("a", x.Build().Schema, new Normal(0, 1));
        model.Coefficients("b", x.Continuous("z", [3d, 5]).Build().Schema, new Normal(0, 1));
        return model.SamplePrior(2, 1, Token);
    }

    // Effects for two years and three sizes. The rows of the second table have no grouping.
    internal static Model Table()
    {
        var years = GroupIndex.Create(Series.Create([2024, 2025], name: "year"), [2024, 2025]);
        var sizes = GroupIndex.Create(Series.Create(["small", "large", "medium"], name: "size"), ["small", "medium", "large"]);
        var model = new Model();
        var table = model.ZeroSumTable("table", 1, Dimension.ForGroups(years), Dimension.ForGroups(sizes));
        var half = model.ZeroSumTable("half", 1, new Dimension("wave", 2), Dimension.ForGroups(sizes));
        model.Observe("y", new Normal(table.Values + half.Values, 1), [1, 2, 3, 2, 1, 0]);
        return model;
    }

    internal static Model Bounded(double lower, double upper)
    {
        var model = new Model();
        var x = model.Parameter("x", new Uniform(lower, upper));
        model.Observe("y", new Normal(x, 1), [0.4]);
        return model;
    }

    // A real, a positive and a probability parameter, with a calculation.
    internal static Model Mixed()
    {
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 1), new Dimension("item", 2));
        var scale = model.Parameter("scale", new HalfNormal(1));
        var rate = model.Parameter("rate", new Beta(2, 3));
        model.Deterministic("double", 2 * beta);
        model.Observe("y", new Normal(beta + rate, scale), [0.4, -0.7]);
        return model;
    }

    internal static Model Named()
    {
        var model = new Model();
        var site = new Dimension("site", ["Leeds", "York"]);
        var rate = model.Parameter("rate", new Beta(2, 3), site);
        model.Deterministic("double", 2 * rate, site);
        model.Observe("y", new Normal(rate, 1), [0.4, 0.7]);
        return model;
    }

    // Proportions of three modes for each of two children. Both have groups, and the modes have numbers for keys.
    internal static Model Categories()
    {
        var children = GroupIndex.Create(Series.Create(["A", "B"], name: "child"), ["A", "B"]);
        var modes = GroupIndex.Create(Series.Create([1, 2, 3], name: "mode"), [1, 2, 3]);
        var model = new Model();
        var shares = model.ProportionsBy("p", new Dirichlet(2, 3, 4), children, Dimension.ForGroups(modes));
        model.Observe("counts", new Multinomial(shares, children), Response.Multinomial([[1, 2, 0], [3, 1, 2]]));
        return model;
    }

    internal static Model RegressionModel()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 2, 4]).Build();
        var model = new Model();
        var beta = model.Coefficients("β", design.Schema, new Normal(0, 2));
        model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.1, 0.9, 3.2, 5.1]), Link.Identity), beta,
            model.Parameter("sigma", new HalfNormal(1)));
        return model;
    }

    // The sampler moves beta.z, and beta is a calculation that keeps its design.
    internal static Model Standardized()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 2, 4]).Build();
        var model = new Model();
        var spread = model.Parameter("spread", new HalfNormal(1));
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, spread), ParameterCoordinates.Standardized);
        model.Deterministic("variance", spread * spread);
        model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.1, 0.9, 3.2, 5.1]), Link.Identity), beta, 1);
        return model;
    }

    // Each way to declare a response: a regression with an offset, a distribution, and log likelihoods with neither.
    internal static Model Counts()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [0, 1, 2]).Build();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var share = model.Parameter("share", new Beta(2, 2));
        model.Observe("visits",
            new RegressionSpec(design, Response.Poisson([1, 3, 9]), Link.Log, Offset.LogExposure([1.0, 2, 2])), beta);
        model.Observe("returns", new Binomial(share), Response.Binomial([3, 5], 8));
        model.ObserveLogLikelihoods("first", Functions.Log(share), LikelihoodKind.Probability, [1], [1]);
        return model;
    }

    // One block with every transform: real, bounded, positive and a probability.
    internal static Model Columns()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("a", [-1, 0, 2, 4])
            .Continuous<double>("b", [1, -1, 0, 2]).Continuous<double>("c", [0, 1, 1, -1]).Build();
        var columns = design.Schema.Columns;
        var model = new Model();
        var beta = model.CoefficientsByColumn("beta", design.Schema,
            [(columns[1], new Uniform(-1, 2)), (columns[2], new HalfNormal(1)), (columns[3], new Beta(2, 3))], new Normal(0, 2));
        model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.1, 0.9, 3.2, 5.1]), Link.Identity), beta, 1);
        return model;
    }

    // The normals, the coefficients and a copy with names of its own.
    internal static Model ApproximateCurve()
    {
        var model = new Model();
        var curve = model.ApproximateGaussianProcess("trend", [-1.0, 0, 2, 4], new HilbertSpaceBasis(1.5, 4.1, 5),
            model.Parameter("length", new LogNormal(0, 0.5)), 1);
        model.Observe("y", new Normal(curve.Values, 0.5), [0.1, 0.9, 0.2, -0.4]);
        model.Deterministic("copy", curve.Coefficients, new Dimension("wave", ["a", "b", "c", "d", "e"]));
        return model;
    }

    internal static (Model Model, GroupIndex<string> Groups, DesignSchema Schema) Hierarchical()
    {
        var age = Series.Create([-1d, -1, 0, 1, 1, 0], name: "age");
        var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
            categories: new CategorySet<string>(["C", "A", "B"], ordered: true));
        var line = Intercept + age;
        var spec = Binomial(Series.Create([3, 4, 5, 7, 8, 5], name: "successes"), 10).On(line + (line | school));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var effects = model.GroupEffects("school", spec.Varying[0],
            GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2)));
        model.Observe("successes", spec, beta, varying: [effects]);
        return (model, (GroupIndex<string>)spec.Varying[0].Groups, spec.Design.Schema);
    }

    internal static Model MarginalProcess()
    {
        var model = new Model();
        model.ObserveGaussianProcess("y", [-1, 0, 0.5, 2], [0.2, -0.3, 0.1, 0.8],
            model.Parameter("length", new HalfNormal(1)),
            model.Parameter("variance", new HalfNormal(1)), model.Parameter("noise", new HalfNormal(0.5)));
        return model;
    }

    internal static Model LatentProcess()
    {
        var model = new Model();
        var curve = model.GaussianProcess("curve", [-1, 0, 0, 2], model.Parameter("length", new HalfNormal(1)), 1,
            jitter: 1e-6);
        model.Observe("y", new Normal(curve.Values, 0.5), [0.2, -0.3, 0.1, 0.8]);
        return model;
    }

    internal static Posterior Fit(Model model) =>
        model.Sample(new NutsOptions(7) { Chains = 2, Warmup = 30, Draws = 20 }, cancellationToken: Token);

    internal static Posterior Scored(Model model)
    {
        var fit = Fit(model);
        return fit.WithLogLikelihoods(model.LogLikelihood(fit, "y", Token));
    }

    // Excludes the first draw, and gives the others unequal weights.
    internal static UpdatedPosterior Weighted(ParameterDraws draws) => draws.Reweight(
        draw => draw is { Chain: 0, Draw: 0 } ? double.NegativeInfinity : 0.3 * draw[draws.Variables[0].Name, 0],
        cancellationToken: Token);

    internal static UpdatedPosterior FailedCheck() =>
        Fit(Mixed()).Reweight(draw => 60.0 * draw["beta", 0], cancellationToken: Token);

    internal static (UpdateModel Batch, UpdatedPosterior Updated) Expand(ParameterDraws draws, string name = "added")
    {
        var batch = draws.BeginUpdate();
        batch.RetainAll();
        var center = Functions.Sum(batch.Fitted(draws.Variables[0].Name));
        var width = batch.Parameter(name + ".width", new HalfNormal(1));
        var share = batch.Parameter(name + ".share", new Beta(2, 2));
        var added = batch.Parameter(name, new Normal(0.1 * center, width));
        batch.Deterministic(name + ".sum", added + share);
        batch.Observe(name + ".y", new Normal(added + share, 1), [0.3]);
        batch.Outcome(name + ".next", new Normal(added, 1), 2);
        return (batch, batch.Update(4, cancellationToken: Token));
    }

    internal static ResampledPosterior Move((UpdateModel Batch, UpdatedPosterior Updated) step) =>
        step.Batch.ResampleAndMove(step.Updated, 2, 0.2, cancellationToken: Token);

    internal static ResampledPosterior Tuned()
    {
        var step = Expand(Weighted(Fit(Mixed())));
        return step.Batch.ResampleAndMove(step.Updated, 2, cancellationToken: Token);
    }

    internal static Predictions PredictFrom(ParameterDraws draws)
    {
        var batch = draws.BeginUpdate();
        batch.Outcome("future", new Normal(batch.Fitted(draws.Variables[^1].Name), 1), draws.Variables[^1].Length);
        return batch.Simulate(draws, 33, Token);
    }

    internal static byte[] Save(ParameterDraws draws)
    {
        using var stream = new MemoryStream();
        draws.Save(stream);
        return stream.ToArray();
    }

    internal static TDraws Load<TDraws>(byte[] bytes) where TDraws : ParameterDraws =>
        ParameterDraws.Load<TDraws>(new MemoryStream(bytes, writable: false));

    internal static TDraws Reload<TDraws>(TDraws draws) where TDraws : ParameterDraws
    {
        var bytes = Save(draws);
        var loaded = Load<TDraws>(bytes);
        Assert.Equal(bytes, Save(loaded));
        return loaded;
    }

    // The file covers the internal state, so equal files mean equal state. The rest checks what a caller sees.
    internal static void AssertSame(ParameterDraws expected, ParameterDraws actual)
    {
        Assert.Equal(expected.GetType(), actual.GetType());
        Assert.Equal(Save(expected), Save(actual));
        Assert.Equal((expected.Seed, expected.UpdateCount, expected.MoveCount), (actual.Seed, actual.UpdateCount, actual.MoveCount));
        AssertSameValues(expected, actual);
        Assert.Equal(expected.Sampler?.Options, actual.Sampler?.Options);
        for (var chain = 0; chain < expected.Sampler?.Options.Chains; chain++)
        {
            Assert.Equal(expected.Sampler.Statistics(chain).ToArray(), actual.Sampler!.Statistics(chain).ToArray());
            AssertSameWarmup(expected.Sampler.Warmup(chain), actual.Sampler.Warmup(chain));
        }

        Assert.Equal((expected.Import?.UpdateCount, expected.Import?.MoveCount, expected.Import?.Divergences),
            (actual.Import?.UpdateCount, actual.Import?.MoveCount, actual.Import?.Divergences));
        for (var chain = 0; chain < (expected.Import is null ? 0 : expected.Chains); chain++)
        {
            Assert.Equal(expected.Import!.Statistics(chain).ToArray(), actual.Import!.Statistics(chain).ToArray());
        }

        switch (expected, actual)
        {
            case (UpdatedPosterior first, UpdatedPosterior second):
                Assert.Equal(first.UpdateDiagnostics, second.UpdateDiagnostics);
                Assert.Equal(Bits(Flat(first.RawLogWeights())), Bits(Flat(second.RawLogWeights())));
                break;
            case (ImportedPosterior first, ImportedPosterior second):
                Assert.Equal(first.WeightCheck, second.WeightCheck);
                Assert.Equal(Bits(Flat(first.RawLogWeights())), Bits(Flat(second.RawLogWeights())));
                break;
            case (ResampledPosterior first, ResampledPosterior second):
                Assert.Equal(first.UpdateDiagnostics, second.UpdateDiagnostics);
                Assert.Equal(first.ResamplingDiagnostics, second.ResamplingDiagnostics);
                Assert.Equal(first.MoveDiagnostics, second.MoveDiagnostics);
                Assert.Equal(first.Ancestors.ToArray(), second.Ancestors.ToArray());
                break;
        }
    }

    // A record compares two arrays by reference, so compare the scales first and then the rest.
    internal static void AssertSameWarmup(WarmupRecord? expected, WarmupRecord? actual)
    {
        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.Equal(Bits([.. expected.InverseMass]), Bits([.. actual.InverseMass]));
        Assert.Equal(expected, actual with { InverseMass = expected.InverseMass });
    }

    internal static void AssertSameValues(DrawSet expected, DrawSet actual)
    {
        Assert.Equal(Bits(expected.Weights()), Bits(actual.Weights()));
        Assert.Equal(expected.Summary(), actual.Summary());
        Assert.Equal(expected.Variables.Count, actual.Variables.Count);
        foreach (var (first, second) in expected.Variables.Zip(actual.Variables))
        {
            Assert.Equal((first.Name, first.Length, first.IsDeterministic), (second.Name, second.Length, second.IsDeterministic));
            Assert.Equal((first.Dimension?.Name, first.Dimension?.Length), (second.Dimension?.Name, second.Dimension?.Length));
            Assert.Equal((first.Dimension?.Basis?.Center, first.Dimension?.Basis?.HalfWidth, first.Dimension?.Basis?.Count),
                (second.Dimension?.Basis?.Center, second.Dimension?.Basis?.HalfWidth, second.Dimension?.Basis?.Count));
            Assert.Equal((first.Dimension?.Kernel, first.Dimension?.HoldsCoefficients),
                (second.Dimension?.Kernel, second.Dimension?.HoldsCoefficients));
            Assert.Equal((first.IsImported, first.CurveBasis?.Center, first.CurveBasis?.HalfWidth, first.CurveBasis?.Count),
                (second.IsImported, second.CurveBasis?.Center, second.CurveBasis?.HalfWidth, second.CurveBasis?.Count));
            for (var element = 0; element < first.Length; element++)
            {
                Assert.Equal(Bits(first.Draws(element)), Bits(second.Draws(element)));
            }
        }
    }

    internal static double[] Flat(ReadOnlyTensorSpan<double> values)
    {
        var flat = new double[values.FlattenedLength];
        values.FlattenTo(flat);
        return flat;
    }

    internal static long[] Bits(double[] values) => Array.ConvertAll(values, BitConverter.DoubleToInt64Bits);

    internal static void AssertWord(string word, Func<object> load)
    {
        var error = Assert.Throws<FormatException>(load);
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
    }

    // Versions 1 and 2 have no record of the likelihood.
    internal static Func<ParameterDraws> AsVersion(int version, byte[] bytes) => Change(bytes, (manifest, arrays) =>
    {
        var content = manifest["content"]!.AsObject();
        content["version"] = version;
        content.Remove("responses");
        if (version < 5)
        {
            RemoveTuning(content, arrays);
        }
    });

    // Version 5 adds the results of warm-up.
    internal static void RemoveTuning(JsonObject content, Dictionary<string, FileArray> arrays)
    {
        RemoveArrays(content["sampler"]?["tuning"], arrays);
        content["sampler"]?.AsObject().Remove("tuning");
    }

    // A part that goes takes its arrays with it. Otherwise the check of the references fails first.
    internal static void RemoveArrays(JsonNode? node, Dictionary<string, FileArray> arrays)
    {
        if (node is JsonObject part)
        {
            foreach (var (name, child) in part)
            {
                if (name == "array")
                {
                    arrays.Remove((string)child!);
                }

                RemoveArrays(child, arrays);
            }
        }
    }

    /// <summary>Makes a file with a correct layout and checksum from the changed parts of another.</summary>
    internal static Func<ParameterDraws> Change(byte[] bytes, Action<JsonObject, Dictionary<string, FileArray>> change)
    {
        var (manifest, arrays) = Parts(bytes);
        change(manifest, arrays);
        var text = Pad(manifest.ToJsonString());
        var header = new JsonObject { ["__metadata__"] = new JsonObject { ["axiotypic"] = "1" } };
        var position = 0;
        Add("manifest", new FileArray("U8", [text.Length], text));
        foreach (var (name, array) in arrays)
        {
            Add(name, array);
        }

        Add("sha256", new FileArray("U8", [32], new byte[32]));
        var head = Pad(header.ToJsonString());
        var length = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(length, head.Length);
        byte[] body = [.. length, .. head, .. text, .. arrays.Values.SelectMany(array => array.Bytes)];
        byte[] file = [.. body, .. SHA256.HashData(body)];
        return () => Load<ParameterDraws>(file);

        void Add(string name, FileArray array)
        {
            header[name] = new JsonObject
            {
                ["dtype"] = array.Type,
                ["shape"] = new JsonArray([.. array.Shape.Select(size => JsonValue.Create(size))]),
                ["data_offsets"] = new JsonArray(position, position += array.Bytes.Length),
            };
        }

        static byte[] Pad(string json)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            return [.. bytes, .. Enumerable.Repeat((byte)' ', (8 - (bytes.Length % 8)) % 8)];
        }
    }

    internal static (JsonObject Manifest, Dictionary<string, FileArray> Arrays) Parts(byte[] bytes)
    {
        var headerLength = (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
        var header = JsonNode.Parse(bytes.AsSpan(8, headerLength))!.AsObject();
        var arrays = new Dictionary<string, FileArray>();
        foreach (var (name, entry) in header.Skip(1))
        {
            var start = 8 + headerLength;
            var values = bytes[(start + (int)entry!["data_offsets"]![0]!)..(start + (int)entry["data_offsets"]![1]!)];
            arrays.Add(name, new((string)entry["dtype"]!, [.. entry["shape"]!.AsArray().Select(size => (int)size!)], values));
        }

        var manifest = JsonNode.Parse(arrays["manifest"].Bytes)!.AsObject();
        arrays.Remove("manifest");
        arrays.Remove("sha256");
        return (manifest, arrays);
    }

    internal sealed record FileArray(string Type, int[] Shape, byte[] Bytes);
}
