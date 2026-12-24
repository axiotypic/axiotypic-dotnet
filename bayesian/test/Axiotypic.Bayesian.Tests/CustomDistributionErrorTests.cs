// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Checks that a mistake in a caller's distribution gives an error that names it, and never a wrong answer.</summary>
public sealed class CustomDistributionErrorTests
{
    private static readonly Dimension s_site = new("site", 3);

    [Fact]
    public void WithoutADrawFunctionAModelFitsButEveryDrawFailsByName()
    {
        var token = TestContext.Current.CancellationToken;
        var silent = Gumbel(1, draw: null);
        var prior = new Model();
        prior.Parameter("height", silent);
        prior.Observe("y", new Normal(0, 1), [0.3]);
        Refuses("no way to draw", "height", () => prior.SamplePrior(1, 1, token));
        var options = new NutsOptions(2) { Chains = 1, Warmup = 50, Draws = 20 };
        var fit = prior.Sample(options, cancellationToken: token);
        Assert.Equal(20, prior.Simulate(fit, 1, token)["y"].DrawsPerChain);

        var data = new Model();
        var center = data.Parameter("center", new Normal(0, 1));
        data.Observe("flood", Gumbel(1, draw: null, center), [0.3, 0.9]);
        var source = data.Sample(options, cancellationToken: token);
        Assert.Equal(2, data.LogLikelihood(source, "flood", token).Loo(token).Pointwise.Count);
        Assert.Equal(20, data.SamplePrior(20, 1, token).Draws);
        Assert.Equal(20, data.Predict(source, token)["flood"].DrawsPerChain);
        Refuses("no way to draw", "flood", () => data.Simulate(source, 1, token));

        var batch = source.BeginUpdate();
        batch.Retain("center");
        batch.Parameter("next", silent);
        Refuses("no way to draw", "next", () => batch.Update(cancellationToken: token));

        void Refuses(string problem, string name, Action action)
        {
            var error = Assert.Throws<InvalidOperationException>(action);
            Assert.Contains(problem, error.Message, StringComparison.Ordinal);
            Assert.Contains("'Gumbel'", error.Message, StringComparison.Ordinal);
            Assert.Contains($"'{name}'", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WithoutAMeanAPredictionLeavesTheResponseOut()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("tau", CustomDistributionTests.HalfCauchy(1));
        model.Outcome("size", CustomDistributionTests.HalfCauchy(2), 2);
        var prior = model.SamplePrior(10, 1, token);
        Assert.Equal(10, model.Simulate(prior, 2, token)["size"].DrawsPerChain);
        var error = Assert.Throws<InvalidOperationException>(() => model.Predict(prior, token));
        Assert.Contains("does not know the mean of 'size'", error.Message, StringComparison.Ordinal);

        // Other responses and calculations do not need that mean.
        model.Outcome("known", new Normal(2, 1), 1);
        model.Deterministic("one", Expr.Constant(1));
        var means = model.Predict(prior, token);
        Assert.Equal(["one", "known"], means.Variables.Select(variable => variable.Name));
        Assert.Equal(2, means["known"].Draws()[3]);
        error = Assert.Throws<InvalidOperationException>(() => means["size"]);
        Assert.Contains("does not know the mean of 'size'", error.Message, StringComparison.Ordinal);
        Assert.Throws<KeyNotFoundException>(() => means["other"]);
    }

    // A sort is a lookup in another order, which is the only way to write one.
    [Theory]
    [InlineData("sum")]
    [InlineData("mean")]
    [InlineData("sort")]
    [InlineData("total")]
    [InlineData("product")]
    public void ADensityThatMixesElementsIsRefused(string mistake)
    {
        foreach (var support in new[] { Support.Real, Support.Positive, Support.Unit })
        {
            Expr Density(Expr x) => mistake switch
            {
                "sum" => x + Functions.Sum(x),
                "mean" => Square(Functions.Log(x) - (Functions.Sum(Functions.Log(x)) / x.Length)),
                "sort" => Functions.Gather(x, x.Length == 1 ? [0] : [2, 0, 1]),
                "total" => x - Functions.LogSumExp(x),
                _ => Functions.Dot(new System.Numerics.Tensors.ReadOnlyTensorSpan<double>(
                    [1, 2, 3, 4, 5, 6, 7, 8, 9], [3, 3]), x),
            };
            CheckRefused("combines the values of different elements", new("Mixed", support, [], Density));
        }
    }

    [Fact]
    public void ADensityWithTheWrongShapeIsRefused()
    {
        CheckRefused("returned 1 values for 3 elements", new("Total", Support.Real, [], x => Functions.Sum(-(x * x))));
        CheckRefused("returned 1 values for 3 elements", new("Fixed", Support.Real, [], _ => Expr.Constant(0)));
        CheckRefused("returned 2 values for 3 elements", new("Short", Support.Real, [], x => Functions.Gather(x, [0, 1])));
        CheckRefused("returned null", new("Missing", Support.Real, [], _ => null!));
    }

    [Fact]
    public void ADensityThatChangesBetweenCallsIsRefused()
    {
        var calls = 0;
        CheckRefused("returned different expressions", new("Number", Support.Real, [], x => x * calls++));
        CheckRefused("returned different expressions",
            new("Operation", Support.Real, [], x => calls++ % 2 == 0 ? Functions.Exp(x) : -x));
        CheckRefused("returned different expressions",
            new("Data", Support.Real, [], x => x * Expr.Constant([1, 2, calls++])));
        CheckRefused("returned different expressions",
            new("Order", Support.Real, [], x => Functions.Gather(x, calls++ % 2 == 0 ? [0, 1, 2] : [0, 2, 1])));
        CheckRefused("returned different expressions",
            new("Depth", Support.Real, [], x => calls++ % 2 == 0 ? Functions.Exp(-x) : Functions.Exp(-(x + 1))));
        CheckRefused("returned different expressions",
            new("Length", Support.Real, [], x => calls++ % 2 == 0 ? x : Functions.Sum(x)));
    }

    [Fact]
    public void AFunctionThatChangesTheModelIsRefused()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var calls = 0;
        var greedy = new CustomDistribution("Greedy", Support.Real, [], x =>
        {
            model.Parameter($"extra{calls++}", new Normal(0, 1));
            return -(x * x);
        });
        foreach (var declare in new Action[]
            { () => model.Parameter("x", greedy), () => model.Observe("x", greedy, [1]), () => model.Outcome("x", greedy, 1) })
        {
            var error = Assert.ThrowsAny<ArgumentException>(declare);
            Assert.Contains("'Greedy' changed the model", error.Message, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("x", model.SamplePrior(1, 1, token).Variables.Select(variable => variable.Name));

        // Even a function that behaves for the first calls cannot leave two parameters with one coordinate.
        var late = new Model();
        var count = 0;
        var patient = new CustomDistribution("Patient", Support.Real, [], x =>
        {
            if (++count == 3)
            {
                late.Parameter("extra", new Normal(0, 1));
            }

            return -(x * x);
        });
        Assert.Throws<ArgumentException>("prior", () => late.Parameter("x", patient));
        Assert.Equal(["extra"], late.Compile().Parameters.Select(p => p.Name));
    }

    [Fact]
    public void AParameterThatIsNotAnInputIsRefused()
    {
        var model = new Model();
        var scale = model.Parameter("scale", new HalfNormal(1));
        var other = new Model().Parameter("scale", new HalfNormal(1));
        // A parameter of this model in the wrong place would be silent. One of another model cannot join an expression.
        CheckRefused("uses a parameter that is not among the inputs",
            new("Forgotten", Support.Real, [], x => -(x * scale)), model, ["scale"]);
        CheckRefused("uses a parameter that is not among the inputs",
            new("Forgotten", Support.Real, [], x => Functions.Gather(other, new int[x.Length])), new Model());
        var mixed = new CustomDistribution("Mixed", Support.Real, [], x => -(x * other));
        Assert.Contains("different models", Assert.Throws<ArgumentException>(() => model.Parameter("y", mixed)).Message,
            StringComparison.Ordinal);

        // The logarithm of a positive parameter reaches the coordinate behind it, and is no mistake.
        model.Parameter("fused", new CustomDistribution("Fused", Support.Real, [scale], x => -(x * x) - Functions.Log(scale)));
        Assert.Throws<ArgumentException>("mean",
            () => new CustomDistribution("Mean", Support.Real, [], x => -x, mean: scale));
        Assert.Throws<ArgumentException>("prior", () => model.Parameter("y",
            new CustomDistribution("Foreign", Support.Real, [other], x => -(x * x))));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("y",
            new CustomDistribution("Mean", Support.Real, [], x => -(x * x), mean: Expr.Constant([1, 2])), 3));
    }

    [Fact]
    public void AnExceptionFromAFunctionReachesTheCallerAndLeavesTheModelUnchanged()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var before = model.Parameter("input", new Normal(0, 1));
        var broken = new CustomDistribution("Broken", Support.Real, [before], _ => throw new TimeoutException("mine"));
        Assert.Throws<TimeoutException>(() => model.Parameter("x", broken));
        Assert.Throws<TimeoutException>(() => model.Observe("x", broken, [1]));
        Assert.Equal(["input"], model.Compile().Parameters.Select(p => p.Name));
        model.Parameter("x", new CustomDistribution("Late", Support.Real, [], x => -(x * x),
            (_, _) => throw new TimeoutException("mine")));
        Assert.Throws<TimeoutException>(() => model.SamplePrior(1, 1, token));
    }

    [Fact]
    public void ADrawOutsideTheSupportIsRefused()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var (support, range, values) in new[]
        {
            (Support.Real, "finite", new[] { double.NaN, double.PositiveInfinity }),
            (Support.Positive, "more than 0", [0, -1, double.NaN, double.PositiveInfinity]),
            (Support.NonNegative, "0 or more", [-double.Epsilon, double.NaN]),
            (Support.Unit, "more than 0 and less than 1", [0, 1, 1.5, -0.1, double.NaN]),
        })
        {
            foreach (var value in values)
            {
                var wrong = new CustomDistribution("Wrong", support, [], x => -x, (_, _) => value);
                var model = new Model();
                model.Parameter("x", wrong);
                var error = Assert.Throws<ArithmeticException>(() => model.SamplePrior(1, 1, token));
                Assert.StartsWith($"The distribution 'Wrong' of 'x' drew a value that is not {range}, at chain 0, draw 0",
                    error.Message, StringComparison.Ordinal);

                var outcome = new Model();
                outcome.Parameter("free", new Normal(0, 1));
                outcome.Outcome("y", wrong, 2);
                Assert.Throws<ArithmeticException>(() => outcome.Simulate(outcome.SamplePrior(1, 1, token), 1, token));
                Assert.Throws<ArithmeticException>(() => wrong.CheckDraws(1));
            }
        }

