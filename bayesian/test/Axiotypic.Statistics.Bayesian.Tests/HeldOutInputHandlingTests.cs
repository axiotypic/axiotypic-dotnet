// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class HeldOutInputHandlingTests
{
    private const string RowDependent =
        "Rebuild row-dependent inputs, learned transforms and custom likelihoods on training rows explicitly.";
    private const string CustomFactor =
        "AddLogDensity can depend on the omitted response. Rebuild the training factors explicitly.";
    private const string SecondResponse =
        "Automatic deletion requires one observation factor. Another factor could use the same response.";
    private const string JointProcess =
        "A joint Gaussian process observation cannot be deleted one row at a time.";
    private const string SeveralValues = "Validation requires a scalar response per row.";
    private const string KeptInputs =
        "Each fit kept the priors and inputs of the full model and left out only the likelihood of its held-out rows.";

    private static readonly double[] s_x = [-2, -1, 0, 1, 2, 3];
    private static readonly double[] s_y = [-1.2, -0.4, 0.3, 0.2, 1.4, 3.1];

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Short => new(7300) { Chains = 2, Warmup = 100, Draws = 100 };
    private static SamplingCheckOptions SchedulingLimits => new(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);

    private static Model Line(double[] y)
    {
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 2));
        var b = model.Parameter("b", new Normal(0, 2));
        model.Observe("y", new Normal(a + (b * s_x), 1), y);
        return model;
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void SixHeldOutScoresOfALineMatchTheirExactValues()
    {
        // Given five rows, a and b are bivariate normal, so the sixth response has a normal distribution. Its log density at
        // the held-out value comes from the matrix formulas for that distribution.
        double[] exact = [-1.2883, -1.1067, -1.0224, -1.3447, -1.1506, -1.7198];
        var options = new NutsOptions(1650) { Chains = 4, Warmup = 1000, Draws = 10_000 };
        var report = Line(s_y).CrossValidate("y", [0, 1, 2, 3, 4, 5], options, HeldOutInputHandling.KeepAsFitted, workers: 2,
            cancellationToken: Token);
        Assert.True(report.IsComplete);
        for (var i = 0; i < exact.Length; i++)
        {
            Assert.Equal(exact[i], report.Pointwise[i].Elpd!.Value, 0.01);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Tier", "Slow")]
    public void GroupScoresAgreeWithAModelBuiltAgainFromItsTrainingRows(bool wholeGroups)
    {
        double[] x = [0.5, -1, 1.5, 0, 1, -0.5, 2, 0.3, -1.2, 0.8, 1.1, -0.7];
        double[] y = [1.9, 0.6, 2.8, -0.7, 0.4, -1.1, 2.2, 0.9, -0.5, 0.1, 0.6, -1.3];
        int[] groups = [0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3];
        int[] folds = wholeGroups ? groups : [0, 1, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2];
        var units = wholeGroups ? groups : null;
        const int Repeats = 6;
        var kept = new List<double[]>();
        var rebuilt = new List<double[]>();
        for (var repeat = 0; repeat < Repeats; repeat++)
        {
            // Different streams make the two sets of scores independent.
            var model = new Model();
            model.Observe("y", Law(model, x, groups), y);
            var options = new NutsOptions(16_500 + (100 * (ulong)repeat))
            {
                Chains = 2,
                Warmup = 300,
                Draws = 400,
                TargetAcceptance = 0.9,
            };
            kept.Add(Scores(model.CrossValidate("y", folds, options, HeldOutInputHandling.KeepAsFitted, units, workers: 2,
                checks: SchedulingLimits, cancellationToken: Token)));
            rebuilt.Add(Scores(model.CrossValidate("y", folds, options with { Seed = options.Seed + 50 }, units, split =>
            {
                var training = new Model();
                var parameters = Declare(training);
                return split.Prepare(training, Response(parameters, split.Training(x), split.Training(groups)),
                    Response(parameters, split.HeldOut(x), split.HeldOut(groups)));
            }, workers: 2, checks: SchedulingLimits, cancellationToken: Token)));
        }

        for (var unit = 0; unit < kept[0].Length; unit++)
        {
            var (first, firstVariance) = Summarize(kept, unit);
            var (second, secondVariance) = Summarize(rebuilt, unit);
            Assert.Equal(first, second, 4 * Math.Sqrt((firstVariance + secondVariance) / Repeats));
        }

        static double[] Scores(CrossValidationReport report)
        {
            Assert.True(report.IsComplete, string.Join(' ', report.Attempts.Select(a => a.Failure?.Message ?? a.Check?.ToString())));
            return [.. report.Pointwise.Select(unit => unit.Elpd!.Value)];
        }

        static (double Mean, double Variance) Summarize(List<double[]> scores, int unit)
        {
            var mean = scores.Average(run => run[unit]);
            return (mean, scores.Sum(run => (run[unit] - mean) * (run[unit] - mean)) / (scores.Count - 1));
        }

        static (Expr A, Expr B, Expr Effects) Declare(Model model) => (model.Parameter("a", new Normal(0, 1)),
            model.Parameter("b", new Normal(0, 1)),
            model.Parameter("tau", new LogNormal(0, 0.4)) * model.Parameter("z", new Normal(0, 1), new Dimension("group", 4)));

        static Normal Response((Expr A, Expr B, Expr Effects) parameters, double[] x, int[] groups) =>
            new(parameters.A + (parameters.B * x) + parameters.Effects[groups], 0.8);

        static Normal Law(Model model, double[] x, int[] groups) => Response(Declare(model), x, groups);
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("custom distribution")]
    [InlineData("custom function")]
    [InlineData("log likelihoods")]
    [InlineData("successes")]
    [InlineData("count ranges")]
    [InlineData("custom counts")]
    [InlineData("censored values")]
    [InlineData("truncated values")]
    [InlineData("ordered answers")]
    [InlineData("several categories")]
    [InlineData("regression")]
    public void EachLikelihoodScoresLikeAModelBuiltAgainFromItsTrainingRows(string likelihood)
    {
        // Row 3 and row 6 are in fold 0, and share a score.
        double[] x = [-1.5, -0.8, -0.2, 0.1, 0.6, 1.2, 1.7, 2.1];
        double[] y = [-0.9, -1.2, 0.4, 0.8, 0.5, 1.9, 1.1, 2.6];
        double[] scales = [0.5, 0.7, 1, 0.8, 0.6, 1.2, 0.9, 1.1];
        int[] counts = [0, 1, 0, 2, 1, 4, 3, 6];
        int[] upper = [1, 1, 2, 2, 3, 4, 9, 8];
        int[] trials = [3, 5, 2, 6, 4, 5, 7, 8];
        int[] folds = [0, 1, 2, 0, 1, 2, 0, 1];
        int[] units = [10, 11, 12, 13, 14, 15, 13, 17];
        double[] exposure = [1, 2, 0.5, 1.5, 1, 1, 2, 3];
        int[] answers = [0, 1, 0, 2, 1, 2, 1, 2];
        // Every fit has a report that is not exact.
        ValueRange[] reports = [new(-0.9), ValueRange.Above(-1.2), new(0.1, 0.4), new(0.8), ValueRange.Below(0.5), new(1.9),
            ValueRange.Above(1.1), new(2, 2.6)];
        double[] limits = [-2, -1.5, 0, 0.5, -1, 0, 1, -0.5];
        // Every fit has a row of each question. Otherwise the two calculations round differently.
        string[] questions = ["a", "b", "c", "b", "c", "a", "c", "a"];

        var model = new Model();
        var line = Line(model, x);
        switch (likelihood)
        {
            case "normal":
                model.Observe("y", new Normal(line, Expr.Constant(scales)), y);
                break;
            case "custom distribution":
                model.Observe("y", LogisticResponse(line, scales), y);
                break;
            case "custom function":
                model.Observe("y", new Normal(Bend(line), Expr.Constant(scales)), y);
                break;
            case "log likelihoods":
                model.ObserveLogLikelihoods("y", new Normal(line, Expr.Constant(scales)).LogDensities(y), LikelihoodKind.Density, y);
                break;
            case "successes":
                model.Observe("y", new Binomial(Functions.Logistic(line)), Response.Binomial(counts, trials));
                break;
            case "count ranges":
                model.Observe("y", new Poisson(Functions.Exp(line)), Ranges(counts, upper));
                break;
            case "custom counts":
                model.Observe("y", CustomPoisson(Functions.Exp(line)), Response.Poisson(counts));
                break;
            case "censored values":
                model.Observe("y", new Normal(line, 1), reports);
                break;
            case "truncated values":
                model.Observe("y", Truncated.ByRow(new Normal(line, 1), limits), reports);
                break;
            case "ordered answers":
                model.Observe("y", Answers(model, line, Questions(questions), questions), Labeled(answers));
                break;
            case "several categories":
                model = new Model();
                model.ObserveLogLikelihoods("y", Categories(Functions.Logistic(model.Parameter("a", new Normal(0, 1))), counts),
                    LikelihoodKind.Probability, Array.ConvertAll(counts, count => (double)count));
                break;
            case "regression":
                model = new Model();
                var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
                model.Observe("y", new RegressionSpec(design, Response.Poisson(counts), Link.Log, Offset.LogExposure(exposure)),
                    model.Coefficients("beta", design.Schema, new Normal(0, 1)));
                break;
        }

        // The same streams give the same draws up to rounding, so the scores need no allowance for sampling error.
        var kept = model.CrossValidate("y", folds, Short, HeldOutInputHandling.KeepAsFitted, units, checks: SchedulingLimits,
            cancellationToken: Token);
        var rebuilt = model.CrossValidate("y", folds, Short, units, Rebuild, checks: SchedulingLimits, cancellationToken: Token);
        Assert.True(kept.IsComplete, kept.Attempts.Select(a => a.Failure?.Message).FirstOrDefault(m => m is not null));
        Assert.True(rebuilt.IsComplete);
        Assert.Equal(rebuilt.Pointwise.Select(unit => unit.Unit), kept.Pointwise.Select(unit => unit.Unit));
        for (var i = 0; i < kept.Pointwise.Count; i++)
        {
            Assert.Equal(rebuilt.Pointwise[i].Elpd!.Value, kept.Pointwise[i].Elpd!.Value, 1e-8);
        }

        ValidationModel Rebuild(ValidationSplit split)
        {
            var training = new Model();
            if (likelihood == "regression")
            {
                var beta = training.Parameter("beta", new Normal(0, 1), new Dimension("coefficient", 2));
                return split.Prepare(training, Rate(split.Training(x), split.Training(exposure)),
                    Rate(split.HeldOut(x), split.HeldOut(exposure)));

                Poisson Rate(double[] x, double[] exposure) => new(Functions.Exp(
                    beta[0] + (beta[1] * x) + Array.ConvertAll(exposure, Math.Log)));
            }

            var a = training.Parameter("a", new Normal(0, 1));
            if (likelihood == "several categories")
            {
                var law = new CustomCountDistribution("Categories", [Functions.Logistic(a)],
                    (response, inputs) => Categories(inputs[0], [.. response.Counts]));
                return split.Prepare(training, law, law);
            }

            var b = training.Parameter("b", new Normal(0, 1));
            var line = a + (b * split.Training(x));
            var future = a + (b * split.HeldOut(x));
            if (likelihood == "ordered answers")
            {
                var index = Questions(questions);
                var cuts = training.Thresholds("cuts", s_answers, new Normal(-1, 1), new HalfNormal(1), index);
                return split.Prepare(training, new OrderedLogistic(line, cuts[index.Map(split.Training(questions))]),
                    new OrderedLogistic(future, cuts[index.Map(split.HeldOut(questions))]));
            }

            return likelihood switch
            {
                "custom distribution" => split.Prepare(training, LogisticResponse(line, split.Training(scales)),
                    LogisticResponse(future, split.HeldOut(scales))),
                "custom function" => split.Prepare(training, new Normal(Bend(line), Expr.Constant(split.Training(scales))),
                    new Normal(Bend(future), Expr.Constant(split.HeldOut(scales)))),
                "successes" => split.Prepare(training, new Binomial(Functions.Logistic(line)),
                    new Binomial(Functions.Logistic(future))),
                "censored values" => split.Prepare(training, new Normal(line, 1), new Normal(future, 1)),
                "truncated values" => split.Prepare(training, Truncated.ByRow(new Normal(line, 1), split.Training(limits)),
                    Truncated.ByRow(new Normal(future, 1), split.HeldOut(limits))),
                "count ranges" => split.Prepare(training, new Poisson(Functions.Exp(line)), new Poisson(Functions.Exp(future))),
                "custom counts" => split.Prepare(training, CustomPoisson(Functions.Exp(line)),
                    CustomPoisson(Functions.Exp(future))),
                _ => split.Prepare(training, new Normal(line, Expr.Constant(split.Training(scales))), new Normal(future, Expr.Constant(split.HeldOut(scales)))),
            };
        }

        // Eight trials per row, with one probability for all rows. The first count decides the second.
        static Expr Categories(Expr share, int[] counts) => new Multinomial(Functions.Concat(share, 1 - share))
            .LogProbabilities(Response.Multinomial([.. counts.Select(count => (int[])[count, 8 - count])]));

        static Expr Line(Model model, double[] x) =>
            model.Parameter("a", new Normal(0, 1)) + (model.Parameter("b", new Normal(0, 1)) * x);

        static CountRange[] Ranges(int[] lower, int[] upper) => [.. lower.Zip(upper, (low, high) => new CountRange(low, high))];
    }

    private static Expr Bend(Expr line) => Functions.Custom("bend", [line], line.Length,
        (inputs, result, _) =>
        {
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = Math.Tanh(inputs[0][i]);
            }
        },
        (_, result, slopes, derivatives, _) =>
        {
            for (var i = 0; i < result.Length; i++)
            {
                derivatives[0][i] += slopes[i] * (1 - (result[i] * result[i]));
            }
        });

    private static readonly string[] s_answers = ["never", "sometimes", "often"];

    private static OrderedAnswers Labeled(int[] positions) => new(s_answers, Array.ConvertAll(positions, k => s_answers[k]));

    private static GroupIndex<string> Questions(string[] rows) =>
        GroupIndex.Create(Series.Create(rows, name: "question"), levels: ["a", "b", "c"]);

    // Each question has thresholds of its own.
    private static OrderedLogistic Answers(Model model, Expr predictor, GroupIndex<string> questions, string[] rows) =>
        new(predictor, model.Thresholds("cuts", s_answers, new Normal(-1, 1), new HalfNormal(1), questions)[questions.Map(rows)]);

    private static CustomDistribution LogisticResponse(Expr center, double[] scales) =>
        new("Logistic", DistributionSupport.Real, [center, Expr.Constant(scales)], (value, inputs) =>
        {
            var z = (value - inputs[0]) / inputs[1];
            return Functions.LogLogistic(z) + Functions.LogLogistic(-z) - Functions.Log(inputs[1]);
        });

    private static CustomCountDistribution CustomPoisson(Expr rate) =>
        new("Counts", [rate], (counts, inputs) => new Poisson(inputs[0]).LogProbabilities(counts),
            (inputs, rng) => rng.NextPoisson(inputs[0]), rate);

    // Each model breaks one rule of automatic deletion.
    private static Model Refused(string reason)
    {
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 1));
        switch (reason)
        {
            case "input":
                model.Observe("y", new Normal(a * [1, 2, 3], 1), [0.1, 0.4, 0.2]);
                break;
            case "custom function":
                // The model cannot see that this shift is the mean of the responses.
                const double Shift = 0.7 / 3;
                model.Observe("y", new Normal(Functions.Custom("shift", [a], 1,
                    (inputs, result, _) => result[0] = inputs[0][0] + Shift,
                    (_, _, slopes, derivatives, _) => derivatives[0][0] += slopes[0]), 1), [0.1, 0.4, 0.2]);
                break;
            case "custom distribution":
                model.Observe("y", LogisticResponse(a, [1]), [0.1, 0.4, 0.2]);
                break;
            case "custom counts":
                model.Observe("y", CustomPoisson(Functions.Exp(a)), Response.Poisson([1, 0, 2]));
                break;
            case "log likelihoods":
                model.ObserveLogLikelihoods("y", new Normal(a, 1).LogDensities([0.1, 0.4, 0.2]), LikelihoodKind.Density,
                    [0.1, 0.4, 0.2]);
                break;
            case "factor":
                model.Observe("y", new Normal(a, 1), [0.1, 0.4, 0.2]);
                model.AddLogDensity(-0.5 * a * a);
                break;
            case "second response":
                model.Observe("y", new Normal(a, 1), [0.1, 0.4, 0.2]);
                model.Observe("other", new Normal(a, 1), [0.3, 0.1, -0.2]);
                break;
            case "process":
                model.ObserveGaussianProcess("y", [0, 1, 2], [0.1, 0.4, 0.2], 1, Functions.Exp(a), 1);
                break;
            case "vectors":
                model.Observe("y", MultivariateNormal.FromFactors(a, [[0.5], [0.5]], 1),
                    new System.Numerics.Tensors.ReadOnlyTensorSpan<double>([0.1, 0.4, 0.2, 0.3, 0.1, 0], [3, 2]));
                break;
            case "categories":
                model.Observe("y", new DirichletMultinomial(Functions.Exp(a), 1), Response.Multinomial([[1, 2], [3, 0], [1, 1]]));
                break;
            case "multinomial":
                model.Observe("y", new Multinomial(model.Proportions("shares", new Dirichlet(1, 1))),
                    Response.Multinomial([[1, 2], [3, 0], [1, 1]]));
                break;
        }

        return model;
    }

    [Theory]
    [InlineData("input", RowDependent)]
    [InlineData("custom function", RowDependent)]
    [InlineData("custom distribution", RowDependent)]
    [InlineData("custom counts", RowDependent)]
    [InlineData("log likelihoods", RowDependent)]
    [InlineData("factor", CustomFactor)]
    [InlineData("second response", SecondResponse)]
    [InlineData("process", JointProcess, SeveralValues)]
    [InlineData("vectors", RowDependent, SeveralValues)]
    [InlineData("categories", RowDependent, SeveralValues)]
    [InlineData("multinomial", RowDependent, SeveralValues)]
    public void WithoutTheChoiceEveryModelIsRefusedAsBefore(string reason, string message, string? folds = null)
    {
        var model = Refused(reason);
        foreach (var error in new[]
        {
            Assert.Throws<InvalidOperationException>(() => model.CrossValidate("y", [0, 1, 2], Short, cancellationToken: Token)),
            Assert.Throws<InvalidOperationException>(() => model.CrossValidate("y", [0, 1, 2], Short, HeldOutInputHandling.Refuse,
                cancellationToken: Token)),
        })
        {
            Assert.Equal(folds ?? message, error.Message);
        }

        // Such a score exists only if the likelihood has several terms.
        var score = reason == "process" ? Score(Refused("input")) : Score(model);
        foreach (var error in new[]
        {
            Assert.Throws<InvalidOperationException>(() => model.LeaveOut(score, 1)),
            Assert.Throws<InvalidOperationException>(() => model.LeaveOut(score, 1, HeldOutInputHandling.Refuse)),
            Assert.Throws<InvalidOperationException>(() => model.RefitFlagged(score, Short, cancellationToken: Token)),
            Assert.Throws<InvalidOperationException>(() => model.RefitFlagged(score, Short, HeldOutInputHandling.Refuse,
                cancellationToken: Token)),
        })
        {
            Assert.Equal(message, error.Message);
        }
    }

    [Theory]
    [InlineData("factor", CustomFactor)]
    [InlineData("second response", SecondResponse)]
    [InlineData("process", JointProcess)]
    [InlineData("vectors", SeveralValues)]
    [InlineData("categories", SeveralValues)]
    [InlineData("multinomial", SeveralValues)]
    public void TheChoiceStillRefusesResponsesThatItCannotSeparate(string reason, string message)
    {
        var model = Refused(reason);
        var score = reason == "process" ? Score(Refused("input")) : Score(model);
        const HeldOutInputHandling Keep = HeldOutInputHandling.KeepAsFitted;
        foreach (var error in new[]
        {
            Assert.Throws<InvalidOperationException>(() => model.CrossValidate("y", [0, 1, 2], Short, Keep, cancellationToken: Token)),
            Assert.Throws<InvalidOperationException>(() => model.LeaveOut(score, 1, Keep)),
            Assert.Throws<InvalidOperationException>(() => model.RefitFlagged(score, Short, Keep, cancellationToken: Token)),
        })
        {
            Assert.Equal(message, error.Message);
        }
    }

    [Theory]
    [InlineData("input")]
    [InlineData("custom distribution")]
    [InlineData("custom counts")]
    [InlineData("log likelihoods")]
    public void TheChoiceAcceptsTheModelsThatOnlyTheInputsRuledOut(string reason)
    {
        var model = Refused(reason);
        var refit = model.LeaveOut(Score(model), 1, HeldOutInputHandling.KeepAsFitted);
        var fit = refit.Training.Sample(Short, cancellationToken: Token);
        Assert.Equal(2, refit.Training.LogLikelihood(fit, "y", Token).Units.Count);
        Assert.True(double.IsFinite(refit.LogPredictiveDensity(fit, Token)));
    }

    private static PredictiveScore Score(Model model)
    {
        var fit = model.Sample(Short, cancellationToken: Token);
        return model.LogLikelihood(fit, "y", Token).Loo(Token);
    }

    [Theory]
    [InlineData("group", "a[2]")]
    [InlineData("slope of a group", "a[2]")]
    [InlineData("shift", "a")]
    [InlineData("column", "a[1]")]
    public void ARowThatAloneUsesAParameterWithoutAPriorStopsItsFit(string use, string name)
    {
        // Rows 4 and 5 are the only ones of group 2, and the only ones with an indicator.
        int[] groups = [0, 0, 1, 1, 2, 2];
        double[] indicator = [0, 0, 0, 0, 1, 1];
        var model = new Model();
        var level = model.Parameter("level", new Normal(0, 2));
        var mean = use switch
        {
            "group" => level + model.FreeParameter("a", new Dimension("group", 3))[groups],
            // The other groups have a treated row in each fold, and group 2 also has a row without the treatment.
            "slope of a group" => level + (model.FreeParameter("a", new Dimension("group", 3))[(int[])[0, 0, 1, 1, 2, 2]]
                * [1.0, 1, 1, 1, 0, 1]),
            "shift" => level + (model.FreeParameter("a") * indicator),
            _ => level + Functions.Dot(new System.Numerics.Tensors.ReadOnlyTensorSpan<double>(
                [1, 0, 2, 0, 1, 0, 3, 0, 1, 1, 2, 1], [6, 2]), model.FreeParameter("a", new Dimension("column", 2))),
        };
        model.Observe("y", new Normal(mean, 1), [0.3, -0.2, 1.1, 0.7, -0.6, 0.1]);

        // The other fits can use every parameter.
        var folds = use == "slope of a group" ? new[] { 0, 1, 0, 1, 0, 7 } : [0, 1, 0, 1, 7, 7];
        var report = model.CrossValidate("y", folds, Short, HeldOutInputHandling.KeepAsFitted, checks: SchedulingLimits,
            cancellationToken: Token);
        Assert.Equal([RefitStatus.Succeeded, RefitStatus.Succeeded, RefitStatus.Failed], report.Attempts.Select(a => a.Status));
        var error = Assert.IsType<InvalidOperationException>(report.Attempts[2].Failure);
        Assert.StartsWith($"The training rows leave '{name}' unused, and it has no prior.", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a lookup of zeros", "b")]
    [InlineData("a product with zeros", "b")]
    [InlineData("zeros divided by it", "b")]
    [InlineData("no trials", "x[1]")]
    [InlineData("no trials, from log odds", "x[1]")]
    [InlineData("no trials, from a normal quantile", "x[1]")]
    [InlineData("no trials, from a log", "x[1]")]
    [InlineData("no trials, from a complementary log-log", "x[1]")]
    [InlineData("no trials, from the complement of a complementary log-log", "x[1]")]
    [InlineData("no trials, beta-binomial", "x[1]")]
    [InlineData("no trials, several categories", "x")]
    [InlineData("a range of every value", "x[1]")]
    [InlineData("a range of every value above a limit", "x[1]")]
    [InlineData("a running total", "x[2]")]
    public void TrainingRowsThatPutNoLimitOnAParameterDoNotCountAsAUse(string use, string name)
    {
        // Only the last row says anything about the parameter. The other rows read it, but have the same density for each
        // of its values.
        var model = new Model();
        var last = 3;
        if (use == "a running total")
        {
            last = 2;
            var steps = model.FreeParameter("x", new Dimension("step", 3));
            model.Observe("y", new Normal(Functions.CumulativeSum(steps), 1), [0.3, -0.2, 1.1]);
        }
        else if (name == "x")
        {
            // Category counts can only come through their log probabilities, with one number to describe each row.
            var share = 0.9 * Functions.Logistic(model.FreeParameter("x"));
            var law = new Multinomial(Functions.Concat(share, 1 - share));
            model.ObserveLogLikelihoods("y", law.LogProbabilities(Response.Multinomial([[0, 0], [0, 0], [0, 0], [1, 2]])),
                LikelihoodKind.Probability, [0, 0, 0, 1]);
        }
        else if (name == "b")
        {
            var b = model.FreeParameter("b");
            var level = model.Parameter("level", new Normal(0, 1));
            var slope = use switch
            {
                "a lookup of zeros" => b * Expr.Constant([0, 1])[(int[])[0, 0, 0, 1]],
                "a product with zeros" => b * (level * Functions.Concat(Expr.Constant([0, 0]), -Expr.Constant([0, 1]))),
                _ => Expr.Constant([0, 0, 0, 1]) / Functions.Exp(b),
            };
            model.Observe("y", new Normal(level + slope, 1), [0.3, -0.2, 1.1, 0.7]);
        }
        else
        {
            var x = model.FreeParameter("x", new Dimension("group", 2))[(int[])[0, 0, 1, 1]];
            var hasLimit = use == "a range of every value above a limit";
            if (hasLimit || use == "a range of every value")
            {
                // Someone who leaves a study as soon as they join it says nothing about the time to an event.
                RealDistribution time = new Weibull(2, Functions.Exp(x));
                model.Observe("y", hasLimit ? Truncated.ByRow(time, [0.5, 0.5, 1, 0.5]) : time,
                    [new(1), ValueRange.Above(2), ValueRange.Above(hasLimit ? 1 : 0), new(0.7)]);
                Check();
                return;
            }

            SuccessDistribution law = use switch
            {
                "no trials" => new Binomial(Functions.Logistic(x) * 0.9),
                "no trials, from log odds" => new Binomial(Functions.Logistic(x)),
                "no trials, from a normal quantile" => new Binomial(Functions.Phi(x)),
                "no trials, from a log" => new Binomial(Functions.Exp(-Functions.Exp(x))),
                "no trials, from a complementary log-log" => new Binomial(Functions.InverseCloglog(x)),
                "no trials, from the complement of a complementary log-log" => new Binomial(1 - Functions.InverseCloglog(x)),
                _ => new BetaBinomial(Functions.Exp(x), 2),
            };
            model.Observe("y", law, Response.Binomial([1, 2, 0, 2], [4, 4, 0, 4]));
        }

        Check();

        void Check()
        {
            var score = Score(model);
            var error = Assert.Throws<InvalidOperationException>(() => model.LeaveOut(score, last, HeldOutInputHandling.KeepAsFitted));
            Assert.StartsWith($"The training rows leave '{name}' unused, and it has no prior.", error.Message, StringComparison.Ordinal);

            // If the last row stays, the parameter has a use.
            Assert.NotNull(model.LeaveOut(score, 0, HeldOutInputHandling.KeepAsFitted));
        }
    }

    [Fact]
    public void TheRowsThatStayKeepTheirReportsAndLimits()
    {
        double[] lower = [0, 5, 10, 15];
        var model = new Model();
        var center = model.Parameter("center", new Normal(0, 1));
        model.Observe("y", Truncated.ByRow(new Normal(center + (Expr)Expr.Constant(lower), 1), lower),
            [new(0.5), ValueRange.Above(6), new(10.2), new(15.1)]);
        var score = Score(model);

        // Without the second row, every report is exact.
        foreach (var (unit, kind) in new[] { (0, LikelihoodKind.Censored), (1, LikelihoodKind.Density) })
        {
            var training = model.LeaveOut(score, unit, HeldOutInputHandling.KeepAsFitted).Training;
            var fit = training.Sample(Short, cancellationToken: Token);
            Assert.Equal(kind, training.LogLikelihood(fit, "y", Token).Kind);
            var simulated = training.Simulate(fit, 7, Token)["y"];
            var expected = training.PredictExpectedResponse(fit, Token)["y"];
            double[] stay = [.. lower.Where((_, row) => row != unit)];
            for (var row = 0; row < stay.Length; row++)
            {
                // Each limit is five above the last, so a value between them belongs to one row.
                Assert.All(simulated.Draws(row), value => Assert.InRange(value, stay[row], stay[row] + 5));
                Assert.All(expected.Draws(row), value => Assert.InRange(value, stay[row], stay[row] + 5));
            }
        }
    }

    [Fact]
    public void ASavedPredictorFromTheTrainingRowsAgreesWithTheirMeans()
    {
        double[] x = [-1.5, -0.8, 0.1, 0.6, 1.2];
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
        var model = new Model();
        model.Observe("y", new RegressionSpec(design, Response.Poisson([0, 1, 1, 2, 4]), Link.Log),
            model.Coefficients("beta", design.Schema, new Normal(0, 1)));
        var training = model.LeaveOut(Score(model), 2, HeldOutInputHandling.KeepAsFitted).Training;
        var fit = training.Sample(Short, cancellationToken: Token);
        var expected = training.PredictExpectedResponse(fit, Token)["y"];
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([-1.5, -0.8, 0.6, 1.2], name: "x")];
        var means = training.ToPredictor(fit, "y", new PredictorOptions { UseDoublePrecision = true }, Token).Predict(rows);
        Assert.Equal(4, expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            Assert.Equal(expected.Draws(row).Average(), means[row], 1e-10);
        }
    }

    [Fact]
    public void APriorThatReadsAFreeParameterIsAUseOfIt()
    {
        var model = new Model();
        var center = model.FreeParameter("center");
        var effects = model.Parameter("effects", new Normal(center, 1), new Dimension("group", 3));
        model.Observe("y", new Normal(effects[(int[])[0, 1, 2, 2]], 1), [0.3, -0.2, 1.1, 0.7]);
        var report = model.CrossValidate("y", [0, 1, 2, 2], Short, HeldOutInputHandling.KeepAsFitted, checks: SchedulingLimits,
            cancellationToken: Token);
        Assert.True(report.IsComplete);
    }

    [Fact]
    public void AnotherHeldOutResponseChangesTheScoreButNotTheTrainingDraws()
    {
        var (first, firstScore) = Run(3.1);
        var (second, secondScore) = Run(-4);
        Assert.Equal(first, second);
        Assert.NotEqual(firstScore, secondScore);

        static (double[] Draws, double Score) Run(double last)
        {
            var model = Line([.. s_y[..5], last]);
            var refit = model.LeaveOut(Score(model), 5, HeldOutInputHandling.KeepAsFitted);
            var fit = refit.Training.Sample(Short, cancellationToken: Token);
            var report = model.CrossValidate("y", [1, 1, 1, 1, 1, 0], Short with { Seed = Short.Seed - 1 },
                HeldOutInputHandling.KeepAsFitted, checks: SchedulingLimits, cancellationToken: Token);
            var score = refit.LogPredictiveDensity(fit, Token);
            Assert.Equal(score, report.Pointwise[5].Elpd);
            return ([.. fit["a"].Draws(), .. fit["b"].Draws()], score);
        }
    }

    [Theory]
    [InlineData("negative binomial", 0, 8)]
    [InlineData("negative binomial", 0, 100_000)]
    [InlineData("negative binomial range", 3, 5)]
    [InlineData("Poisson range", 3, 5)]
    [InlineData("ordered answers", 0, 2)]
    public void AnotherHeldOutCountDoesNotChangeHowTheFitCalculatesTheOtherRows(string likelihood, int first, int second)
    {
        // The training rows have eight different counts, four times each. A table then saves work, but rounds differently.
        // The last count, or its range, must not decide whether the training fit uses the table or the formula for ranges.
        var draws = new[] { first, second }.Select(last =>
        {
            var model = new Model();
            var mean = Functions.Exp(model.Parameter("a", new Normal(0, 1)) +
                (model.Parameter("b", new Normal(0, 1)) * Enumerable.Range(0, 33).Select(i => (i - 16) * 0.025).ToArray()));
            int[] counts = [.. Enumerable.Range(0, 32).Select(i => i % 8), last];
            CountDistribution law = likelihood == "Poisson range" ? new Poisson(mean)
                : new NegativeBinomial(mean, Functions.Exp(model.Parameter("k", new Normal(0, 1))));
            if (likelihood == "ordered answers")
            {
                var cuts = model.Thresholds("cuts", s_answers, new Normal(-1, 1), new HalfNormal(1));
                model.Observe("y", new OrderedLogistic(Functions.Log(mean), cuts), Labeled(Array.ConvertAll(counts, k => k % 3)));
            }
            else if (likelihood == "negative binomial")
            {
                model.Observe("y", law, Response.Poisson(counts));
            }
            else
            {
                model.Observe("y", law, counts.Select((k, i) => new CountRange(i < 32 ? k : first, k)).ToArray());
            }

            var fit = model.LeaveOut(Score(model), 32, HeldOutInputHandling.KeepAsFitted).Training.Sample(Short, cancellationToken: Token);
            return fit["a"].Draws();
        }).ToArray();
        Assert.Equal(draws[0], draws[1]);
    }

    [Fact]
    public void ThresholdsOfAGroupWithoutTrainingRowsComeFromTheirPrior()
    {
        double[] x = [-1, 0.5, 1, 2, 3];
        int[] answers = [1, 1, 0, 0, 2];
        string[] questions = ["b", "c", "a", "b", "a"];
        var model = Declare(x, answers, questions);
        var refit = model.LeaveOut(Score(model), 1, HeldOutInputHandling.KeepAsFitted);
        var byHand = Declare(refit.Split.Training(x), refit.Split.Training(answers), refit.Split.Training(questions)).Compile();
        var (expected, actual) = (new double[byHand.CoordinateCount], new double[byHand.CoordinateCount]);
        for (var shift = 0; shift < 20; shift++)
        {
            var position = expected.Select((_, i) => Math.Sin(1 + (2.3 * i) + shift)).ToArray();
            Assert.Equal(byHand.Evaluate(position, expected), refit.Training.Evaluate(position, actual), 1e-12);
            Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-12));
        }

        // The answer lies between the two thresholds of question c, which are the last ones.
        var fit = refit.Training.Sample(Short, cancellationToken: Token);
        var average = Enumerable.Range(0, fit.Chains * fit.Draws).Average(i =>
        {
            var predictor = fit["a"].Draws()[i] + (0.5 * fit["b"].Draws()[i]);
            return VariableDraws.Logistic(fit["cuts"].Draws(5)[i] - predictor) -
                VariableDraws.Logistic(fit["cuts"].Draws(4)[i] - predictor);
        });
        Assert.Equal(Math.Log(average), refit.LogPredictiveDensity(fit, Token), 1e-12);

        static Model Declare(double[] x, int[] answers, string[] rows)
        {
            var model = new Model();
            var line = model.Parameter("a", new Normal(0, 1)) + (model.Parameter("b", new Normal(0, 1)) * x);
            model.Observe("y", Answers(model, line, Questions(["a", "b", "c"]), rows), Labeled(answers));
            return model;
        }
    }

    [Fact]
    public void AHeldOutResponseCannotLimitAParameterOfTheTrainingFit()
    {
        // A response has density 2 (theta - y) / theta^2 between 0 and theta. Every response in a fit is therefore a lower
        // limit for theta. If the fit calculated the held-out term and ignored it, theta would still have to exceed 3.
        var low = Smallest(0.5);
        var high = Smallest(3);
        Assert.InRange(low, 0.9, 1.5);
        Assert.Equal(low, high);

        static double Smallest(double last)
        {
            var model = new Model();
            var theta = model.Parameter("theta", new LogNormal(0.5, 0.5));
            var law = new CustomDistribution("Triangle", DistributionSupport.Positive, [theta], (y, inputs) =>
                Math.Log(2) + Functions.Log(inputs[0] - y) - (2 * Functions.Log(inputs[0])));
            model.Observe("y", law, [0.2, 0.5, 0.9, 0.4, last]);
            double[][] start = [[Math.Log(5)], [Math.Log(5)]];
            var full = model.Sample(Short, start, Token);
            var score = model.LogLikelihood(full, "y", Token).Loo(Token);
            var refit = model.LeaveOut(score, 4, HeldOutInputHandling.KeepAsFitted);
            return refit.Training.Sample(Short with { Draws = 1000 }, start, Token)["theta"].Draws().Min();
        }
    }

    [Theory]
    [InlineData("normal")]
    [InlineData("custom counts")]
    [InlineData("successes")]
    [InlineData("ordered answers")]
    [InlineData("unordered answers")]
    public void ATrainingModelPredictsItsOwnRows(string likelihood)
    {
        double[] x = [-1, 0, 1, 2, 3];
        int[] trials = [4, 1, 6, 3, 5];
        string[] questions = ["b", "a", "a", "b", "c"];
        var model = Declare(new Model(), x, trials, questions);
        var refit = model.LeaveOut(Score(model), 1, HeldOutInputHandling.KeepAsFitted);
        var fit = refit.Training.Sample(Short, cancellationToken: Token);
        var expected = Declare(new Model(), refit.Split.Training(x), refit.Split.Training(trials),
            refit.Split.Training(questions)).Compile();
        var other = expected.Sample(Short, cancellationToken: Token);
        Same(4, expected.Simulate(other, 5, Token), refit.Training.Simulate(fit, 5, Token));
        // Each of the four rows has one probability per possible answer.
        Same(likelihood is "ordered answers" or "unordered answers" ? 12 : 4, expected.PredictExpectedResponse(other, Token),
            refit.Training.PredictExpectedResponse(fit, Token));

        void Same(int length, Predictions a, Predictions b)
        {
            for (var row = 0; row < length; row++)
            {
                foreach (var (first, second) in a["y"].Draws(row).Zip(b["y"].Draws(row)))
                {
                    Assert.Equal(first, second, 1e-8);
                }
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => b["y"].Draws(length));
        }

        Model Declare(Model model, double[] x, int[] trials, string[] rows)
        {
            var line = model.Parameter("a", new Normal(0, 1)) + (model.Parameter("b", new Normal(0, 0.5)) * x);
            switch (likelihood)
            {
                case "normal":
                    model.Observe("y", new Normal(line, Functions.Exp(line)), x);
                    break;
                case "ordered answers":
                    model.Observe("y", Answers(model, line, Questions(questions), rows),
                        Labeled(Array.ConvertAll(trials, n => n % 3)));
                    break;
                case "unordered answers":
                    model.Observe("y", new Categorical(line, 0),
                        new UnorderedAnswers(s_answers, Array.ConvertAll(trials, n => s_answers[n % 3])));
                    break;
                case "successes":
                    model.Observe("y", new Binomial(Functions.Logistic(line)),
                        Response.Binomial(Array.ConvertAll(trials, n => n / 2), trials));
                    break;
                default:
                    model.Observe("y", CustomPoisson(Functions.Exp(line)), Response.Poisson(trials));
                    break;
            }

            return model;
        }
    }

    [Fact]
    public void RefitsAndInfluenceTakeTheChoiceAndSaySo()
    {
        // The last row is far from the others and has a small error, so its importance weights are poor.
        double[] scales = [1, 1, 1, 1, 1, 0.35];
        var model = new Model();
        var level = model.Parameter("level", new Normal(0, 1));
        model.Observe("y", new Normal(level + (0.5 * Expr.Constant([-2.5, -1.5, -0.5, 0.5, 1.5, 2.5])), Expr.Constant(scales)),
            [-1, -0.5, 0, 0.5, 1, 2.25]);
        var target = new ObservationTarget("y", ["a", "b", "c", "d", "e", "f"], "measurement", "known x");
        model.IdentifyObservations(target);
        var options = Short with { Chains = 4, Warmup = 300, Draws = 500 };
        var full = model.Sample(options, cancellationToken: Token);
        var score = model.LogLikelihood(full, "y", Token).Loo(Token);
        Assert.True(score.Pointwise[5].HasWarning);

        options = options with { Seed = 7400 };
        var refits = model.RefitFlagged(score, options, HeldOutInputHandling.KeepAsFitted, cancellationToken: Token);
        Assert.True(refits.IsComplete);
        var training = model.LeaveOut(score, 5, HeldOutInputHandling.KeepAsFitted);
        var fit = training.Training.Sample(options with { Seed = 7405 }, cancellationToken: Token);
        Assert.Equal(training.LogPredictiveDensity(fit, Token), refits.Score.Pointwise[5].Elpd);
        Assert.Contains(KeptInputs, refits.ToString(), StringComparison.Ordinal);

        var quantity = new InfluenceTarget(target, "level", "level of the measurements");
        var influence = score.Influence(full, quantity, ["f"], options,
            split => model.LeaveOut(split, HeldOutInputHandling.KeepAsFitted), cancellationToken: Token);
        Assert.Equal(fit["level"].Summary(0, 0.9, Token).Mean, influence.Rows[0].Omitted!.Mean);
        Assert.Contains(KeptInputs, influence.ToString(), StringComparison.Ordinal);

        // Without the choice the same call refuses the model, and says nothing about its inputs.
        var refused = score.Influence(full, quantity, ["f"], options, model.LeaveOut, cancellationToken: Token);
        Assert.Equal(RowDependent, refused.Rows[0].Attempt.Failure!.Message);
        Assert.DoesNotContain("kept the priors", refused.ToString(), StringComparison.Ordinal);

        // Two refits can treat their inputs in different ways.
        var mixed = score.Influence(full, quantity, ["e", "f"], options, split => split.HeldOutRows[0] == 5
            ? model.LeaveOut(split, HeldOutInputHandling.KeepAsFitted) : Rebuild(split), cancellationToken: Token);
        Assert.Contains("1 of 2 fits kept the priors and inputs", mixed.ToString(), StringComparison.Ordinal);

        RefitModel Rebuild(RefitSplit split)
        {
            var fresh = new Model();
            var mean = fresh.Parameter("level", new Normal(0, 1));
            return split.Prepare(fresh, new Normal(mean, Expr.Constant(split.Training(scales))), new Normal(mean, Expr.Constant(split.HeldOut(scales))));
        }
    }

    [Fact]
    public void TheCrossValidationReportSaysThatTheInputsStayed()
    {
        var model = Line(s_y);
        var kept = model.CrossValidate("y", [0, 0, 0, 1, 1, 1], Short, HeldOutInputHandling.KeepAsFitted, checks: SchedulingLimits,
            cancellationToken: Token);
        Assert.Contains(KeptInputs + " If a prior or an input was calculated from the responses, the fit still uses the " +
            "held-out responses.", kept.ToString(), StringComparison.Ordinal);

        var common = new Model();
        common.Observe("y", new Normal(common.Parameter("a", new Normal(0, 2)), 1), s_y);
        var refused = common.CrossValidate("y", [0, 0, 0, 1, 1, 1], Short, HeldOutInputHandling.Refuse, checks: SchedulingLimits,
            cancellationToken: Token);
        Assert.True(refused.IsComplete);
        Assert.DoesNotContain("kept the priors", refused.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void CallsThatPassTheDefaultByPositionKeepTheirMeaning()
    {
        // These compiled before the choice existed. The first omits the units and the second asks for no workers.
        var model = new Model();
        model.Observe("y", new Normal(model.Parameter("a", new Normal(0, 2)), 1), s_y);
        var report = model.CrossValidate("y", [0, 0, 0, 1, 1, 1], Short, default, checks: SchedulingLimits,
            cancellationToken: Token);
        Assert.Equal(6, report.Pointwise.Count);
        var score = Score(model);
        Assert.Throws<ArgumentOutOfRangeException>("workers", () => model.RefitFlagged(score, Short, default,
            cancellationToken: Token));
    }

    [Fact]
    public void AnUnknownChoiceIsAnError()
    {
        var model = Line(s_y);
        var score = Score(model);
        const HeldOutInputHandling Unknown = (HeldOutInputHandling)2;
        Assert.Throws<ArgumentOutOfRangeException>("inputs", () => model.CrossValidate("y", [0, 1, 0, 1, 0, 1], Short, Unknown,
            cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("inputs", () => model.LeaveOut(score, 1, Unknown));
        Assert.Throws<ArgumentOutOfRangeException>("inputs", () => model.LeaveOut(score.LeaveOut(1), Unknown));
        Assert.Throws<ArgumentOutOfRangeException>("inputs", () => model.RefitFlagged(score, Short, Unknown,
            cancellationToken: Token));
    }
}
