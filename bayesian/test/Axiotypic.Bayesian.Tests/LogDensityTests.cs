// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Bayesian.Functions;

namespace Axiotypic.Bayesian;

/// <summary>Checks the log density or probability of each observation as an expression against <c>Observe</c>.</summary>
/// <remarks>Other tests compare what <c>Observe</c> adds with values from outside this library.</remarks>
public sealed class LogDensityTests
{
    private static readonly double[] s_shares = [0.2, 0.35, 0.1, 0.6];

    public static TheoryData<string> Distributions => ["Normal", "HalfNormal", "LogNormal", "Beta"];
    public static TheoryData<string> CountDistributions => ["logit", "probability", "log probability", "beta-binomial"];

    [Theory]
    [MemberData(nameof(Distributions))]
    public void TheTermsHaveTheBitsOfObserve(string name)
    {
        foreach (var rows in new[] { 4, 6000 })
        {
            var data = Repeat(s_shares, rows);
            foreach (var byRow in new[] { false, true })
            {
                var direct = Density(byRow ? rows : 1, (model, x) => model.Observe("y", Create(name, x), data));
                var terms = Density(byRow ? rows : 1, (model, x) => model.AddLogDensity(Sum(Create(name, x).LogDensity(data))));
                Assert.Equal(direct, terms);
            }
        }
    }

