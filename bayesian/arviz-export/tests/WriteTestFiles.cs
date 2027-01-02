#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Writes the files of saved draws that the Python tests open, and expected.json, which says what .NET knows about them.
// The Python tests compare the two, so nothing in expected.json comes from the file: the hashes and the summaries
// come from the draws in memory. Give a directory to write somewhere else than files/. After it, give the names of the
// files to write. The others then stay as they are, with their part of expected.json.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

var directory = args.Length > 0 ? args[0] : Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "files");
Directory.CreateDirectory(directory);

var mixed = Mixed().Sample(new NutsOptions(7) { Chains = 2, Warmup = 200, Draws = 30 });
var weighted = Expand(mixed.Reweight(draw => 0.3 * draw["beta", 0]), out var batch);
var scored = Mixed();
var fit = scored.Sample(new NutsOptions(7) { Chains = 2, Warmup = 30, Draws = 20 });

// The same y as Mixed, with only an intercept. A separate response tests totals in first-appearance order.
var pooled = new Model();
pooled.Observe("y", new Normal(pooled.Parameter("mean", new Normal(0, 1)), 1), [0.5, 1.5, 1.0]);
pooled.Observe("visits", new Poisson(pooled.Parameter("rate", new HalfNormal(2))), Response.Poisson([1, 2, 0, 3]));
var intercept = pooled.Sample(new NutsOptions(17) { Chains = 2, Warmup = 100, Draws = 50 });
// The first two elements have opposite one-sided limits. There is no design schema.
var limited = new Model();
var locations = Truncated.ByRow(new Normal(0, 1), [1, double.NegativeInfinity, -2], [double.PositiveInfinity, -1, 2]);
var means = limited.Parameter("location", locations, new Dimension("site", 3));
// With only one report per site, assume the standard deviation of the measurement error is close to 2.
var noise = limited.Parameter("noise", new Truncated(new Normal(2, 0.25), lower: 0.25));
limited.Observe("y", new Normal(means, noise), [ValueRange.Above(1), ValueRange.Below(-1), new ValueRange(0.5)]);
var selected = limited.Sample(new NutsOptions(31) { Chains = 2, Warmup = 200, Draws = 100 });
var likelihoods = new Dictionary<string, PointwiseLogLikelihood[]>
{
    ["scored"] = [scored.LogLikelihood(fit, "y")],
    ["limited"] = [limited.LogLikelihood(selected, "y")],
    ["pooled"] = [pooled.LogLikelihood(intercept, "y"), pooled.LogLikelihood(intercept, "visits").ByGroup([8, -3, 8, -3])],
};

// Odd chains, and 201 draws in all, so that a quantile at 5% falls on a draw.
var dimensions = Dimensions().Sample(new NutsOptions(5) { Chains = 3, Warmup = 200, Draws = 67 });
var normal = new Model();
normal.Parameter("location", new Normal(0, 1));
var shares = new Model();
var mode = new Dimension("mode", ["sign", "speech", "both"]);
var p = shares.Proportions("p", new Dirichlet(2, 3, 4), mode);
shares.Observe("words", new Multinomial(p), Response.Multinomial([[10, 20, 30]]));
var grouped = new Model();
var children = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "child"), ["A", "B"]);
var byChild = grouped.ProportionsBy("p", new Dirichlet(2, 3, 4), children, mode);
grouped.Observe("words", new Multinomial(byChild, children), Response.Multinomial([[1, 0, 2], [2, 2, 1], [3, 1, 0]]));

// The categories have numbers for keys, and the file keeps those keys as well as the names.
var categories = new Model();
var stages = GroupIndex.Create(Series.Create([1, 2, 3], name: "stage"), [1, 2, 3]);
var byStage = categories.ProportionsBy("p", new Dirichlet(2, 3, 4), children, Dimension.ForGroups(stages));
categories.Observe("words", new Multinomial(byStage, children), Response.Multinomial([[1, 0, 2], [2, 2, 1], [3, 1, 0]]));

