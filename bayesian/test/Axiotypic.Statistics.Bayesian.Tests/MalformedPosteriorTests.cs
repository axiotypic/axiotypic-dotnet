// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Bayesian.Sampling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

// Files that are cut, damaged or contradict themselves. Each must fail with the word for its fault.
public sealed class MalformedPosteriorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ACutOrChangedFileFails()
    {
        var model = new Model();
        model.Parameter("scale", new HalfNormal(1));
        var bytes = Save(model.Sample(new NutsOptions(1) { Chains = 1, Warmup = 2, Draws = 2 }, cancellationToken: Token)
            .Reweight(_ => 0, cancellationToken: Token));
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => Load<ParameterDraws>(bytes[..length]));
        }

        AssertWord("TrailingData", () => Load<ParameterDraws>([.. bytes, 0]));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            Assert.Throws<FormatException>(() => Load<ParameterDraws>(changed));
        }

        changedLast(bytes);
        AssertWord("LimitExceeded", () => ParameterDraws.Load<ParameterDraws>(new MemoryStream(bytes),
            new SavedFileLimits { MaxFileBytes = bytes.Length - 1 }));

        static void changedLast(byte[] bytes)
        {
            var changed = bytes.ToArray();
            changed[^1] ^= 1;
            AssertWord("Damaged", () => Load<ParameterDraws>(changed));
        }
    }

    [Fact]
    public void LoadWithoutATypeArgumentChecksTheFileAndLeavesTheStreamOpen()
    {
        var model = new Model();
        model.Parameter("scale", new HalfNormal(1));
        var bytes = Save(model.SamplePrior(2, 1, Token));
        var damaged = bytes.ToArray();
        damaged[^1] ^= 1;
        AssertFails("Truncated", bytes[..^1]);
        AssertFails("TrailingData", [.. bytes, 0]);
        AssertFails("Damaged", damaged);
        AssertFails("LimitExceeded", bytes, new SavedFileLimits { MaxFileBytes = bytes.Length - 1 });
        Assert.Throws<ArgumentNullException>("source", () => ParameterDraws.Load(null!));

        using var exact = new MemoryStream(bytes);
        AssertSame(Load<PriorDraws>(bytes), ParameterDraws.Load(exact, new SavedFileLimits { MaxFileBytes = bytes.Length }));
        Assert.True(exact.CanRead);
        Assert.Equal(bytes.Length, exact.Position);

        static void AssertFails(string word, byte[] bytes, SavedFileLimits? limits = null)
        {
            using var stream = new MemoryStream(bytes);
            AssertWord(word, () => ParameterDraws.Load(stream, limits));
            Assert.True(stream.CanRead);
        }
    }

    [Theory]
    [InlineData("posterior", "UnknownFormat", "", "format", "\"axiotypic.pipeline\"")]
    [InlineData("posterior", "UnknownVersion", "", "version", "6")]
    [InlineData("posterior", "UnknownVersion", "", "version", "0")]
    [InlineData("posterior", "UnknownField", "", "version", "2")]
    [InlineData("posterior", "UnknownField", "", "version", "1")]
    [InlineData("posterior", "UnknownField", "", "extra", "1")]
    [InlineData("posterior", "MissingField", "", "sampler", null)]
    [InlineData("posterior", "MissingField", "", "seed", null)]
    [InlineData("posterior", "UnknownType", "", "kind", "\"other\"")]
    [InlineData("posterior", "UnknownType", "", "randomStreams", "\"other\"")]
    [InlineData("posterior", "InvalidValue", "", "seed", "-1")]
    [InlineData("posterior", "InvalidValue", "", "seed", "1e3")]
    [InlineData("posterior", "InvalidValue", "", "chains", "0")]
    [InlineData("posterior", "InvalidValue", "", "moveCount", "1")]
    [InlineData("posterior", "InvalidReference", "", "variables", "[]")]
    [InlineData("posterior", "InvalidValue", "", "update", "{}")]
    [InlineData("posterior", "DimensionMismatch", "", "draws", "19")]
    [InlineData("posterior", "DimensionMismatch", "", "chains", "2147483647")]
    [InlineData("posterior", "UnknownType", "parameters.0", "transform", "\"other\"")]
    [InlineData("posterior", "InvalidValue", "parameters.0", "transform", "[\"identity\",\"log\"]")]
    [InlineData("regression", "InvalidValue", "parameters.0", "transform", "[\"log\"]")]
    [InlineData("regression", "InvalidValue", "parameters.0", "transform", "[\"log\",\"log\"]")]
    [InlineData("regression", "UnknownType", "parameters.0", "transform", "[\"identity\",\"other\"]")]
    [InlineData("regression", "InvalidValue", "parameters.0", "transform", "[\"identity\",\"scaledLogit\"]")]
    [InlineData("regression", "InvalidValue", "parameters.0", "transform", "[\"log\",{\"transform\":\"scaledLogit\",\"lower\":5,\"upper\":2}]")]
    [InlineData("regression", "InvalidValue", "parameters.0", "transform", "[\"log\",{\"transform\":\"logit\",\"lower\":2,\"upper\":5}]")]
    [InlineData("posterior", "UnknownField", "parameters.0", "offset", "0")]
    [InlineData("posterior", "InvalidValue", "parameters.0", "name", "\" \"")]
    [InlineData("posterior", "InvalidValue", "parameters.0", "name", "\"rate\"")]
    [InlineData("posterior", "InvalidValue", "parameters.0", "name", "\"double\"")]
    [InlineData("posterior", "DimensionMismatch", "parameters.0", "length", "3")]
    [InlineData("posterior", "DimensionMismatch", "parameters.0", "dimension", "9")]
    [InlineData("posterior", "InvalidValue", "parameters.0", "transform", "\"log\"")]
    [InlineData("posterior", "InvalidValue", "parameters.1", "transform", "\"identity\"")]
    [InlineData("posterior", "InvalidValue", "parameters.0", "lower", "0")]
    [InlineData("bounded", "MissingField", "parameters.0", "upper", null)]
    [InlineData("bounded", "InvalidValue", "parameters.0", "upper", "-3")]
    [InlineData("bounded", "InvalidValue", "parameters.0", "lower", "5")]
    [InlineData("bounded", "InvalidValue", "parameters.0", "upper", "1e999")]
    [InlineData("bounded", "InvalidValue", "parameters.0", "transform", "\"logit\"")]
    [InlineData("posterior", "DimensionMismatch", "dimensions.0", "length", "3")]
    [InlineData("posterior", "InvalidValue", "dimensions.0", "trainingRows", "false")]
    [InlineData("posterior", "DimensionMismatch", "variables.0", "parameter", "1")]
    [InlineData("posterior", "DimensionMismatch", "variables.0", "parameter", "-1")]
    [InlineData("posterior", "InvalidReference", "variables.0", "values", "{\"array\":\"values.1\"}")]
    [InlineData("posterior", "UnknownType", "sampler", "method", "\"other\"")]
    [InlineData("posterior", "MissingField", "sampler", "energy", null)]
    [InlineData("posterior", "InvalidValue", "sampler", "targetAcceptance", "1")]
    [InlineData("posterior", "InvalidValue", "sampler", "maxDepth", "31")]
    [InlineData("posterior", "InvalidValue", "sampler", "maxDepth", "0")]
    [InlineData("posterior", "InvalidValue", "sampler", "initialStepSize", "0")]
    [InlineData("posterior", "InvalidValue", "sampler", "initialStepSize", "5e-324")]
    [InlineData("posterior", "InvalidValue", "sampler", "maxEnergyIncrease", "1e999")]
    [InlineData("posterior", "InvalidValue", "sampler", "warmup", "0")]
    [InlineData("posterior", "UnknownType", "sampler", "terminations", "[\"other\"]")]
    [InlineData("posterior", "InvalidValue", "sampler", "terminations", "[\"turning\",\"turning\"]")]
    [InlineData("posterior", "InvalidValue", "sampler", "terminations", "[]")]
    [InlineData("posterior", "UnknownField", "", "version", "4")]
    [InlineData("posterior", "UnknownField", "sampler.tuning", "extra", "1")]
    [InlineData("posterior", "MissingField", "sampler.tuning", "parameters", null)]
    [InlineData("posterior", "MissingField", "sampler.tuning", "chains", null)]
    [InlineData("posterior", "MissingField", "sampler.tuning", "inverseMass", null)]
    [InlineData("posterior", "InvalidValue", "sampler.tuning", "parameters", "2")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning", "parameters", "4")]
    [InlineData("expanded", "InvalidValue", "sampler.tuning", "parameters", "0")]
    [InlineData("expanded", "InvalidValue", "sampler.tuning", "parameters", "7")]
    [InlineData("expanded", "DimensionMismatch", "sampler.tuning", "parameters", "2")]
    [InlineData("expanded", "DimensionMismatch", "sampler.tuning", "parameters", "4")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning", "chains", "[]")]
    [InlineData("posterior", "UnknownField", "sampler.tuning.chains.1", "extra", "1")]
    [InlineData("posterior", "MissingField", "sampler.tuning.chains.1", "stepSize", null)]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "stepSize", "5e-324")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "initialStepSize", "0")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "meanAcceptance", "1.5")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "divergences", "-1")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "divergences", "31")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "maximumDepthHits", "-1")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "maximumDepthHits", "30")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "leapfrogSteps", "29")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "leapfrogSteps", "30691")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "massUpdates", "0")]
    [InlineData("posterior", "InvalidValue", "sampler.tuning.chains.0", "massUpdates", "31")]
    [InlineData("posterior", "InvalidValue", "", "responses", "[]")]
    [InlineData("counts", "MissingField", "responses.0", "name", null)]
    [InlineData("counts", "InvalidValue", "responses.0", "name", "\" \"")]
    [InlineData("counts", "InvalidValue", "responses.0", "name", "\"returns\"")]
    [InlineData("counts", "MissingField", "responses.0", "distribution", null)]
    [InlineData("counts", "InvalidValue", "responses.0", "distribution", "\"\"")]
    [InlineData("counts", "MissingField", "responses.0", "link", null)]
    [InlineData("counts", "UnknownType", "responses.0", "link", "\"probit\"")]
    [InlineData("counts", "InvalidValue", "responses.0", "link", "1")]
    [InlineData("counts", "UnknownType", "responses.0", "offset", "\"none\"")]
    [InlineData("counts", "UnknownField", "responses.0", "family", "\"poisson\"")]
    [InlineData("counts", "MissingField", "responses.1", "offset", "\"fixed\"")]
    [InlineData("counts", "MissingField", "responses.2", "link", "\"log\"")]
    [InlineData("prior", "InvalidValue", "", "responses", "[{\"name\":\"y\"}]")]
    [InlineData("weightedPrior", "InvalidValue", "", "responses", "[{\"name\":\"y\"}]")]
    [InlineData("importedAndExpanded", "InvalidValue", "", "responses", "[{\"name\":\"y\"}]")]
    [InlineData("scored", "InvalidValue", "", "logLikelihoods", "[]", "InvalidReference")]
    [InlineData("scored", "InvalidValue", "logLikelihoods.0", "name", "\" \"")]
    [InlineData("scored", "InvalidValue", "logLikelihoods.0", "distribution", "\"\"")]
    [InlineData("scored", "UnknownType", "logLikelihoods.0", "kind", "\"other\"")]
    [InlineData("scored", "UnknownField", "logLikelihoods.0", "data", "1")]
    [InlineData("scored", "InvalidValue", "logLikelihoods.0", "length", "0")]
    [InlineData("scored", "DimensionMismatch", "logLikelihoods.0", "length", "3")]
    [InlineData("scored", "MissingField", "logLikelihoods.0", "values", null)]
    [InlineData("prior", "InvalidValue", "", "kind", "\"updated\"", "MissingField")]
    [InlineData("prior", "InvalidValue", "", "chains", "2")]
    [InlineData("named", "DimensionMismatch", "dimensions.0", "elementNames", "[\"Leeds\"]")]
    [InlineData("named", "DimensionMismatch", "dimensions.0", "elementNames", "[]")]
    [InlineData("named", "InvalidValue", "dimensions.0", "elementNames", "[\"Leeds\",\"Leeds\"]")]
    [InlineData("named", "InvalidValue", "dimensions.0", "elementNames", "[\"Leeds\",\" \"]")]
    [InlineData("named", "InvalidValue", "dimensions.0", "elementNames", "[\"Leeds\",null]")]
    [InlineData("named", "InvalidValue", "dimensions.0", "elementNames", "\"Leeds\"")]
    [InlineData("named", "InvalidValue", "dimensions.0", "trainingRows", "false")]
    [InlineData("categories", "InvalidValue", "dimensions.0", "elementNames", null)]
    [InlineData("categories", "InvalidValue", "dimensions.0", "trainingRows", "true")]
    [InlineData("categories", "InvalidValue", "dimensions.0", "columnSchema", "\"mode\"")]
    [InlineData("categories", "DimensionMismatch", "dimensions.0", "columnSchema", "2")]
    [InlineData("categories", "DimensionMismatch", "dimensions.0", "columnSchema", "1")]
    [InlineData("categories", "DimensionMismatch", "schemas.0.groups.0", "keys", "[1,2,3,4]")]
    [InlineData("hierarchical", "InvalidValue", "dimensions.2", "columnSchema", "1")]
    [InlineData("categories", "InvalidValue", "dimensions.0", "curve",
        "{\"center\":0,\"halfWidth\":1,\"kernel\":\"squaredExponential\",\"holdsCoefficients\":true}")]
    [InlineData("categories", "InvalidValue", "dimensions.0", "rowSchema", "1")]
    [InlineData("table", "InvalidValue", "dimensions.2", "elementNames", null)]
    [InlineData("table", "InvalidValue", "dimensions.2", "trainingRows", "true")]
    [InlineData("table", "DimensionMismatch", "dimensions.2", "rowSchema", "1")]
    [InlineData("table", "DimensionMismatch", "dimensions.2", "columnSchema", "2")]
    [InlineData("table", "InvalidValue", "dimensions.2", "columnSchema", "\"size\"")]
    [InlineData("hierarchical", "UnknownField", "dimensions.2", "rowGroups", "1")]
    [InlineData("hierarchical", "InvalidValue", "dimensions.2", "rowSchema", "1")]
    [InlineData("hierarchical", "InvalidValue", "dimensions.2", "elementNames", "[\"x\",\"y\",\"z\"]")]
    [InlineData("hierarchical", "InvalidValue", "parameters.0", "schema", "1")]
    [InlineData("hierarchical", "DimensionMismatch", "schemas.0", "columns", "[\"a\"]")]
    [InlineData("hierarchical", "InvalidValue", "dimensions.2", "schema", "0")]
    [InlineData("hierarchical", "InvalidValue", "dimensions.2", "curve",
        "{\"center\":0,\"halfWidth\":1,\"kernel\":\"squaredExponential\",\"holdsCoefficients\":true}")]
    [InlineData("curve", "InvalidValue", "dimensions.1", "trainingRows", "true")]
    [InlineData("curve", "InvalidValue", "dimensions.1", "curve", "true")]
    [InlineData("curve", "DimensionMismatch", "dimensions.1", "length", "6")]
    [InlineData("curve", "MissingField", "dimensions.1.curve", "center", null)]
    [InlineData("curve", "MissingField", "dimensions.1.curve", "halfWidth", null)]
    [InlineData("curve", "MissingField", "dimensions.1.curve", "kernel", null)]
    [InlineData("curve", "MissingField", "dimensions.1.curve", "holdsCoefficients", null)]
    [InlineData("curve", "UnknownField", "dimensions.1.curve", "order", "1")]
    [InlineData("curve", "UnknownType", "dimensions.1.curve", "kernel", "\"matern32\"")]
    [InlineData("curve", "InvalidValue", "dimensions.1.curve", "center", "\"NaN\"")]
    [InlineData("curve", "InvalidValue", "dimensions.1.curve", "halfWidth", "0")]
    [InlineData("curve", "InvalidValue", "dimensions.1.curve", "halfWidth", "1e-300")]
    [InlineData("curve", "InvalidValue", "dimensions.1.curve", "holdsCoefficients", "\"yes\"")]
    [InlineData("curve", "InvalidValue", "dimensions.0.curve", "holdsCoefficients", "true")]
    [InlineData("hierarchical", "MissingField", "variables.8", "column", null)]
    [InlineData("hierarchical", "InvalidValue", "variables.8", "schema", null)]
    [InlineData("hierarchical", "InvalidValue", "variables.8", "schema", "1")]
    [InlineData("hierarchical", "DimensionMismatch", "variables.8", "column", "2")]
    [InlineData("standardized", "DimensionMismatch", "schemas.0", "columns", "[\"a\"]")]
    [InlineData("standardized", "DimensionMismatch", "variables.2", "schema", "1")]
    [InlineData("standardized", "DimensionMismatch", "variables.3", "schema", "0")]
    [InlineData("standardized", "DimensionMismatch", "parameters.0", "schema", "0")]
    [InlineData("standardized", "InvalidValue", "variables.2", "schema", "\"0\"")]
    [InlineData("standardized", "InvalidValue", "variables.2", "column", "0")]
    [InlineData("hierarchical", "DimensionMismatch", "variables.8", "column", "-1")]
    [InlineData("hierarchical", "InvalidValue", "variables.8", "dimension", null)]
    [InlineData("hierarchical", "DimensionMismatch", "dimensions.2", "name", "\"other\"")]
    [InlineData("hierarchical", "InvalidValue", "dimensions.2", "trainingRows", "true")]
    [InlineData("expanded", "DimensionMismatch", "update", "originalDraws", "7")]
    [InlineData("expanded", "DimensionMismatch", "update", "outputDraws", "160")]
    [InlineData("expanded", "InvalidValue", "update", "number", "0")]
    [InlineData("expanded", "InvalidValue", "update", "number", "4294967296")]
    [InlineData("expanded", "InvalidValue", "weightCheck", "effectiveSampleSize", "\"NaN\"")]
    [InlineData("expanded", "InvalidValue", "weightCheck", "paretoK", "\"other\"")]
    [InlineData("expanded", "InvalidValue", "weightCheck", "paretoK", "\"NaN\"")]
    [InlineData("expanded", "InvalidValue", "weightCheck", "effectiveSampleSize", "0.5")]
    [InlineData("expanded", "InvalidValue", "weightCheck", "effectiveSampleSize", "41")]
    [InlineData("expanded", "InvalidValue", "weightCheck", "maximumWeight", "2")]
    [InlineData("expanded", "InvalidValue", "weightCheck", "maximumWeight", "0")]
    [InlineData("expanded", "InvalidValue", "weightCheck", "threshold", "0.8")]
    [InlineData("expanded", "MissingField", "", "weights", null)]
    [InlineData("expanded", "InvalidValue", "", "moves", "{}")]
    [InlineData("moved", "DimensionMismatch", "moves", "transitions", "1")]
    [InlineData("moved", "InvalidValue", "moves", "stepSize", "5e-324")]
    [InlineData("moved", "InvalidValue", "moves", "rejectedMass", "2")]
    [InlineData("moved", "InvalidValue", "moves", "distinctParents", "0")]
    [InlineData("moved", "InvalidValue", "resampling", "distinctAncestors", "41")]
    [InlineData("moved", "InvalidValue", "", "moveCount", "1")]
    [InlineData("resampled", "InvalidValue", "resampling", "distinctAncestors", "1")]
    [InlineData("moved", "MissingField", "", "moves", null)]
    [InlineData("tuned", "MissingField", "moves.tuning", "succeeded", null)]
    [InlineData("resampled", "InvalidValue", "", "separateChains", "true")]
    [InlineData("tuned", "InvalidValue", "", "separateChains", "1")]
    [InlineData("expanded", "MissingField", "", "separateChains", "true")]
    [InlineData("posterior", "InvalidValue", "", "separateChains", "true")]
    [InlineData("tuned", "UnknownField", "moves.tuning", "other", "1")]
    [InlineData("tuned", "InvalidValue", "moves.tuning", "divergences", "801")]
    [InlineData("tuned", "InvalidValue", "moves.tuning", "meanAcceptance", "1.5")]
    [InlineData("tuned", "InvalidValue", "moves.tuning", "distinctStarts", "0")]
    [InlineData("tuned", "InvalidValue", "moves.tuning", "distinctStarts", "9")]
    [InlineData("tuned", "MissingField", "moves.tuning", "newParameters", null)]
    [InlineData("tuned", "InvalidValue", "moves.tuning", "newParameters", "0")]
    [InlineData("tuned", "InvalidValue", "moves.tuning", "newParameters", "99")]
    [InlineData("tuned", "DimensionMismatch", "moves.tuning", "newParameters", "2")]
    [InlineData("imported", "MissingField", "", "import", null)]
    [InlineData("imported", "InvalidValue", "", "kind", "\"posterior\"")]
    [InlineData("imported", "InvalidValue", "", "parameters", "[{\"name\":\"p\",\"length\":1,\"transform\":\"identity\"}]")]
    [InlineData("imported", "InvalidValue", "", "weightCheck", "{}")]
    [InlineData("imported", "InvalidValue", "", "moveCount", "1")]
    [InlineData("imported", "UnknownType", "import", "format", "\"other\"")]
    [InlineData("imported", "UnknownVersion", "import", "version", "2")]
    [InlineData("imported", "UnknownField", "import", "energy", "1")]
    [InlineData("imported", "MissingField", "import", "updates", null)]
    [InlineData("imported", "InvalidValue", "import", "updates", "-1")]
    [InlineData("imported", "DimensionMismatch", "import", "originalDraws", "16")]
    [InlineData("imported", "DimensionMismatch", "import", "originalDraws", "64")]
    [InlineData("imported", "InvalidValue", "import", "originalDraws", "0")]
    [InlineData("imported", "InvalidValue", "variables.0", "imported", "false")]
    [InlineData("imported", "InvalidValue", "variables.0", "imported", null)]
    [InlineData("imported", "InvalidValue", "variables.0", "name", "\"twice\"")]
    [InlineData("importedCurve", "InvalidValue", "variables.1.curveBasis", "halfWidth", "0")]
    [InlineData("importedCurve", "InvalidValue", "variables.1.curveBasis", "center", "\"NaN\"")]
    [InlineData("importedCurve", "MissingField", "variables.1.curveBasis", "center", null)]
    [InlineData("importedWeights", "InvalidValue", "import", "updates", "0")]
    [InlineData("importedWeights", "MissingField", "", "weightCheck", null)]
    [InlineData("importedWeights", "InvalidValue", "", "weights", null)]
    [InlineData("importedWeights", "InvalidValue", "weightCheck", "effectiveSampleSize", "65")]
    [InlineData("imported", "MissingField", "import", "moves", null)]
    [InlineData("imported", "InvalidValue", "import", "moves", "-1")]
    [InlineData("imported", "InvalidValue", "import", "moves", "1")]
    [InlineData("importedWeights", "InvalidValue", "import", "moves", "1")]
    [InlineData("importedMoves", "InvalidValue", "import", "moves", "9")]
    [InlineData("importedMoves", "InvalidValue", "import", "updates", "0")]
    [InlineData("importedMoves", "InvalidValue", "", "moveCount", "0")]
    [InlineData("importedMovesAndExpanded", "InvalidValue", "", "moveCount", "9")]
    [InlineData("importedMovesAndExpanded", "MissingField", "", "moveCount", "11")]
    [InlineData("importedMovesAndExpanded", "DimensionMismatch", "update", "originalDraws", "16")]
    [InlineData("importedMovesAndMoved", "InvalidValue", "", "moveCount", "10")]
    [InlineData("importedMovesAndMoved", "MissingField", "", "sources", null)]
    [InlineData("importedAndExpanded", "InvalidValue", "import", "updates", "2")]
    [InlineData("importedAndExpanded", "DimensionMismatch", "update", "originalDraws", "16")]
    [InlineData("importedAndExpanded", "MissingField", "", "import", null)]
    [InlineData("expanded", "InvalidValue", "variables.0", "imported", "true")]
    public void AChangedManifestFailsWithItsWord(string example, string word, string path, string field, string? json,
        string? other = null)
    {
        var bytes = Save(ExampleDraws[example]());
        AssertWord(other ?? word, Change(bytes, (manifest, arrays) =>
        {
            JsonNode target = manifest["content"]!;
            foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                target = int.TryParse(part, out var index) ? target[index]! : target[part]!;
            }

            if (json is null)
            {
                RemoveArrays(target[field], arrays);
                target.AsObject().Remove(field);
            }
            else
            {
                target[field] = JsonNode.Parse(json);
            }
        }));
    }

    // The site has two names, and so do the groups, so only the kind of the parameter is wrong.
    [Theory]
    [InlineData("rowSchema")]
    [InlineData("columnSchema")]
    public void AnOrdinaryParameterCannotHaveTheGroupsOfATable(string side)
    {
        var error = Assert.Throws<FormatException>(Change(Save(ExampleDraws["named"]()), (manifest, _) =>
        {
            var content = manifest["content"]!;
            content["schemas"] = JsonNode.Parse("""
                [{
                  "format": "axiotypic.design-schema", "version": 1, "intercept": false, "inputs": [], "terms": [], "columns": [],
                  "groups": [{ "name": "site", "type": "string", "comparer": "ordinal", "keys": ["a", "b"] }]
                }]
                """);
            content["dimensions"]![0]![side] = 0;
        }));
        Assert.StartsWith("InvalidValue. ", error.Message, StringComparison.Ordinal);
        Assert.Contains("$.content.parameters[0].dimension", error.Message, StringComparison.Ordinal);
    }

    // The coefficients have two names, and the group has two keys, so only the two sources of labels conflict.
    [Theory]
    [InlineData("rowSchema")]
    [InlineData("columnSchema")]
    public void CalculatedCoefficientsCannotHaveTheGroupsOfATable(string side)
    {
        var error = Assert.Throws<FormatException>(Change(Save(ExampleDraws["standardized"]()), (manifest, _) =>
        {
            var content = manifest["content"]!;
            content["schemas"]!.AsArray().Add(JsonNode.Parse("""
                {
                  "format": "axiotypic.design-schema", "version": 1, "intercept": false, "inputs": [], "terms": [], "columns": [],
                  "groups": [{ "name": "size", "type": "string", "comparer": "ordinal", "keys": ["a", "b"] }]
                }
                """));
            var dimension = content["dimensions"]![(int)content["variables"]![2]!["dimension"]!]!;
            dimension["elementNames"] = new JsonArray("a", "b");
            dimension[side] = 1;
        }));
        Assert.StartsWith("InvalidValue. ", error.Message, StringComparison.Ordinal);
        Assert.Contains("$.content.variables[2].dimension", error.Message, StringComparison.Ordinal);
    }

    // The six shares have a group each, so the lengths agree and only the kind of the parameter is wrong.
    [Fact]
    public void TheSharesOfSeveralGroupsCannotBeGroupsThemselves()
    {
        var error = Assert.Throws<FormatException>(Change(Save(ExampleDraws["categories"]()), (manifest, _) =>
        {
            var content = manifest["content"]!;
            var dimension = content["dimensions"]![0]!.AsObject();
            var groups = content["schemas"]![0]!["groups"]![0]!;
            groups["name"] = (string)dimension["name"]!;
            groups["keys"] = new JsonArray(1, 2, 3, 4, 5, 6);
            dimension.Remove("elementNames");
            dimension.Remove("columnSchema");
            dimension["schema"] = 0;
        }));
        Assert.StartsWith("InvalidValue. ", error.Message, StringComparison.Ordinal);
        Assert.Contains("$.content.parameters[0].dimension", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("categories", 0)]
    [InlineData("table", 2)]
    public void TheGroupsOfATableCannotBeTheColumnsOfADesign(string example, int dimension)
    {
        var error = Assert.Throws<FormatException>(Change(Save(ExampleDraws[example]()), (manifest, _) =>
        {
            var content = manifest["content"]!;
            var schemas = content["schemas"]!.AsArray();
            schemas.Add(JsonNode.Parse("""
                {
                  "format": "axiotypic.design-schema", "version": 1, "intercept": true, "inputs": [], "terms": [],
                  "columns": ["Intercept"]
                }
                """));
            content["dimensions"]![dimension]!["columnSchema"] = schemas.Count - 1;
        }));
        Assert.StartsWith("InvalidValue. ", error.Message, StringComparison.Ordinal);
        Assert.Contains($"$.content.dimensions[{dimension}].columnSchema", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bounded", "UnknownField")]
    [InlineData("columns", "InvalidValue")]
    [InlineData("curve", "UnknownField")]
    public void VersionOneHasNoneOfTheFieldsOfVersionTwo(string example, string word) =>
        AssertWord(word, AsVersion(1, Save(ExampleDraws[example]())));

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void OneSidedBoundsAndCensoredScoresRequireVersionFive(int version)
    {
        var model = new Model();
        var scale = model.Parameter("s", new HalfNormal(1));
        model.Observe("y", new Normal(0, scale), [ValueRange.Below(1), new ValueRange(0.25)]);
        var fit = model.Sample(new NutsOptions(7) { Chains = 1, Warmup = 20, Draws = 10 }, cancellationToken: Token);
        var scored = fit.WithLogLikelihoods(model.LogLikelihood(fit, "y", Token));
        AssertWord("UnknownType", AsVersion(version, Save(scored)));

        var normal = new Normal(0, 1);
        var prior = new Model();
        prior.Parameter("a", new Truncated(normal, lower: 1));
        prior.Parameter("b", new Truncated(normal, upper: -1));
        var bytes = Save(prior.SamplePrior(3, 7, Token));
        AssertWord("UnknownType", AsVersion(version, bytes));
        AssertWord("InvalidValue", Change(bytes, (manifest, _) => manifest["content"]!["parameters"]![0]!["upper"] = 3));
        AssertWord("MissingField", Change(bytes, (manifest, _) => manifest["content"]!["parameters"]![1]!.AsObject().Remove("upper")));
        var mixed = new Model();
        mixed.Parameter("pair", Truncated.ByRow(normal, lower: [1, 2]), new Dimension("row", 2));
        AssertWord("InvalidValue", AsVersion(version, Save(mixed.SamplePrior(3, 7, Token))));
    }

    [Fact]
    public void EachMoveEndsForOnlyOneReason()
    {
        var bytes = Save(ExampleDraws["moved"]());
        var atLimit = Change(bytes, (manifest, _) =>
        {
            var moves = manifest["content"]!["moves"]!;
            moves["divergences"] = moves["transitions"]!.GetValue<long>() - 1;
            moves["maximumDepthHits"] = 1;
        });
        AssertWord("InvalidValue", Change(Save(atLimit()), (manifest, _) =>
            manifest["content"]!["moves"]!["maximumDepthHits"] = 2));
    }

    [Fact]
    public void ANewerImportGivesItsVersionAndNotItsFields() =>
        AssertWord("UnknownVersion", Change(Save(ExampleDraws["imported"]()), (manifest, _) =>
        {
            manifest["content"]!["import"]!["version"] = 2;
            manifest["content"]!["import"]!["energy"] = 1;
        }));

    [Fact]
    public void KeysThatShareAHashCodeDoNotSlowALoad()
    {
        // A hash table for this many keys has as many buckets. The default hash code of a number is the number itself, so
        // it puts all of the shared keys in one bucket, and each of the separate keys in a bucket of its own. With a
        // random seed, both files take about as long.
        const int Length = 43_627;
        var fit = Mixed().Sample(new NutsOptions(7) { Chains = 1, Warmup = 2, Draws = 1 }, cancellationToken: Token);
        var shared = File(Length);
        var separate = File(Length + 1);
        Assert.Equal(separate.Length, shared.Length);
        TimeRatio.AssertAtMost(10, () => Load<Posterior>(shared), () => Load<Posterior>(separate));

        byte[] File(int step)
        {
            var keys = Enumerable.Range(0, Length).Select(i => i * step).ToArray();
            return Save(fit.WithLogLikelihoods([.. Enumerable.Range(0, 5).Select(i =>
                new PointwiseLogLikelihood(fit, $"y{i}", "Normal", LikelihoodKind.Density, new double[Length], Length, keys))]));
        }
    }

    [Fact]
    public void ALabelThatNothingUsesFails()
    {
        var bytes = Save(Fit(Mixed()));
        AssertWord("InvalidValue", Change(bytes, (manifest, _) =>
            manifest["content"]!["dimensions"]!.AsArray().Add(JsonNode.Parse("""{"name":"unused","length":1}"""))));
        AssertWord("InvalidValue", Change(bytes, (manifest, _) => manifest["content"]!["schemas"] = JsonNode.Parse(
            """
            [{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[],"terms":[],"columns":["Intercept"]}]
            """)));
        AssertWord("UnknownVersion", Change(Save(Fit(RegressionModel())), (manifest, _) =>
            manifest["content"]!["schemas"]![0]!["version"] = 2));
    }

    [Theory]
    [InlineData("posterior", "values.0", double.NaN)]
    [InlineData("posterior", "values.0", double.PositiveInfinity)]
    [InlineData("posterior", "values.1", 0.0)]
    [InlineData("posterior", "values.2", 1.5)]
    [InlineData("posterior", "coordinates.1", double.NaN)]
    [InlineData("posterior", "sampler.logDensity", double.NegativeInfinity)]
    [InlineData("posterior", "sampler.energy", double.NaN)]
    [InlineData("posterior", "sampler.energy", double.PositiveInfinity)]
    [InlineData("posterior", "sampler.meanAcceptance", 1.5)]
    [InlineData("posterior", "sampler.maximumEnergyIncrease", -1.0)]
    [InlineData("posterior", "sampler.maximumEnergyIncrease", double.NaN)]
    [InlineData("posterior", "sampler.depth", 11)]
    [InlineData("posterior", "sampler.leapfrogSteps", 0)]
    [InlineData("posterior", "sampler.termination", 3)]
    [InlineData("scored", "logLikelihoods.values.0", double.NegativeInfinity)]
    [InlineData("scored", "logLikelihoods.values.0", double.NaN)]
    [InlineData("expanded", "weights.rawLogWeights", double.NaN)]
    [InlineData("expanded", "weights.rawLogWeights", double.PositiveInfinity)]
    [InlineData("expanded", "weights.normalized", -0.5)]
    [InlineData("expanded", "weights.normalized", 0.5)]
    [InlineData("expanded", "weights.normalized", double.NaN)]
    [InlineData("moved", "sources", 1)]
    [InlineData("moved", "resampling.ancestors", 160)]
    [InlineData("resampled", "rowIds", -1)]
    [InlineData("imported", "import.logDensity", double.NaN)]
    [InlineData("imported", "import.meanAcceptance", 1.5)]
    [InlineData("imported", "import.stepSize", 0.0)]
    [InlineData("imported", "import.depth", 32)]
    [InlineData("imported", "import.leapfrogSteps", 0)]
    [InlineData("imported", "import.diverged", 2)]
    [InlineData("imported", "values.0", double.NaN)]
    [InlineData("bounded", "values.0", -3.1)]
    [InlineData("bounded", "values.0", 4.1)]
    [InlineData("bounded", "coordinates.0", double.PositiveInfinity)]
    public void AnArrayWithABadValueFails(string example, string name, object value)
    {
        AssertWord("InvalidValue", Change(Save(ExampleDraws[example]()), (_, arrays) =>
        {
            var bytes = arrays[name].Bytes;
            switch (value)
            {
                case double number:
                    BinaryPrimitives.WriteDoubleLittleEndian(bytes, number);
                    break;
                case int number when arrays[name].Type == "I32":
                    BinaryPrimitives.WriteInt32LittleEndian(bytes, number);
                    break;
                case int number:
                    bytes[0] = (byte)number;
                    break;
            }
        }));
    }

    [Fact]
    public void OneWeightCannotExceedOneEvenWithinTheToleranceForTheSum()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var weighted = model.SamplePrior(2, 7, Token)
            .Reweight(draw => draw.Draw == 0 ? 0 : double.NegativeInfinity, cancellationToken: Token);
        AssertWord("InvalidValue", Change(Save(weighted), (_, arrays) =>
            BinaryPrimitives.WriteDoubleLittleEndian(arrays["weights.normalized"].Bytes, Math.BitIncrement(1.0))));
    }

    [Theory]
    [InlineData(NutsTermination.MaximumDepth, 2, 3, false)]
    [InlineData(NutsTermination.MaximumDepth, 10, 1022, false)]
    [InlineData(NutsTermination.MaximumDepth, 10, 1023, true)]
    [InlineData(NutsTermination.Divergence, 0, 1, true)]
    [InlineData(NutsTermination.Divergence, 2, 3, false)]
    [InlineData(NutsTermination.Divergence, 2, 7, true)]
    [InlineData(NutsTermination.Divergence, 2, 8, false)]
    [InlineData(NutsTermination.Divergence, 10, 1024, false)]
    [InlineData(NutsTermination.Turning, 0, 1, false)]
    [InlineData(NutsTermination.Turning, 2, 2, false)]
    [InlineData(NutsTermination.Turning, 2, 3, true)]
    [InlineData(NutsTermination.Turning, 2, 4, false)]
    [InlineData(NutsTermination.Turning, 2, 5, true)]
    [InlineData(NutsTermination.Turning, 10, 1023, true)]
    public void ATransitionMustMatchTheWorkOfItsDoublings(NutsTermination reason, int depth, int steps, bool valid)
    {
        // Depth two admits three steps. The next four can fail at any step or turn at a join after two or four.
        var fit = Mixed().Sample(new NutsOptions(7) { Chains = 1, Warmup = 2, Draws = 1 }, cancellationToken: Token);
        var load = Change(Save(fit), (_, arrays) =>
        {
            arrays["sampler.termination"].Bytes[0] = (byte)reason;
            BinaryPrimitives.WriteDoubleLittleEndian(arrays["sampler.maximumEnergyIncrease"].Bytes,
                reason == NutsTermination.Divergence ? double.PositiveInfinity : 0);
            BinaryPrimitives.WriteInt32LittleEndian(arrays["sampler.depth"].Bytes, depth);
            BinaryPrimitives.WriteInt32LittleEndian(arrays["sampler.leapfrogSteps"].Bytes, steps);
        });
        if (valid)
        {
            Assert.Equal(steps, Assert.IsType<Posterior>(load()).Statistics(0)[0].LeapfrogSteps);
        }
        else
        {
            AssertWord("InvalidValue", load);
        }
    }

    [Fact]
    public void AnExcludedDrawCanHaveNoValueButOthersCannot()
    {
        var updated = Expand(Weighted(Fit(Mixed()))).Updated;
        Assert.True(double.IsNaN(updated["added"].ChainValues(0)[0, 0]));
        var bytes = Save(updated);
        var index = updated.Variables.ToList().FindIndex(variable => variable.Name == "added");
        AssertWord("InvalidValue", Change(bytes, (_, arrays) =>
            BinaryPrimitives.WriteDoubleLittleEndian(arrays[$"values.{index}"].Bytes, double.PositiveInfinity)));
        AssertWord("InvalidValue", Change(bytes, (_, arrays) =>
            BinaryPrimitives.WriteDoubleLittleEndian(arrays[$"values.{index}"].Bytes.AsSpan(^8), double.NaN)));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ADamagedFileGivesNoOtherException()
    {
        // The checksum is correct each time, so the checks of the format must find the damage or accept the value.
        var random = new Philox(20261223);
        foreach (var name in new[] { "posterior", "scored", "hierarchical", "expanded", "moved", "tuned", "weightedParticles",
            "importedWeights", "importedAndMoved", "importedMoves", "importedMovesAndMoved" })
        {
            var bytes = Save(ExampleDraws[name]());
            for (var i = 0; i < 300; i++)
            {
                var changed = Change(bytes, (_, arrays) =>
                {
                    var array = arrays.ElementAt(random.NextInt32(arrays.Count)).Value.Bytes;
                    array[random.NextInt32(array.Length)] ^= (byte)(1 << random.NextInt32(8));
                });
                try
                {
                    _ = changed();
                }
                catch (FormatException)
                {
                }
            }
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ADamagedManifestGivesNoOtherException()
    {
        var random = new Philox(20261228);
        string[] values = ["null", "true", "-1", "0", "1", "0.5", "2147483648", "1e300", "\"\"", "\"x\"", "[]", "{}"];
        foreach (var name in ExampleDraws.Keys)
        {
            var bytes = Save(ExampleDraws[name]());
            for (var i = 0; i < 300; i++)
            {
                var changed = Change(bytes, (manifest, arrays) => Damage(manifest, arrays, random, values));
                try
                {
                    _ = changed();
                }
                catch (FormatException)
                {
                }
            }
        }
    }

    // Removes, replaces or repeats one value of the manifest.
    private static void Damage(JsonObject manifest, Dictionary<string, FileArray> arrays, Philox random, string[] values)
    {
        var nodes = Descendants(manifest).ToArray();
        var node = Pick();
        switch (random.NextInt32(4))
        {
            case 0:
                Remove();
                break;
            case 1:
                // The arrays of the part go too. Otherwise the check of the references finds every removal.
                RemoveArrays(node, arrays);
                Remove();
                break;
            case 2:
                node.ReplaceWith(JsonNode.Parse(values[random.NextInt32(values.Length)]));
                break;
            case 3 when node.Parent is JsonArray list:
                list.Add(node.DeepClone());
                break;
            default:
                node.ReplaceWith(Pick().DeepClone());
                break;
        }

        JsonNode Pick() => nodes[random.NextInt32(nodes.Length)];

        void Remove()
        {
            if (node.Parent is JsonArray list)
            {
                list.Remove(node);
            }
            else
            {
                node.Parent!.AsObject().Remove(node.GetPropertyName());
            }
        }

        static IEnumerable<JsonNode> Descendants(JsonNode node)
        {
            var children = node switch
            {
                JsonObject part => part.Select(pair => pair.Value),
                JsonArray list => list,
                _ => [],
            };
            return children.OfType<JsonNode>().SelectMany(child => Descendants(child).Prepend(child));
        }
    }
}
