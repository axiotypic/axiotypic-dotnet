// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class StartingValuesTests
{
    private static readonly NutsOptions s_short = new(2143) { Chains = 4, Warmup = 20, Draws = 5 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ChainsStartAtValuesOnTheScalesOfTheModel()
    {
        var recorded = NutsSampler.SampleRecorded(Recall().Compile(), s_short, [Values(("start", [0.85]), ("rate", [0.1]))],
            cancellationToken: Token);
        Assert.True(recorded.Succeeded);
        Assert.Equal("supplied-v1", recorded.Record.Initialization);
        foreach (var chain in recorded.Record.Chains)
        {
            var position = Assert.Single(chain.Attempts).Position;
            Assert.Equal(Math.Log(0.85 / 0.15), position[0], 1e-14);
            Assert.Equal(Math.Log(0.1), position[1], 1e-14);
        }

        // The same coordinates give the same draws.
        var vector = recorded.Record.Chains[0].Attempts[0].Position.ToArray();
        var expected = Recall().Sample(s_short, [vector, vector, vector, vector], Token);
        var actual = Recall().Sample(s_short, [Values(("rate", [0.1]), ("start", [0.85]))], Token);
        Assert.Equal(expected["start"].Draws(), actual["start"].Draws());
        Assert.Equal(expected["rate"].Draws(), actual["rate"].Draws());
    }

    [Fact]
    public void EachChainCanHaveItsOwnValues()
    {
        IReadOnlyDictionary<string, double[]>[] starts =
            [.. Enumerable.Range(1, 4).Select(i => Values(("start", [0.2 * i]), ("rate", [0.05 * i])))];
        var record = NutsSampler.SampleRecorded(Recall().Compile(), s_short, starts, cancellationToken: Token).Record;
        for (var i = 0; i < 4; i++)
        {
            var position = Assert.Single(record.Chains[i].Attempts).Position;
            Assert.Equal(starts[i]["start"][0], Logistic(position[0]), 1e-14);
            Assert.Equal(starts[i]["rate"][0], Math.Exp(position[1]), 1e-14);
        }
    }

    [Fact]
    public void ANamedParameterKeepsItsValueAndLeavesTheOtherStartsAlone()
    {
        var compiled = Recall().Compile();
        var random = NutsSampler.SampleRecorded(compiled, s_short, cancellationToken: Token).Record;
        var partial = NutsSampler.SampleRecorded(compiled, s_short, [Values(("start", [0.85]))], cancellationToken: Token).Record;
        Assert.Equal("partly-supplied-uniform-minus2-plus2-v1", partial.Initialization);
        var rates = new HashSet<double>();
        for (var i = 0; i < 4; i++)
        {
            var position = Assert.Single(partial.Chains[i].Attempts).Position;
            Assert.Equal(Math.Log(0.85 / 0.15), position[0], 1e-14);
            Assert.Equal(random.Chains[i].Attempts[0].Position[1], position[1]);
            Assert.True(rates.Add(position[1]));
        }
    }

    [Fact]
    public void ARejectedStartDrawsOnlyTheOthersAgain()
    {
        // The density needs x above zero, and random starts give that half of the time.
        var compiled = PositiveOnly();
        var options = s_short with { Chains = 8 };
        var run = NutsSampler.SampleRecorded(compiled, options, [Values(("kept", [0.25]))], cancellationToken: Token);
        Assert.True(run.Succeeded);
        Assert.Contains(run.Record.Chains, chain => chain.Attempts.Length > 1);
        foreach (var chain in run.Record.Chains)
        {
            Assert.All(chain.Attempts, attempt => Assert.Equal(0.25, attempt.Position[1]));
            Assert.Equal(chain.Attempts.Length, chain.Attempts.Select(attempt => attempt.Position[0]).Distinct().Count());
            Assert.All(chain.Attempts.SkipLast(1), attempt => Assert.Equal(StartStatus.NonfiniteDensity, attempt.Status));
        }

        using var file = new MemoryStream();
        run.Record.Save(file);
        file.Position = 0;
        var replay = SamplingRecord.Load(file).Replay(compiled, 4, Token);
        Assert.True(replay.Succeeded);
        Assert.Equal("partly-supplied-uniform-minus2-plus2-v1", replay.Record.Initialization);
        for (var i = 0; i < options.Chains; i++)
        {
            Assert.Equal(run.Record.Chains[i].Attempts.Select(attempt => attempt.Position.ToArray()),
                replay.Record.Chains[i].Attempts.Select(attempt => attempt.Position.ToArray()));
            Assert.Equal(run.Sample.Chains[i].Values.ToArray(), replay.Sample.Chains[i].Values.ToArray());
        }
    }

    [Fact]
    public void AStartThatCannotWorkFailsAfterOneTryOrAHundred()
    {
        var compiled = PositiveOnly();
        var all = NutsSampler.SampleRecorded(compiled, s_short, [Values(("x", [-1]), ("kept", [0]))], cancellationToken: Token);
        Assert.False(all.Succeeded);
        Assert.Single(all.Record.Chains[0].Attempts);
        Assert.Equal("startingValues", Assert.IsType<ArgumentException>(all.Failure).ParamName);

        var some = NutsSampler.SampleRecorded(compiled, s_short, [Values(("x", [-1]))], cancellationToken: Token);
        Assert.False(some.Succeeded);
        Assert.Equal(100, some.Record.Chains[0].Attempts.Length);
        Assert.Contains("kept the starting values that you set", some.Failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ChainsCanSetDifferentParameters()
    {
        var compiled = Recall().Compile();
        var options = s_short with { Chains = 3 };
        var run = NutsSampler.SampleRecorded(compiled, options,
            [Values(("start", [0.85]), ("rate", [0.1])), Values(("rate", [0.2])), Values()], cancellationToken: Token);
        var random = NutsSampler.SampleRecorded(compiled, options, cancellationToken: Token).Record;
        Assert.Equal(Math.Log(0.1), run.Record.Chains[0].Attempts[0].Position[1], 1e-14);
        Assert.Equal(random.Chains[1].Attempts[0].Position[0], run.Record.Chains[1].Attempts[0].Position[0]);
        Assert.Equal(random.Chains[2].Attempts[0].Position.ToArray(), run.Record.Chains[2].Attempts[0].Position.ToArray());

        using var file = new MemoryStream();
        run.Record.Save(file);
        file.Position = 0;
        var loaded = SamplingRecord.Load(file);
        Assert.Equal(run.Sample!.Chains[0].Values.ToArray(), loaded.Replay(compiled, cancellationToken: Token).Sample!.Chains[0].Values.ToArray());
    }

    [Fact]
    public void WorkersDoNotChangeTheStarts()
    {
        var one = Run(1);
        var four = Run(4);
        Assert.Equal(one["x"].Draws(), four["x"].Draws());
        Assert.Equal(one["kept"].Draws(), four["kept"].Draws());

        Posterior Run(int workers) => PositiveOnly().Sample(s_short with { MaxDegreeOfParallelism = workers },
            [Values(("kept", [0.25]))], Token);
    }

    [Fact]
    public void EveryKindOfParameterConvertsToCoordinatesAndBack()
    {
        var model = new Model();
        var sites = new Dimension("site", ["North", "South", "East"]);
        var region = GroupIndex.Create(Series.Create(["a", "b", "a", "b"], name: "region"), ["a", "b"]);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("dose", [1, 2]).Build().Schema;
        _ = model.Parameter("real", new Normal(0, 1), sites);
        _ = model.Parameter("positive", new Exponential(1));
        _ = model.Parameter("unit", new Beta(2, 2), sites);
        _ = model.Parameter("between", new Uniform(-3, 5));
        _ = model.Parameter("above", new Truncated(new Normal(0, 1), lower: 2));
        _ = model.Parameter("below", new Truncated(new Normal(0, 1), upper: -1));
        _ = model.CoefficientsByColumn("mixed", design, [(design.Columns[0], new Normal(0, 1)), (design.Columns[1], new Exponential(1))]);
        _ = model.Coefficients("slopes", design, new Normal(0, 1));
        _ = model.Proportions("shares", new Dirichlet(1, 1, 1, 1));
        _ = model.ProportionsBy("sharesBy", new Dirichlet(2, 1, 1), region);
        var scale = model.Parameter("scale", new HalfNormal(1));
        _ = model.ZeroSumEffects("effect", scale, sites);
        _ = model.ZeroSumEffects("contrast", scale, sites, ZeroSumCoordinates.EffectScale);
        var compiled = model.Compile();

        var values = Values(
            ("real", [-1.5, 0, 1e6]),
            ("positive", [1e-300]),
            ("unit", [0.25, 1e-12, 1 - 1e-12]),
            ("between", [4.999]),
            ("above", [2.0001]),
            ("below", [-40]),
            ("mixed", [-0.5, 0.75]),
            ("slopes", [3, -4]),
            ("shares", [0.1, 0.2, 0.7 - 1e-9, 1e-9]),
            ("sharesBy", [0.5, 0.25, 0.25, 0.01, 0.01, 0.98]),
            ("scale", [2]),
            ("effect.z", [0.5, -0.25]),
            ("contrast.contrast", [1.5, 2.5]));
        Assert.Equal(compiled.Parameters.Select(parameter => parameter.Name).Order(), values.Keys.Order());

        // The sampler's own conversion gives the values back. It is separate code.
        var position = Assert.Single(compiled.ToPositions([values], 1));
        Assert.All(position, coordinate => Assert.True(double.IsFinite(coordinate)));
        foreach (var parameter in compiled.Parameters)
        {
            var draws = new VariableDraws(1, 1, parameter);
            draws.Store(0, 0, position.AsSpan(parameter.Offset, parameter.Length), parameter.Transform, parameter.Bounds);
            var expected = values[parameter.Name];
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], draws.Row(0, 0)[i], 1e-13 * Math.Abs(expected[i]));
            }
        }
    }

    [Theory]
    [InlineData(-1e15, 1e15)]
    [InlineData(-1e15, 2.5e15)]
    [InlineData(-2.5e15, 1e15)]
    public void AStartInsideAWideIntervalKeepsItsValue(double lower, double upper)
    {
        // The density is finite only above 0, which is a tiny part of the interval away from the start.
        var model = new Model();
        var x = model.Parameter("x", new Uniform(lower, upper));
        model.AddLogDensity(Functions.Log(x));
        var run = NutsSampler.SampleRecorded(model.Compile(), s_short, [Values(("x", [1.0]))], cancellationToken: Token);
        Assert.True(run.Succeeded, run.Failure?.Message);
        var start = Assert.Single(run.Record.Chains[0].Attempts).Position[0];
        Assert.Equal(Math.Log((1 - lower) / (upper - 1)), start, 5e-16);
    }

    [Theory]
    [InlineData(0, 1, 1e-310, -713.8013788281542)]
    [InlineData(-double.MaxValue, double.MaxValue, double.MaxValue / 2, 1.0986122886681098)]
    [InlineData(-double.MaxValue, double.MaxValue, -double.MaxValue / 2, -1.0986122886681098)]
    public void AStartConvertsWhenARatioOrADistanceDoesNotFitInADouble(double lower, double upper, double value, double expected)
    {
        var model = new Model();
        _ = model.Parameter("x", new Uniform(lower, upper));
        var position = Assert.Single(model.Compile().ToPositions([Values(("x", [value]))], 1));
        Assert.Equal(expected, Assert.Single(position), 1e-12);
    }

    [Fact]
    public void TheMessagesDoNotFollowTheCurrentCulture()
    {
        var model = new Model();
        _ = model.Parameter("x", new Uniform(-0.5, 1.5));
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("") { NumberFormat = new NumberFormatInfo { NumberDecimalSeparator = ",", NegativeSign = "~" } };
            var error = Assert.Throws<ArgumentException>(() => model.Sample(s_short, [Values(("x", [-2.5]))], Token));
            Assert.StartsWith("'x' cannot start at -2.5. Use a value strictly between -0.5 and 1.5.", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Theory]
    [InlineData("start", new[] { 1.5 }, "'start' cannot start at 1.5. Use a value strictly between 0 and 1.")]
    [InlineData("start", new[] { 0.0 }, "'start' cannot start at 0. Use a value strictly between 0 and 1.")]
    [InlineData("rate", new[] { -0.1 }, "'rate' cannot start at -0.1. Use a value above 0.")]
    [InlineData("rate", new[] { double.PositiveInfinity }, "'rate' cannot start at")]
    [InlineData("rate", new[] { double.NaN }, "'rate' cannot start at NaN.")]
    [InlineData("rate", new[] { 0.1, 0.2 }, "'rate' needs 1 starting value, not 2.")]
    [InlineData("rate", null, "'rate' needs 1 starting value, not 0.")]
    [InlineData("Rate", new[] { 0.1 }, "The model has no parameter named 'Rate'. It has 'start', 'rate'.")]
    [InlineData("half", new[] { 0.5 }, "'half' is a calculation, so it cannot have a starting value.")]
    public void AValueThatDoesNotFitThrowsBeforeSampling(string name, double[]? values, string message)
    {
        var model = Recall();
        _ = model.Deterministic("half", Expr.Constant(0.5));
        var progress = new SamplingProgress(4);
        foreach (var error in new[]
        {
            Assert.Throws<ArgumentException>("startingValues", () => model.Sample(s_short, [Values((name, values!))], Token)),
            Assert.Throws<ArgumentException>("startingValues", () => NutsSampler.SampleRecorded(model.Compile(), s_short,
                [Values((name, values!))], progress, Token)),
        })
        {
            Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
        }

        // The monitor is still free for the corrected call.
        Assert.True(NutsSampler.SampleRecorded(model.Compile(), s_short, [Values(("rate", [0.1]))], progress, Token).Succeeded);
    }

    [Fact]
    public void TheNumberOfSetsMustBeOneOrTheNumberOfChains()
    {
        var one = Values(("rate", [0.1]));
        Reject([one, one], "Supply one set of starting values for all chains, or one for each of the 4 chains. There are 2.");
        Reject([], "Supply one set of starting values for all chains");
        Reject([one, one, one, null!], "A set of starting values is null.");

        static void Reject(IReadOnlyDictionary<string, double[]>[] sets, string message)
        {
            var error = Assert.Throws<ArgumentException>("startingValues", () => Recall().Sample(s_short, sets, Token));
            Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(new[] { 0.5, 0.5 }, "'shares' needs 3 starting values, not 2.")]
    [InlineData(new[] { 0.5, 0.25, 0.2 }, "The starting values of 'shares' must be above 0 and add up to 1.")]
    [InlineData(new[] { 0.5, 0.5, 0.0 }, "The starting values of 'shares' must be above 0 and add up to 1.")]
    [InlineData(new[] { 0.5, 0.75, -0.25 }, "The starting values of 'shares' must be above 0 and add up to 1.")]
    [InlineData(new[] { 0.5, 0.5, double.NaN }, "The starting values of 'shares' must be above 0 and add up to 1.")]
    public void ProportionsMustAddUpToOne(double[] shares, string message)
    {
        var model = new Model();
        _ = model.Proportions("shares", new Dirichlet(1, 1, 1));
        var error = Assert.Throws<ArgumentException>("startingValues", () => model.Sample(s_short, [Values(("shares", shares))], Token));
        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMessageNamesTheElementAndTheEffect()
    {
        var model = new Model();
        var sites = new Dimension("site", ["North", "South"]);
        var scale = model.Parameter("scale", new Exponential(1), sites);
        _ = model.ZeroSumEffects("effect", Functions.Sum(scale), sites);
        var element = Assert.Throws<ArgumentException>(() => model.Sample(s_short, [Values(("scale", [1, -2]))], Token));
        Assert.StartsWith("'scale[South]' cannot start at -2. Use a value above 0.", element.Message, StringComparison.Ordinal);
        var effect = Assert.Throws<ArgumentException>(() => model.Sample(s_short, [Values(("effect", [1, -1]))], Token));
        Assert.StartsWith("'effect' is a calculation, so it cannot have a starting value.", effect.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACallThatPassesNullForThePositionsStillStartsAtRandom()
    {
        var expected = Recall().Sample(s_short, cancellationToken: Token)["rate"].Draws();
        Assert.Equal(expected, Recall().Sample(s_short, null, Token)["rate"].Draws());
        Assert.Equal(expected, Recall().Compile().Sample(s_short, null, Token)["rate"].Draws());
        var run = NutsSampler.SampleRecorded(Recall().Compile(), s_short, null, Token);
        Assert.Equal("uniform-minus2-plus2-v1", run.Record.Initialization);
    }

    private static Dictionary<string, double[]> Values(params (string Name, double[] Values)[] values) =>
        values.ToDictionary(value => value.Name, value => value.Values);

    private static double Logistic(double x) => 1 / (1 + Math.Exp(-x));

    // The example of issue 2143: five groups of 60 people recalled a list after 0 to 14 days.
    private static Model Recall()
    {
        double[] days = [0, 1, 3, 7, 14];
        var model = new Model();
        var start = model.Parameter("start", new Uniform(0, 1));
        var rate = model.Parameter("rate", new Exponential(1));
        model.Observe("recalled", new Binomial(start * Functions.Exp(-rate * days)), Response.Binomial([51, 44, 35, 22, 12], 60));
        return model;
    }

    private static CompiledModel PositiveOnly()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var kept = model.FreeParameter("kept");
        model.AddLogDensity(Functions.Log(x) - 0.5 * x * x - 0.5 * kept * kept);
        return model.Compile();
    }
}
