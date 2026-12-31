// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks each continuous distribution for data, simulated outcomes, updates and leave-one-out scores.</summary>
public sealed class ObservedDistributionTests
{
    // The second shape of the beta distribution. With 2, its density needs no gamma function.
    private const double Second = 2;
    private static readonly double[] s_observed = [0.35, 0.8, 0.12, 0.61];
    // The first input of each distribution, relative to a parameter.
    private static readonly double[] s_factors = [0.5, 1, 2, 3];

    public static TheoryData<string> Names => ["Normal", "HalfNormal", "LogNormal", "Beta"];

    [Theory]
    [MemberData(nameof(Names))]
    public void DataAddTheLogDensityOfEveryValue(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var model = Declare(name);
        var target = model.Compile();
        foreach (var u in new[] { -0.9, 0.2, 1.1 })
        {
            var input = Math.Exp(u);
            // The prior of the parameter is a standard normal on its logarithm.
            var expected = (-0.5 * u * u) - (0.5 * Math.Log(2 * Math.PI));
            expected += s_observed.Zip(s_factors, (y, factor) => LogDensity(name, input * factor, y)).Sum();
            Assert.Equal(expected, target.Evaluate([u], new double[1]), 12);
            GraphTests.CheckGradient(target, [u]);
        }

        var fit = model.Sample(new NutsOptions(29) { Chains = 2, Warmup = 200, Draws = 200 }, cancellationToken: token);
        var log = model.LogLikelihood(fit, "y", token);
        Assert.Equal(name, log.Distribution);
        Assert.Equal(LikelihoodKind.Density, log.Kind);
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            var input = fit["input"].ChainValues(1)[draw, 0];
            for (var row = 0; row < s_observed.Length; row++)
            {
                Assert.Equal(LogDensity(name, input * s_factors[row], s_observed[row]),
                    log.AsTensorSpan()[1, draw, row], 11);
            }
        }

        var score = log.Loo(token);
        Assert.True(double.IsFinite(score.Elpd));