// The rows of the second table have no groups, so the file has only those of its columns.
var tables = new Model();
var years = GroupIndex.Create(Series.Create([2024, 2025], name: "year"), [2024, 2025]);
var sizes = GroupIndex.Create(Series.Create(["small", "large", "medium"], name: "size"), ["small", "medium", "large"]);
var both = tables.ZeroSumTable("both", 1, Dimension.ForGroups(years), Dimension.ForGroups(sizes));
var one = tables.ZeroSumTable("one", 1, new Dimension("wave", 2), Dimension.ForGroups(sizes));
tables.Observe("y", new Normal(both.Values + one.Values, 1), [1, 2, 3, 2, 1, 0]);
var draws = new Dictionary<string, ParameterDraws>
{
    ["prior"] = Mixed().SamplePrior(60, 11),
    ["normal"] = normal.SamplePrior(60, 11),
    ["shares"] = shares.Sample(new NutsOptions(1690) { Chains = 2, Warmup = 100, Draws = 30 }),
    ["grouped"] = grouped.Sample(new NutsOptions(1690) { Chains = 2, Warmup = 100, Draws = 30 }),
    ["hierarchical"] = Hierarchical().Sample(new NutsOptions(123) { Chains = 4, Warmup = 500, Draws = 200 })
        .Keep("beta", "school.intercept.scale", "school.correlation", "school.intercept.effect", "school.slope1.effect",
            "school.slope2.effect"),
    ["dimensions"] = dimensions,
    ["divergent"] = Divergent(),
    ["scored"] = fit.WithLogLikelihoods(likelihoods["scored"]),
    ["pooled"] = intercept.WithLogLikelihoods(likelihoods["pooled"]),
    ["weighted"] = weighted,
    ["resampled"] = weighted.Resample(5),
    ["moved"] = batch.ResampleAndMove(weighted, 2, 0.2),
    ["tuned"] = batch.ResampleAndMove(weighted, 2),
    ["bounded"] = Bounded().Sample(new NutsOptions(3) { Chains = 2, Warmup = 200, Draws = 30 }),
    ["curve"] = Curve().Sample(new NutsOptions(3) { Chains = 2, Warmup = 200, Draws = 30 }),
    ["counts"] = Counts().Sample(new NutsOptions(3) { Chains = 2, Warmup = 200, Draws = 30 }),
    ["limited"] = selected.WithLogLikelihoods(likelihoods["limited"]),
    ["categories"] = categories.Sample(new NutsOptions(1690) { Chains = 2, Warmup = 100, Draws = 30 }),
    ["standardized"] = Standardized().Sample(new NutsOptions(2351) { Chains = 2, Warmup = 100, Draws = 30 }),
    ["table"] = tables.Sample(new NutsOptions(1596) { Chains = 2, Warmup = 100, Draws = 30 }),
};

var names = args.Skip(1).ToHashSet();
if (names.Except(draws.Keys).FirstOrDefault() is { } unknown)
{
    Console.Error.WriteLine($"There is no file '{unknown}'. The names are {string.Join(", ", draws.Keys)}.");
    return 1;
}

var summary = Path.Combine(directory, "expected.json");
var expected = names.Count == 0 ? [] : JsonNode.Parse(File.ReadAllText(summary))!.AsObject();
foreach (var (name, item) in draws.Where(pair => names.Count == 0 || names.Contains(pair.Key)))
{
    using (var file = File.Create(Path.Combine(directory, name + ".axiotypic")))
    {
        item.Save(file);
    }

    expected[name] = Describe(item);
    if (likelihoods.TryGetValue(name, out var responses))
    {
        var scores = new JsonObject();
        foreach (var response in responses)
        {
            var values = new double[item.Chains * item.Draws * response.Units.Count];
            response.CopyTo(new TensorSpan<double>(values, [item.Chains, item.Draws, response.Units.Count]));
            var loo = response.Loo();
            scores[response.Name] = new JsonObject
            {
                ["sha256"] = Hash(values),
                ["units"] = new JsonArray([.. response.Units.Select(unit => JsonValue.Create(unit))]),
                ["elpd"] = Number(loo.Elpd),
                ["pointwise"] = new JsonArray([.. loo.Pointwise.Select(score => Number(score.Elpd))]),
                ["paretoK"] = new JsonArray([.. loo.Pointwise.Select(score => Number(score.ParetoK!.Value))]),
            };
        }

        expected[name]!["logLikelihoods"] = scores;
    }
}

var options = new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
using (var file = File.Create(summary))
{
    using (var json = new Utf8JsonWriter(file, options))
    {
        expected.WriteTo(json);
    }

    file.WriteByte((byte)'\n');
}

return 0;

static Model Mixed()
{
    var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 1, 2]).Build();
    var model = new Model();
    var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
    var scale = model.Parameter("scale", new HalfNormal(1));
    model.Parameter("rate", new Beta(2, 3), new Dimension("site", ["Leeds", "Köln"]));
    model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.5, 1.5, 1.0]), Link.Identity), beta, scale);
    model.Deterministic("double", 2 * beta.Values);
    return model;
}

