// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Compares ordered answers with high-precision values, with other ways to write the same model and with a posterior from
/// numerical integration. <c>ReferenceValues/README.md</c> describes the values.
/// </summary>
public sealed class OrderedLogisticTests
{
    // Fixed before the first comparison. A distance near 40 rounds by up to 2^-48, or 16 ε. That error becomes a relative
    // error of a small probability, which can hold two such factors. Double their total to leave room for the other
    // roundings. A result of exactly zero has no tolerance.
    private const double Tolerance = 64 * 2.220446049250313e-16;

    // The limits for the draws follow NegativeBinomialPosteriorTests. They and the seed were fixed before the first run.
    private const ulong Seed = 20261230;
    private const double FalseAlarmRate = 0.001;
    private const double LeastEffectiveSampleSize = 8000;
    private const double LargestRHat = 1.01;

    private static readonly JsonElement s_data = ReferenceFile.Load("ordered_logistic.json");
    private static readonly string[] s_four = ["never", "sometimes", "often", "always"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static NutsOptions Short => new(1448) { Chains = 2, Warmup = 200, Draws = 200 };

    // Thresholds with any values, without a prior. Only the library can create them, so a caller cannot do this.
    private static ThresholdsExpr Free(Model model, string[] labels)
    {
        var cut = model.FreeParameter("cut", new Dimension("threshold", labels.Length - 1));
        int[] lower = [.. Enumerable.Range(0, labels.Length - 2)];
        return new(cut, lower.Length == 0 ? null : Gather(cut, [.. lower.Select(k => k + 1)]) - Gather(cut, lower), labels, null);
    }

    private static GroupIndex<string> Questions(params string[] rows) =>
        GroupIndex.Create(Series.Create(rows, name: "question"), levels: ["sleep", "mood"]);

    // Lists every draw of the first element, then those of the next.
    private static double[] AllDraws(VariableDraws values) =>
        [.. Enumerable.Range(0, values.Length).SelectMany(element => values.Draws(element))];

    [Fact]
    public void LogProbabilitiesAndSlopesMatchFortyDigitsInBothTails()
    {
        var failures = new StringBuilder();
        var cases = 0;
        foreach (var entry in s_data.GetProperty("answers").EnumerateArray())
        {
            var x = entry.GetProperty("predictor").GetDouble();
            double?[] ends = [Number(entry.GetProperty("below")), Number(entry.GetProperty("above"))];
            double[] thresholds = [.. ends.Where(end => end.HasValue).Select(end => end!.Value)];

            // The lowest of two answers, the highest of two, or the middle one of three.
            var labels = thresholds.Length == 1 ? new[] { "low", "high" } : ["low", "middle", "high"];
            var answer = ends[0] is null ? "low" : ends[1] is null ? "high" : "middle";
            var model = new Model();
            var predictor = model.FreeParameter("x");
            model.Observe("y", new OrderedLogistic(predictor, Free(model, labels)), new OrderedAnswers(labels, [answer]));
            var actual = Density.Evaluate(model, [x, .. thresholds]);
            double[] expected = [entry.GetProperty("logarithm").GetDouble(), .. entry.GetProperty("slopes").EnumerateArray()
                .Where(slope => slope.ValueKind != JsonValueKind.Null).Select(slope => slope.GetDouble())];

            var probabilities = new double[labels.Length];
            OrderedLogisticKernels.Probabilities(x, thresholds, probabilities);
            actual = [.. actual, probabilities[Array.IndexOf(labels, answer)]];
            expected = [.. expected, entry.GetProperty("probability").GetDouble()];
            Assert.Equal(expected.Length, actual.Length);
            for (var i = 0; i < expected.Length; i++)
            {
                if (!(Math.Abs(actual[i] - expected[i]) <= Tolerance * Math.Abs(expected[i])))
                {
                    failures.AppendLine(CultureInfo.InvariantCulture,
                        $"Value {i} is {actual[i]:R}, not {expected[i]:R}, for {entry.GetRawText()}");
                }
            }

            cases++;
        }

        Assert.Equal(924, cases);
        Assert.True(failures.Length == 0, failures.ToString());

        static double? Number(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.GetDouble();
    }

    // The two thresholds of a middle answer have large and opposite slopes if the gap is small. Moving the first threshold
    // moves both, so these must not take part in its slope. Every slope is a sum of terms that are at most about 1, so the
    // tolerance is relative to 1 or to the result, whichever is larger. It was fixed before the first comparison.
    [Fact]
    public void TheSlopeOfTheFirstThresholdKeepsItsDigitsWhenAGapIsSmall()
    {
        var failures = new StringBuilder();
        var cases = 0;
        foreach (var entry in s_data.GetProperty("model").EnumerateArray())
        {
            var model = new Model();
            var predictor = model.FreeParameter("x");
            var cut = model.Thresholds("cut", ["low", "middle", "high"], new Normal(0, 1), new HalfNormal(1));
            model.Observe("y", new OrderedLogistic(predictor, cut), new OrderedAnswers(cut.Labels, ["middle"]));
            var actual = Density.Evaluate(model, ReferenceFile.Doubles(entry.GetProperty("position")));
            double[] expected = [entry.GetProperty("logDensity").GetDouble(), .. ReferenceFile.Doubles(entry.GetProperty("slopes"))];
            for (var i = 0; i < expected.Length; i++)
            {
                if (!(Math.Abs(actual[i] - expected[i]) <= Tolerance * Math.Max(1, Math.Abs(expected[i]))))
                {
                    failures.AppendLine(CultureInfo.InvariantCulture,
                        $"Value {i} is {actual[i]:R}, not {expected[i]:R}, for {entry.GetRawText()}");
                }
            }

            cases++;
        }

        Assert.Equal(42, cases);
        Assert.True(failures.Length == 0, failures.ToString());
    }

    // The issue sets this tolerance.
    [Fact]
    public void TwoAnswersEqualABinomialOutcome()
    {
        double[] x = [-30, -3, -0.5, 0, 0.25, 2, 9, 35];
        string[] answers = ["no", "yes", "no", "yes", "yes", "no", "no", "yes"];
        var expected = new Model();
        var predictor = expected.FreeParameter("x") * Expr.Constant(x);
        expected.Observe("y", new Binomial(Logistic(predictor - expected.FreeParameter("cut"))),
            Response.Binomial([.. answers.Select(answer => answer == "yes" ? 1 : 0)], 1));
        var ordered = new Model();
        predictor = ordered.FreeParameter("x") * Expr.Constant(x);
        ordered.Observe("y", new OrderedLogistic(predictor, Free(ordered, ["no", "yes"])),
            new OrderedAnswers(["no", "yes"], answers));
        foreach (var position in (double[][])[[0, 0], [1, 0.5], [-1.5, 2], [0.1, -20], [1, 35], [-1, -35]])
        {
            AssertClose(Density.Evaluate(expected, position), Density.Evaluate(ordered, position), 1e-12);
        }
    }

    // The custom count subtracts two values of the logistic function, which is accurate enough at these distances. The issue
    // sets this tolerance.
    [Fact]
    public void FourAnswersEqualACustomCountDistribution()
    {
        double[] x = [-1.5, -0.4, 0, 0.3, 0.9, 1.4, 2, -0.8];
        int[] levels = [0, 1, 2, 3, 0, 3, 2, 1];
        var custom = new Model();
        var predictor = custom.FreeParameter("x") * Expr.Constant(x);
        var cut = custom.FreeParameter("cut", new Dimension("threshold", 3));
        custom.Observe("y", Graded(predictor, Gather(cut, [0]), Gather(cut, [1]), Gather(cut, [2])), Response.Poisson(levels));
        var ordered = new Model();
        predictor = ordered.FreeParameter("x") * Expr.Constant(x);
        ordered.Observe("y", new OrderedLogistic(predictor, Free(ordered, s_four)),
            new OrderedAnswers(s_four, [.. levels.Select(level => s_four[level])]));
        foreach (var position in (double[][])[[0, -1, 0, 1], [1, -2, -0.5, 1.5], [-2, -0.1, 0.1, 3], [0.7, 1, 1.5, 1.75]])
        {
            AssertClose(Density.Evaluate(custom, position), Density.Evaluate(ordered, position), 1e-10);
        }

        static CustomCountDistribution Graded(Expr predictor, params Expr[] cuts) =>
            new("Graded", [predictor, .. cuts], (counts, p) =>
            {
                var rows = counts.Counts.ToArray();

                // The probability of a level at or below the one that lies this far under the answer of each row.
                Expr AtOrBelow(int under)
                {
                    var total = Expr.Constant([.. rows.Select(row => row - under >= 3 ? 1.0 : 0)]);
                    for (var k = 0; k < 3; k++)
                    {
                        var isLevel = Expr.Constant([.. rows.Select(row => row - under == k ? 1.0 : 0)]);
                        total += isLevel * Logistic(p[k + 1] - p[0]);
                    }

                    return total;
                }

                return Log(AtOrBelow(0) - AtOrBelow(1));
            });
    }

    // The same data as a logistic regression. FindBestFit ignores the priors, so any other program that fits the model by
    // maximum likelihood should give these probabilities of yes.
    [Fact]
    public void TheYesOrNoExampleMatchesMaximumLikelihood()
    {
        var example = s_data.GetProperty("yesOrNo");
        var labels = example.GetProperty("labels").Deserialize<string[]>()!;
        var x = ReferenceFile.Doubles(example.GetProperty("x"));
        var expected = ReferenceFile.Doubles(example.GetProperty("probabilityOfYes"));
        var (threshold, slope) = (example.GetProperty("threshold").GetDouble(), example.GetProperty("slope").GetDouble());
        var model = new Model();
        var beta = model.Parameter("slope", new Normal(0, 1));
        var cut = model.Thresholds("cut", labels, new Normal(0, 5));
        var law = new OrderedLogistic(beta * Expr.Constant(x), cut);
        model.Observe("y", law, new OrderedAnswers(labels, example.GetProperty("answers").Deserialize<string[]>()!));

        // Chosen before the first comparison, as in FindBestFitTests: 1e-5 standard errors for the estimates and 1e-8 for
        // the fit. The standard errors are near 0.3 and 1.4.
        var best = model.FindBestFit(new BestFitOptions(1448), cancellationToken: Token).GetFitOrThrow();
        Assert.Equal(example.GetProperty("logLikelihood").GetDouble(), best.LogLikelihood, 1e-8);
        Assert.Equal(slope, best["slope"].Value, 3e-6);
        Assert.Equal(threshold, best["cut.first"].Value, 1.4e-5);

        // The probabilities at those estimates, in the order of the labels.
        for (var i = 0; i < x.Length; i++)
        {
            var row = new double[2];
            OrderedLogisticKernels.Probabilities(slope * x[i], [threshold], row);
            Assert.Equal(expected[i], row[1], 1e-14);
            Assert.Equal(1 - expected[i], row[0], 1e-14);
        }
    }

    // Adds up the library's own density on a grid. The Python script gets the same quantities from a formula that it
    // writes out. A trial of this grid in Python moved no result by more than a relative 2e-11.
    [Fact]
    [Trait("Tier", "Slow")]
    public void TheDensityOfASmallModelIntegratesToTheReference()
    {
        var target = SmallModel().Compile();
        (int Count, double First, double Last)[] axes = [(57, -8, 8), (73, -13, 11), (121, -16, 4)];
        var names = Quantities(0, 0, 0);
        var sums = new double[names.Length + 1];
        var position = new double[3];
        var gradient = new double[3];
        for (var i = 0; i < axes[0].Count; i++)
        {
            for (var j = 0; j < axes[1].Count; j++)
            {
                for (var k = 0; k < axes[2].Count; k++)
                {
                    (position[0], position[1], position[2]) = (Point(axes[0], i), Point(axes[1], j), Point(axes[2], k));
                    var weight = Math.Exp(target.Evaluate(position, gradient));
                    sums[0] += weight;
                    var quantities = Quantities(position[0], position[1], Math.Exp(position[2]));
                    for (var q = 0; q < quantities.Length; q++)
                    {
                        sums[q + 1] += weight * quantities[q].Value;
                    }
                }
            }
        }

        var reference = s_data.GetProperty("posterior");
        var cell = axes.Aggregate(1.0, (product, axis) => product * (axis.Last - axis.First) / (axis.Count - 1));
        Assert.Equal(reference.GetProperty("logEvidence").GetDouble(), Math.Log(sums[0] * cell), 1e-9);
        for (var q = 0; q < names.Length; q++)
        {
            var expected = reference.GetProperty(names[q].Name).GetDouble();
            Assert.Equal(expected, sums[q + 1] / sums[0], 1e-9 * Math.Abs(expected));
        }

        static double Point((int Count, double First, double Last) axis, int i) =>
            axis.First + (i * (axis.Last - axis.First) / (axis.Count - 1));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void DrawsMatchTheIntegratedPosterior()
    {
        var model = SmallModel();
        var reference = s_data.GetProperty("posterior");
        var options = new NutsOptions(Seed) { Chains = 4, Warmup = 1000, Draws = 20_000, TargetAcceptance = 0.99 };
        var fit = model.Sample(options, cancellationToken: Token);
        Assert.Equal((0, 0L), (fit.Divergences, (long)fit.MaximumDepthHits));

        // The probabilities come from the library's own predictions. The first row is on the old rota and the last on the new.
        var expected = model.PredictExpectedResponse(fit, Token)["tired"];
        var chains = new Dictionary<string, IReadOnlyList<double[]>>
        {
            ["change"] = fit["change"].ByChain(),
            ["first"] = fit["cut"].ByChain(0),
            ["second"] = fit["cut"].ByChain(1),
            ["gap"] = fit["cut.gaps"].ByChain(),
            ["neverOld"] = expected.ByChain(0),
            ["oftenOld"] = expected.ByChain(2),
            ["oftenNew"] = expected.ByChain(expected.Length - 1),
        };
        foreach (var name in (string[])["change", "first", "second", "gap"])
        {
            chains[$"{name}^2"] = [.. chains[name].Select(chain => chain.Select(value => value * value).ToArray())];
        }

        var limit = NormalDistribution.Standard.UpperQuantile(FalseAlarmRate / chains.Count / 2);
        var report = new StringBuilder();
        var passes = true;
        foreach (var (name, values) in chains)
        {
            double[] all = [.. values.SelectMany(chain => chain)];
            var size = ChainDiagnostics.EffectiveSampleSize(values);
            var rHat = ChainDiagnostics.RankNormalizedRHat(values);
            var error = Stats.StandardDeviation<double>(all) / Math.Sqrt(size);
            var difference = (Stats.Mean<double>(all) - reference.GetProperty(name).GetDouble()) / error;
            passes &= size >= LeastEffectiveSampleSize && rHat <= LargestRHat && Math.Abs(difference) <= limit;
            report.AppendLine(CultureInfo.InvariantCulture,
                $"{name,-12} {difference,6:F2} standard errors of at most {limit:F2}. ESS {size:F0}. R-hat {rHat:F4}.");
        }

        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.True(passes, report.ToString());
    }

    [Fact]
    public void PredictionsGiveOneProbabilityForEachAnswerAndOneSimulatedPosition()
    {
        var model = new Model();
        var slope = model.Parameter("slope", new Normal(0, 1));
        var cut = model.Thresholds("cut", s_four, new Normal(-1, 1), new HalfNormal(1));
        model.Outcome("next", new OrderedLogistic(slope * Expr.Constant([-1.0, 2]), cut), 2);
        var draws = model.SamplePrior(4000, 21, Token);
        var expected = model.PredictExpectedResponse(draws, Token)["next"];
        var simulated = model.Simulate(draws, 22, Token)["next"];

        Assert.Equal((8, 2), (expected.Length, simulated.Length));
        Assert.Equal(["0, never", "0, sometimes", "0, often", "0, always", "1, never", "1, sometimes", "1, often", "1, always"],
            Enumerable.Range(0, 8).Select(i => expected.Dimension!.ElementLabel(i)!));
        var slopes = draws["slope"].Draws();
        double[][] cuts = [.. Enumerable.Range(0, 3).Select(k => draws["cut"].Draws(k))];
        double[][] probabilities = [.. Enumerable.Range(0, 8).Select(i => expected.Draws(i))];
        for (var draw = 0; draw < 4000; draw++)
        {
            for (var row = 0; row < 2; row++)
            {
                var predictor = slopes[draw] * (row == 0 ? -1 : 2);
                double[] below = [0, .. cuts.Select(cut => 1 / (1 + Math.Exp(predictor - cut[draw]))), 1];
                for (var k = 0; k < 4; k++)
                {
                    Assert.Equal(below[k + 1] - below[k], probabilities[(row * 4) + k][draw], 1e-14);
                }
            }
        }

        // The share of each simulated answer has a standard error of at most 0.008 around the average probability.
        for (var row = 0; row < 2; row++)
        {
            var positions = simulated.Draws(row);
            Assert.All(positions, position => Assert.Contains(position, (double[])[0, 1, 2, 3]));
            for (var k = 0; k < 4; k++)
            {
                Assert.Equal(probabilities[(row * 4) + k].Average(), positions.Count(p => p == k) / 4000.0, 0.04);
            }
        }
    }

    // Each uniform value picks the answer whose range of the cumulative probability holds it.
    [Fact]
    public void ADrawStaysInRangeAtTheEndsOfTheUniformInterval()
    {
        double[] thresholds = [-1, 0, 2];
        Assert.Equal(0, OrderedLogisticKernels.Draw(0, thresholds, 0));
        Assert.Equal(3, OrderedLogisticKernels.Draw(0, thresholds, Math.BitDecrement(1)));
        Assert.Equal(1, OrderedLogisticKernels.Draw(0, thresholds, VariableDraws.Logistic(-1)));
        Assert.Equal(0, OrderedLogisticKernels.Draw(-800, thresholds, Math.BitDecrement(1)));
        Assert.Equal(3, OrderedLogisticKernels.Draw(800, thresholds, double.Epsilon));
    }

    [Fact]
    public void EachRowUsesTheThresholdsOfItsQuestion()
    {
        string[] rows = ["mood", "sleep", "mood", "sleep", "sleep"];
        string[] answers = ["often", "never", "sometimes", "always", "never"];
        double[] x = [0.2, -0.4, 1, 0.5, -1.1];
        double[] position = [0.8, -1, 0.3, 0.1, -0.2, -0.5, 0.4];
        var questions = Questions(rows);
        var model = new Model();
        var slope = model.Parameter("slope", new Normal(0, 1));
        var cut = model.Thresholds("cut", s_four, new Normal(0, 1), new HalfNormal(1), questions);
        var law = new OrderedLogistic(slope * Expr.Constant(x), cut[questions]);
        model.Observe("y", law, new OrderedAnswers(s_four, answers));
        var actual = Density.Evaluate(model, position);

        // Write the same model with separate thresholds and a separate outcome for each question. The first threshold and
        // the two gaps of a question are at these positions above.
        var expected = new double[8];
        foreach (var (question, map) in new[] { ("sleep", new[] { 0, 1, 3, 4 }), ("mood", [0, 2, 5, 6]) })
        {
            int[] own = [.. Enumerable.Range(0, 5).Where(row => rows[row] == question)];
            var part = new Model();
            var partSlope = question == "sleep" ? part.Parameter("slope", new Normal(0, 1)) : part.FreeParameter("slope");
            var partCut = part.Thresholds("cut", s_four, new Normal(0, 1), new HalfNormal(1));
            part.Observe("y", new OrderedLogistic(partSlope * Expr.Constant([.. own.Select(row => x[row])]), partCut),
                new OrderedAnswers(s_four, [.. own.Select(row => answers[row])]));
            var density = Density.Evaluate(part, [.. map.Select(i => position[i])]);
            expected[0] += density[0];
            for (var i = 0; i < map.Length; i++)
            {
                expected[map[i] + 1] += density[i + 1];
            }
        }

        AssertClose(expected, actual, 1e-12);

        // A prediction reads the same rows. The lookup can also give the questions of new rows.
        model.Outcome("next", new OrderedLogistic(0, cut[questions.Map(["mood"])]), 1);
        var draws = model.SamplePrior(5, 23, Token);
        var next = model.PredictExpectedResponse(draws, Token)["next"];
        Assert.Equal([.. draws["cut"].Draws(3).Select(value => 1 / (1 + Math.Exp(-value)))], next.Draws(0), (a, b) =>
            Math.Abs(a - b) <= 1e-14);
    }

    [Fact]
    public void ScoresAndChecksReadTheSameRows()
    {
        var model = SmallModel();
        var fit = model.Sample(Short, cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "tired", Token);
        Assert.Equal(LikelihoodKind.Probability, terms.Kind);
        var values = new double[fit.Chains * fit.Draws * terms.Units.Count];
        terms.AsTensorSpan().FlattenTo(values);
        var expected = model.PredictExpectedResponse(fit, Token)["tired"];
        for (var row = 0; row < 10; row++)
        {
            var probabilities = expected.Draws((row * 3) + s_answers[row]);
            for (var draw = 0; draw < probabilities.Length; draw++)
            {
                Assert.Equal(Math.Log(probabilities[draw]), values[(draw * 10) + row], 1e-13);
            }
        }

        // Each score is the logarithm of a probability, so it is below zero.
        var loo = terms.Loo(Token);
        Assert.Equal(10, loo.Pointwise.Count);
        Assert.All(loo.Pointwise, point => Assert.True(point.Elpd < 0));

        var check = model.CheckPredictions(fit, "tired", 24, cancellationToken: Token);
        Assert.Equal(s_answers.Select(answer => (double)answer), check.Observed.ToArray());
        Assert.All(check.Pit(25, Token), value => Assert.InRange(value, 0, 1));
        var simulated = new double[values.Length];
        model.Simulate(fit, 24, Token)["tired"].CopyDrawsTo(new TensorSpan<double>(simulated, [fit.Chains, fit.Draws, 10]));
        Assert.All(terms.LooPit(new(simulated, [fit.Chains, fit.Draws, 10]), [.. Enumerable.Repeat(0.5, 10)], Token),
            point => Assert.InRange(point.Value, 0, 1));
    }

    [Fact]
    public void RefitsKeepTheAnswersOfTheRowsTheyUse()
    {
        var model = SmallModel();
        var fit = model.Sample(Short, cancellationToken: Token);
        var loo = model.LogLikelihood(fit, "tired", Token).Loo(Token);
        var refit = loo.LeaveOut(1).Prepare(Parts(out var training, 1), training.Training, training.HeldOut);

        // The fit without the second row, written by hand.
        var byHand = new Model();
        var law = SmallLaw(byHand, [.. s_newRota.Where((_, row) => row != 1)]);
        byHand.Observe("tired", law, new OrderedAnswers(s_labels,
            [.. s_answers.Where((_, row) => row != 1).Select(answer => s_labels[answer])]));
        double[] position = [0.3, -0.7, 0.2];
        var gradient = new double[3];
        Assert.Equal(Density.Evaluate(byHand, position)[0], refit.Training.Evaluate(position, gradient));

        // Its score is the log of the average probability of the answer in that row.
        var draws = refit.Training.Sample(Short, cancellationToken: Token);
        var average = Enumerable.Range(0, draws.Chains * draws.Draws).Average(i =>
            VariableDraws.Logistic(draws["cut"].Draws(1)[i]) - VariableDraws.Logistic(draws["cut"].Draws(0)[i]));
        Assert.Equal(Math.Log(average), refit.LogPredictiveDensity(draws, Token), 1e-12);

        // Rebuilding every fold needs the same two distributions.
        var limits = new SamplingCheckOptions(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);
        var folds = model.CrossValidate("tired", [0, 1, 0, 1, 0, 1, 0, 1, 0, 1], Short, checks: limits, rebuild: split =>
        {
            var fresh = new Model();
            var cut = SmallThresholds(fresh, out var change);
            return split.Prepare(fresh, new OrderedLogistic(change * Expr.Constant(split.Training(s_newRota)), cut),
                new OrderedLogistic(change * Expr.Constant(split.HeldOut(s_newRota)), cut));
        }, cancellationToken: Token);
        Assert.True(folds.IsComplete);
        Assert.True(folds.Elpd < 0);

        // Without the function, the library cannot know how the predictor depends on the rows.
        Assert.Throws<InvalidOperationException>(() => model.LeaveOut(loo, 1));

        // Two labels cannot name three positions.
        var wrong = new Model();
        var two = new OrderedLogistic(0, wrong.Thresholds("cut", ["no", "yes"], new Normal(0, 1)));
        var error = Assert.Throws<ArgumentException>("training", () => loo.LeaveOut(1).Prepare(wrong, two, two));
        Assert.Contains("Use the same labels in the same order", error.Message, StringComparison.Ordinal);

        // The score holds positions. The same labels in the opposite order would give each position another answer.
        foreach (var (first, second, parameter) in ((bool, bool, string)[])
            [(false, true, "heldOut"), (true, false, "training"), (true, true, "training")])
        {
            var mixed = new Model();
            var cuts = new[] { s_labels, [.. s_labels.Reverse()] }.Select((labels, i) =>
                mixed.Thresholds($"cut{i}", labels, new Normal(0, 1), new HalfNormal(1))).ToArray();
            error = Assert.Throws<ArgumentException>(parameter, () => loo.LeaveOut(1).Prepare(mixed,
                new OrderedLogistic(0, cuts[first ? 1 : 0]), new OrderedLogistic(0, cuts[second ? 1 : 0])));
            Assert.Contains("'often', 'sometimes', 'never'", error.Message, StringComparison.Ordinal);
        }

        // Even without labels, a supplied position must have a corresponding answer.
        var values = new double[fit.Chains * fit.Draws * 10];
        model.LogLikelihood(fit, "tired", Token).AsTensorSpan().FlattenTo(values);
        var supplied = PointwiseLogLikelihood.FromValues(fit, "tired", LikelihoodKind.Probability,
            new ReadOnlyTensorSpan<double>(values, [fit.Chains, fit.Draws, 10]), [.. s_answers.Select(answer => (double)answer)]);
        var split = supplied.Loo(Token).LeaveOut(1);
        error = Assert.Throws<ArgumentException>("training", () => split.Prepare(wrong, two, two));
        Assert.Contains("position above 1", error.Message, StringComparison.Ordinal);

        // The two laws must still agree with each other when the supplied positions have no labels.
        var reversed = new Model();
        var trainCuts = reversed.Thresholds("train", s_labels, new Normal(0, 1), new HalfNormal(1));
        var testCuts = reversed.Thresholds("test", [.. s_labels.Reverse()], new Normal(0, 1), new HalfNormal(1));
        error = Assert.Throws<ArgumentException>("heldOut", () => split.Prepare(reversed,
            new OrderedLogistic(0, trainCuts), new OrderedLogistic(0, testCuts)));
        Assert.Contains("Use the same labels in the same order", error.Message, StringComparison.Ordinal);

        static Model Parts(out (OrderedLogistic Training, OrderedLogistic HeldOut) laws, int left)
        {
            var fresh = new Model();
            var cut = SmallThresholds(fresh, out var change);
            laws = (new(change * Expr.Constant([.. s_newRota.Where((_, row) => row != left)]), cut),
                new(change * s_newRota[left], cut));
            return fresh;
        }
    }

    // The two models have the same positions and different answers.
    [Fact]
    public void ScoresOfDifferentAnswersCannotBeCompared()
    {
        string[] labels = ["low", "middle", "high"];
        int[] positions = [0, 2, 1, 1, 0];
        var likelihoods = new[] { labels, [.. labels.Reverse()], labels }.Select(list =>
        {
            var model = new Model();
            var cut = model.Thresholds("cut", list, new Normal(0, 1), new HalfNormal(1));
            model.Observe("y", new OrderedLogistic(0, cut), new OrderedAnswers(list, [.. positions.Select(k => list[k])]));
            return model.LogLikelihood(model.Sample(Short, cancellationToken: Token), "y", Token);
        }).ToArray();
        var scores = Array.ConvertAll(likelihoods, likelihood => likelihood.Loo(Token));
        var error = Assert.Throws<ArgumentException>(() => ModelComparison.Compare(scores[0], scores[1]));
        Assert.Contains("labels of the ordered answers differ", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, ModelComparison.Compare(scores[0], scores[2]).ElpdDifference, 1e-12);

        // Put the unlabeled copy first, including in the stable sort by score.
        var copy = PointwiseLogLikelihood.FromValues(likelihoods[0].Source, "y", LikelihoodKind.Probability,
            likelihoods[0].AsTensorSpan(), [.. positions.Select(i => (double)i)]);
        var models = new Dictionary<string, PredictiveScore>
        {
            ["supplied"] = copy.Loo(Token),
            ["original"] = scores[0],
            ["same"] = scores[2],
        };
        Assert.Equal(3, ModelRanking.Create(models).Models.Count);
        models.Add("reversed", scores[1]);
        error = Assert.Throws<ArgumentException>("scores", () => ModelRanking.Create(models));
        Assert.Contains("labels of the ordered answers differ", error.Message, StringComparison.Ordinal);
        Assert.Contains("original", error.Message, StringComparison.Ordinal);
        Assert.Contains("reversed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelAveragingChecksAnswerLabelsWithinEachBatch()
    {
        var count = Candidate("a");
        var ordered = Candidate("b", "low", "high");
        var reversed = Candidate("c", "high", "low");
        var error = Assert.Throws<ArgumentException>(() =>
            ModelAverage.Predict([count, ordered, reversed], 256, 42, cancellationToken: Token));
        Assert.Contains("labels of the ordered answers differ", error.Message, StringComparison.Ordinal);

        static ModelCandidate Candidate(string name, params string[] labels)
        {
            var model = new Model();
            model.Parameter("x", new Normal(0, 1));
            if (labels.Length == 0)
            {
                model.Observe("y", new Poisson(1), Response.Poisson([0]));
            }
            else
            {
                var cut = model.Thresholds("cut", labels, new Normal(0, 1));
                model.Observe("y", new OrderedLogistic(0, cut), new OrderedAnswers(labels, [labels[0]]));
            }

            model.IdentifyObservations(new("y", ["today"], "answer", "baseline"));
            model.Outcome("next", new Poisson(1), 1);
            return new(name, 1, model.Compile(), 29, "identity", [new("next", ["tomorrow"], "answer", "today")]);
        }
    }

    // A simulated answer is a position, so a mixture needs the same labels in every model.
    [Fact]
    public void AMixtureOfSimulatedAnswersNeedsTheSameLabels()
    {
        ModelCandidate two = Candidate("a", "low", "high"), three = Candidate("b", "low", "middle", "high");
        ModelCandidate reversed = Candidate("c", "high", "low"), count = Candidate("0"), same = Candidate("d", "low", "high");
        foreach (var models in (ModelCandidate[][])[[two, three], [two, reversed], [count, two, reversed]])
        {
            var error = Assert.Throws<ArgumentException>(() => Mix(models));
            Assert.Contains("labels of the ordered answers differ", error.Message, StringComparison.Ordinal);
        }

        // An expected response has one probability for each answer, with its label.
        Assert.Throws<ArgumentException>(() => Mix([two, reversed], simulate: false));
        Assert.All(Mix([two, same]).Predictions!["next"].Draws(1), position => Assert.InRange(position, 0, 1));

        static ModelAverage Mix(ModelCandidate[] models, bool simulate = true) =>
            ModelAverage.Predict(models, 1024, 28, simulate, cancellationToken: Token);

        static ModelCandidate Candidate(string name, params string[] labels)
        {
            var model = new Model();
            model.Observe("reading", new Normal(model.Parameter("level", new Normal(0, 1)), 1), [0.3]);
            model.IdentifyObservations(new("reading", ["monday"], "cm", "baseline"));
            if (labels.Length == 0)
            {
                model.Outcome("next", new Poisson(1), 2);
            }
            else
            {
                var cut = model.Thresholds("cut", labels, new Normal(0, 1), new HalfNormal(1));
                model.Outcome("next", new OrderedLogistic(0, cut), 2);
            }

            return new(name, 1, model.Compile(), 29, "identity", [new("next", ["tuesday", "friday"], "answer", "monday")]);
        }
    }

    [Fact]
    public void ACheckRefusesAPositionWithoutAnAnswer()
    {
        string[] keys = ["ann", "ben"];
        var model = new Model();
        var cut = model.Thresholds("cut", ["low", "middle", "high"], new Normal(0, 1), new HalfNormal(1));
        model.Outcome("next", new OrderedLogistic(0, cut), 2);
        var draws = model.SamplePrior(20, 30, Token);
        var simulated = model.Simulate(draws, 31, Token);
        var target = new ObservationTarget("next", keys, "answer", "new people");
        foreach (var wrong in (double[])[3, -1, 0.5])
        {
            var error = Assert.Throws<ArgumentException>("observations", () =>
                PredictiveCheck.FromSimulations(target, [2, wrong], simulated, keys));
            Assert.Contains("from 0 to 2 at row 1", error.Message, StringComparison.Ordinal);
            Assert.Throws<ArgumentException>("observations", () => model.CheckSuppliedStatistics(draws, target, [2, wrong], keys, 31,
                values => values[0], cancellationToken: Token));
        }

        Assert.Equal([0.0, 2], PredictiveCheck.FromSimulations(target, [0, 2], simulated, keys).Observed.ToArray());
    }

    // Three people answer two questions. The average of a product of probabilities over the effect of each person must match a
    // sum over equally spaced points.
    [Fact]
    public void AnEffectOfEachPersonCanBeAveragedOut()
    {
        string[] names = ["a", "b", "a", "b", "c"];
        string[] rows = ["sleep", "sleep", "mood", "mood", "sleep"];
        int[] answers = [0, 2, 1, 3, 3];
        var people = GroupIndex.Create(Series.Create(names, name: "person"), levels: ["a", "b", "c"]);
        var questions = Questions(rows);
        var model = new Model();
        var spread = model.Parameter("spread", new HalfNormal(1));
        var effect = model.ParameterBy("effect", new Normal(0, spread), people);
        var cut = model.Thresholds("cut", s_four, new Normal(-1, 1), new HalfNormal(1), questions);
        model.Observe("y", new OrderedLogistic(effect[people], cut[questions]),
            new OrderedAnswers(s_four, [.. answers.Select(answer => s_four[answer])]));
        var fit = model.Sample(Short with { Draws = 20 }, cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "y", "effect", Token);
        Assert.Equal([0, 1, 2], terms.Units);
        var values = new double[fit.Chains * fit.Draws * 3];
        terms.AsTensorSpan().FlattenTo(values);
        var probabilities = new double[4];
        for (var draw = 0; draw < values.Length / 3; draw++)
        {
            double[] thresholds = [.. Enumerable.Range(0, 6).Select(k => fit["cut"].Draws(k)[draw])];
            var sd = fit["spread"].Draws()[draw];
            for (var person = 0; person < 3; person++)
            {
                double total = 0, weights = 0;
                for (var z = -10.0; z <= 10; z += 0.05)
                {
                    var product = 1.0;
                    for (var row = 0; row < 5; row++)
                    {
                        if (names[row] == people.Keys[person])
                        {
                            OrderedLogisticKernels.Probabilities(sd * z, thresholds.AsSpan(3 * questions.Codes[row], 3),
                                probabilities);
                            product *= probabilities[answers[row]];
                        }
                    }

                    var weight = Math.Exp(-z * z / 2);
                    weights += weight;
                    total += weight * product;
                }

                Assert.Equal(Math.Log(total / weights), values[(draw * 3) + person], 1e-8);
            }
        }
    }

    [Fact]
    public void SavedDrawsGiveTheSamePredictions()
    {
        static Model Build(GroupIndex questions, params string[] labels)
        {
            var model = new Model();
            var slope = model.Parameter("slope", new Normal(0, 1));
            var cut = model.Thresholds("cut", labels, new Normal(-1, 1), new HalfNormal(1), questions);
            model.Observe("y", new OrderedLogistic(slope * Expr.Constant([0.0, 1, 2, 3]), cut[questions]),
                new OrderedAnswers(labels, [labels[0], labels[1], labels[2], labels[1]]));
            return model;
        }

        string[] rows = ["mood", "sleep", "mood", "sleep"];
        var model = Build(Questions(rows), "never", "sometimes", "often");
        var fit = model.Sample(Short, cancellationToken: Token);
        var loaded = SavedPosteriorFiles.Reload(fit);
        SavedPosteriorFiles.AssertSame(fit, loaded);
        Assert.Equal("mood, sometimes|often", loaded["cut"].Dimension!.ElementLabel(3));

        // A program that starts from the file declares the same model again.
        var again = Build(Questions(rows), "never", "sometimes", "often");
        Assert.Equal(AllDraws(model.PredictExpectedResponse(fit, Token)["y"]),
            AllDraws(again.PredictExpectedResponse(loaded, Token)["y"]));
        Assert.Equal(AllDraws(model.Simulate(fit, 26, Token)["y"]), AllDraws(again.Simulate(loaded, 26, Token)["y"]));

        // The file names each threshold after the answers on both sides, so it notices another list of answers.
        foreach (var labels in (string[][])[["never", "rarely", "often"], ["often", "sometimes", "never"], ["rarely", "sometimes", "often"]])
        {
            Assert.Throws<ArgumentException>(() => Build(Questions(rows), labels).PredictExpectedResponse(loaded, Token));
        }
    }

    // Two answers have no gap, and the first threshold has no labels of its own. The last two pairs would have the same names
    // if a label could hold the mark between two answers without a backslash before it.
    [Fact]
    public void SavedDrawsNeedTheSameLabelsInTheSameOrder()
    {
        foreach (var (saved, declared) in ((string[], string[])[])
            [(["no", "yes"], ["yes", "no"]), (["no", "yes"], ["no", "maybe"]), (["low", "middle", "high"], ["high", "middle", "low"]),
                (["a|b", "c"], ["a", "b|c"]), ([@"a\", "b"], ["a", @"\b"])])
        {
            var loaded = SavedPosteriorFiles.Reload(Build(saved).Sample(Short, cancellationToken: Token));
            Assert.Equal(saved.Length, Build(saved).PredictExpectedResponse(loaded, Token)["next"].Length);
            var error = Assert.Throws<ArgumentException>(() => Build(declared).PredictExpectedResponse(loaded, Token));
            Assert.Contains("'cut'", error.Message, StringComparison.Ordinal);
        }

        static Model Build(string[] labels)
        {
            var model = new Model();
            var cut = model.Thresholds("cut", labels, new Normal(0, 1), new HalfNormal(1));
            model.Outcome("next", new OrderedLogistic(0, cut), 1);
            return model;
        }
    }

    [Fact]
    public void AScopeAddsItsNameToEveryPart()
    {
        var model = new Model();
        var scope = model.Scope("diary");
        var cut = scope.Thresholds("cut", ["no", "maybe", "yes"], new Normal(0, 1), new HalfNormal(1));
        scope.Observe("y", new OrderedLogistic(0, cut), new OrderedAnswers(["no", "maybe", "yes"], ["maybe", "yes"]));
        scope.Outcome("next", new OrderedLogistic(1, cut), 3);
        var draws = model.SamplePrior(2, 27, Token);
        Assert.Equal(["diary.cut.first", "diary.cut.gaps", "diary.cut"], draws.Variables.Select(variable => variable.Name));
        Assert.Equal(9, model.PredictExpectedResponse(draws, Token)["diary.next"].Length);
    }

    [Fact]
    public void AnswersAndRowsMustFitTheDistribution()
    {
        var model = new Model();
        var cut = model.Thresholds("cut", ["low", "middle", "high"], new Normal(0, 1), new HalfNormal(1));
        var law = new OrderedLogistic(Expr.Constant([1.0, 2]), cut);
        Assert.Throws<ArgumentNullException>("thresholds", () => new OrderedLogistic(0, null!));
        Assert.Throws<ArgumentOutOfRangeException>("predictor", () => new OrderedLogistic(double.NaN, cut));
        Assert.Throws<ArgumentNullException>("distribution", () => model.Observe("y", null!, new OrderedAnswers(["a", "b"], ["a"])));
        Assert.Throws<ArgumentNullException>("answers", () => model.Observe("y", law, null!));
        Assert.Throws<ArgumentNullException>("answers", () => law.LogProbabilities(null!));

        // The same labels in the opposite order would turn the sign of every slope without another error.
        foreach (var labels in (string[][])[["high", "middle", "low"], ["low", "middle"], ["low", "Middle", "high"]])
        {
            var answers = new OrderedAnswers(labels, ["low", "low"]);
            var error = Assert.Throws<ArgumentException>("answers", () => model.Observe("y", law, answers));
            Assert.Contains("Use the same labels in the same order", error.Message, StringComparison.Ordinal);
            Assert.Throws<ArgumentException>("answers", () => law.LogProbabilities(answers));
        }

        Assert.Throws<ArgumentException>("distribution", () =>
            model.Observe("y", law, new OrderedAnswers(["low", "middle", "high"], ["low", "low", "high"])));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("y", law, 3));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => model.Outcome("y", law, 0));

        var other = new Model();
        Assert.Throws<ArgumentException>("distribution", () => other.Outcome("y", law, 2));
        Assert.Throws<ArgumentException>("distribution", () =>
            other.Observe("y", law, new OrderedAnswers(["low", "middle", "high"], ["low", "high"])));
        Assert.Throws<ArgumentException>("thresholds", () => new OrderedLogistic(other.Parameter("x", new Normal(0, 1)), cut));

        // Nothing above took the name.
        model.Observe("y", law, new OrderedAnswers(["low", "middle", "high"], ["low", "high"]));
    }

    // Terms that the caller adds up give the same density as an outcome.
    [Fact]
    public void LogProbabilitiesCanBePartOfAnotherDensity()
    {
        double[] position = [-0.3, 0.4];
        var answers = new OrderedAnswers(["low", "middle", "high"], ["low", "middle", "high", "middle"]);
        var expected = Build((model, law) => model.Observe("y", law, answers));
        var actual = Build((model, law) => model.AddLogDensity(Sum(law.LogProbabilities(answers))));
        Assert.Equal(expected, actual);

        double[] Build(Action<Model, OrderedLogistic> observe)
        {
            var model = new Model();
            observe(model, new(0.7, model.Thresholds("cut", answers.Labels, new Normal(0, 1), new HalfNormal(1))));
            return Density.Evaluate(model, position);
        }
    }

    private static readonly string[] s_labels = ["never", "sometimes", "often"];
    private static readonly double[] s_newRota = [0, 0, 0, 0, 0, 1, 1, 1, 1, 1];
    private static readonly int[] s_answers =
        [.. new[] { "old", "new" }.SelectMany(name => s_data.GetProperty("posterior").GetProperty(name)
            .Deserialize<string[]>()!).Select(answer => Array.IndexOf(s_labels, answer))];

    private static ThresholdsExpr SmallThresholds(Model model, out Expr change)
    {
        change = model.Parameter("change", new Normal(0, 1));
        return model.Thresholds("cut", s_labels, new Normal(-1, 1.5), new HalfNormal(2));
    }

    private static OrderedLogistic SmallLaw(Model model, double[] after)
    {
        var cut = SmallThresholds(model, out var change);
        return new(change * Expr.Constant(after), cut);
    }

    private static Model SmallModel()
    {
        var model = new Model();
        var law = SmallLaw(model, s_newRota);
        model.Observe("tired", law, new OrderedAnswers(s_labels, [.. s_answers.Select(answer => s_labels[answer])]));
        return model;
    }

    // The same quantities as in ordered_logistic.py.
    private static (string Name, double Value)[] Quantities(double change, double first, double gap)
    {
        var second = first + gap;
        return
        [
            ("change", change), ("change^2", change * change), ("first", first), ("first^2", first * first),
            ("second", second), ("second^2", second * second), ("gap", gap), ("gap^2", gap * gap),
            ("oftenOld", 1 / (1 + Math.Exp(second))), ("oftenNew", 1 / (1 + Math.Exp(second - change))),
            ("neverOld", 1 / (1 + Math.Exp(-first))),
        ];
    }

    private static void AssertClose(double[] expected, double[] actual, double relative)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.True(Math.Abs(actual[i] - expected[i]) <= relative * Math.Abs(expected[i]),
                $"Value {i} is {actual[i]:R}, not {expected[i]:R}.");
        }
    }
}