        // The name of the distribution and the terms survive a file.
        var saved = SavedPosteriorFiles.Reload(fit.WithLogLikelihoods(log)).LogLikelihood("y");
        Assert.Equal(name, saved.Distribution);
        Assert.Equal(score.Elpd, saved.Loo(token).Elpd);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void OutcomesAreDrawnFromTheDistributionInRowOrder(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var model = Declare(name);
        model.Outcome("next", Create(name, model.Parameter("other", new LogNormal(0, 0.2))), 2);
        var prior = model.SamplePrior(30, 5, token);
        var simulated = model.Simulate(prior, 9, token);
        var means = model.PredictExpectedResponse(prior, token);
        var rng = InferenceStreams.Create(9, InferenceOperation.Predict, 0, 0);
        for (var draw = 0; draw < prior.Draws; draw++)
        {
            var input = prior["input"].ChainValues(0)[draw, 0];
            var other = prior["other"].ChainValues(0)[draw, 0];
            foreach (var (outcome, inputs) in new[]
                { ("y", Array.ConvertAll(s_factors, factor => input * factor)), ("next", [other, other]) })
            {
                foreach (var (row, value) in inputs.Index())
                {
                    var expected = PriorDistributionTests.Next(name, value, Second, rng);
                    var actual = simulated[outcome].ChainValues(0)[draw, row];
                    Assert.Equal(expected, actual, 1e-12 * Math.Max(1, Math.Abs(expected)));
                    var mean = Moments(name, value).Mean;
                    Assert.Equal(mean, means[outcome].ChainValues(0)[draw, row], 1e-12 * Math.Max(1, Math.Abs(mean)));
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void SimulatedValuesHaveTheExpectedMeanAndVariance(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        model.Outcome("y", Create(name, 0.4), 1);
        var draws = model.Simulate(model.SamplePrior(50_000, 6, token), 7, token)["y"].Draws();
        var (mean, variance, fourth) = Moments(name, 0.4);
        PositiveAndUnitPriorTests.CheckMoments(draws, mean, variance, fourth);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AnUpdateWeighsAndPredictsWithTheDistribution(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("input", new LogNormal(0, 0.3));
        var source = model.SamplePrior(200, 31, token);
        var batch = source.BeginUpdate();
        var distribution = Create(name, batch.Retain("input"));
        batch.Observe("y", distribution, s_observed);
        batch.Outcome("next", distribution, 1);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var inputs = source["input"].Draws();
        var weights = inputs.Select(x => Math.Exp(s_observed.Sum(y => LogDensity(name, x, y)))).ToArray();
        var total = weights.Sum();
        var actual = updated.Weights();
        var means = batch.PredictExpectedResponse(updated, token)["next"].Draws();
        var simulated = batch.Simulate(updated, 12, token)["next"].Draws();
        var rng = InferenceStreams.Create(12, InferenceOperation.UpdatePredict, 1, 0);
        for (var i = 0; i < inputs.Length; i++)
        {
            Assert.Equal(weights[i] / total, actual[i] / actual.Sum(), 12);
            Assert.Equal(Moments(name, inputs[i]).Mean, means[i], 12);
            // Observations come before outcomes in the stream.
            _ = s_observed.Sum(_ => PriorDistributionTests.Next(name, inputs[i], Second, rng));
            Assert.Equal(PriorDistributionTests.Next(name, inputs[i], Second, rng), simulated[i], 12);
        }
    }

    [Theory]
    [InlineData("HalfNormal")]
    [InlineData("LogNormal")]
    [InlineData("Beta")]
    public void AValueThatTheDistributionCannotGiveIsRefused(string name)
    {
        // Each list has the values nearest to a limit on both sides.
        double[] inside, outside;
        (inside, outside) = name switch
        {
            "HalfNormal" => ([0, -0.0, double.Epsilon, 1, 1e150], [-double.Epsilon, -1]),
            "LogNormal" => ([double.Epsilon, 1, double.MaxValue], [0, -0.0, -double.Epsilon, -1]),
            _ => (new[] { double.Epsilon, 0.5, double.BitDecrement(1) },
                new[] { 0, -0.0, 1, -double.Epsilon, double.BitIncrement(1), 2 }),
        };
        var token = TestContext.Current.CancellationToken;
        foreach (var good in inside)
        {
            var model = new Model();
            // A uniform beta and other moderate inputs, so that only the value can cause a failure.
            var input = model.Parameter("input", new LogNormal(0, 1));
            model.Observe("y", Create(name, input), [good]);
            Assert.True(double.IsFinite(model.Compile().Evaluate([0], new double[1])), $"{name} at {good:R}");
        }

        var refused = new Model();
        var parameter = refused.Parameter("input", new LogNormal(0, 1));
        var before = refused.Compile();
        var batch = refused.SamplePrior(4, 1, token).BeginUpdate();
        batch.Retain("input");
        foreach (var bad in outside)
        {
            foreach (var observe in new Action[]
            {
                () => refused.Observe("y", Create(name, parameter), [inside[^1], bad]),
                () => refused.Scope("part").Observe("y", Create(name, parameter), [inside[^1], bad]),
                () => batch.Observe("y", Create(name, 1), [inside[^1], bad]),
            })
            {
                var error = Assert.Throws<ArgumentException>("observed", observe);
                Assert.Contains("index 1", error.Message, StringComparison.Ordinal);
                Assert.Contains(name, error.Message, StringComparison.Ordinal);
            }
        }

        foreach (var missing in new[] { double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentException>("observed", () => refused.Observe("y", Create(name, parameter), [missing]));
        }

        Assert.Throws<ArgumentException>("observed", () => refused.Observe<int>("y", Create(name, parameter), [-1]));
        Assert.Throws<ArgumentException>(() => refused.Observe("y", Create(name, Expr.Constant([1, 2])), [0.1, 0.2, 0.3]));

        // The name is still free, and the density has not changed.
        refused.Outcome("y", Create(name, parameter), 1);
        Assert.Equal(before.Evaluate([0.3], new double[1]), refused.Compile().Evaluate([0.3], new double[1]));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AScopeQualifiesTheNameOfTheData(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var scope = model.Scope("study");
        var input = scope.Parameter("input", new LogNormal(0, 1));
        scope.Observe("y", Create(name, input), s_observed);
        scope.Observe<float>("single", Create(name, input), [0.25f]);
        var fit = model.Sample(new NutsOptions(29) { Chains = 1, Warmup = 50, Draws = 5 }, cancellationToken: token);
        var x = fit["study.input"].Draws()[4];
        Assert.Equal(LogDensity(name, x, 0.8), model.LogLikelihood(fit, "study.y", token).AsTensorSpan()[0, 4, 1], 12);
        Assert.Equal(LogDensity(name, x, 0.25), model.LogLikelihood(fit, "study.single", token).AsTensorSpan()[0, 4, 0], 12);
    }

    [Fact]
    public void ALogNormalModelIsAGaussianModelOfTheLogarithms()
    {
        var token = TestContext.Current.CancellationToken;
        double[] values = [1.2, 0.4, 3.1, 2.2, 0.9, 5.6, 1.7, 0.8];
        var logs = Array.ConvertAll(values, Math.Log);
        // One model holds both likelihoods, so that both scores use the same draws.
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var sd = model.Parameter("sd", new HalfNormal(1));
        model.Observe("values", new LogNormal(mean, sd), values);
        model.Observe("logs", new Normal(mean, sd), logs);
        var fit = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 200, Draws = 300 }, cancellationToken: token);

        // The densities differ by the change of variables alone, which depends on no parameter.
        var expected = model.LogLikelihood(fit, "logs", token).Loo(token);
        var actual = model.LogLikelihood(fit, "values", token).Loo(token);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(expected.Pointwise[i].Elpd - logs[i], actual.Pointwise[i].Elpd, 9);
        }
    }

    [Fact]
    public void DifferentDistributionsOfTheSameDataCanBeCompared()
    {
        var token = TestContext.Current.CancellationToken;
        var settings = new NutsOptions(3) { Chains = 2, Warmup = 200, Draws = 300 };
        PredictiveScore Score(Func<Model, RealDistribution> create)
        {
            var model = new Model();
            model.Observe("share", create(model), s_observed);
            return model.LogLikelihood(model.Sample(settings, cancellationToken: token), "share", token).Loo(token);
        }

        var beta = Score(m => new Beta(m.Parameter("a", new LogNormal(0, 1)), m.Parameter("b", new LogNormal(0, 1))));
        var normal = Score(m => new Normal(m.Parameter("mean", new Normal(0, 1)), m.Parameter("sd", new HalfNormal(1))));
        var comparison = ModelComparison.Compare(normal, beta);
        Assert.Equal(beta.Elpd - normal.Elpd, comparison.ElpdDifference, 12);
    }

    [Fact]
    public void AMeanThatOverflowsStopsAPredictionButNotASimulation()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        // The mean is exp(800). A value above the largest double would need a draw 17 standard deviations out.
        model.Outcome("y", new LogNormal(0, 40), 1);
        var prior = model.SamplePrior(100, 6, token);
        Assert.All(model.Simulate(prior, 7, token)["y"].Draws(), x => Assert.True(x > 0 && double.IsFinite(x)));
        Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(prior, token));

        var huge = new Model();
        huge.Parameter("unused", new Normal(0, 1));
        huge.Outcome("y", new LogNormal(800, 1), 1);
        Assert.Throws<ArithmeticException>(() => huge.Simulate(huge.SamplePrior(1, 6, token), 7, token));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AnInputThatIsNotPositiveStopsASimulation(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var input = model.Parameter("input", new Normal(0, 1));
        model.Outcome("y", Create(name, input), 1);
        var prior = model.SamplePrior(50, 3, token);
        var error = Assert.Throws<ArithmeticException>(() => model.Simulate(prior, 4, token));
        Assert.StartsWith($"Invalid {(name == "Beta" ? "shape" : "scale")} for 'y'", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(prior, token));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AnInputThatIsNotPositiveRejectsAFitAndStopsAnUpdate(string name)
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var factor in new[] { -1, 0 })
        {
            var model = new Model();
            model.Observe("y", Create(name, factor * model.Parameter("input", new LogNormal(0, 1))), s_observed);
            var gradient = new double[1];
            Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([0.2], gradient));
            Assert.True(double.IsNaN(gradient[0]));

            var source = new Model();
            source.Parameter("input", new LogNormal(0, 1));
            var batch = source.SamplePrior(5, 3, token).BeginUpdate();
            batch.Observe("y", Create(name, factor * batch.Retain("input")), s_observed);
            Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: token));
        }
    }

    [Theory]
    [InlineData("Normal", 0.5, 0)]
    [InlineData("HalfNormal", 1e-18, 0.98)]
    [InlineData("LogNormal", 0.5, 0)]
    [InlineData("Beta", 0.5, 0)]
    public void AnInputThatRoundsToZeroInSomeDrawsStopsAnUpdate(string name, double observed, double share)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("p", new Beta(0.05, 0.05));
        var prior = model.SamplePrior(200, 42, token);
        var values = prior["p"].Draws();
        var first = Array.IndexOf(values, 1);
        Assert.True(first > 0);

        // The logarithm of 1 - p keeps its digits, so only the input itself shows that it rounded to zero.
        var error = Assert.Throws<ArithmeticException>(() => Update(prior, p => 1 - p));
        Assert.Equal($"Invalid {(name == "Beta" ? "shape" : "scale")} for 'y' at chain 0, draw {first}, row 0.", error.Message);

        // The logarithm of 1 - p stays finite, as bayesian/Priors.md says. Its exponential keeps those draws, which can
        // have most of the weight.
        Assert.InRange(RoundedShare(Update(prior, p => Functions.Exp(Functions.Log(1 - p)))), share, 1);

        // A draw that an earlier batch ruled out has no weight to lose.
        var possible = prior.Reweight(draw => draw["p"] == 1 ? double.NegativeInfinity : 0, smooth: false, token);
        Assert.Equal(0, RoundedShare(Update(possible, p => 1 - p)));

        double RoundedShare(UpdatedPosterior updated)
        {
            var weights = updated.Weights();
            return weights.Where((_, i) => values[i] == 1).Sum() / weights.Sum();
        }

        UpdatedPosterior Update(ParameterDraws source, Func<Expr, Expr> input)
        {
            var batch = source.BeginUpdate();
            batch.Observe("y", Create(name, input(batch.Retain("p"))), [observed]);
            return batch.Update(smooth: false, cancellationToken: token);
        }
    }

    [Fact]
    public void AnInputThatOverflowsInSomeDrawsStopsAnUpdate()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("u", new Normal(0, 1000));
        var prior = model.SamplePrior(50, 3, token);
        foreach (var create in new Func<Expr, RealDistribution>[]
            { u => new Normal(Functions.Exp(u), 1), u => new HalfNormal(1 + Functions.Exp(u)) })
        {
            var batch = prior.BeginUpdate();
            batch.Observe("y", create(batch.Retain("u")), [0.5]);
            var error = Assert.Throws<ArithmeticException>(() => batch.Update(smooth: false, cancellationToken: token));
            Assert.StartsWith("Invalid 'y' at chain 0, draw ", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(48)]
    [InlineData(50)]
    [InlineData(300)]
    public void AConcentratedBetaKeepsItsGradientAtTheMean(int exponent)
    {
        // The value is the mean, so what is left of the derivative is (1 / 6 - 1 / 8) / a for the shape 3 a.
        var a = Math.ScaleB(1, exponent);
        Assert.Equal(0.125, Derivative(t => new Beta(a, 3 * a * t), 0.25), 1e-15);
        Assert.Equal(0.125, Derivative(t => new Beta(3 * a * t, a), 0.75), 1e-15);

        static double Derivative(Func<Expr, Beta> create, double observed)
        {
            var model = new Model();
            model.Observe("y", create(model.FreeParameter("t")), [observed]);
            var gradient = new double[1];
            Assert.True(double.IsFinite(model.Compile().Evaluate([1], gradient)));
            return gradient[0];
        }
    }

    [Fact]
    public void ADensityThatFitsDoesNotOverflow()
    {
        // The square of 1.5e154 does not fit in a double, but half of it does.
        foreach (var (create, observed) in new (Func<Expr, RealDistribution>, double)[]
        {
            (s => new Normal(3e154, s), 0),
            (s => new HalfNormal(s), 3e154),
            (s => new LogNormal(3e154, s), 1),
        })
        {
            var model = new Model();
            model.Observe("y", create(model.FreeParameter("s")), [observed]);
            var gradient = new double[1];
            Assert.Equal(-1.125e308, model.Compile().Evaluate([2], gradient), 1e294);
            Assert.Equal(1.125e308, gradient[0], 1e294);
        }
    }

    [Fact]
    public void AMeanThatFitsDoesNotOverflow()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        // The square of σ does not fit in a double, but half of it does, and it cancels μ.
        model.Outcome("y", new LogNormal(-Math.ScaleB(1, 1023), Math.ScaleB(1, 512)), 1);
        Assert.Equal([1], model.PredictExpectedResponse(model.SamplePrior(1, 6, token), token)["y"].Draws());
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AnInputCanAddUpLogarithmsWithAnImpossibleTerm(string name)
    {
        var token = TestContext.Current.CancellationToken;
        // The input is x + 0, added up as logarithms. The log of zero has no weight, so the input is x.
        var actual = Build(x => Functions.LogAddExp(Functions.Log(x), Functions.Log(0 * x)));
        var expected = Build(Functions.Log);
        foreach (var u in new[] { -0.9, 0.2, 1.1 })
        {
            var gradient = new double[1];
            var expectedGradient = new double[1];
            Assert.Equal(expected.Compile().Evaluate([u], expectedGradient), actual.Compile().Evaluate([u], gradient), 12);
            Assert.Equal(expectedGradient[0], gradient[0], 12);
        }

        var settings = new NutsOptions(29) { Chains = 1, Warmup = 100, Draws = 20 };
        var fit = actual.Sample(settings, cancellationToken: token);
        var log = actual.LogLikelihood(fit, "y", token).AsTensorSpan();
        var means = actual.PredictExpectedResponse(fit, token)["next"].Draws();
        var simulated = actual.Simulate(fit, 9, token)["next"].Draws();
        var inputs = fit["input"].Draws();
        for (var draw = 0; draw < inputs.Length; draw++)
        {
            Assert.Equal(LogDensity(name, inputs[draw], s_observed[1]), log[0, draw, 1], 11);
            var mean = Moments(name, inputs[draw]).Mean;
            Assert.Equal(mean, means[draw], 1e-12 * Math.Max(1, mean));
            Assert.True(double.IsFinite(simulated[draw]));
        }

        // If every term is impossible, the fit rejects the position, and a prediction throws.
        var impossible = Build(x => Functions.LogAddExp(Functions.Log(0 * x), Functions.Log(0 * x)));
        var rejected = new double[1];
        Assert.Equal(double.NegativeInfinity, impossible.Compile().Evaluate([0.2], rejected));
        Assert.True(double.IsNaN(rejected[0]));
        var draws = new Model();
        var free = draws.Parameter("input", new LogNormal(0, 1));
        draws.Outcome("next", Create(name, Functions.Exp(Functions.LogAddExp(Functions.Log(0 * free), Functions.Log(0 * free)))), 1);
        var prior = draws.SamplePrior(3, 5, token);
        Assert.Throws<ArithmeticException>(() => draws.PredictExpectedResponse(prior, token));
        Assert.Throws<ArithmeticException>(() => draws.Simulate(prior, 5, token));

        Model Build(Func<Expr, Expr> logInput)
        {
            var model = new Model();
            var distribution = Create(name, Functions.Exp(logInput(model.Parameter("input", new LogNormal(0, 1)))));
            model.Observe("y", distribution, s_observed);
            model.Outcome("next", distribution, 1);
            return model;
        }
    }

    private static Model Declare(string name)
    {
        var model = new Model();
        var input = model.Parameter("input", new LogNormal(0, 1));
        model.Observe("y", Create(name, input * Expr.Constant(s_factors)), s_observed);
        return model;
    }

    // The input is a positive one, so that one parameter suits every distribution.
    private static RealDistribution Create(string name, Expr input) => name switch
    {
        "Normal" => new Normal(0.3, input),
        "HalfNormal" => new HalfNormal(input),
        "LogNormal" => new LogNormal(0.3, input),
        _ => new Beta(input, Second),
    };

    // The textbook formula of each density, with scalars and no graph.
    private static double LogDensity(string name, double input, double y)
    {
        double Gaussian(double x, double mean) =>
            (-0.5 * Math.Log(2 * Math.PI)) - Math.Log(input) - ((x - mean) * (x - mean) / (2 * input * input));

        return name switch
        {
            "Normal" => Gaussian(y, 0.3),
            "HalfNormal" => Math.Log(2) + Gaussian(y, 0),
            "LogNormal" => Gaussian(Math.Log(y), 0.3) - Math.Log(y),
            _ => ((input - 1) * Math.Log(y)) + Math.Log(1 - y) + Math.Log(input) + Math.Log(input + 1),
        };
    }

    // The mean, the variance and the fourth central moment.
    private static (double Mean, double Variance, double Fourth) Moments(string name, double input)
    {
        if (name == "Normal")
        {
            return (0.3, input * input, 3 * Math.Pow(input, 4));
        }

        var raw = new double[5];
        for (var k = 0; k <= 4; k++)
        {
            raw[k] = name switch
            {
                "HalfNormal" => Math.Pow(input, k) * new[] { 1, Math.Sqrt(2 / Math.PI), 1, 2 * Math.Sqrt(2 / Math.PI), 3 }[k],
                "LogNormal" => Math.Exp((0.3 * k) + (0.5 * k * k * input * input)),
                _ => k == 0 ? 1 : raw[k - 1] * (input + k - 1) / (input + Second + k - 1),
            };
        }

        var mean = raw[1];
        return (mean, raw[2] - (mean * mean),
            raw[4] - (4 * mean * raw[3]) + (6 * mean * mean * raw[2]) - (3 * Math.Pow(mean, 4)));
    }

    // A constant shape needs no derivative, so its density skips one. The other derivatives must not change.
    [Theory]
    [InlineData("StudentT", false)]
    [InlineData("StudentT", true)]
    [InlineData("HalfStudentT", true)]
    [InlineData("Gamma", false)]
    [InlineData("Gamma", true)]
    [InlineData("InverseGamma", false)]
    [InlineData("InverseGamma", true)]
    public void AConstantShapeGivesTheDerivativesOfAParameterWithItsValue(string name, bool prior)
    {
        foreach (var shape in new[] { 1, 2.5, 40 })
        {
            foreach (var x in new[] { -3, 0.2, 2.6 })
            {
                double[] point = prior ? [0.3, -0.4, x] : [0.3, -0.4];
                var constant = new double[point.Length];
                var parameter = new double[point.Length + 1];
                Declare(null).Evaluate(point, constant);
                Declare(shape).Evaluate([shape, .. point], parameter);
                Assert.Equal(constant, parameter[1..]);
                Assert.True(double.IsFinite(parameter[0]));

                CompiledModel Declare(double? free)
                {
                    var model = new Model();
                    DistributionInput input = free is null ? shape : model.Parameter("shape", new Normal(0, 1));
                    var location = model.Parameter("location", new Normal(0, 1));
                    var scale = model.Parameter("scale", new HalfNormal(1));
                    RealDistribution distribution = name switch
                    {
                        "StudentT" => new StudentT(input, location, scale),
                        "HalfStudentT" => new HalfStudentT(input, scale),
                        "InverseGamma" => new InverseGamma(input, scale),
                        _ => new Gamma(input, scale),
                    };
                    if (prior)
                    {
                        model.Parameter("x", distribution);
                    }
                    else
                    {
                        model.Observe("y", distribution, [0.001, 0.4, 2, 90]);
                    }

                    return model.Compile();
                }
            }
        }
    }

    // A density can calculate a term once for all rows that share it. An invalid row must not take its place.
    [Theory]
    [InlineData("StudentT", -1.5386881313, -1.8255379881)]
    [InlineData("Gamma", -1.2846828705, -0.5518149192)]
    public void AnInvalidFirstRowLeavesTheOtherRowsUnchanged(string name, double second, double third)
    {
        // The expected values are ln(3/8) - 2.5 ln(1 + 1/(4 s²)) - ln(s) and 2.5 ln(b) - ln Γ(2.5) - b, for 1 and 2.
        var model = new Model();
        var row = model.Parameter("shift", new Normal(0, 1e-12)) + Expr.Constant([-1.0, 1, 2]);
        RealDistribution distribution = name == "Gamma" ? new Gamma(2.5, row) : new StudentT(4, 0, row);
        model.Deterministic("valid", Functions.Gather(distribution.LogDensities([1, 1, 1]), [1, 2]));
        var valid = model.SamplePrior(1, 3, TestContext.Current.CancellationToken).GetDraw(0, 0);
        Assert.Equal(second, valid["valid", 0], 1e-9);
        Assert.Equal(third, valid["valid", 1], 1e-9);
    }
}