// The sampler moves beta.z, so beta is a calculation. The file still has its design.
static Model Standardized()
{
    var design = new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [0, 1, 2, 3])
        .Continuous("age", [0.5, -1, 1, 0]).Build();
    var model = new Model();
    var spread = model.Parameter("spread", new HalfNormal(1));
    var beta = model.Coefficients("beta", design.Schema, new Normal(0, Functions.Concat(5, spread, spread)),
        ParameterCoordinates.Standardized);
    model.Observe("y", new RegressionSpec(design, Response.Gaussian([0.2, 1.1, 2.3, 2.8]), Link.Identity), beta, 1);
    return model;
}

// Bounds, and a block with a transform for each column: real, bounded, positive and a probability.
static Model Bounded()
{
    var design = new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [0, 1, 2, 3, 4, 5])
        .Continuous("age", [0.5, -1, 1, 0, -0.5, 0]).Continuous("weight", [-1, 0, 0.5, 1, -0.5, 0]).Build();
    var columns = design.Schema.Columns;
    var model = new Model();
    var beta = model.CoefficientsByColumn("beta", design.Schema,
        [(columns[1], new Uniform(-0.5, 3)), (columns[2], new HalfNormal(1)), (columns[3], new Beta(2, 2))], new Normal(0, 5));
    var noise = model.Parameter("noise", new Uniform(0.1, 2));
    model.Observe("y", new RegressionSpec(design, Response.Gaussian([-0.8, 0.7, 2.9, 4.1, 4.6, 5.8]), Link.Identity), beta, noise);
    return model;
}

// A curve from ten sine waves, and its values at three inputs that the fit did not use.
static Model Curve()
{
    var model = new Model();
    var length = model.Parameter("length", new LogNormal(0.5, 0.5));
    var height = model.Parameter("height", new HalfNormal(1));
    var trend = model.ApproximateGaussianProcess("trend", [0.0, 1, 2, 3, 5, 6], new HilbertSpaceBasis(3.25, 7.5, 10),
        length, height * height);
    model.Observe("y", new Normal(trend.Values, 0.3), [-0.4, 0.3, 1.1, 0.9, -0.2, -0.8]);
    model.Deterministic("named", trend.Coefficients, new Dimension("wave", [.. "abcdefghij".Select(letter => letter.ToString())]));
    model.Deterministic("grid", trend.At([0.5, 4, 8]));
    return model;
}

// Each way to declare a response: a regression with an offset, a distribution, and log likelihoods with neither.
static Model Counts()
{
    var design = new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [0, 1, 2, 3]).Build();
    var model = new Model();
    var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
    var share = model.Parameter("share", new Beta(2, 2));
    model.Observe("visits",
        new RegressionSpec(design, Response.Poisson([1, 3, 4, 9]), Link.Log, Offset.LogExposure([1.0, 2, 2, 3])), beta);
    model.Observe("returns", new Binomial(share), Response.Binomial([3, 5], 8));
    model.ObserveLogLikelihoods("first", Functions.Log(share), LikelihoodKind.Probability, [1], [1]);
    return model;
}

// Two slopes, so the names slope1 and slope2 do not say which column they belong to. No row has the school D.
static Model Hierarchical()
{
    var age = Series.Create([-1d, -1, 0, 1, 1, 0, 0.5, -0.5], name: "age");
    var income = Series.Create([0.3, -0.7, 1.1, -0.2, 0.9, -1.4, 0.6, -0.6], name: "income");
    var school = Series.Create(["B", "A", "C", "B", "C", "A", "A", "B"], name: "school",
        categories: new CategorySet<string>(["C", "A", "B", "D"], ordered: true));
    var line = Intercept + age + income;
    var spec = Binomial(Series.Create([3, 4, 5, 7, 8, 5, 6, 2], name: "successes"), 10).On(line + (line | school));
    var model = new Model();
    var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
    var effects = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Correlated(
        [new HalfNormal(1), new HalfNormal(0.5), new HalfNormal(0.5)], CorrelationPrior.Lkj(2)));
    model.Observe("successes", spec, beta, varying: [effects]);
    return model;
}