        // A simulated value can be exactly 0. A parameter cannot, because its coordinate would be infinite.
        var zero = new CustomDistribution("Zero", Support.NonNegative, [], x => -x, (_, _) => 0);
        var zeros = new Model();
        zeros.Parameter("free", new Normal(0, 1));
        zeros.Outcome("y", zero, 1);
        Assert.Equal([0.0], zeros.Simulate(zeros.SamplePrior(1, 1, token), 1, token)["y"].Draws());
        var impossible = new Model();
        impossible.Parameter("x", zero);
        Assert.Throws<ArithmeticException>(() => impossible.SamplePrior(1, 1, token));
    }

    [Fact]
    public void AFunctionThatKeepsTheRandomNumbersFails()
    {
        var token = TestContext.Current.CancellationToken;
        IRandomSource? kept = null;
        var model = new Model();
        model.Parameter("x", new CustomDistribution("Keeper", Support.Real, [], x => -x,
            (_, rng) => (kept ??= rng).NextDouble()), s_site);
        var error = Assert.Throws<InvalidOperationException>(() => model.SamplePrior(2, 1, token));
        Assert.Contains("only during the call", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => kept!.NextUInt32());
    }

    // The function takes a different number of random numbers each time.
    [Fact]
    public async Task TheSameSeedGivesTheSameDrawsOnEveryThread()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var before = model.Parameter("before", new Normal(0, 1));
        model.Parameter("x", new CustomDistribution("Greedy", Support.Real, [before], x => -0.5 * (x * x), Greedy), s_site);
        model.Parameter("after", new Normal(0, 1));
        model.Outcome("y", new CustomDistribution("Greedy", Support.Real, [before], x => -0.5 * (x * x), Greedy), 4);
        var compiled = model.Compile();
        double[][] Run()
        {
            var prior = compiled.SamplePrior(300, 8, token);
            var outcomes = compiled.Simulate(prior, 9, token);
            return [prior["before"].Draws(), prior["x"].Draws(2), prior["after"].Draws(), outcomes["y"].Draws(3)];
        }

        var expected = Run();
        foreach (var actual in await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(Run, token))))
        {
            Assert.Equal(expected, actual);
        }

        static double Greedy(ReadOnlySpan<double> inputs, IRandomSource rng)
        {
            var total = inputs[0];
            while (rng.NextDouble() < 0.7)
            {
                total += rng.NextDouble();
            }

            return total;
        }
    }

    [Fact]
    public void ADeclarationNeedsEveryPart()
    {
        static Expr Density(Expr x) => -x;
        Assert.Throws<ArgumentException>("name", () => new CustomDistribution(" ", Support.Real, [], Density));
        Assert.Throws<ArgumentNullException>("support", () => new CustomDistribution("X", null!, [], Density));
        Assert.Throws<ArgumentNullException>("inputs", () => new CustomDistribution("X", Support.Real, null!, Density));
        Assert.Throws<ArgumentException>("inputs", () => new CustomDistribution("X", Support.Real, [null!], Density));
        Assert.Throws<ArgumentNullException>("logDensity", () => new CustomDistribution("X", Support.Real, [], null!));

        // The inputs are a copy, so a later change of the array has no effect.
        Expr[] inputs = [1, 2];
        var gumbel = new CustomDistribution("X", Support.Real, inputs, x => -(x * x), (values, _) => values[0]);
        inputs[0] = 5;
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", gumbel);
        Assert.Equal(1, model.SamplePrior(1, 1, token)["x"].Draws()[0]);
    }

    [Fact]
    public void AnObservedValueMustBeInTheSupport()
    {
        foreach (var (support, good, bad) in new (Support, double[], double[])[]
        {
            (Support.Real, [-1e300, 0, 5], [double.NaN]),
            (Support.Positive, [double.Epsilon, 5], [0, -1]),
            (Support.NonNegative, [0, 5], [-double.Epsilon]),
            (Support.Unit, [double.Epsilon, 0.5], [0, 1, 2]),
        })
        {
            var flat = new CustomDistribution("Flat", support, [], x => 0 * x);
            foreach (var value in bad)
            {
                Assert.Throws<ArgumentException>("observed", () => new Model().Observe("y", flat, [.. good, value]));
            }

            new Model().Observe("y", flat, good);
        }
    }

    [Fact]
    public void TheCheckPassesForCorrectDistributions()
    {
        foreach (var name in CustomDistributionTests.Names)
        {
            foreach (var input in new[] { 0.05, 0.4, 3, 40 })
            {
                CustomDistributionTests.Copy(name, input).CheckDensity();
            }

            CustomDistributionTests.Copy(name, 0.7).CheckDraws(1);
        }

        // A tail so heavy that the mean does not exist, a density that is infinite at both limits, and two sharp peaks.
        CustomDistributionTests.HalfCauchy(5).CheckDraws(2);
        CustomDistributionTests.HalfCauchy(1e-6).CheckDensity();
        CustomDistributionTests.Copy("Beta", 0.02).CheckDensity();
        CustomDistributionTests.TwoNormals(0.4, -7.13, 11.4, 0.03).CheckDraws(3);
        var cauchy = new CustomDistribution("Cauchy", Support.Real, [], x => -Math.Log(Math.PI) - Functions.Log(1 + (x * x)),
            (_, rng) => Math.Tan(Math.PI * (rng.NextDouble() - 0.5)));
        cauchy.CheckDraws(4);
        Gumbel(1.5, GumbelDraw).CheckDraws(5);

        // The draws show where a narrow peak is. Without them the check fails, and does not pass by mistake.
        var narrow = CustomDistributionTests.TwoNormals(0.4, 1000, 1001, 0.001);
        narrow.CheckDraws(6);
        Assert.Contains("missed a narrow peak", Assert.Throws<InvalidOperationException>(narrow.CheckDensity).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheCheckFindsAWrongDensityOrDraw()
    {
        var unscaled = new CustomDistribution("Bare", Support.Real, [], x => -0.5 * (x * x));
        Fails("adds up to 2.50663 and not to 1", unscaled.CheckDensity);
        var slightly = new CustomDistribution("Near", Support.Real, [],
            x => (-0.5 * (x * x)) - (0.5 * Math.Log(2 * Math.PI)) + 2e-6);
        Fails("and not to 1", slightly.CheckDensity);
        // This caller added the change of variables, which the model also adds.
        Fails("and not to 1", new CustomDistribution("Twice", Support.Positive, [], x => -x + Functions.Log(x) + 0.3).CheckDensity);
        Fails("infinite", new CustomDistribution("Pole", Support.Real, [], x => Functions.Exp(x * x)).CheckDensity);
        Fails("has no way to draw", () => unscaled.CheckDraws(1));

        // Draws with a scale 5% too large, with a sign error, and with a single value.
        Fails("do not match", () => Gumbel(1, (i, rng) => 1.05 * GumbelDraw(i, rng)).CheckDraws(1));
        Fails("do not match", () => Gumbel(1, (i, rng) => -GumbelDraw(i, rng)).CheckDraws(1));
        Fails("do not match", () => Gumbel(1, (_, _) => 0.4).CheckDraws(1));

        var model = new Model();
        var scale = model.Parameter("scale", new HalfNormal(1));
        Fails("one fixed number for each input", CustomDistributionTests.HalfCauchy(scale).CheckDensity);
        Fails("one fixed number for each input", CustomDistributionTests.HalfCauchy(Expr.Constant([1, 2])).CheckDensity);

        static void Fails(string message, Action check) =>
            Assert.Contains(message, Assert.Throws<InvalidOperationException>(check).Message, StringComparison.Ordinal);
    }

    // The bound allows one failure in ten million seeds. A mistake in it would show in a few hundred.
    [Fact]
    [Trait("Tier", "Slow")]
    public void CorrectDrawsPassForEverySeed()
    {
        var gumbel = Gumbel(0.8, GumbelDraw);
        Parallel.For(0, 300, seed => gumbel.CheckDraws((ulong)seed));
    }

    private static Expr Square(Expr x) => x * x;

    private static double GumbelDraw(ReadOnlySpan<double> inputs, IRandomSource rng) =>
        inputs[0] - (inputs[1] * Math.Log(-Math.Log(rng.NextDouble())));

    private static CustomDistribution Gumbel(Expr scale, DrawFunction? draw, Expr? location = null)
    {
        var center = location ?? 0.5;
        return new("Gumbel", Support.Real, [center, scale], x =>
        {
            var z = (x - center) / scale;
            return -z - Functions.Exp(-z) - Functions.Log(scale);
        }, draw, center + (0.5772156649015329 * scale));
    }

    private static void CheckRefused(string problem, CustomDistribution distribution, Model? model = null,
        string[]? names = null)
    {
        model ??= new Model();
        foreach (var (parameter, declare) in new (string, Action)[]
        {
            ("prior", () => model.Parameter("x", distribution, s_site)),
            ("likelihood", () => model.Observe("x", distribution, [0.1, 0.2, 0.3])),
            ("distribution", () => model.Outcome("x", distribution, 3)),
        })
        {
            var error = Assert.Throws<ArgumentException>(parameter, declare);
            Assert.StartsWith($"The density function of '{distribution.Name}' {problem}", error.Message, StringComparison.Ordinal);
        }

        // The name is still free, and nothing was declared.
        model.Parameter("x", new Normal(0, 1));
        Assert.Equal([.. names ?? [], "x"], model.Compile().Parameters.Select(p => p.Name));
    }
}
