// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CalculationTests
{
    private static readonly double[] s_y = [1.2, 0.4, 2.2, 0.9, 1.7, 1.1];

    private static readonly NutsOptions s_options = new(1) { Chains = 2, Warmup = 100, Draws = 50 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Each of these has a response, or an unrelated outcome, that stops PredictExpectedResponse.
    private static readonly Dictionary<string, Action<Model, Expr, Expr>> s_withoutMeans = new()
    {
        ["logLikelihoods"] = (model, mu, sd) => model.ObserveLogLikelihoods("y",
            -0.5 * ((s_y - mu) / sd) * ((s_y - mu) / sd) - Functions.Log(sd) - 0.5 * Math.Log(2 * Math.PI),
            LikelihoodKind.Density, s_y),
        ["customDistribution"] = (model, mu, sd) => model.Observe("y",
            new CustomDistribution("Mine", DistributionSupport.Real, [mu, sd], (y, inputs) =>
                -0.5 * ((y - inputs[0]) / inputs[1]) * ((y - inputs[0]) / inputs[1]) - Functions.Log(inputs[1])
                - 0.5 * Math.Log(2 * Math.PI)), s_y),
        ["cauchy"] = (model, mu, sd) => model.Observe("y", new StudentT(1, mu, sd), s_y),
        ["estimatedDegrees"] = (model, mu, sd) =>
            model.Observe("y", new StudentT(model.Parameter("degrees", new Uniform(0.5, 3)), mu, sd), s_y),
        ["unseenGroup"] = (model, mu, sd) =>
        {
            model.Observe("y", new Normal(mu, sd), s_y);
            var design = new DesignMatrixBuilder(3).Intercept().Build();
            var spec = new RegressionSpec(design, Response.Gaussian([0d, 1, 2]), Link.Identity)
                .WithVarying(Schools("A", "B", "A"), design);
            var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
            var effect = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
            model.Observe("score", spec, beta, 1, varying: [effect]);
            model.OutcomeWithNewGroups("next", spec, design, beta, [effect.ForPrediction<string>(design, ["A", "C", "D"])],
                standardDeviation: 1);
        },
    };

    public static TheoryData<string> WithoutMeans => [.. s_withoutMeans.Keys];

    // The code in Predictions.md, under "Calculate another quantity". CalculationTests.fs runs the F# version.
    [Fact]
    public void TheExampleGivesAMedianNearTheOneInTheGuide()
    {
        double[] y = [1.2, 0.4, 2.2, 0.9, 1.7, 1.1];
        var scores = new Model();
        var mu = scores.Parameter("mu", new Normal(0, 5));
        var sd = scores.Parameter("sd", new HalfNormal(2));
        scores.Observe("y", new Normal(mu, sd), y);
        var fit = scores.Sample(new NutsOptions(1), cancellationToken: Token);

        var ratio = scores.Calculate(fit, "ratio", sd / mu, cancellationToken: Token);

        // A sum over a grid of 26,000 means and 2,500 standard deviations gives a median of 0.5900.
        var precision = ratio.QuantilePrecision(0.5);
        Assert.InRange(precision.MonteCarloStandardError, 0, 0.01);
        Assert.InRange(Math.Abs(precision.Estimate - 0.5900), 0, 4 * precision.MonteCarloStandardError);

        var names = new Dimension("quantity", ["ratio", "difference"]);
        var several = scores.Calculate(fit, "compare", Functions.Concat(sd / mu, mu - sd), names, Token);
        Assert.Equal(["compare[ratio]", "compare[difference]"], several.Summaries(Token).Select(row => row.Name));
        Assert.Equal(ratio.Draws(), several.Draws(0));
        Assert.Equal(fit["mu"].Draws().Zip(fit["sd"].Draws(), (a, b) => a - b), several.Draws(1));
    }

    [Fact]
    public void EachValueComesFromTheParametersAtTheSameDraw()
    {
        var (model, mu, sd) = Declare();
        var fit = model.Sample(new NutsOptions(1), cancellationToken: Token);
        var ratio = model.Calculate(fit, "ratio", sd / mu, cancellationToken: Token);
        AssertRatio(fit, ratio);
        Assert.Equal(("ratio", 1, true), (ratio.Name, ratio.Length, ratio.IsDeterministic));
        Assert.Equal(ratio.Draws(), model.Compile().Calculate(fit, "ratio", sd / mu, cancellationToken: Token).Draws());

        // The model can also record the calculation. Both ways give the same bits and the same summary.
        model.Deterministic("ratio", sd / mu);
        var recorded = model.PredictExpectedResponse(fit, Token)["ratio"];
        Assert.Equal(recorded.Draws(), ratio.Draws());
        Assert.Equal(Summary(recorded), Summary(ratio));
    }

    [Theory]
    [MemberData(nameof(WithoutMeans))]
    public void AResponseWithoutAMeanDoesNotStopACalculation(string kind)
    {
        var (model, mu, sd) = Declare(s_withoutMeans[kind]);
        var fit = model.Sample(s_options, cancellationToken: Token);
        AssertRatio(fit, model.Calculate(fit, "ratio", sd / mu, cancellationToken: Token));

        // The case is a real one only while predictions refuse the model.
        Assert.ThrowsAny<SystemException>(() => model.PredictExpectedResponse(fit, Token));
    }

    [Theory]
    [MemberData(nameof(WithoutMeans))]
    public void AReloadedFitGivesTheSameValues(string kind)
    {
        var (model, mu, sd) = Declare(s_withoutMeans[kind]);
        var fit = model.Sample(s_options, cancellationToken: Token);
        var expected = model.Calculate(fit, "ratio", sd / mu, cancellationToken: Token);
        var loaded = Reload(fit);
        Assert.Equal(expected.Draws(), model.Calculate(loaded, "ratio", sd / mu, cancellationToken: Token).Draws());

        var (again, m, s) = Declare(s_withoutMeans[kind]);
        Assert.Equal(expected.Draws(), again.Calculate(loaded, "ratio", s / m, cancellationToken: Token).Draws());
    }

    [Fact]
    public void PriorAndResampledDrawsKeepTheirOrder()
    {
        var (model, mu, sd) = Declare();
        var prior = model.SamplePrior(40, 3, Token);
        var fit = model.Sample(s_options, cancellationToken: Token);
        var selected = fit.Reweight(draw => draw["mu"], cancellationToken: Token).Resample(5, Token);
        foreach (var source in (ParameterDraws[])[prior, selected, fit.Keep("sd", "mu"), Reload(prior), Reload(selected)])
        {
            AssertRatio(source, model.Calculate(source, "ratio", sd / mu, cancellationToken: Token));
        }

        // Selected rows are not steps of a sampler, so they have no effective sample size.
        var unordered = model.Calculate(selected, "ratio", sd / mu, cancellationToken: Token);
        Assert.True(double.IsNaN(Summary(unordered).EffectiveSampleSize));
        var ordered = model.Calculate(fit, "ratio", sd / mu, cancellationToken: Token);
        Assert.True(double.IsFinite(Summary(ordered).EffectiveSampleSize));
    }

    [Fact]
    public void ReweightedDrawsKeepTheirWeights()
    {
        var (model, mu, sd) = Declare();
        var fit = model.Sample(s_options, cancellationToken: Token);
        var weighted = fit.Reweight(draw => draw is { Chain: 1, Draw: 4 } ? double.NegativeInfinity : 0.7 * draw["mu"],
            smooth: false, Token);
        var weights = weighted.Weights();
        var ratio = model.Calculate(weighted, "ratio", sd / mu, cancellationToken: Token);
        Assert.Equal(weights, weighted.Weights());

        // An excluded draw has no value. Every other draw has the one from its own row.
        var values = ratio.Draws();
        var expected = fit["sd"].Draws().Zip(fit["mu"].Draws(), (a, b) => a / b).ToArray();
        var excluded = fit.Draws + 4;
        Assert.Equal(0, weights[excluded]);
        Assert.True(double.IsNaN(values[excluded]));
        expected[excluded] = values[excluded] = 0;
        Assert.Equal(expected, values);

        var mean = weights.Zip(values, (w, x) => w * x).Sum();
        Assert.Equal(mean, Summary(ratio).Mean, 1e-12);
        Assert.NotEqual(expected.Average(), Summary(ratio).Mean, 1e-3);
        Assert.Equal(weights.Zip(values, (w, x) => x > 0.5 ? w : 0).Sum(), ratio.Probability(x => x > 0.5), 1e-12);
        var reloaded = model.Calculate(Reload(weighted), "ratio", sd / mu, cancellationToken: Token);
        Assert.Equal(ratio.Draws().Select(BitConverter.DoubleToInt64Bits), reloaded.Draws().Select(BitConverter.DoubleToInt64Bits));
        Assert.Equal(Summary(ratio), Summary(reloaded));
    }

    [Fact]
    public void AnUpdateWithANewParameterKeepsItsRowsAndWeights()
    {
        var (model, mu, sd) = Declare();
        var fit = model.Sample(s_options, cancellationToken: Token);
        var batch = fit.BeginUpdate();
        batch.RetainAll();
        batch.Observe("later", new Normal(batch.Fitted("mu") + batch.Parameter("shift", new Normal(0, 1)), 1), [2d]);
        var updated = batch.Update(3, cancellationToken: Token);
        var ratio = model.Calculate(updated, "ratio", sd / mu, cancellationToken: Token);
        AssertRatio(updated, ratio);
        Assert.Equal(updated.Weights().Zip(ratio.Draws(), (w, x) => w * x).Sum(), Summary(ratio).Mean, 1e-12);

        // The graph of the update is another model.
        var error = Assert.Throws<ArgumentException>("value",
            () => model.Calculate(updated, "twice", 2 * batch.Fitted("mu"), cancellationToken: Token));
        Assert.StartsWith("Use an expression from this model.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACalculationLeavesTheModelUnchanged()
    {
        var (model, mu, sd) = Declare();
        model.Deterministic("twice", 2 * mu);
        var before = model.Compile();
        var fit = before.Sample(s_options, cancellationToken: Token);

        // The label can also be a name that the model already uses.
        foreach (var name in (string[])["ratio", "mu", "twice", "y"])
        {
            Assert.Equal(name, model.Calculate(fit, name, sd / mu, cancellationToken: Token).Name);
        }

        var after = model.Compile();
        Assert.Equal(before.Outputs, after.Outputs);
        Assert.Equal(before.Parameters, after.Parameters);
        Assert.Same(before.DensityId, after.DensityId);
        Assert.Equal(2 * fit["mu"].Draws()[7], model.PredictExpectedResponse(fit, Token)["twice"].Draws()[7]);
        model.Deterministic("ratio", sd / mu);
        Assert.Equal(["twice", "ratio"], model.Compile().Outputs.Select(output => output.Name));
    }

    [Fact]
    public void NamesOfTheElementsFollowTheRulesOfDeterministic()
    {
        var groups = Schools("B", "A", "B");
        var sites = new Dimension("site", ["north", "south"]);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), groups);
        var site = model.Parameter("site", new Normal(0, 1), sites);
        var draws = model.SamplePrior(5, 1, Token);

        string[] keys = [.. draws["level"].Summaries(Token).Select(row => row.Name["level".Length..])];
        var squares = model.Calculate(draws, "square", level * level, cancellationToken: Token);
        Assert.Equal(keys.Select(key => "square" + key), squares.Summaries(Token).Select(row => row.Name));
        Assert.Equal(["x[0]", "x[1]"], Names(site, null));
        Assert.Equal(["x[north]", "x[south]"], Names(site, sites));

        Refused(level, new Dimension("site", 3), "as many elements");
        Refused(site, Dimension.ForGroups(Schools("B", "A")), "different group dimension");
        Refused(site, new Dimension("site", ["south", "north"]), "another order");

        IEnumerable<string> Names(Expr value, Dimension? dimension) =>
            model.Calculate(draws, "x", value, dimension, Token).Summaries(Token).Select(row => row.Name);

        void Refused(Expr value, Dimension dimension, string reason)
        {
            var error = Assert.Throws<ArgumentException>(nameof(dimension),
                () => model.Calculate(draws, "x", value, dimension, Token));
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
            var same = Assert.Throws<ArgumentException>(nameof(dimension), () => model.Deterministic("x", value, dimension));
            Assert.Equal(same.Message, error.Message);
        }
    }

    [Fact]
    public void AnInvalidArgumentIsNamed()
    {
        var (model, mu, sd) = Declare();
        var draws = model.SamplePrior(5, 1, Token);
        Refused<ArgumentNullException>("source", null!, "ratio", sd / mu);
        Refused<ArgumentNullException>("name", draws, null!, sd / mu);
        Refused<ArgumentException>("name", draws, " ", sd / mu);
        Refused<ArgumentNullException>("value", draws, "ratio", null!);
        var error = Refused<ArgumentException>("value", draws, "ratio", Declare().Mu);
        Assert.StartsWith("Use an expression from this model.", error.Message, StringComparison.Ordinal);
        Assert.Throws<OperationCanceledException>(
            () => model.Calculate(draws, "ratio", sd / mu, null, new CancellationToken(true)));

        T Refused<T>(string parameter, ParameterDraws source, string name, Expr value) where T : ArgumentException =>
            Assert.Throws<T>(parameter, () => model.Calculate(source, name, value, cancellationToken: Token));
    }

    [Fact]
    public void DrawsThatDoNotFitTheModelAreRefused()
    {
        var (model, mu, sd) = Declare();
        var original = model.Compile();
        var fit = original.Sample(s_options, cancellationToken: Token);

        // Predictions need every parameter too, whether or not they use it.
        Refused("The draws omit 'sd'.", fit.Keep("mu"));
        Refused("Use draws of 'mu' from this model.", Declare().Model.SamplePrior(5, 1, Token));
        Refused("The draws come from another program", NetMCImportTests.Import("original"));

        // One observation more gives another posterior. The draws of the first fit do not describe it.
        const string Changed = "The data, priors or log factors of this model differ from those of the original fit.";
        model.Observe("more", new Normal(mu, sd), [9d]);
        var refit = model.Sample(s_options, cancellationToken: Token);
        Refused(Changed, fit);
        Refused(Changed, fit.Reweight(_ => 0, cancellationToken: Token));
        Assert.StartsWith(Changed, Assert.Throws<ArgumentException>("source",
            () => original.Calculate(refit, "x", mu, cancellationToken: Token)).Message, StringComparison.Ordinal);
        AssertRatio(fit, original.Calculate(fit, "ratio", sd / mu, cancellationToken: Token));
        AssertRatio(refit, model.Calculate(refit, "ratio", sd / mu, cancellationToken: Token));

        void Refused(string reason, ParameterDraws source)
        {
            var error = Assert.Throws<ArgumentException>(nameof(source),
                () => model.Calculate(source, "x", mu, cancellationToken: Token));
            Assert.StartsWith(reason, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ASnapshotRefusesAParameterThatCameLater()
    {
        var (model, mu, sd) = Declare();
        var snapshot = model.Compile();
        var draws = snapshot.SamplePrior(5, 1, Token);
        var later = model.Parameter("later", new Normal(0, 1));
        var error = Assert.Throws<ArgumentException>("value",
            () => snapshot.Calculate(draws, "sum", mu + later, cancellationToken: Token));
        Assert.StartsWith("The expression uses a parameter that was declared after this model was compiled.", error.Message,
            StringComparison.Ordinal);
        AssertRatio(draws, snapshot.Calculate(draws, "ratio", sd / mu, cancellationToken: Token));
    }

    [Fact]
    public void AValueThatIsNotFiniteNamesTheQuantityAndTheDraw()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var draws = model.SamplePrior(40, 3, Token);

        // The exponential function overflows above 709.78.
        var first = Array.FindIndex(draws["x"].Draws(), value => value > 0.70979);
        Assert.InRange(first, 1, 39);
        var huge = Functions.Exp(1000 * x);
        var error = Assert.Throws<ArithmeticException>(() => model.Calculate(draws, "huge", huge, cancellationToken: Token));
        Assert.Equal($"The value of 'huge' is not finite at chain 0, draw {first}.", error.Message);
        error = Assert.Throws<ArithmeticException>(
            () => model.Calculate(draws, "pair", Functions.Concat(x, huge), cancellationToken: Token));
        Assert.Equal($"The value of 'pair' is not finite at chain 0, draw {first}, element 1.", error.Message);

        // An infinity on the way to a finite result is no fault, as for Deterministic.
        Assert.Equal(0, model.Calculate(draws, "none", 1 / (1 + huge), cancellationToken: Token).Draws()[first]);

        // An update that rules out such a draw leaves nothing to calculate there.
        var possible = draws.Reweight(draw => draw["x"] > 0.70979 ? double.NegativeInfinity : 0, smooth: false, Token);
        Assert.True(double.IsNaN(model.Calculate(possible, "huge", huge, cancellationToken: Token).Draws()[first]));
    }

    // A log-sum ignores minus infinity, the log of zero. An overflow in one of its terms must not pass as one.
    [Fact]
    public void AnOverflowInATermOfALogSumIsRefusedWhateverElseUsesTheTerm()
    {
        var model = new Model();
        var x = model.Parameter("x", new Uniform(1, 1.1));
        var draws = model.SamplePrior(2, 42, Token);

        // The term is exactly 0, so the log-sum should be log(2). But -2e308 is too large for a double.
        var a = 1e308 * x;
        var large = -a - a;
        var total = Functions.LogAddExp(large + a + a, 0);
        foreach (var value in (Expr[])[total, Functions.Concat(total, Functions.Exp(large))])
        {
            Assert.Throws<ArithmeticException>(() => model.Calculate(draws, "x", value, cancellationToken: Token));
        }

        // Named calculations share their terms in the same way.
        model.Deterministic("total", total);
        model.Deterministic("share", Functions.Exp(large));
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(2, 42, Token));

        // A probability of exactly zero still adds nothing.
        var impossible = Functions.Log(0 * x) + x;
        var pair = model.Calculate(draws, "x", Functions.Concat(Functions.LogAddExp(impossible, 1), Functions.Exp(impossible)),
            cancellationToken: Token);
        Assert.Equal([1, 1], pair.Draws(0));
        Assert.Equal([0, 0], pair.Draws(1));
    }

    // A file has no identity for the density, so a call compares each saved curve with the one in the model.
    [Fact]
    public void AReloadedCurveIsCheckedWithoutTheOtherCalculations()
    {
        const int Draws = 200, Unrelated = 100_000;
        var (model, mu, sd) = Curve(1);
        var loaded = Reload(model.SamplePrior(Draws, 1, Token));
        model.Deterministic("unrelated", mu + new double[Unrelated]);
        var compiled = model.Compile();
        var token = Token;
        AssertRatio(loaded, compiled.Calculate(loaded, "ratio", sd / mu, cancellationToken: token));
        var allocated = AllocationCounter.Allocated(() => compiled.Calculate(loaded, "ratio", sd / mu, cancellationToken: token));
        Assert.InRange(allocated, Draws * sizeof(double), Unrelated);

        var (other, m, s) = Curve(1.5);
        var error = Assert.Throws<ArgumentException>(() => other.Calculate(loaded, "ratio", s / m, cancellationToken: token));
        Assert.Contains("The curve 'curve' has other values in the file.", error.Message, StringComparison.Ordinal);

        // The calculation before the curve gives the two different positions among the outputs.
        static (Model Model, Expr Mu, Expr Sd) Curve(double end)
        {
            var (model, mu, sd) = Declare((_, _, _) => { });
            model.Deterministic("twice", 2 * mu);
            model.GaussianProcess("curve", [0, end], model.Parameter("length", new HalfNormal(1)), 1);
            return (model, mu, sd);
        }
    }

    [Fact]
    public void ALargeModelAllocatesLittle()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(5, 1));
        var sd = model.Parameter("sd", new HalfNormal(2));
        model.Observe("y", new Normal(mu, sd), [.. Enumerable.Range(0, 5000).Select(i => 4 + i / 2500.0)]);
        var draws = model.SamplePrior(4000, 1, Token);
        var token = Token;
        var allocated = AllocationCounter.Allocated(() => model.Calculate(draws, "ratio", sd / mu, cancellationToken: token));

        // The result alone takes 32,000 bytes. One value for each row and draw would take 160,000,000.
        Assert.InRange(allocated, 32_000, 1 << 20);
    }

    [Fact]
    public void AMissingMeanNamesTheResponse()
    {
        var model = new Model();
        var degrees = model.Parameter("degrees", new Uniform(0.5, 3));
        var x = model.Parameter("x", new Normal(0, 1));
        model.Outcome("other", new Normal(x, 1), 2);
        model.Outcome("tails", new StudentT(degrees, x, 1), 2);
        var draws = model.SamplePrior(40, 1, Token);

        // The mean exists only above one degree of freedom.
        var first = Array.FindIndex(draws["degrees"].Draws(), value => value <= 1);
        Assert.InRange(first, 1, 39);
        AssertMessage($"The mean of 'tails' does not exist or is not finite at chain 0, draw {first}.", model, draws);
        Assert.Equal(40, model.Simulate(draws, 2, Token).Draws);
    }

    [Fact]
    public void OnlyAMeanThatIsNotFiniteIsReportedAsOne()
    {
        const string NoMean = "The mean of 'y' does not exist or is not finite at chain 0, draw 0.";
        const string Invalid = "Invalid 'y' at chain 0, draw 0.";
        Check(NoMean, (model, huge) => model.Outcome("y", new Normal(huge, 1), 1));
        Check(NoMean, (model, huge) => model.Outcome("y", new StudentT(1, 0, 1), 1));
        Check(NoMean, (model, huge) => model.Outcome("y", new HalfStudentT(1, 1), 1));
        Check(NoMean, (model, huge) => model.Outcome("y", new LogNormal(0, Functions.Log(huge / huge + 1e300)), 1));
        Check(NoMean, (model, huge) => model.Outcome("y", new Poisson(huge), 1));
        Check(NoMean, (model, huge) => model.Outcome("y", new MultivariateNormal(Functions.Concat(0, huge),
            model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(2)), Expr.Constant([1d, 1])), 1));
        Check(NoMean, (model, huge) => model.ObserveGaussianProcess("y", [0d, 1], [0d, 1], 1, 1, 1, mean: huge));

        // The mean is 0 here. The scale is at fault.
        Check(Invalid, (model, huge) => model.Outcome("y", new Normal(0, huge), 1));

        // Ordered answers have a probability for each answer and no mean.
        Check(Invalid, (model, huge) => model.Outcome("y", new OrderedLogistic(huge,
            model.Thresholds("cut", ["low", "middle", "high"], new Normal(0, 1), new HalfNormal(1))), 1));

        static void Check(string expected, Action<Model, Expr> declare)
        {
            var model = new Model();
            // Every value from this prior overflows the exponential function.
            var huge = Functions.Exp(model.Parameter("x", new Uniform(800, 900)));
            declare(model, huge);
            AssertMessage(expected, model, model.SamplePrior(2, 1, Token));
        }
    }

    private static GroupIndex<string> Schools(params string[] rows) =>
        GroupIndex.Create(Series.Create(rows, name: "school"), ["B", "A"]);

    private static ElementSummary Summary(VariableDraws values) => values.Summary(0, 0.9, Token);

    private static void AssertMessage(string expected, Model model, ParameterDraws draws) =>
        Assert.Equal(expected, Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(draws, Token)).Message);

    private static (Model Model, Expr Mu, Expr Sd) Declare(Action<Model, Expr, Expr>? respond = null)
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 5));
        var sd = model.Parameter("sd", new HalfNormal(2));
        (respond ?? ((m, mean, scale) => m.Observe("y", new Normal(mean, scale), s_y)))(model, mu, sd);
        return (model, mu, sd);
    }

    // Divides the two saved values at each chain and draw. The results must have the same bits.
    private static void AssertRatio(ParameterDraws source, VariableDraws ratio)
    {
        Assert.Equal((source.Chains, source.Draws), (ratio.Chains, ratio.DrawsPerChain));
        for (var chain = 0; chain < source.Chains; chain++)
        {
            for (var draw = 0; draw < source.Draws; draw++)
            {
                var row = source.GetDraw(chain, draw);
                Assert.Equal(row["sd"] / row["mu"], ratio.ChainValues(chain)[draw, 0]);
            }
        }
    }
}
