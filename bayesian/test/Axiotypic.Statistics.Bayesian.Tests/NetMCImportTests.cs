// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json.Nodes;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks the import of the files in <c>ReferenceValues/netmc</c>. Its README says where each one came from.</summary>
public sealed class NetMCImportTests
{
    // The sums have 64 terms. Each summary needs a few of them, so rounding stays far below this relative error.
    private const double Tolerance = 1e-12;

    // The autocorrelations and the fitted tail divide one difference of such sums by another.
    private const double DiagnosticTolerance = 1e-10;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("p", 0.5060685641161075, 0.24709729887865584, 0.16510971833261837, 0.8949655335573922)]
    [InlineData("twice", 1.012137128232215, 0.49419459775731167, 0.33021943666523673, 1.7899310671147843)]
    public void SummariesMatchTheOnesFromNetMC(string name, double mean, double deviation, double lower, double upper)
    {
        var summary = Import("original")[name].Summary(0, 0.9, Token);
        AssertClose(mean, summary.Mean, Tolerance);
        AssertClose(deviation, summary.StandardDeviation, Tolerance);
        AssertClose(lower, summary.Lower, Tolerance);
        AssertClose(upper, summary.Upper, Tolerance);
        AssertClose(34.81061004362762, summary.EffectiveSampleSize, DiagnosticTolerance);
        AssertClose(1.0591428236688218, summary.RHat, DiagnosticTolerance);
    }

    // Both programs round 64 / 5 down to 12 weights for the Pareto fit.
    [Theory]
    [InlineData("weighted", "p", 1)]
    [InlineData("weighted", "twice", 2)]
    [InlineData("trimmed", "p", 1)]
    public void WeightedSummariesMatchTheOnesFromNetMC(string file, string name, double scale)
    {
        var draws = Import(file);
        var summary = draws[name].Summary(0, 0.9, Token);
        var weights = draws.Weights();
        AssertClose(scale * 0.3321821794109698, summary.Mean, Tolerance);
        AssertClose(scale * 0.1178704524671539, summary.StandardDeviation / BiasCorrection(weights), Tolerance);
        Assert.Equal(scale * 0.1775712994154124, summary.Lower);
        Assert.Equal(scale * 0.5491777732610611, summary.Upper);
        AssertClose(27.220320624458772, summary.EffectiveSampleSize, DiagnosticTolerance);
        Assert.Equal(double.NaN, summary.RHat);
        Assert.True(draws.WeightCheck!.Passed);
    }

    [Theory]
    [InlineData("weighted")]
    [InlineData("trimmed")]
    public void SmoothedWeightsAndTailShapeMatchNetMC(string file)
    {
        var draws = Import(file);
        var weights = draws.Weights();
        AssertClose(-0.37793335764675606, draws.WeightCheck!.ParetoK, DiagnosticTolerance);
        AssertClose(4.550109798073386E-05, weights[0], DiagnosticTolerance);
        AssertClose(0.036395593873610375, weights.Max(), DiagnosticTolerance);
    }

    // NetMC also gives an effective sample size. This library does not after a selection, because copies of one draw need
    // not be neighbors. In the file with 256 moves, p has few distinct values and its R-hat is high in NetMC too.
    [Theory]
    [InlineData("moved", "p", 0.5338315379734462, 0.23671043277499718, 0.17889818324901513, 0.8883307615693598, 1.085162618998812)]
    [InlineData("moved", "level", 2.4895505680313925, 0.01339938541117285, 2.4749392426953594, 2.5039253095577347,
        11.969881213812572)]
    [InlineData("moved-256", "p", 0.5188394200141905, 0.2551321405372057, 0.1055970895209815, 0.9129472050534024,
        1.1602590670266406)]
    [InlineData("moved-256", "level", 2.5001358650487333, 0.0010076713397329906, 2.498582887944168, 2.5019603650252655,
        1.0010556679172489)]
    public void SummariesOfMovedDrawsMatchTheOnesFromNetMC(string file, string name, double mean, double deviation, double lower,
        double upper, double rHat)
    {
        var draws = Import(file);
        foreach (var summary in new[] { draws[name].Summary(0, 0.9, Token), Reload(draws)[name].Summary(0, 0.9, Token) })
        {
            AssertClose(mean, summary.Mean, Tolerance);

            // The standard deviation of level is a small difference of values near 2.5, which costs up to four digits.
            AssertClose(deviation, summary.StandardDeviation, DiagnosticTolerance);
            AssertClose(lower, summary.Lower, Tolerance);
            AssertClose(upper, summary.Upper, Tolerance);
            AssertClose(rHat, summary.RHat, DiagnosticTolerance);
            Assert.Equal(double.NaN, summary.EffectiveSampleSize);
            Assert.Equal(double.NaN, summary.BulkEffectiveSampleSize);
            Assert.Equal(double.NaN, summary.TailEffectiveSampleSize);
            Assert.Equal(double.NaN, summary.MonteCarloStandardError);
        }
    }

    // The chains began far apart, and ten moves did not bring them together.
    [Fact]
    public void TheWarningOfTooFewMovesSurvives()
    {
        var few = Import("moved");
        var many = Import("moved-256");
        foreach (var draws in new[] { few, Reload(few), Reload(few).Keep("level"), Reload(few.Keep("level")) })
        {
            Assert.True(draws["level"].Summary(0, 0.9, Token).RHat > 1.1);
            Assert.True(draws["level"].Summary(0, 0.9, Token).RankNormalizedRHat > 1.1);
        }

        foreach (var draws in new[] { many, Reload(many) })
        {
            Assert.InRange(draws["level"].Summary(0, 0.9, Token).RHat, 0.9, 1.01);
        }

        // A calculation from the draws has the same problem as the draws.
        var batch = few.BeginUpdate();
        batch.Deterministic("shifted", batch.Fitted("level") + 1);
        Assert.True(batch.PredictExpectedResponse(few, Token)["shifted"].Summary(0, 0.9, Token).RHat > 1.1);
        Assert.Equal(double.NaN, batch.PredictExpectedResponse(few, Token)["shifted"].Summary(0, 0.9, Token).EffectiveSampleSize);
    }

    [Fact]
    public void OneChainOfMovedDrawsHasNoRHat()
    {
        var draws = Read(Change("moved", json =>
        {
            json["statistics"]!.AsArray().RemoveAt(1);
            foreach (var item in json["variables"]!.AsArray())
            {
                item!["chains"]!.AsArray().RemoveAt(1);
            }
        }));
        Assert.Equal(1, draws.Chains);
        Assert.Equal(double.NaN, draws["level"].Summary(0, 0.9, Token).RHat);
        Assert.Equal(double.NaN, draws["level"].Summary(0, 0.9, Token).RankNormalizedRHat);
    }

    [Fact]
    public void ALaterStepCountsMovedDrawsAsSeparate()
    {
        var imported = Import("moved");
        var flat = imported.Reweight(_ => 0, cancellationToken: Token);
        AssertClose(64, flat.UpdateDiagnostics.WeightCheck.EffectiveSampleSize, Tolerance);
        Assert.False(flat.UpdateDiagnostics.EarlierWeightFailure);
        Assert.Equal(double.NaN, flat["p"].Summary(0, 0.9, Token).EffectiveSampleSize);
        Assert.Equal((2u, 10), (flat.UpdateCount, flat.MoveCount));

        // A selection here runs across the chains, so they can share ancestors from then on.
        var selected = flat.Resample(cancellationToken: Token);
        Assert.Equal(10, selected.MoveCount);
        Assert.Equal(double.NaN, selected["level"].Summary(0, 0.9, Token).RHat);
        var moved = Move(Expand(imported));
        Assert.Equal(10 + moved.MoveDiagnostics!.MovesPerParticle, moved.MoveCount);

        // Two moves inside each chain keep the warning of the file.
        Assert.True(moved.HasSeparateChains);
        Assert.True(moved["level"].Summary(0, 0.9, Token).RHat > 1.1);
        Assert.False(selected.HasSeparateChains);
    }

    // An update can make several draws from each original one. After moves, nothing says which rows are copies of a draw.
    [Fact]
    public void MovedRowsDoNotStayWithAnOriginalDraw()
    {
        var file = Repeat("moved");
        var draws = Read(file);
        Assert.Equal((64, 32), (draws.Draws, draws.Import!.Draws));
        AssertSame(draws, Reload(draws));
        var updated = draws.Reweight(draw => 2 * draw["p"], cancellationToken: Token);
        AssertSame(updated, Reload(updated));
        AssertSame(updated, Reload(draws).Reweight(draw => 2 * draw["p"], cancellationToken: Token));
        Assert.Equal((64, 64, 64), (updated.UpdateDiagnostics.OriginalDraws, updated.UpdateDiagnostics.InputDraws,
            updated.UpdateDiagnostics.OutputDraws));
        var selected = updated.Resample(cancellationToken: Token);
        Assert.Equal(64, selected.Draws);
        AssertSame(selected, Reload(selected));
    }

    // NetMC corrects a weighted standard deviation for the bias of a small sample, and this library does not.
    private static double BiasCorrection(double[] weights) => Math.Sqrt(1 - weights.Sum(weight => weight * weight));

    [Theory]
    [InlineData("original", 0, 0, false)]
    [InlineData("weighted", 1, 0, true)]
    [InlineData("trimmed", 1, 0, true)]
    [InlineData("curve", 0, 0, false)]
    [InlineData("moved", 1, 10, false)]
    [InlineData("moved-256", 1, 256, false)]
    public void TheImportKeepsWhatTheFileSays(string file, uint updates, int moves, bool weighted)
    {
        var json = Json(file);
        var draws = Import(file);
        Assert.Equal((ulong)json["seed"]!, draws.Seed);
        Assert.Equal(updates, draws.UpdateCount);
        Assert.Equal(updates, draws.Import!.UpdateCount);
        Assert.Equal(moves, draws.MoveCount);
        Assert.Equal(moves, draws.Import.MoveCount);
        Assert.Equal(json["variables"]!.AsArray().Select(item => (string)item!["name"]!), draws.Variables.Select(item => item.Name));
        foreach (var item in json["variables"]!.AsArray())
        {
            for (var chain = 0; chain < draws.Chains; chain++)
            {
                Assert.Equal(Doubles(item!["chains"]![chain]!), Flat(draws[(string)item["name"]!].ChainValues(chain)));
            }
        }

        for (var chain = 0; chain < draws.Chains; chain++)
        {
            var expected = json["statistics"]![chain]!;
            var actual = draws.Import.Statistics(chain).ToArray();
            Assert.Equal(Doubles(expected["logDensity"]!), actual.Select(draw => draw.LogDensity));
            Assert.Equal(Doubles(expected["acceptanceProbability"]!), actual.Select(draw => draw.MeanAcceptance));
            Assert.Equal(Doubles(expected["stepSize"]!), actual.Select(draw => draw.StepSize));
            Assert.Equal(expected["treeDepth"]!.AsArray().Select(value => (int)value!), actual.Select(draw => draw.Depth));
            Assert.Equal(expected["leapfrogSteps"]!.AsArray().Select(value => (int)value!), actual.Select(draw => draw.LeapfrogSteps));
            Assert.Equal(expected["diverged"]!.AsArray().Select(value => (bool)value!), actual.Select(draw => draw.Diverged));
        }

        Assert.Equal(weighted, draws.WeightCheck is not null);
        Assert.Equal(weighted ? [.. json["logWeights"]!.AsArray().SelectMany(chain => Doubles(chain!))] : [], Flat(draws.RawLogWeights()));
    }

    [Fact]
    public void WhatTheFileLacksIsUnknown()
    {
        var draws = Import("weighted");
        Assert.Null(draws.Sampler);
        Assert.Equal(SavedTrainingData.Derived, draws.TrainingData);
        Assert.False(draws.Import!.HasUnknownUpdates);
        Assert.All(draws.Variables, variable =>
        {
            Assert.True(variable.IsImported);
            Assert.False(variable.IsDeterministic);
            Assert.Null(variable.Dimension);
            Assert.Null(variable.Schema);
            Assert.Null(variable.CurveBasis);
        });

        // Two updates happened, and the file describes only the second.
        var later = Read(Change("weighted", json => json["updates"] = 2));
        Assert.True(later.Import!.HasUnknownUpdates);
        Assert.Equal(3u, later.Reweight(_ => 0, cancellationToken: Token).UpdateCount);

        // Updates and selections keep the marks.
        var moved = Move(Expand(draws));
        Assert.Same(draws.Import, moved.Import);
        Assert.True(moved["p"].IsImported);
        Assert.False(moved["added"].IsImported);
    }

    // The exact log likelihood of the counts. A constant added to every raw log weight has no effect.
    [Theory]
    [InlineData("weighted")]
    [InlineData("trimmed")]
    public void ALaterUpdateContinuesFromTheRawWeights(string file)
    {
        var imported = Import(file);
        CheckRatios(imported["p"], Flat(imported.RawLogWeights()), 3, 7);
        var batch = imported.BeginUpdate();
        batch.Observe("hits", new Binomial(batch.Retain("p")), Response.Binomial([7], 10));
        var updated = batch.Update(cancellationToken: Token);
        Assert.Equal(2u, updated.UpdateCount);
        CheckRatios(updated["p"], Flat(updated.RawLogWeights()), 10, 10);

        static void CheckRatios(VariableDraws variable, double[] raw, int successes, int failures)
        {
            var expected = Array.ConvertAll(variable.Draws(), p => (successes * Math.Log(p)) + (failures * Math.Log(1 - p)));
            Assert.Equal(64, raw.Length);
            for (var i = 1; i < raw.Length; i++)
            {
                Assert.Equal(expected[i] - expected[0], raw[i] - raw[0], 1e-10);
            }
        }
    }

    [Theory]
    [InlineData("original")]
    [InlineData("weighted")]
    [InlineData("trimmed")]
    [InlineData("curve")]
    [InlineData("moved")]
    [InlineData("moved-256")]
    public void TheNextUpdateOfAConvertedFileIsTheSame(string file)
    {
        var imported = Import(file);
        var converted = Reload(imported);
        AssertSame(imported, converted);
        var expected = Next(imported);
        var actual = Next(converted);
        AssertSame(expected, actual);
        AssertSame(expected, Reload(actual));
        AssertSame(Next(expected), Next(actual));

        static UpdatedPosterior Next(ParameterDraws source)
        {
            var batch = source.BeginUpdate();
            var name = source.Variables[0].Name;
            var level = batch.Parameter(source.UpdateCount > source.Import!.UpdateCount ? "second" : "first", new Normal(0, 1));
            batch.RetainAll();
            batch.Observe("y", new Normal(level + Functions.Sum(batch.Fitted(name)), 1), [0.4]);
            return batch.Update(2, seed: 9, cancellationToken: Token);
        }
    }

    // The files have the same seed and the same draws of p, so only the number of updates can change the new draws.
    [Fact]
    public void TheNumberOfUpdatesSelectsTheNextRandomNumbers()
    {
        var original = Expand(Import("original")).Updated["added.width"].Draws();
        var weighted = Expand(Import("weighted")).Updated["added.width"].Draws();
        Assert.NotEqual(original, weighted);
        Assert.Equal(weighted, Expand(Import("trimmed")).Updated["added.width"].Draws());
    }

    [Fact]
    public void ACurveHasTheValuesFromNetMC()
    {
        var draws = Reload(Import("curve"));
        var coefficients = draws["curve weights"];
        var basis = coefficients.CurveBasis!;
        Assert.Equal((5, 12.5, 4), (basis.Center, basis.HalfWidth, basis.Count));
        Assert.Null(draws["amplitude"].CurveBasis);
        var functions = new double[12];
        basis.Evaluate([1, 5, 9], new TensorSpan<double>(functions, [3, 4]));
        var weights = new double[4];
        for (var chain = 0; chain < draws.Chains; chain++)
        {
            for (var draw = 0; draw < draws.Draws; draw++)
            {
                // The model in NetMC had a length scale of 3.
                var amplitude = draws["amplitude"].ChainValues(chain)[draw, 0];
                basis.Weights(3, amplitude * amplitude, weights);
                for (var i = 0; i < 3; i++)
                {
                    var value = 0.0;
                    for (var j = 0; j < 4; j++)
                    {
                        value += functions[(4 * i) + j] * weights[j] * coefficients.ChainValues(chain)[draw, j];
                    }

                    Assert.Equal(draws["at"].ChainValues(chain)[draw, i], value, 1e-14);
                }
            }
        }

        // An update and a selection keep the basis.
        Assert.Equal(12.5, Move(Expand(draws))["curve weights"].CurveBasis!.HalfWidth);
    }

    [Fact]
    public void ADrawWithNoWeightCanHaveAnyValue()
    {
        var file = Change("weighted", json =>
        {
            json["logWeights"]![1]![2] = "-Infinity";
            json["variables"]![0]!["chains"]![1]![2] = "Infinity";
            json["variables"]![1]!["chains"]![1]![2] = "NaN";
        });
        var draws = Reload(Read(file));
        Assert.True(double.IsNaN(draws["p"].ChainValues(1)[2, 0]));
        Assert.True(double.IsNaN(draws["twice"].ChainValues(1)[2, 0]));
        Assert.Equal(0, draws.Weights()[34]);
        Assert.True(double.IsFinite(draws["p"].Summary(0, 0.9, Token).Mean));
        Assert.Equal(double.NegativeInfinity, draws.Reweight(_ => 0, cancellationToken: Token).RawLogWeights()[1, 2]);
    }

    // An update can repeat each draw of the fit. The weight check must count the repeats as one source.
    [Theory]
    [InlineData("original")]
    [InlineData("weighted")]
    public void RepeatedRowsStayWithTheirOriginalDraw(string file)
    {
        var repeated = Read(Repeat(file));
        Assert.Equal(64, repeated.Draws);
        Assert.Equal(32, repeated.Import!.Draws);
        var once = Update(Import(file));
        var twice = Update(repeated);
        AssertSame(twice, Update(Reload(repeated)));
        AssertSame(twice, Reload(twice));
        Assert.Equal((32, 64, 64), (twice.UpdateDiagnostics.OriginalDraws, twice.UpdateDiagnostics.InputDraws, twice.UpdateDiagnostics.OutputDraws));
        AssertClose(once.UpdateDiagnostics.WeightCheck.EffectiveSampleSize, twice.UpdateDiagnostics.WeightCheck.EffectiveSampleSize, Tolerance);
        AssertClose(once.UpdateDiagnostics.WeightCheck.ParetoK, twice.UpdateDiagnostics.WeightCheck.ParetoK, DiagnosticTolerance);
        AssertClose(once["p"].Summary(0, 0.9, Token).Mean, twice["p"].Summary(0, 0.9, Token).Mean, Tolerance);
        Assert.Equal(32, twice.Resample(cancellationToken: Token).Draws);

        static UpdatedPosterior Update(ParameterDraws draws) => draws.Reweight(draw => 2 * draw["p"], cancellationToken: Token);
    }

    [Fact]
    public void KeepChangesNothingElse()
    {
        var weighted = Import("weighted");
        AssertSame(Import("trimmed"), weighted.Keep("p"));
        Assert.Same(weighted.Import, weighted.Keep("p").Import);
    }

    [Fact]
    public void AModelCannotPredictFromDrawsWithoutKnownParameters()
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(2, 2));
        model.Deterministic("twice", 2 * p);
        var draws = Import("original");
        var error = Assert.Throws<ArgumentException>(() => model.PredictExpectedResponse(draws, Token));
        Assert.Contains("BeginUpdate", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => model.PredictExpectedResponse(Reload(draws), Token));

        var batch = draws.BeginUpdate();
        batch.Deterministic("again", 2 * batch.Fitted("p"));
        Assert.Equal(draws["twice"].Draws(), batch.PredictExpectedResponse(draws, Token)["again"].Draws());
    }

    [Fact]
    public void OnlyTheExplicitImportReadsAFileFromNetMC()
    {
        AssertWord("LimitExceeded", () => Load<ParameterDraws>(Bytes("original")));
        AssertWord("InvalidText", () => Read(Save(Import("original"))));
        Assert.Throws<ArgumentException>("randomStreams", () => ImportedPosterior.FromNetMC(Open("original"), "xoshiro256++"));
        Assert.Throws<ArgumentNullException>("randomStreams", () => ImportedPosterior.FromNetMC(Open("original"), null!));
        Assert.Throws<ArgumentNullException>("source", () => ImportedPosterior.FromNetMC(null!, PhiloxStreams.Scheme));
    }

    [Fact]
    public void AConvertedFileHasTheDocumentedText()
    {
        var (manifest, arrays) = Parts(Save(Import("curve")));
        var expected = """
            {
              "trainingData": "derived",
              "content": {
                "format": "axiotypic.posterior",
                "version": 3,
                "kind": "imported",
                "chains": 2,
                "draws": 5,
                "seed": 4,
                "randomStreams": "philox4x64-10-v1",
                "moveCount": 0,
                "variables": [
                  { "name": "amplitude", "length": 1, "imported": true, "values": { "array": "values.0" } },
                  {
                    "name": "curve weights",
                    "length": 4,
                    "imported": true,
                    "curveBasis": { "center": 5, "halfWidth": 12.5 },
                    "values": { "array": "values.1" }
                  },
                  { "name": "at", "length": 3, "imported": true, "values": { "array": "values.2" } }
                ],
                "import": {
                  "format": "netmc",
                  "version": 1,
                  "updates": 0,
                  "moves": 0,
                  "originalDraws": 5,
                  "logDensity": { "array": "import.logDensity" },
                  "meanAcceptance": { "array": "import.meanAcceptance" },
                  "stepSize": { "array": "import.stepSize" },
                  "depth": { "array": "import.depth" },
                  "leapfrogSteps": { "array": "import.leapfrogSteps" },
                  "diverged": { "array": "import.diverged" }
                }
              }
            }
            """;
        Assert.Equal(JsonNode.Parse(expected)!.ToJsonString(), manifest.ToJsonString());
        Assert.Equal([2, 5], arrays["import.diverged"].Shape);
        Assert.Equal("U8", arrays["import.diverged"].Type);
        var content = Parts(Save(Import("weighted"))).Manifest["content"]!.AsObject();
        Assert.Equal(["weightCheck", "weights"], content.Select(field => field.Key).TakeLast(2));
    }

    // Files from before NetMC could move draws, or keep the interval of a curve, lack these fields.
    [Fact]
    public void AnEarlierFileCanLackTwoFields() => AssertSame(Import("original"), Read(Change("original", json =>
    {
        json.Remove("moves");
        json["variables"]![0]!.AsObject().Remove("interval");
    })));

    [Theory]
    [InlineData("original", "UnknownVersion", "", "format", "2")]
    [InlineData("original", "MissingField", "", "format", null)]
    [InlineData("original", "InvalidValue", "", "format", "\"1\"")]
    [InlineData("original", "MissingField", "", "seed", null)]
    [InlineData("original", "InvalidValue", "", "seed", "-1")]
    [InlineData("original", "InvalidValue", "", "seed", "null")]
    [InlineData("original", "MissingField", "", "updates", null)]
    [InlineData("original", "InvalidValue", "", "updates", "-1")]
    [InlineData("original", "InvalidValue", "", "updates", "4294967296")]
    [InlineData("original", "MissingField", "", "logWeights", null)]
    [InlineData("original", "UnknownField", "", "logWeight", "null")]
    [InlineData("original", "InvalidValue", "", "logWeights", "[[0],[0]]")]
    [InlineData("original", "InvalidValue", "", "variables", "[]")]
    [InlineData("original", "InvalidValue", "", "variables", "null")]
    [InlineData("original", "InvalidValue", "", "statistics", "[]")]
    [InlineData("original", "InvalidValue", "", "statistics", "[null,null]")]
    [InlineData("original", "InvalidValue", "", "moves", "-1")]
    [InlineData("original", "InvalidValue", "", "moves", "10")]
    [InlineData("weighted", "InvalidValue", "", "moves", "10")]
    [InlineData("weighted", "InvalidValue", "", "updates", "0")]
    [InlineData("moved", "InvalidValue", "", "updates", "0")]
    [InlineData("moved", "InvalidValue", "", "moves", "2147483648")]
    [InlineData("moved", "InvalidValue", "", "logWeights", "[[0],[0]]")]
    [InlineData("moved", "InvalidValue", "variables.1.chains.1", "31", "\"NaN\"")]
    [InlineData("original", "InvalidValue", "variables.0", "length", "0")]
    [InlineData("original", "DimensionMismatch", "variables.0", "length", "2")]
    [InlineData("original", "DimensionMismatch", "variables.0", "length", "2147483647")]
    // 32 × 134,217,729 is 32 more than 2³², so a product in 32 bits would match the 32 values.
    [InlineData("original", "DimensionMismatch", "variables.1", "length", "134217729")]
    [InlineData("original", "DimensionMismatch", "variables.1", "chains", "[[1]]")]
    [InlineData("original", "DimensionMismatch", "variables.1", "chains", "[[1],[1]]")]
    [InlineData("original", "InvalidValue", "variables.0", "chains", "[[],[]]")]
    [InlineData("original", "InvalidValue", "variables.0", "chains", "[null,null]")]
    [InlineData("original", "InvalidValue", "variables.0.chains.0", "0", "\"NaN\"")]
    [InlineData("original", "InvalidValue", "variables.1.chains.1", "31", "\"Infinity\"")]
    [InlineData("weighted", "InvalidValue", "variables.0.chains.0", "0", "\"NaN\"")]
    [InlineData("original", "InvalidValue", "variables.0", "name", "\"twice\"")]
    [InlineData("original", "InvalidValue", "variables.0", "name", "\" \"")]
    [InlineData("original", "InvalidValue", "variables.0", "name", "\"p\\u001b[2J\"")]
    [InlineData("original", "MissingField", "variables.0", "name", null)]
    [InlineData("original", "UnknownField", "variables.0", "dimension", "\"group\"")]
    [InlineData("curve", "MissingField", "variables.1.interval", "centre", null)]
    [InlineData("curve", "MissingField", "variables.1.interval", "halfWidth", null)]
    [InlineData("curve", "UnknownField", "variables.1.interval", "center", "5")]
    [InlineData("curve", "InvalidValue", "variables.1.interval", "centre", "null")]
    [InlineData("curve", "InvalidValue", "variables.1.interval", "centre", "\"Infinity\"")]
    [InlineData("curve", "InvalidValue", "variables.1.interval", "centre", "1e300")]
    [InlineData("curve", "InvalidValue", "variables.1.interval", "halfWidth", "0")]
    [InlineData("curve", "InvalidValue", "variables.1.interval", "halfWidth", "-12.5")]
    [InlineData("curve", "InvalidValue", "variables.1.interval", "halfWidth", "\"NaN\"")]
    [InlineData("original", "MissingField", "statistics.0", "treeDepth", null)]
    [InlineData("original", "UnknownField", "statistics.0", "energy", "[]")]
    [InlineData("original", "DimensionMismatch", "statistics.0", "diverged", "[true]")]
    [InlineData("original", "DimensionMismatch", "statistics.1", "logDensity", "[1]")]
    [InlineData("original", "InvalidValue", "statistics.0.logDensity", "0", "\"NaN\"")]
    [InlineData("original", "InvalidValue", "statistics.0.acceptanceProbability", "0", "1.1")]
    [InlineData("original", "InvalidValue", "statistics.0.acceptanceProbability", "0", "-0.1")]
    [InlineData("original", "InvalidValue", "statistics.0.stepSize", "0", "0")]
    [InlineData("original", "InvalidValue", "statistics.0.treeDepth", "0", "-1")]
    [InlineData("original", "InvalidValue", "statistics.0.treeDepth", "0", "32")]
    [InlineData("original", "InvalidValue", "statistics.0.leapfrogSteps", "0", "0")]
    [InlineData("original", "InvalidValue", "statistics.1.diverged", "31", "1")]
    [InlineData("weighted", "DimensionMismatch", "", "logWeights", "[[1,2],[1,2]]")]
    [InlineData("weighted", "DimensionMismatch", "", "logWeights", "[[1,2]]")]
    [InlineData("weighted", "InvalidValue", "logWeights.0", "0", "\"NaN\"")]
    [InlineData("weighted", "InvalidValue", "logWeights.1", "31", "\"Infinity\"")]
    [InlineData("weighted", "InvalidValue", "logWeights.1", "31", "null")]
    public void ADamagedFileFailsWithItsWord(string file, string word, string path, string field, string? value)
    {
        AssertWord(word, () => Read(Change(file, json =>
        {
            JsonNode target = json;
            foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                target = target is JsonArray ? target[int.Parse(part, CultureInfo.InvariantCulture)]! : target[part]!;
            }

            if (target is JsonArray list)
            {
                list[int.Parse(field, CultureInfo.InvariantCulture)] = JsonNode.Parse(value!);
            }
            else if (value is null)
            {
                Assert.True(target.AsObject().Remove(field));
            }
            else
            {
                target[field] = JsonNode.Parse(value);
            }
        })));
    }

    [Fact]
    public void WeightsThatExcludeEveryDrawFail() => AssertWord("InvalidValue", () => Read(Change("trimmed", json =>
    {
        foreach (var chain in json["logWeights"]!.AsArray())
        {
            for (var i = 0; i < 32; i++)
            {
                chain![i] = "-Infinity";
            }
        }
    })));

    [Fact]
    public void DrawsWithoutAnUpdateHaveNoRepeats() => AssertWord("DimensionMismatch", () => Read(Change("trimmed", json =>
    {
        json["updates"] = 0;
        json["logWeights"] = null;
        foreach (var chain in json["variables"]![0]!["chains"]!.AsArray())
        {
            for (var i = 0; i < 32; i++)
            {
                chain!.AsArray().Add(0.5);
            }
        }
    })));

    [Theory]
    [InlineData("", "InvalidJson")]
    [InlineData("null", "InvalidJson")]
    [InlineData("[1, 2]", "InvalidJson")]
    [InlineData("not JSON", "InvalidJson")]
    [InlineData("{}", "MissingField")]
    [InlineData("""{"format":1}""", "MissingField")]
    [InlineData("""{"format":1,"seed":1,"seed":2}""", "RepeatedField")]
    [InlineData("""{"format":1,"format":1}""", "RepeatedField")]
    [InlineData("""{"format":1} 2""", "InvalidJson")]
    [InlineData("""{"format":1,"seed":[[[[[[[[[[[[[[[[1]]]]]]]]]]]]]]]]}""", "LimitExceeded")]
    public void TextThatIsNotSuchAFileFails(string text, string word) =>
        AssertWord(word, () => Read(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void ACutFileFailsAndSoDoesOneThatIsTooLong()
    {
        var bytes = Bytes("trimmed");
        var last = Array.LastIndexOf(bytes, (byte)'}');
        for (var length = 0; length <= last; length++)
        {
            AssertWord("InvalidJson", () => Read(bytes[..length]));
        }

        AssertWord("InvalidText", () => Read([.. bytes[..10], 0xFF, .. bytes[10..]]));
        var exact = new SavedFileLimits { MaxFileBytes = bytes.Length };
        var less = new SavedFileLimits { MaxFileBytes = bytes.Length - 1 };
        foreach (var known in new[] { true, false })
        {
            using var fits = new NetworkStream(bytes, known);
            AssertSame(Import("trimmed"), ImportedPosterior.FromNetMC(fits, PhiloxStreams.Scheme, exact));
            using var tooLong = new NetworkStream(bytes, known);
            AssertWord("LimitExceeded", () => ImportedPosterior.FromNetMC(tooLong, PhiloxStreams.Scheme, less));
        }
    }

    // One long row of draws and many short rows of weights. An array for every weight that the first row implies would
    // take 32 MB for the first file. For the second, its length does not fit in 32 bits.
    [Theory]
    [InlineData(1_000, 4_000)]
    [InlineData(50_000, 50_000)]
    public void AShortFileCannotAskForALongArray(int chains, int draws)
    {
        var bytes = ManyChains(chains, draws, weights: string.Join(',', Enumerable.Repeat("[0]", chains)));
        var before = AllocationCounter.Start();
        AssertWord("DimensionMismatch", () => Read(bytes));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 60L * bytes.Length);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheTimeToReadManyChainsIsInProportionToTheFile()
    {
        // One long file and many short ones hold the same number of chains. If the reader goes through each list once,
        // both take about as long. A reader that found each chain from the start of one of its two lists took at least
        // 12 times as long for the long file. Both sides do the same work, so other programs slow both alike. Do not
        // time only one short file: it can end before another program gets the processor, and the long file cannot.
        const int Files = 120;
        const int Chains = 500;
        const double Limit = 4;
        var shortFile = ManyChains(Chains, 1, weights: null);
        var longFile = ManyChains(Files * Chains, 1, weights: null);

        // The load can change between the two times, so a high ratio counts only if it happens every time.
        var ratio = double.PositiveInfinity;
        for (var attempt = 0; attempt < 3 && ratio > Limit; attempt++)
        {
            // The long file goes first, so that the time to compile the reader cannot hide a slow read of it.
            var watch = Stopwatch.StartNew();
            Assert.Equal(Files * Chains, Read(longFile).Chains);
            var together = watch.Elapsed;
            watch.Restart();
            for (var i = 0; i < Files; i++)
            {
                Assert.Equal(Chains, Read(shortFile).Chains);
            }

            ratio = Math.Min(ratio, together / watch.Elapsed);
        }

        Assert.InRange(ratio, 0, Limit);
    }

    [Fact]
    public void ADamagedFileGivesNoOtherException()
    {
        var random = new Philox(20261224);
        foreach (var name in new[] { "original", "weighted", "curve", "moved" })
        {
            var bytes = Bytes(name);
            for (var i = 0; i < 500; i++)
            {
                var changed = bytes.ToArray();
                changed[random.NextInt32(changed.Length)] ^= (byte)(1 << random.NextInt32(8));
                try
                {
                    // Whatever the reader accepts must also have a saved form.
                    _ = Reload(Read(changed));
                }
                catch (FormatException)
                {
                }
            }
        }
    }

    internal static ImportedPosterior Import(string name) => Read(Bytes(name));

    private static ImportedPosterior Read(byte[] bytes) =>
        ImportedPosterior.FromNetMC(new MemoryStream(bytes, writable: false), PhiloxStreams.Scheme);

    private static byte[] Bytes(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "netmc", name + ".json"));

    private static MemoryStream Open(string name) => new(Bytes(name), writable: false);

    private static JsonObject Json(string name) => JsonNode.Parse(Bytes(name))!.AsObject();

    private static byte[] Change(string name, Action<JsonObject> change)
    {
        var json = Json(name);
        change(json);
        return Encoding.UTF8.GetBytes(json.ToJsonString());
    }

    // An update that makes two draws from each one writes them next to each other.
    private static byte[] Repeat(string name) => Change(name, json =>
    {
        json["updates"] = 1;
        foreach (var chain in json["variables"]!.AsArray().SelectMany(item => item!["chains"]!.AsArray())
            .Concat(json["logWeights"]?.AsArray() ?? []))
        {
            var values = chain!.AsArray();
            for (var i = values.Count - 1; i >= 0; i--)
            {
                values.Insert(i, values[i]!.DeepClone());
            }
        }
    });

    /// <summary>Makes a file whose fit has one draw per chain. Only the first row of the variable has more.</summary>
    private static byte[] ManyChains(int chains, int draws, string? weights)
    {
        const string Statistics = """
            {"logDensity":[0],"acceptanceProbability":[1],"stepSize":[1],"treeDepth":[1],"leapfrogSteps":[1],"diverged":[false]}
            """;
        var text = $$"""
            {"format":1,"seed":1,"updates":{{(weights is null ? 0 : 1)}},
            "statistics":[{{string.Join(',', Enumerable.Repeat(Statistics, chains))}}],
            "logWeights":{{(weights is null ? "null" : $"[{weights}]")}},
            "variables":[{"name":"a","length":1,"chains":[
            [{{string.Join(',', Enumerable.Repeat("0", draws))}}]{{string.Concat(Enumerable.Repeat(",[0]", chains - 1))}}]}]}
            """;
        return Encoding.UTF8.GetBytes(text);
    }

    private static double[] Doubles(JsonNode values) => [.. values.AsArray().Select(value => (double)value!)];

    private static void AssertClose(double expected, double actual, double tolerance) =>
        Assert.Equal(expected, actual, Math.Abs(expected) * tolerance);

    /// <summary>A stream that can fail to know its length, as one from a network does.</summary>
    private sealed class NetworkStream(byte[] bytes, bool known) : MemoryStream(bytes)
    {
        public override bool CanSeek => known;
    }
}