    [Theory]
    [MemberData(nameof(CountDistributions))]
    public void TheCountTermsHaveTheBitsOfObserve(string name)
    {
        foreach (var rows in new[] { 4, 6000 })
        {
            var counts = Response.Binomial(Repeat([0, 2, 9, 4], rows), 9);
            foreach (var byRow in new[] { false, true })
            {
                var direct = Density(byRow ? rows : 1, (model, x) => Observe(model, name, x, counts));
                var terms = Density(byRow ? rows : 1, (model, x) => model.AddLogDensity(Sum(LogProbability(name, x, counts))));
                Assert.Equal(direct, terms);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Distributions))]
    public void OneObservedValuePairsWithEveryValueOfAnInput(string name)
    {
        var one = Evaluate(3, x => Create(name, x).LogDensity([0.35]));
        Assert.Equal(3, one.Length);
        Assert.Equal(Evaluate(3, x => Create(name, x).LogDensity([0.35, 0.35, 0.35])), one);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(Evaluate(3, x => Create(name, Gather(x, [i])).LogDensity([0.35]))[0], one[i], 1e-14);
        }
    }

    [Theory]
    [MemberData(nameof(CountDistributions))]
    public void OneCountPairsWithEveryValueOfAnInput(string name)
    {
        var one = Evaluate(3, x => LogProbability(name, x, Response.Binomial([2], 9)));
        Assert.Equal(3, one.Length);
        Assert.Equal(Evaluate(3, x => LogProbability(name, x, Response.Binomial([2, 2, 2], 9))), one);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(Evaluate(3, x => LogProbability(name, Gather(x, [i]), Response.Binomial([2], 9)))[0], one[i], 1e-14);
        }
    }

    [Fact]
    public void ASecondInputAloneCanHaveManyValues()
    {
        var values = Evaluate(3, x => new Normal(0, Exp(x)).LogDensity([0.35]));
        for (var i = 0; i < 3; i++)
        {
            var sd = Math.Exp(Position(3)[i]);
            Assert.Equal(-0.5 * Math.Pow(0.35 / sd, 2) - Math.Log(sd) - (0.5 * Math.Log(2 * Math.PI)), values[i], 1e-14);
        }

        Assert.Equal(3, new BetaBinomial(2, Expr.Constant([1, 2, 3])).LogProbability(Response.Binomial([1], 4)).Length);
    }

    [Fact]
    public void OtherNumberTypesAndLaterChangesToTheDataGiveTheSameTerms()
    {
        double[] data = [1, 2, 3];
        var model = new Model();
        var normal = new Normal(model.Parameter("mean"), 1);
        var terms = normal.LogDensity(data);
        Array.Clear(data);
        int[] counts = [1, 2, 3];
        model.AddLogDensity(Sum(terms) - Sum(normal.LogDensity<int>(counts)));
        Assert.Equal(0, model.Compile().Evaluate([0.3], new double[1]));
        Assert.Equal(3, normal.LogDensity([1m, 2m, 3m]).Length);
    }

    [Fact]
    public void AValueThatObserveRefusesIsRefusedHereToo()
    {
        var normal = new Normal(0, 1);
        Assert.Throws<ArgumentException>("observed", () => normal.LogDensity([]));
        Assert.Throws<ArgumentException>("observed", () => normal.LogDensity([1, double.NaN]));
        Assert.Throws<ArgumentException>("observed", () => normal.LogDensity([double.NegativeInfinity]));
        Assert.Throws<ArgumentException>("observed", () => new HalfNormal(1).LogDensity([1, -1]));
        Assert.Throws<ArgumentException>("observed", () => new Beta(1, 1).LogDensity([1.0]));
        var missing = Response.Binomial<double>([1, double.NaN], 3);
        Assert.Throws<ArgumentException>("counts", () => BinomialLikelihood.FromLogit(0).LogProbability(missing));
        Assert.Throws<ArgumentException>("counts", () => new BetaBinomial(1, 1).LogProbability(missing));
        Assert.Throws<ArgumentNullException>("counts", () => BinomialLikelihood.FromLogit(0).LogProbability(null!));
        Assert.Throws<ArgumentNullException>("counts", () => new BetaBinomial(1, 1).LogProbability(null!));
    }

    [Fact]
    public void LengthsAndModelsMustMatch()
    {
        var three = Expr.Constant([1, 2, 3]);
        Assert.Throws<ArgumentException>("observed", () => new Normal(three, 1).LogDensity([1, 2]));
        Assert.Throws<ArgumentException>("observed", () => new Normal(three, Expr.Constant([1, 2])).LogDensity([1]));
        Assert.Throws<ArgumentException>("counts",
            () => BinomialLikelihood.FromLogit(three).LogProbability(Response.Binomial([1, 2], 9)));
        Assert.Throws<ArgumentException>("observed",
            () => new Normal(new Model().Parameter("a"), Exp(new Model().Parameter("b"))).LogDensity([1]));
        Assert.Equal(1, new Normal(0, 1).LogDensity([1.0]).Length);
    }

    // The group keys and the element names of an input must survive, so that a result can have them too.
    [Theory]
    [MemberData(nameof(Distributions))]
    [MemberData(nameof(CountDistributions))]
    public void TheTermsKeepTheGroupsAndTheOrderOfAnInput(string name)
    {
        var groups = Dimension.ForGroups(GroupIndex.Create(Series.Create(["a", "b", "c"], name: "site"), ["a", "b", "c"]));
        var model = new Model();
        model.Deterministic("grouped", Exp(Terms(model.Parameter("x", groups))), groups);

        var named = model.Parameter("named", new Dimension("site", ["a", "b", "c"]));
        Assert.Throws<ArgumentException>("dimension",
            () => model.Deterministic("reordered", Terms(named), new Dimension("site", ["c", "b", "a"])));

        Expr Terms(Expr x) => name is "Normal" or "HalfNormal" or "LogNormal" or "Beta"
            ? Create(name, x).LogDensity([0.2, 0.35, 0.1])
            : LogProbability(name, x, Response.Binomial([0, 2, 9], 9));
    }

    // Neither chance can explain both counts, so each term is minus infinity for one of them.
    [Fact]
    public void AMixtureCanHaveACountThatOneOfItsPartsCannotGive()
    {
        var counts = Response.Binomial([0, 3], 3);
        var model = new Model();
        var share = model.Parameter("share", new Beta(1, 1));
        var never = BinomialLikelihood.FromProbability(0).LogProbability(counts);
        var always = BinomialLikelihood.FromProbability(1).LogProbability(counts);
        model.AddLogDensity(Sum(LogAddExp(Log(share) + never, Log(1 - share) + always)));
        var gradient = new double[1];
        // At a share of p the density is p (1 − p) of the data times p (1 − p) for the change of variables.
        Assert.Equal(4 * Math.Log(0.5), model.Compile().Evaluate([0], gradient), 1e-14);
        Assert.Equal(0, gradient[0], 1e-14);
    }

    [Fact]
    public void AMixtureInBlocksGivesTheSameBitsForAnyNumberOfWorkers()
    {
        const int Rows = 20_000;
        var data = Repeat(s_shares, Rows);
        var model = new Model();
        var x = model.Parameter("x", new Dimension("part", 3));
        var sd = Exp(Gather(x, [2]));
        model.AddLogDensity(Sum(LogAddExp(new Normal(Gather(x, [0]), sd).LogDensity(data),
            new Normal(Gather(x, [1]), sd).LogDensity(data)) - Math.Log(2)));
        var target = model.Compile();
        Assert.True(target.RepaysWorkers);
        // Whole vectors would need a value and a derivative of each row for more than ten operations.
        Assert.True(target.WorkspaceLength < 4 * Rows);
        var expected = new double[3];
        var value = target.Evaluate([0.1, 0.5, -1], expected, 1, out _);
        Assert.Equal(data.Sum(y => Math.Log((Term(y, 0.1) + Term(y, 0.5)) / 2)), value, 1e-8);
        foreach (var workers in new[] { 2, 3, 8 })
        {
            var gradient = new double[3];
            Assert.Equal(value, target.Evaluate([0.1, 0.5, -1], gradient, workers, out _));
            Assert.Equal(expected, gradient);
        }

        static double Term(double y, double mean) =>
            Math.Exp(-0.5 * Math.Pow((y - mean) * Math.E, 2)) * Math.E / Math.Sqrt(2 * Math.PI);
    }

    private static RealDistribution Create(string name, Expr x) => name switch
    {
        "Normal" => new Normal(x, Exp(0.3 * x)),
        "HalfNormal" => new HalfNormal(Exp(x)),
        "LogNormal" => new LogNormal(x, 0.8),
        _ => new Beta(Exp(x), 2),
    };

    private static Expr LogProbability(string name, Expr x, BinomialResponse counts) => name == "beta-binomial"
        ? Shapes(x).LogProbability(counts)
        : Binomial(name, x).LogProbability(counts);

    private static void Observe(Model model, string name, Expr x, BinomialResponse counts)
    {
        if (name == "beta-binomial")
        {
            model.Observe("y", Shapes(x), counts);
        }
        else
        {
            model.Observe("y", Binomial(name, x), counts);
        }
    }

    private static BetaBinomial Shapes(Expr x) => new(Exp(x), 2);

    private static BinomialLikelihood Binomial(string name, Expr x) => name switch
    {
        "logit" => BinomialLikelihood.FromLogit(x),
        "probability" => BinomialLikelihood.FromProbability(0.1 + (0.8 * Logistic(x))),
        _ => BinomialLikelihood.FromProbability(Exp(-Exp(x))),
    };

    private static double[] Position(int length) => [.. Enumerable.Range(0, length).Select(i => 0.4 - (0.3 * (i % 5)))];

    private static T[] Repeat<T>(T[] values, int length) =>
        [.. Enumerable.Range(0, length).Select(i => values[i % values.Length])];

    // Returns the density and then its gradient.
    private static double[] Density(int length, Action<Model, Expr> add)
    {
        var model = new Model();
        add(model, model.Parameter("x", new Dimension("element", length)));
        var gradient = new double[length];
        var value = model.Compile().Evaluate(Position(length), gradient);
        Assert.True(double.IsFinite(value));
        return [value, .. gradient];
    }

    // Reads each term from the derivative of the sum with weights, which are parameters.
    private static double[] Evaluate(int length, Func<Expr, Expr> create)
    {
        var model = new Model();
        var terms = create(model.Parameter("x", new Dimension("element", length)));
        var weights = model.Parameter("weight", new Dimension("term", terms.Length));
        model.AddLogDensity(Sum(weights * terms));
        var gradient = new double[length + terms.Length];
        model.Compile().Evaluate([.. Position(length), .. new double[terms.Length]], gradient);
        return gradient[length..];
    }
}