// Dimensions that share a name, and names that a tree cannot hold as they are.
static Model Dimensions()
{
    var model = new Model();
    model.Parameter("first", new Normal(0, 1), new Dimension("item", ["a", "b"]));
    model.Parameter("second", new Normal(1, 2), new Dimension("item", ["b", "a"]));
    model.Parameter("same", new Normal(2, 1), new Dimension("item", ["a", "b"]));
    model.Parameter("third", new Normal(3, 1), new Dimension("item", 2));
    model.Parameter("fourth", new Normal(4, 1), new Dimension("item", 2));
    model.Parameter("item_2", new Normal(5, 1));
    model.Parameter("year", new Normal(6, 1), Dimension.ForGroups(GroupIndex.Create(Series.Create([2031, -4], name: "year"), [2031, -4])));
    model.Parameter("isNew", new Normal(7, 1),
        Dimension.ForGroups(GroupIndex.Create(Series.Create([true, false], name: "draw"), [true, false])));
    model.Parameter("cost/benefit", new Normal(8, 1));

    // The curve has a value for each of four training rows, and curve.z one for each of three different inputs.
    model.GaussianProcess("curve", [-1, 0, 0, 2], model.Parameter("length", new HalfNormal(1)), 1, jitter: 1e-6);
    return model;
}

// A step this large makes the energy larger than a double can hold.
static Posterior Divergent()
{
    var model = new Model();
    model.Parameter("x", new Normal(0, 1));
    return model.Sample(new NutsOptions(8) { Chains = 1, Warmup = 1, Draws = 40, InitialStepSize = 1e200, AdaptMass = false }, [[1.0]]);
}

static UpdatedPosterior Expand(ParameterDraws draws, out UpdateModel batch)
{
    batch = draws.BeginUpdate();
    batch.RetainAll();
    var added = batch.Parameter("added", new Normal(0.1 * Functions.Sum(batch.Fitted("beta")), 1));
    batch.Observe("added.y", new Normal(added, 1), [0.3]);
    return batch.Update(1);
}

static JsonObject Describe(ParameterDraws draws)
{
    var result = new JsonObject { ["chains"] = draws.Chains, ["draws"] = draws.Draws, ["seed"] = draws.Seed.ToString(null, null) };
    var variables = new JsonObject();
    foreach (var variable in draws.Variables)
    {
        var values = new double[draws.Chains * draws.Draws * variable.Length];
        variable.CopyDrawsTo(new TensorSpan<double>(values, [draws.Chains, draws.Draws, variable.Length]));
        variables[variable.Name] = new JsonObject
        {
            ["length"] = variable.Length,
            ["column"] = variable.EffectColumn?.DisplayName,
            ["sha256"] = Hash(values),
            ["summary"] = new JsonObject(variable.Summaries().Select(line => KeyValuePair.Create(line.Name, (JsonNode?)new JsonObject
            {
                ["mean"] = Number(line.Mean),
                ["standardDeviation"] = Number(line.StandardDeviation),
                ["lower"] = Number(line.Lower),
                ["upper"] = Number(line.Upper),
                ["splitRHat"] = Number(line.RHat),
                ["meanEss"] = Number(line.EffectiveSampleSize),
                ["rankRHat"] = Number(line.RankNormalizedRHat),
                ["bulkEss"] = Number(line.BulkEffectiveSampleSize),
                ["tailEss"] = Number(line.TailEffectiveSampleSize),
            }))),
        };
    }

    result["variables"] = variables;
    if (draws is Posterior posterior)
    {
        var records = Enumerable.Range(0, posterior.Chains).SelectMany(chain => posterior.Statistics(chain).ToArray()).ToArray();
        result["sampler"] = new JsonObject
        {
            ["lp"] = Hash([.. records.Select(record => record.LogDensity)]),
            ["energy"] = Hash([.. records.Select(record => record.Energy)]),
            ["acceptance_rate"] = Hash([.. records.Select(record => record.MeanAcceptance)]),
            ["tree_depth"] = new JsonArray([.. records.Select(record => JsonValue.Create(record.Depth))]),
            ["n_steps"] = new JsonArray([.. records.Select(record => JsonValue.Create(record.LeapfrogSteps))]),
            ["diverging"] = new JsonArray(
                [.. records.Select(record => JsonValue.Create(record.Termination == NutsTermination.Divergence))]),
        };
        result["ebfmi"] = new JsonArray([.. Enumerable.Range(0, posterior.Chains).Select(chain => Number(posterior.Ebfmi(chain)))]);
    }

    return result;
}

// JSON has no NaN or infinity.
static JsonNode Number(double value) =>
    double.IsFinite(value) ? JsonValue.Create(value) : JsonValue.Create(value.ToString(System.Globalization.CultureInfo.InvariantCulture));

static string Hash(double[] values)
{
    var bytes = new byte[values.Length * sizeof(double)];
    for (var i = 0; i < values.Length; i++)
    {
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(i * sizeof(double)), values[i]);
    }

    return Convert.ToHexStringLower(SHA256.HashData(bytes));
}
